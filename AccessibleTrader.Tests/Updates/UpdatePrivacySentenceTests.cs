using AccessibleTrader.BlazorClient.Components;
using AccessibleTrader.Core.Services.Updates;
using Xunit;

namespace AccessibleTrader.Tests.Updates;

/// <summary>
/// The Updates tab tells the user what an update check sends. Until 2026-12-25 it said "this version
/// number and your computer's IP address, and nothing else" while the request's User-Agent also named
/// the download kind. These pin the sentence to what the fetcher really sends.
/// </summary>
public class UpdatePrivacySentenceTests
{
    [Fact]
    public void The_privacy_sentence_names_everything_the_user_agent_carries()
    {
        Assert.True(UpdateVersion.TryParse("2.19.0", out var running));
        using var http = new HttpClient();
        var fetcher = new HttpUpdateFetcher(http, running, "linux-browser");

        Assert.Contains("2.19.0", fetcher.UserAgent);
        Assert.Contains("version number", SettingsModal.UpdatePrivacy);
        if (fetcher.UserAgent.Contains("linux-browser", StringComparison.Ordinal))
            Assert.Contains("kind of download", SettingsModal.UpdatePrivacy);
    }

    [Fact]
    public void The_privacy_sentence_does_not_claim_nothing_else_is_sent()
    {
        Assert.DoesNotContain("nothing else", SettingsModal.UpdatePrivacy, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void The_privacy_sentence_says_the_file_list_comes_from_GitHub()
    {
        Assert.StartsWith("https://github.com/", UpdateChecker.ReleaseDownloadBase);
        Assert.Contains("GitHub", SettingsModal.UpdatePrivacy);
    }
}
