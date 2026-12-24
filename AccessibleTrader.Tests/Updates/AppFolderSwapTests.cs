using AccessibleTrader.Launcher;
using Xunit;

namespace AccessibleTrader.Tests.Updates;

/// <summary>
/// The Windows launcher's update swap (AccessibleTrader.Launcher/AppFolderSwap.cs), the same rule
/// as the starter scripts that <see cref="StarterScriptUpdateTests"/> run.
/// </summary>
public class AppFolderSwapTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "att-swap-" + Guid.NewGuid().ToString("N"));

    public AppFolderSwapTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try { Directory.Delete(_root, true); } catch (IOException) { }
    }

    private string P(params string[] parts) => Path.Combine(new[] { _root }.Concat(parts).ToArray());

    private void Folder(string name, string version, bool complete = false)
    {
        Directory.CreateDirectory(P(name));
        File.WriteAllText(P(name, "version.txt"), version);
        if (complete) File.WriteAllText(P(name, AppFolderSwap.CompleteMark), "");
    }

    private string Version() => File.ReadAllText(P("app", "version.txt"));

    [Fact]
    public void A_finished_update_replaces_app_and_leaves_nothing_behind()
    {
        Folder("app", "v1");
        Folder("app.new", "v2", complete: true);
        Folder("app.old", "v0");   // left by an earlier swap that was stopped

        Assert.Equal(AppFolderSwap.Result.Installed, AppFolderSwap.Apply(_root));

        Assert.Equal("v2", Version());
        Assert.False(Directory.Exists(P("app.new")));
        Assert.False(Directory.Exists(P("app.old")));
        Assert.False(File.Exists(P("app", AppFolderSwap.CompleteMark)));
    }

    [Fact]
    public void An_unfinished_download_is_removed_and_app_is_untouched()
    {
        Folder("app", "v1");
        Folder("app.new", "v2");

        Assert.Equal(AppFolderSwap.Result.Unfinished, AppFolderSwap.Apply(_root));

        Assert.Equal("v1", Version());
        Assert.False(Directory.Exists(P("app.new")));
    }

    [Fact]
    public void Nothing_waiting_changes_nothing()
    {
        Folder("app", "v1");
        Assert.Equal(AppFolderSwap.Result.NothingWaiting, AppFolderSwap.Apply(_root));
        Assert.Equal("v1", Version());
    }

    [Fact]
    public void When_app_cannot_be_moved_it_is_tried_again_then_left_as_it_was()
    {
        // No app folder at all: the first rename fails every time.
        Folder("app.new", "v2", complete: true);
        int sleeps = 0;

        Assert.Equal(AppFolderSwap.Result.Failed, AppFolderSwap.Apply(_root, attempts: 3, sleep: _ => sleeps++));

        Assert.Equal(2, sleeps);
        Assert.True(File.Exists(P("app.new", AppFolderSwap.CompleteMark)), "the update is kept for the next start");
    }

    [Fact]
    public void When_the_new_folder_cannot_take_its_place_the_old_app_is_put_back()
    {
        Folder("app", "v1");
        Folder("app.new", "v2", complete: true);
        void Move(string from, string to)
        {
            if (from.EndsWith("app.new", StringComparison.Ordinal)) throw new IOException("in use");
            Directory.Move(from, to);
        }

        Assert.Equal(AppFolderSwap.Result.Failed, AppFolderSwap.Apply(_root, move: Move));

        Assert.Equal("v1", Version());
        Assert.False(Directory.Exists(P("app.old")));
    }

    [Fact]
    public void The_launcher_is_replaced_by_the_copy_the_update_carried_and_the_old_one_deleted_next_time()
    {
        Folder("app", "v2");
        File.WriteAllText(P("app", AppFolderSwap.LauncherCopy), "launcher v2");
        string self = P("Accessible Trader.exe");
        File.WriteAllText(self, "launcher v1");

        Assert.True(AppFolderSwap.ReplaceLauncher(_root, self));
        Assert.Equal("launcher v2", File.ReadAllText(self));
        Assert.Equal("launcher v1", File.ReadAllText(self + ".old"));

        Assert.False(AppFolderSwap.ReplaceLauncher(_root, self), "the same launcher is not copied again");
        AppFolderSwap.RemoveOldLauncher(self);
        Assert.False(File.Exists(self + ".old"));
    }

    [Fact]
    public void An_update_without_a_launcher_copy_leaves_the_launcher_alone()
    {
        Folder("app", "v2");
        string self = P("Accessible Trader.exe");
        File.WriteAllText(self, "launcher v1");
        Assert.False(AppFolderSwap.ReplaceLauncher(_root, self));
        Assert.Equal("launcher v1", File.ReadAllText(self));
    }

    [Fact]
    public void Apply_update_waits_for_the_app_swaps_replaces_the_launcher_and_passes_the_rest_on()
    {
        Folder("app", "v1");
        Folder("app.new", "v2", complete: true);
        File.WriteAllText(P("app.new", AppFolderSwap.LauncherCopy), "launcher v2");
        string self = P("Accessible Trader.exe");
        File.WriteAllText(self, "launcher v1");
        int waited = 0;

        var rest = AppFolderSwap.BeforeStart(_root, self, new[] { "--apply-update", "4242", "--no-launch" },
            pid => waited = pid);

        Assert.Equal(4242, waited);
        Assert.Equal(new[] { "--no-launch" }, rest);
        Assert.Equal("v2", Version());
        Assert.Equal("launcher v2", File.ReadAllText(self));
    }

    [Fact]
    public void A_plain_start_applies_a_waiting_update_once_and_keeps_every_argument()
    {
        Folder("app.new", "v2", complete: true);   // no app: the rename fails
        int sleeps = 0, waited = 0;
        var rest = AppFolderSwap.BeforeStart(_root, P("Accessible Trader.exe"), new[] { "--no-launch" },
            pid => waited++, _ => sleeps++);
        Assert.Equal(new[] { "--no-launch" }, rest);
        Assert.Equal(0, sleeps);
        Assert.Equal(0, waited);

        BeforeStartWithApplyUpdate();
        Assert.Equal(19, sleeps);

        void BeforeStartWithApplyUpdate() => AppFolderSwap.BeforeStart(_root, P("Accessible Trader.exe"),
            new[] { "--apply-update", "1" }, _ => { }, _ => sleeps++);
    }

    [Fact]
    public void An_old_launcher_left_from_the_last_update_is_deleted_at_start()
    {
        string self = P("Accessible Trader.exe");
        File.WriteAllText(self + ".old", "launcher v1");
        AppFolderSwap.BeforeStart(_root, self, Array.Empty<string>(), _ => { });
        Assert.False(File.Exists(self + ".old"));
    }

    [Fact]
    public void A_launcher_path_that_is_not_there_is_left_alone_without_an_error()
    {
        Folder("app", "v2");
        File.WriteAllText(P("app", AppFolderSwap.LauncherCopy), "launcher v2");
        string self = P("not here.exe");   // Environment.ProcessPath was null and the guess is wrong
        Assert.False(AppFolderSwap.ReplaceLauncher(_root, self));
        Assert.False(File.Exists(self));
    }
}
