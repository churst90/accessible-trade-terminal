namespace AccessibleTrader.Core.Services
{
    /// <summary>
    /// What startup says about plugin trust (2026-12-19). Before this, a refused plugin and a
    /// plugin loaded with no check were both reported only to the log, which the desktop app does
    /// not keep: a user who installed a plugin heard nothing when it did not load, and a user with
    /// the allow-everything switch on heard nothing about the files it let through.
    /// </summary>
    public static class PluginTrustAnnouncement
    {
        /// <summary>Names spoken before "and N more": a folder of twenty refused files should not
        /// be a minute of speech.</summary>
        internal const int MaxNamesSpoken = 5;

        /// <summary>
        /// One sentence group for startup, or null when there is nothing to say. The switch comes
        /// first because it is the bigger risk, and it is said on every start while it is on.
        /// <paramref name="userCanTrust"/> is false on the hosted site, which says nothing: its
        /// plugin folders are the server's business, not the visitor's.
        /// </summary>
        public static string? Compose(PluginTrustPolicy policy, bool userCanTrust)
        {
            if (!userCanTrust) return null;
            var parts = new List<string>();

            if (policy.UnverifiedAllowedBySwitch)
            {
                parts.Add("Warning: unverified plugins are allowed. The allow unverified plugins environment variable is on, so plugin files load without a check.");
                var unchecked_ = policy.LoadedUnverified;
                if (unchecked_.Count > 0)
                    parts.Add($"Plugins loaded without a check: {Names(unchecked_)}.");
            }

            var refused = policy.Refused;
            if (refused.Count == 1)
                parts.Add($"1 plugin was not loaded because you have not trusted it: {Names(refused)}. To trust it, open Settings, Plugins tab.");
            else if (refused.Count > 1)
                parts.Add($"{refused.Count} plugins were not loaded because you have not trusted them: {Names(refused)}. To trust one, open Settings, Plugins tab.");

            return parts.Count == 0 ? null : string.Join(" ", parts);
        }

        private static string Names(IReadOnlyList<PluginFileRecord> plugins)
        {
            var names = plugins.Select(p => p.Name).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            var spoken = string.Join(", ", names.Take(MaxNamesSpoken));
            return names.Count > MaxNamesSpoken ? $"{spoken} and {names.Count - MaxNamesSpoken} more" : spoken;
        }
    }
}
