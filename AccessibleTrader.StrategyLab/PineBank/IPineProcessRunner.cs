using System.Diagnostics;

namespace AccessibleTrader.StrategyLab.PineBank;

public sealed record PineProcessOutcome(
    int ExitCode,
    string StandardOutput,
    string StandardError,
    bool TimedOut,
    bool Cancelled);

public interface IPineProcessRunner
{
    PineProcessOutcome Run(
        string executable,
        IReadOnlyList<string> arguments,
        TimeSpan timeout,
        CancellationToken cancellationToken);
}

public sealed class SystemPineProcessRunner : IPineProcessRunner
{
    public PineProcessOutcome Run(
        string executable,
        IReadOnlyList<string> arguments,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested)
            return new PineProcessOutcome(-1, "", "", false, true);

        var startInfo = new ProcessStartInfo
        {
            FileName = executable,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        foreach (string argument in arguments)
            startInfo.ArgumentList.Add(argument);

        using var process = new Process { StartInfo = startInfo };
        process.Start();

        Task<string> stdoutTask = process.StandardOutput.ReadToEndAsync();
        Task<string> stderrTask = process.StandardError.ReadToEndAsync();

        bool timedOut = false;
        bool cancelled = false;
        bool completed;
        try
        {
            completed = process.WaitForExitAsync().Wait(timeout, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            completed = false;
            cancelled = true;
        }
        catch (AggregateException ex) when (ex.InnerException is OperationCanceledException)
        {
            completed = false;
            cancelled = true;
        }

        if (!completed)
        {
            if (!cancelled && cancellationToken.IsCancellationRequested)
                cancelled = true;
            else if (!cancelled)
                timedOut = true;

            try
            {
                if (!process.HasExited) process.Kill(entireProcessTree: true);
            }
            catch
            {
            }
            try { process.WaitForExit(); } catch { }
        }

        string stdout = SafeRead(stdoutTask);
        string stderr = SafeRead(stderrTask);
        int exitCode = -1;
        try { exitCode = process.ExitCode; } catch { }

        return new PineProcessOutcome(exitCode, stdout, stderr, timedOut, cancelled);
    }

    private static string SafeRead(Task<string> task)
    {
        try { return task.GetAwaiter().GetResult(); }
        catch { return ""; }
    }
}
