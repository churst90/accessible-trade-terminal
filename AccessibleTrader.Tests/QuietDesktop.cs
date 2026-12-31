using System.Runtime.CompilerServices;

namespace AccessibleTrader.Tests
{
    /// <summary>
    /// Runs as this test assembly loads, before any test: sets
    /// <see cref="AccessibleTrader.WebHost.Services.DesktopOutput.Variable"/> so that no host this
    /// suite starts plays chart tones through the speakers, speaks through spd-say or Orca, raises
    /// notifications or opens a browser. A suite run on Cody's machine did all of that, while he
    /// was working, until 2026-10-01. Child processes inherit it.
    /// <see cref="QuietDesktopTests"/> checks it took effect.
    /// </summary>
    internal static class QuietDesktop
    {
        [ModuleInitializer]
        internal static void Engage() =>
            Engage2();

        private static void Engage2()
        {
            Environment.SetEnvironmentVariable(AccessibleTrader.WebHost.Services.DesktopOutput.Variable, "1");
            // No host this suite starts may touch the real keyring, keychain or DPAPI (an unlock prompt
            // on a desktop). The selector reads this and returns the DataProtection files.
            Environment.SetEnvironmentVariable(
                AccessibleTrader.WebHost.Services.SecretStore.SecretStoreSelector.EnvVariable, "file");
        }
    }
}
