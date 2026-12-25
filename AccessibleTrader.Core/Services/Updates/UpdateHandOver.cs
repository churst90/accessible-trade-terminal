using System.Diagnostics;

namespace AccessibleTrader.Core.Services.Updates;

/// <summary>
/// The last step of an install, the same on every head: start what the plan names, set its exit
/// code, and end the app. Returns only when that could not be done, with the sentence to say.
/// </summary>
public sealed class UpdateHandOver
{
    public const string DidNotClose = "The terminal did not close. Close it and start it again to finish the update.";

    private readonly Action _stop;

    /// <param name="stop">Ends the app: the server's StopApplication, or the desktop app's quit.</param>
    public UpdateHandOver(Action stop) => _stop = stop;

    /// <summary>Test seams: what starts the program, what sets the exit code, and how long to
    /// wait for the app to end before saying it did not.</summary>
    public Func<ProcessStartInfo, Process?> Start { get; set; } = Process.Start;
    public Action<int> SetExitCode { get; set; } = c => Environment.ExitCode = c;
    public TimeSpan StopWait { get; set; } = TimeSpan.FromSeconds(30);

    public static string NotStarted(string file) =>
        $"{Path.GetFileName(file)} could not be started, so nothing was installed. Download the new version from the website.";

    public async Task<string> RunAsync(UpdateRestartPlan plan)
    {
        if (plan.Problem != null) return plan.Problem;
        if (plan.FileName != null)
        {
            var info = new ProcessStartInfo(plan.FileName) { UseShellExecute = false };
            foreach (var a in plan.Arguments) info.ArgumentList.Add(a);
            try
            {
                if (Start(info) == null) return NotStarted(plan.FileName);
            }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or IOException
                or InvalidOperationException or UnauthorizedAccessException)
            {
                return NotStarted(plan.FileName);
            }
        }
        SetExitCode(plan.ExitCode);
        _stop();
        await Task.Delay(StopWait).ConfigureAwait(false);
        return DidNotClose;
    }
}
