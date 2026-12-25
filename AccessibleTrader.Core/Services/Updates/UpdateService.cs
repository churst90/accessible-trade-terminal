namespace AccessibleTrader.Core.Services.Updates;

/// <summary>A newer version to tell the user about.</summary>
/// <param name="InstallsItself">False for the Mac app, which offers the download page instead.</param>
public sealed record UpdateOffer(UpdateVersion Version, UpdateVersion Running, Uri? Notes, bool InstallsItself);

/// <summary>Opens the update window in this terminal (its window publishes it on its own bus).</summary>
public sealed record OpenUpdateWindowEvent(UpdateOffer Offer);

public enum UpdatePhase { Idle, Checking, Downloading, Installing, Failed }

/// <summary>
/// What the update window and the Updates tab both show. They share this one state, so closing
/// the window during a download does not stop it and the tab shows the same progress line.
/// </summary>
public sealed record UpdateStatus(UpdatePhase Phase, string? Progress, UpdateState State)
{
    public UpdateVersion? Available(UpdateVersion running) =>
        UpdateVersion.TryParse(State.AvailableVersion, out var v) && v > running ? v : null;
}

/// <summary>What the head does with an update: the chime, the window or the toast, and speech.</summary>
public interface IUpdatePresenter
{
    /// <summary>
    /// The chime, then the window when the terminal is open (or when it next opens, if it is busy)
    /// or a desktop notification when the browser is closed. Called once per version, after
    /// <c>update-state.json</c> records it.
    /// </summary>
    Task AnnounceAsync(UpdateOffer offer);

    /// <summary>One sentence on the Interface channel.</summary>
    void Speak(string sentence);

    /// <summary>
    /// Starts what <paramref name="plan"/> names and ends the app with its exit code. Returns only
    /// when that could not be done, with the sentence that says so.
    /// </summary>
    Task<string> HandOverAsync(UpdateRestartPlan plan);
}

/// <summary>
/// The updater while the terminal runs (docs/UPDATER_DESIGN.md sections 3 to 5): a check at
/// startup and every hour, each new version announced once, and one download at a time shared by
/// the window and the Updates tab. With no package marker it does nothing.
/// </summary>
public sealed class UpdateService
{
    public static readonly TimeSpan CheckEvery = TimeSpan.FromHours(1);

    private readonly UpdateChecker _checker;
    private readonly UpdateInstaller _installer;
    private readonly UpdateStateStore _store;
    private readonly IUpdatePresenter _presenter;
    private readonly string _appDirectory;
    private readonly string _downloadDirectory;
    private readonly Func<DateTime> _utcNow;
    private readonly Func<TimeSpan, CancellationToken, Task> _delay;
    private readonly SemaphoreSlim _busy = new(1, 1);

    private UpdateManifest? _manifest;      // the last verified one, for the download
    private string? _dismissedThisRun;      // Not now

    public UpdateService(UpdatePackage? package, UpdateVersion running, UpdateChecker checker, UpdateInstaller installer,
        UpdateStateStore store, IUpdatePresenter presenter, string appDirectory, string downloadDirectory,
        Func<DateTime>? utcNow = null, Func<TimeSpan, CancellationToken, Task>? delay = null)
    {
        Package = package;
        Running = running;
        _checker = checker;
        _installer = installer;
        _store = store;
        _presenter = presenter;
        _appDirectory = appDirectory;
        _downloadDirectory = downloadDirectory;
        _utcNow = utcNow ?? (() => DateTime.UtcNow);
        _delay = delay ?? Task.Delay;
        Status = new(UpdatePhase.Idle, null, UpdateState.Empty);
    }

    /// <summary>
    /// The updater for the copy running now: its marker (none when run from source, so it does
    /// nothing), the website, and <c>update-state.json</c> and the download folder in app data.
    /// </summary>
    public static UpdateService ForThisCopy(IPlatformPathService paths, IUpdatePresenter presenter, HttpClient http,
        string? appDirectory = null)
    {
        string app = appDirectory ?? AppContext.BaseDirectory;
        var found = UpdateVersion.Running();
        var package = found == null ? null : UpdatePackage.Detect(app);
        UpdateVersion running = found ?? new UpdateVersion(0, 0, 0);
        var fetch = new HttpUpdateFetcher(http, running, package?.Kind ?? "none");
        return new UpdateService(package, running, new UpdateChecker(fetch), new UpdateInstaller(fetch),
            new UpdateStateStore(paths), presenter, app, Path.Combine(paths.AppDataDirectory, DownloadFolder));
    }

    /// <summary>Where a download waits to be checked, inside app data.</summary>
    public const string DownloadFolder = "updates";

    /// <summary>This copy's marker; null when it did not come from a release download.</summary>
    public UpdatePackage? Package { get; }
    public UpdateVersion Running { get; }
    public bool Enabled => Package != null;
    public UpdateStatus Status { get; private set; }
    public event Action? Changed;

    /// <summary>True once <see cref="LoadAsync"/> has read the state, so the startup window can be offered.</summary>
    public bool IsLoaded { get; private set; }

    /// <summary>Reads <c>update-state.json</c> so the tab and the startup window have it.</summary>
    public async Task LoadAsync()
    {
        var state = await _store.ReadAsync().ConfigureAwait(false);
        if (state.InstallingVersion != null)
            state = await _store.MutateAsync(s => UpdateRules.Started(s, Running)).ConfigureAwait(false);
        IsLoaded = true;
        Set(Status with { State = state });
    }

    /// <summary>
    /// The version the window offers when the terminal opens, or null: a newer one is known, not
    /// skipped, and not put off with Not now in this run.
    /// </summary>
    public UpdateOffer? OfferAtStartup()
    {
        if (!Enabled || UpdateRules.ToOfferAtStartup(Status.State, Running) is not { } v) return null;
        if (_dismissedThisRun == v.ToString()) return null;
        return Offer(v, Status.State);
    }

    /// <summary>The newer version known, for the Updates tab: shown even when skipped or put off.</summary>
    public UpdateOffer? Known() => Enabled && Status.Available(Running) is { } v ? Offer(v, Status.State) : null;

    /// <summary>
    /// The sentence after an update ("Accessible Trader 2.19.1 is installed.", or that it was put
    /// back), once: the first window to ask gets it and it is cleared.
    /// </summary>
    public async Task<string?> TakeAfterUpdateNoticeAsync()
    {
        if (!Enabled || Status.State.AfterUpdateNotice == null) return null;
        string? notice = null;
        var state = await _store.MutateAsync(s =>
        {
            notice = s.AfterUpdateNotice;
            return s with { AfterUpdateNotice = null };
        }).ConfigureAwait(false);
        Set(Status with { State = state });
        return notice;
    }

    /// <summary>Not now: the window is not offered again for this version in this run.</summary>
    public void NotNow(UpdateVersion v)
    {
        _dismissedThisRun = v.ToString();
        // Another tab waiting to offer it hears this and drops it.
        Changed?.Invoke();
    }

    /// <summary>
    /// Checks now, then every hour while <paramref name="autoCheck"/> is on. A check that fails
    /// is recorded and says nothing; the next one tries again.
    /// </summary>
    public async Task RunAsync(Func<bool> autoCheck, CancellationToken ct)
    {
        if (!Enabled) return;
        while (!ct.IsCancellationRequested)
        {
            if (autoCheck()) await CheckAsync(announce: true, ct).ConfigureAwait(false);
            try { await _delay(CheckEvery, ct).ConfigureAwait(false); }
            catch (OperationCanceledException) { return; }
        }
    }

    /// <summary>
    /// Check now, from the Updates tab. The result is shown there, so a version found this way is
    /// recorded as announced and does not open the window or chime.
    /// </summary>
    public Task<UpdateCheckResult?> CheckNowAsync(CancellationToken ct) => CheckAsync(announce: false, ct);

    private async Task<UpdateCheckResult?> CheckAsync(bool announce, CancellationToken ct)
    {
        if (Package == null || !await _busy.WaitAsync(0, ct).ConfigureAwait(false)) return null;
        UpdateOffer? toAnnounce = null;
        UpdateCheckResult result;
        try
        {
            Set(Status with { Phase = UpdatePhase.Checking, Progress = null });
            result = await _checker.CheckAsync(Running, Package, ct).ConfigureAwait(false);
            if (result.Manifest != null) _manifest = result.Manifest;
            // Recorded before anything is said or shown, so a restart loop cannot repeat it.
            var state = await _store.MutateAsync(s =>
            {
                var next = UpdateRules.Checked(s, result, _utcNow());
                if (UpdateRules.ToAnnounce(next, Running) is { } v)
                {
                    if (announce) toAnnounce = Offer(v, next);
                    next = UpdateRules.Announced(next, v);
                }
                return next;
            }).ConfigureAwait(false);
            Set(new(UpdatePhase.Idle, null, state));
        }
        finally
        {
            _busy.Release();
        }
        if (toAnnounce != null) await _presenter.AnnounceAsync(toAnnounce).ConfigureAwait(false);
        return result;
    }

    public async Task SkipAsync(UpdateVersion v)
    {
        Set(Status with { State = await _store.MutateAsync(s => UpdateRules.Skipped(s, v)).ConfigureAwait(false) });
    }

    public async Task StopSkippingAsync()
    {
        Set(Status with { State = await _store.MutateAsync(UpdateRules.StopSkipping).ConfigureAwait(false) });
    }

    /// <summary>
    /// Downloads, checks and installs the known version, speaking the start, each quarter and the
    /// result on the Interface channel. Returns false, with the reason spoken and kept in
    /// <see cref="UpdateStatus.Progress"/>, when it did not install; on success the app ends.
    /// </summary>
    public async Task<bool> InstallAsync(CancellationToken ct)
    {
        if (Package is not { InstallsItself: true } || !await _busy.WaitAsync(0, ct).ConfigureAwait(false)) return false;
        try
        {
            if (Status.Available(Running) is not { } v) return Fail("No newer version is known. Choose Check now.");

            if (_manifest?.Version != v)
            {
                // Known from an earlier run: fetch and verify its manifest again before downloading.
                Set(Status with { Phase = UpdatePhase.Checking, Progress = null });
                var check = await _checker.CheckAsync(Running, Package, ct).ConfigureAwait(false);
                if (check.Manifest != null) _manifest = check.Manifest;
                if (check.Manifest?.Version != v)
                {
                    // The user agreed to v, so nothing else goes in without asking again. The check
                    // is recorded, so the tab shows what the website offers now.
                    if (check.Outcome != UpdateCheckOutcome.Failed)
                        Set(Status with { State = await _store.MutateAsync(s =>
                        {
                            var next = UpdateRules.Checked(s, check, _utcNow());
                            return check.Available is { } newer ? UpdateRules.Announced(next, newer) : next;
                        }).ConfigureAwait(false) });
                    return Fail(check.Outcome switch
                    {
                        UpdateCheckOutcome.UpToDate => $"Version {v} is no longer offered. You are up to date.",
                        UpdateCheckOutcome.Available => $"Version {check.Available} has replaced {v} on the website. "
                            + $"Nothing was installed. Download again to install {check.Available}.",
                        _ => check.Message,
                    });
                }
            }

            string start = $"Downloading Accessible Trader {v}.";
            _presenter.Speak(start);
            Set(Status with { Phase = UpdatePhase.Downloading, Progress = start });
            var said = new Quarters(this, v);
            var staged = await _installer.StageAsync(_manifest!, Package, _appDirectory, _downloadDirectory, said, ct)
                .ConfigureAwait(false);
            if (!staged.Ok) return Fail(staged.Message);

            var plan = UpdateInstaller.PlanRestart(staged.Staged!, _appDirectory, Environment.ProcessId,
                Environment.GetEnvironmentVariable(UpdateInstaller.StarterVariable));
            if (plan.Problem != null) return Fail(plan.Problem);

            string installing = $"Installing Accessible Trader {v}. The terminal will close and open again.";
            _presenter.Speak(installing);
            // Recorded first, so the next start can say whether it went in.
            var handing = await _store.MutateAsync(s => UpdateRules.HandingOver(s, v)).ConfigureAwait(false);
            Set(Status with { Phase = UpdatePhase.Installing, Progress = installing, State = handing });
            string result = await _presenter.HandOverAsync(plan).ConfigureAwait(false);
            // Nothing was started, so there is nothing to report at the next start. When the app
            // merely did not close, the launcher or starter is waiting and the record stays.
            if (result != UpdateHandOver.DidNotClose)
                Set(Status with { State = await _store.MutateAsync(UpdateRules.HandOverFailed).ConfigureAwait(false) });
            return Fail(result);
        }
        finally
        {
            _busy.Release();
        }
    }

    /// <summary>Speaks 25, 50 and 75 percent, each once. The end is said by what follows.</summary>
    private sealed class Quarters(UpdateService owner, UpdateVersion v) : IProgress<double>
    {
        private int _said;
        public void Report(double fraction)
        {
            if (!(fraction < 1)) return;
            int quarter = (int)(fraction * 4);
            if (quarter <= _said) return;
            _said = quarter;
            string line = $"Downloaded {quarter * 25} percent of Accessible Trader {v}.";
            owner._presenter.Speak(line);
            owner.Set(owner.Status with { Progress = line });
        }
    }

    private bool Fail(string message)
    {
        _presenter.Speak(message);
        Set(Status with { Phase = UpdatePhase.Failed, Progress = message });
        return false;
    }

    private UpdateOffer Offer(UpdateVersion v, UpdateState state)
    {
        Uri? notes = Uri.TryCreate(state.AvailableNotes, UriKind.Absolute, out var u) ? u : null;
        return new(v, Running, notes, Package?.InstallsItself == true);
    }

    private void Set(UpdateStatus s)
    {
        Status = s;
        Changed?.Invoke();
    }
}
