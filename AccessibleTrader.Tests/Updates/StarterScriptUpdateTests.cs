using System.Diagnostics;
using System.Runtime.Versioning;
using Xunit;

namespace AccessibleTrader.Tests.Updates;

/// <summary>
/// The Linux and macOS WebHost starters finish an update (docs/UPDATER_DESIGN.md section 5): on
/// exit code 75 they swap app.new in, replace themselves with the starter the update carried, and
/// start the new server with --no-launch. Run here with a fake server, under sh (dash on the CI
/// runners) and bash in POSIX mode, which is what /bin/sh is on a Mac.
/// </summary>
[UnsupportedOSPlatform("windows")]
public class StarterScriptUpdateTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "att-starter-" + Guid.NewGuid().ToString("N"));

    public StarterScriptUpdateTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try { Directory.Delete(_root, true); } catch (IOException) { }
    }

    public static TheoryData<string, string> Shells()
    {
        var d = new TheoryData<string, string>();
        foreach (string starter in new[] { "accessible-trader", "Accessible Trader.command" })
        {
            d.Add(starter, "sh");
            d.Add(starter, "bash --posix");
        }
        return d;
    }

    private static string RepoFile(string relative)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "Directory.Build.props"))) dir = dir.Parent;
        return Path.Combine(dir!.FullName, relative);
    }

    private string Log => Path.Combine(_root, "log");

    /// <summary>A fake server: logs its version, arguments and ATT_STARTER, then runs <paramref name="then"/>.</summary>
    private void Server(string appDir, string version, string then)
    {
        Directory.CreateDirectory(appDir);
        string path = Path.Combine(appDir, "AccessibleTrader.WebHost");
        File.WriteAllText(path, $"#!/bin/sh\necho \"{version} $* starter=$ATT_STARTER cwd=$(basename \"$PWD\")\" >> '{Log}'\n{then}\n");
        File.SetUnixFileMode(path, (UnixFileMode)0b111_101_101);
    }

    private string Starter(string name)
    {
        string path = Path.Combine(_root, name);
        File.Copy(RepoFile(Path.Combine("packaging", "webhost", name)), path);
        File.SetUnixFileMode(path, (UnixFileMode)0b111_101_101);
        return path;
    }

    private static Process Start(string shell, string starter, params string[] args)
    {
        var parts = shell.Split(' ');
        var psi = new ProcessStartInfo(parts[0]) { RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (string p in parts.Skip(1)) psi.ArgumentList.Add(p);
        psi.ArgumentList.Add(starter);
        foreach (string a in args) psi.ArgumentList.Add(a);
        return Process.Start(psi)!;
    }

    private static int Finish(Process p)
    {
        Assert.True(p.WaitForExit(20_000), "the starter did not finish");
        return p.ExitCode;
    }

    /// <summary>The fake v1 stages v2 the way the app does (app.new + .complete) and exits 75.</summary>
    private string StageV2Then75(string? newStarterText = null)
    {
        string appNew = Path.Combine(_root, "app.new");
        string makeV2 = $"mkdir -p '{appNew}' && cp -p '{Path.Combine(_root, "v2", "AccessibleTrader.WebHost")}' '{appNew}/'";
        if (newStarterText != null)
            makeV2 += $" && cp '{Path.Combine(_root, "v2", "starter")}' '{appNew}/'\"$STARTER\"";
        return makeV2 + $" && touch '{appNew}/.complete' && exit 75";
    }

    [Theory]
    [MemberData(nameof(Shells))]
    public void Exit_75_swaps_in_the_update_and_starts_it_without_a_new_browser_tab(string name, string shell)
    {
        if (OperatingSystem.IsWindows()) return;
        Server(Path.Combine(_root, "v2"), "v2", "exit 0");
        Server(Path.Combine(_root, "app"), "v1", StageV2Then75());
        string starter = Starter(name);

        Assert.Equal(0, Finish(Start(shell, starter, "--port", "1")));

        var lines = File.ReadAllLines(Log);
        Assert.Equal(new[]
        {
            "v1 --port 1 starter=restart-on-75 cwd=app",
            "v2 --port 1 --no-launch starter=restart-on-75 cwd=app",
        }, lines);
        Assert.False(Directory.Exists(Path.Combine(_root, "app.new")));
        Assert.False(Directory.Exists(Path.Combine(_root, "app.old")));
        Assert.False(File.Exists(Path.Combine(_root, "app", ".complete")));
    }

    [Theory]
    [MemberData(nameof(Shells))]
    public void The_starter_the_update_carried_replaces_this_one(string name, string shell)
    {
        if (OperatingSystem.IsWindows()) return;
        Server(Path.Combine(_root, "v2"), "v2", "exit 0");
        string newStarter = File.ReadAllText(RepoFile(Path.Combine("packaging", "webhost", name))) + "\n# the starter of v2\n";
        File.WriteAllText(Path.Combine(_root, "v2", "starter"), newStarter);
        Server(Path.Combine(_root, "app"), "v1", "STARTER='" + name + "'; " + StageV2Then75(newStarter));
        string starter = Starter(name);

        Assert.Equal(0, Finish(Start(shell, starter)));

        Assert.Equal(newStarter, File.ReadAllText(starter));
        Assert.Equal(2, File.ReadAllLines(Log).Length);
        Assert.False(File.Exists(starter + ".new"));
        Assert.True(File.GetUnixFileMode(starter).HasFlag(UnixFileMode.UserExecute));
    }

    [Theory]
    [MemberData(nameof(Shells))]
    public void A_finished_update_left_waiting_goes_in_at_the_next_start_and_an_unfinished_one_is_removed(string name, string shell)
    {
        if (OperatingSystem.IsWindows()) return;
        Server(Path.Combine(_root, "app"), "v1", "exit 0");
        Server(Path.Combine(_root, "app.new"), "v2", "exit 0");
        File.WriteAllText(Path.Combine(_root, "app.new", ".complete"), "");
        string starter = Starter(name);
        Assert.Equal(0, Finish(Start(shell, starter)));
        Assert.Equal(new[] { "v2  starter=restart-on-75 cwd=app" }, File.ReadAllLines(Log));

        File.Delete(Log);
        Server(Path.Combine(_root, "app.new"), "v3", "exit 0");   // no .complete: the download stopped
        Assert.Equal(0, Finish(Start(shell, starter)));
        Assert.Equal(new[] { "v2  starter=restart-on-75 cwd=app" }, File.ReadAllLines(Log));
        Assert.False(Directory.Exists(Path.Combine(_root, "app.new")));
    }

    [Theory]
    [MemberData(nameof(Shells))]
    public void Any_other_exit_code_ends_the_starter_with_that_code(string name, string shell)
    {
        if (OperatingSystem.IsWindows()) return;
        Server(Path.Combine(_root, "app"), "v1", "exit 3");
        Assert.Equal(3, Finish(Start(shell, Starter(name))));
        Assert.Single(File.ReadAllLines(Log));
    }

    [Theory]
    [MemberData(nameof(Shells))]
    public void Stopping_the_starter_stops_the_server(string name, string shell)
    {
        if (OperatingSystem.IsWindows()) return;
        string stopped = Path.Combine(_root, "stopped");
        Server(Path.Combine(_root, "app"), "v1",
            // 7, not 143: the starter must end with the server's own code, after the server has ended.
            // Bounded, so a starter that fails to pass the signal on leaves nothing running.
            $"trap 'sleep 0.3; echo term > \"{stopped}\"; exit 7' TERM\ni=0; while [ $i -lt 100 ]; do sleep 0.1; i=$((i+1)); done");
        var p = Start(shell, Starter(name));
        for (int i = 0; i < 100 && !File.Exists(Log); i++) Thread.Sleep(50);
        Thread.Sleep(200);
        Process.Start("kill", new[] { "-TERM", p.Id.ToString() })!.WaitForExit();

        Assert.Equal(7, Finish(p));
        Assert.True(File.Exists(stopped), "the server was not told to stop");
    }

    [Fact]
    public void The_two_starters_share_one_body()
    {
        static string Body(string name)
        {
            string text = File.ReadAllText(RepoFile(Path.Combine("packaging", "webhost", name)));
            return text[text.IndexOf("\n# Updates (", StringComparison.Ordinal)..];
        }
        Assert.Equal(Body("accessible-trader"), Body("Accessible Trader.command"));
    }
}
