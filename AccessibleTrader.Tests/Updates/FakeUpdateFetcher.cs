using AccessibleTrader.Core.Services.Updates;

namespace AccessibleTrader.Tests.Updates;

/// <summary>Canned answers by URL; a missing URL is a 404.</summary>
internal sealed class FakeUpdateFetcher : IUpdateFetcher
{
    public readonly Dictionary<string, byte[]> Files = new();
    public Exception? Throw;
    /// <summary>When set, every request waits for it, so a test can see the updater mid-check.</summary>
    public Task? Gate;
    public readonly List<string> Asked = new();
    /// <summary>The progress reported during a download, after the first half is written.</summary>
    public double[] Steps = { 0.5, 1.0 };

    public async Task<byte[]?> GetAsync(Uri uri, CancellationToken ct)
    {
        Asked.Add(uri.ToString());
        if (Gate != null) await Gate;
        if (Throw != null) throw Throw;
        return Files.TryGetValue(uri.ToString(), out var b) ? b : null;
    }

    public async Task<bool> DownloadAsync(Uri uri, Stream to, IProgress<double>? progress, CancellationToken ct)
    {
        Asked.Add(uri.ToString());
        if (Throw != null) throw Throw;
        if (!Files.TryGetValue(uri.ToString(), out var b)) return false;
        int half = b.Length / 2;
        await to.WriteAsync(b.AsMemory(0, half), ct);
        foreach (double s in Steps[..^1]) progress?.Report(s);
        await to.WriteAsync(b.AsMemory(half), ct);
        progress?.Report(Steps[^1]);
        return true;
    }
}
