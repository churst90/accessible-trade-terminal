using System.Diagnostics;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Updates;
using AccessibleTrader.WebHost.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Newtonsoft.Json.Linq;
using NSubstitute;

namespace AccessibleTrader.Tests.Updates;

/// <summary>
/// The server's half of an update (Cody, 2026-12-24): with the browser closed it chimes and
/// notifies, and it ends the server so the new version can go in.
/// </summary>
public sealed class WebHostUpdateHeadTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "att-updhead-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { Directory.Delete(_root, true); } catch (DirectoryNotFoundException) { }
    }

    private sealed class Spy : IDesktopAlertPresenter
    {
        public readonly List<string> Log = new();
        public bool Lands = true;
        public string Describe() => "spy";
        public void PlayNotificationSound() => Log.Add("alert sound");
        public void PlaySoundFile(string wavPath) => Log.Add($"play {wavPath}");
        public bool CanNotify => true;
        public string DescribeToast() => "spy";
        public bool Notify(string title, string text, bool urgent)
        {
            Log.Add($"notify {title} | {text} | urgent {urgent}");
            return Lands;
        }
        public void Speak(string text) => Log.Add($"say {text}");
    }

    private sealed class Rig : IDisposable
    {
        public readonly Spy Presenter = new();
        public readonly IHostApplicationLifetime Lifetime = Substitute.For<IHostApplicationLifetime>();
        public readonly WebHostUpdateHead Head;
        public readonly List<ProcessStartInfo> Started = new();
        public int? ExitCode;
        public readonly TimeSpan BuiltStopWait;
        private readonly ServiceProvider _sp;
        private readonly HeadlessSession _session;

        public Rig(string root, bool interfaceSounds = true)
        {
            var settings = Substitute.For<ISettingsManager>();
            settings.GetSetting(SettingsKeys.InterfaceEarconsEnabled).Returns(JToken.FromObject(interfaceSounds));
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddSingleton(settings);
            _sp = services.BuildServiceProvider();
            _session = new HeadlessSession(_sp.GetRequiredService<IServiceScopeFactory>(), NullLogger<HeadlessSession>.Instance);

            var paths = Substitute.For<IPlatformPathService>();
            paths.AppDataDirectory.Returns(root);
            Head = new WebHostUpdateHead(Presenter, _session, Lifetime, paths, NullLogger<WebHostUpdateHead>.Instance);
            Head.HandOver.Start = info => { Started.Add(info); return Process.GetCurrentProcess(); };
            Head.HandOver.SetExitCode = c => ExitCode = c;
            BuiltStopWait = Head.HandOver.StopWait;
            Head.HandOver.StopWait = TimeSpan.Zero;
        }

        public void Dispose() { _session.Dispose(); _sp.Dispose(); }
    }

    [Fact]
    public void The_chime_is_the_update_chime_written_to_the_sounds_folder()
    {
        using var rig = new Rig(_root);
        rig.Head.PlayChime();

        string file = Path.Combine(_root, "sounds", UpdateChime.FileName);
        Assert.Equal(new[] { $"play {file}" }, rig.Presenter.Log);
        Assert.Equal(UpdateChime.Wav(), File.ReadAllBytes(file));
    }

    [Fact]
    public void With_interface_sounds_off_there_is_no_chime()
    {
        using var rig = new Rig(_root, interfaceSounds: false);
        rig.Head.PlayChime();
        Assert.Empty(rig.Presenter.Log);
    }

    [Fact]
    public void The_notification_is_not_urgent_and_says_whether_it_landed()
    {
        using var rig = new Rig(_root);
        rig.Presenter.Lands = false;
        Assert.False(rig.Head.Notify("Accessible Trader 2.19.0 is available", UpdateHub.NotificationBody));
        Assert.Equal(new[] { $"notify Accessible Trader 2.19.0 is available | {UpdateHub.NotificationBody} | urgent False" },
            rig.Presenter.Log);
    }

    [Fact]
    public async Task The_launcher_is_started_with_its_arguments_and_the_server_stops()
    {
        using var rig = new Rig(_root);
        var plan = new UpdateRestartPlan("/x/Accessible Trader.exe", new[] { "--apply-update", "42", "--no-launch" }, 0);

        Assert.Equal(UpdateHandOver.DidNotClose, await rig.Head.HandOverAsync(plan));

        var info = Assert.Single(rig.Started);
        Assert.Equal("/x/Accessible Trader.exe", info.FileName);
        Assert.Equal(new[] { "--apply-update", "42", "--no-launch" }, info.ArgumentList);
        Assert.False(info.UseShellExecute);
        Assert.Equal(0, rig.ExitCode);
        rig.Lifetime.Received(1).StopApplication();
    }

    [Fact]
    public async Task A_starter_restart_stops_with_exit_code_75_and_starts_nothing()
    {
        using var rig = new Rig(_root);
        await rig.Head.HandOverAsync(new UpdateRestartPlan(null, Array.Empty<string>(), UpdateInstaller.RestartExitCode));

        Assert.Empty(rig.Started);
        Assert.Equal(75, rig.ExitCode);
        rig.Lifetime.Received(1).StopApplication();
    }

    [Fact]
    public void It_says_the_terminal_did_not_close_only_after_the_host_has_given_up()
    {
        using var rig = new Rig(_root);
        Assert.True(rig.BuiltStopWait > new HostOptions().ShutdownTimeout,
            $"waits {rig.BuiltStopWait}, the host {new HostOptions().ShutdownTimeout}");
    }

    [Fact]
    public async Task A_launcher_that_will_not_start_stops_nothing_and_says_so()
    {
        using var rig = new Rig(_root);
        rig.Head.HandOver.Start = _ => throw new System.ComponentModel.Win32Exception("no");

        string said = await rig.Head.HandOverAsync(new UpdateRestartPlan("/x/Accessible Trader.exe", new[] { "--apply-update", "42" }, 0));

        Assert.Equal(UpdateHandOver.NotStarted("/x/Accessible Trader.exe"), said);
        Assert.Contains("nothing was installed", said);
        Assert.Null(rig.ExitCode);
        rig.Lifetime.DidNotReceive().StopApplication();
    }

    [Fact]
    public async Task A_plan_with_a_problem_is_said_and_nothing_stops()
    {
        using var rig = new Rig(_root);
        string said = await rig.Head.HandOverAsync(new UpdateRestartPlan(null, Array.Empty<string>(), 0, "Use the starter."));

        Assert.Equal("Use the starter.", said);
        Assert.Empty(rig.Started);
        Assert.Null(rig.ExitCode);
        rig.Lifetime.DidNotReceive().StopApplication();
    }

    [Fact]
    public void The_chime_file_is_a_wav_of_the_three_notes()
    {
        byte[] wav = UpdateChime.Wav(22050);
        Assert.Equal("RIFF", System.Text.Encoding.ASCII.GetString(wav, 0, 4));
        Assert.Equal("WAVE", System.Text.Encoding.ASCII.GetString(wav, 8, 4));
        double seconds = (wav.Length - 44) / 2.0 / 22050;
        Assert.InRange(seconds, 0.76, 0.78);   // the last note starts at 320 ms and holds 450 ms
        // Sound at each note's start, not silence.
        foreach (var n in UpdateChime.Notes)
        {
            int at = 44 + 2 * (int)(n.StartMs / 1000 * 22050 + 200);
            int peak = 0;
            for (int i = 0; i < 200; i++) peak = Math.Max(peak, Math.Abs((int)BitConverter.ToInt16(wav, at + 2 * i)));
            Assert.True(peak > 3000, $"note at {n.StartMs} ms is silent ({peak})");
        }
    }
}
