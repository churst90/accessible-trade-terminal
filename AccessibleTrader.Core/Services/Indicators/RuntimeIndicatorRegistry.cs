using System.Collections.Concurrent;
using AccessibleTrader.Sdk.Interfaces;

namespace AccessibleTrader.Core.Services.Indicators
{
    /// <summary>
    /// Providers added while the app runs (an imported Pine script, a runtime-compiled
    /// indicator). The four consumers that keep their own provider lists also ask this one,
    /// so a script registered at run time reaches the menu, the chart engine, the strategy
    /// builder and the backtest warm-up without restarting.
    ///
    /// <para>
    /// Registered with the same lifetime as <see cref="ICustomIndicatorRegistry"/>: scoped on
    /// the hosted terminal (one browser circuit, one user) and singleton on the desktop heads.
    /// Two hosted scopes never see each other's scripts.
    /// </para>
    /// </summary>
    public interface IRuntimeIndicatorRegistry
    {
        void Register(IIndicatorProvider provider);
        void Unregister(string code);
        bool TryGet(string code, out IIndicatorProvider? provider);
        IReadOnlyCollection<IIndicatorProvider> All { get; }
        event Action? Changed;
    }

    public class RuntimeIndicatorRegistry : IRuntimeIndicatorRegistry
    {
        private readonly ConcurrentDictionary<string, IIndicatorProvider> _byCode =
            new(StringComparer.OrdinalIgnoreCase);
        // Keyed by the provider itself, not its Name: two imported scripts may share a title
        // ("My script"), and a title key would let one overwrite or unregister the other.
        private readonly ConcurrentDictionary<IIndicatorProvider, byte> _all =
            new(ReferenceEqualityComparer.Instance);

        public event Action? Changed;

        public void Register(IIndicatorProvider provider)
        {
            ArgumentNullException.ThrowIfNull(provider);
            _all[provider] = 0;
            foreach (var meta in provider.GetIndicators())
            {
                if (!string.IsNullOrEmpty(meta.Code))
                    _byCode[meta.Code] = provider;
            }
            Changed?.Invoke();
        }

        public void Unregister(string code)
        {
            if (string.IsNullOrEmpty(code)) return;
            if (!_byCode.TryRemove(code, out var provider)) return;
            if (!_byCode.Values.Any(p => ReferenceEquals(p, provider)))
                _all.TryRemove(provider, out _);
            Changed?.Invoke();
        }

        public bool TryGet(string code, out IIndicatorProvider? provider)
        {
            if (string.IsNullOrEmpty(code))
            {
                provider = null;
                return false;
            }
            return _byCode.TryGetValue(code, out provider);
        }

        public IReadOnlyCollection<IIndicatorProvider> All => _all.Keys.ToList();
    }
}
