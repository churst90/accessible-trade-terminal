using AccessibleTrader.Core.Strategies.Outline;

namespace AccessibleTrader.Core.Services.Strategies
{
    /// <summary>
    /// The saved strategies as outlines, the form the Strategies window works in. The same
    /// library object also answers <see cref="IStrategyLibrary"/>, which shows each outline the old
    /// saved spec can hold as that spec.
    /// </summary>
    public interface IOutlineLibrary
    {
        /// <summary>Every saved outline, including those the old spec cannot hold.</summary>
        IReadOnlyList<StrategyOutline> Outlines { get; }

        StrategyOutline? GetOutlineById(string id);

        /// <summary>Insert a new outline or replace the one with the same id, then save.</summary>
        void Upsert(StrategyOutline outline);

        /// <summary>Remove an outline by id, then save. No-op if not present.</summary>
        void RemoveOutline(string id);

        /// <summary>Persist the current list to strategies.json.</summary>
        void Save();

        /// <summary>Reload from disk, discarding any unsaved in-memory changes.</summary>
        void Reload();
    }
}
