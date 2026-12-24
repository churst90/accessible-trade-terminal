using AccessibleTrader.Core.Services.Updates;

namespace AccessibleTrader.Tests.Updates;

/// <summary>Canned answers by URL; a missing URL is a 404.</summary>
internal sealed class FakeUpdateFetcher : IUpdateFetcher
{
    public readonly Dictionary<string, byte[]> Files = new();
    public Exception? Throw;
    public readonly List<string> Asked = new();

    public Task<byte[]?> GetAsync(Uri uri, CancellationToken ct)
    {
        Asked.Add(uri.ToString());
        if (Throw != null) throw Throw;
        return Task.FromResult(Files.TryGetValue(uri.ToString(), out var b) ? b : null);
    }

    public async Task<bool> DownloadAsync(Uri uri, Stream to, IProgress<double>? progress, CancellationToken ct)
    {
        Asked.Add(uri.ToString());
        if (Throw != null) throw Throw;
        if (!Files.TryGetValue(uri.ToString(), out var b)) return false;
        int half = b.Length / 2;
        await to.WriteAsync(b.AsMemory(0, half), ct);
        progress?.Report(0.5);
        await to.WriteAsync(b.AsMemory(half), ct);
        progress?.Report(1.0);
        return true;
    }
}
