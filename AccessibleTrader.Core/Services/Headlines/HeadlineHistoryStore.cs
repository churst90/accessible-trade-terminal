using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;

namespace AccessibleTrader.Core.Services.Headlines
{
    internal sealed record HeadlineHistoryDocument(List<HeadlineRecord> Records);

    public sealed class HeadlineHistoryStore
    {
        private static readonly ConcurrentDictionary<string, object> PathLocks =
            new(OperatingSystem.IsWindows()
                ? StringComparer.OrdinalIgnoreCase
                : StringComparer.Ordinal);

        private static readonly JsonSerializerOptions Options = new()
        {
            WriteIndented = true,
            PropertyNameCaseInsensitive = true,
            Converters = { new JsonStringEnumConverter() },
        };

        private readonly string _filepath;
        private readonly object _gate;
        private readonly ILogger<HeadlineHistoryStore>? _logger;
        private readonly TimeProvider _time;

        public HeadlineHistoryStore(
            IPlatformPathService paths,
            ILogger<HeadlineHistoryStore>? logger = null,
            TimeProvider? time = null)
        {
            _filepath = Path.GetFullPath(Path.Combine(paths.AppDataDirectory, "headlines.json"));
            _gate = PathLocks.GetOrAdd(_filepath, _ => new object());
            _logger = logger;
            _time = time ?? TimeProvider.System;
        }

        internal TimeProvider Time => _time;

        internal DateTime NowUtc => _time.GetUtcNow().UtcDateTime;

        internal IReadOnlyList<HeadlineRecord> Load()
        {
            lock (_gate)
            {
                return ReadUnlocked(out _);
            }
        }

        internal void Save(IReadOnlyList<HeadlineRecord> records)
        {
            lock (_gate)
            {
                try
                {
                    var existing = ReadUnlocked(out bool readable);
                    if (!readable) return;
                    var merged = HeadlineHistory.Normalize(existing.Concat(records), NowUtc);
                    string json = JsonSerializer.Serialize(new HeadlineHistoryDocument(merged), Options);
                    AtomicFile.WriteAllText(_filepath, json);
                }
                catch (Exception ex)
                {
                    _logger?.LogWarning(
                        "Headline history write failed ({Type}).", ex.GetType().Name);
                }
            }
        }

        private IReadOnlyList<HeadlineRecord> ReadUnlocked(out bool ok)
        {
            ok = true;
            try
            {
                if (!File.Exists(_filepath)) return Array.Empty<HeadlineRecord>();

                string json = File.ReadAllText(_filepath);
                if (string.IsNullOrWhiteSpace(json)) return Array.Empty<HeadlineRecord>();

                var doc = JsonSerializer.Deserialize<HeadlineHistoryDocument>(json, Options);
                return doc?.Records ?? new List<HeadlineRecord>();
            }
            catch (JsonException ex)
            {
                _logger?.LogWarning(
                    "Headline history file did not parse ({Type}); quarantined.", ex.GetType().Name);
                CorruptFileQuarantine.MoveAside(_filepath, ex);
                return Array.Empty<HeadlineRecord>();
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(
                    "Headline history read failed ({Type}).", ex.GetType().Name);
                ok = false;
                return Array.Empty<HeadlineRecord>();
            }
        }
    }
}
