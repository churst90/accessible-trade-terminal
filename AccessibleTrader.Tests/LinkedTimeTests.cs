using AccessibleTrader.Core.Services.Sharing;

namespace AccessibleTrader.Tests
{
    /// <summary>
    /// "Last changed" and the update log's times: relative and absolute together, in UTC, as the
    /// accessibility lead set them (docs/SHARED_CHARTS_DESIGN.md).
    /// </summary>
    public class LinkedTimeTests
    {
        private static readonly DateTimeOffset Now = new(2026, 12, 29, 20, 30, 0, TimeSpan.Zero);

        [Theory]
        [InlineData(0, "just now")]
        [InlineData(59, "just now")]
        [InlineData(60, "1 minute ago, at 20:29 UTC")]
        [InlineData(12 * 60, "12 minutes ago, at 20:18 UTC")]
        [InlineData(60 * 60, "1 hour ago, at 19:30 UTC")]
        [InlineData(5 * 3600 + 10, "5 hours ago, at 15:29 UTC")]
        [InlineData(21 * 3600, "yesterday at 23:30 UTC")]
        [InlineData(3 * 86400, "last Saturday at 20:30 UTC")]
        [InlineData(7 * 86400, "on 22 December 2026 at 20:30 UTC")]
        public void SaysHowLongAgoAndWhen(int secondsAgo, string said) =>
            Assert.Equal(said, LinkedTime.Said(Now.AddSeconds(-secondsAgo), Now));

        [Fact]
        public void AnotherZoneIsSaidInUtc() =>
            Assert.Equal("12 minutes ago, at 20:18 UTC",
                LinkedTime.Said(new DateTimeOffset(2026, 12, 29, 15, 18, 0, TimeSpan.FromHours(-5)), Now));

        [Fact]
        public void TheMachineFormIsUtc() =>
            Assert.Equal("2026-12-29T20:18:00Z",
                LinkedTime.Machine(new DateTimeOffset(2026, 12, 29, 15, 18, 0, TimeSpan.FromHours(-5))));
    }
}
