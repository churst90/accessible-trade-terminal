using System.Text.Json;
using System.Text.Json.Serialization;

namespace AccessibleTrader.Sharing.Contracts
{
    /// <summary>
    /// <b>ShareDocument v1: what one person's chart looks like to everyone they share it with.</b>
    ///
    /// <para>One definition, used by the desktop writer, the relay (which checks it and otherwise
    /// treats it as bytes) and the website viewer. Times are Unix milliseconds UTC. Bars and values
    /// are columns of equal length, with <c>null</c> for no value (series only; a bar always has all
    /// five numbers). Every enum is a lower-case word from the lists in <see cref="ShareWords"/>; a
    /// word not in the list is refused, not guessed at. Unknown fields are ignored, so a later
    /// minor change does not break an older reader; a higher <c>version</c> is refused.</para>
    ///
    /// <para>Reading goes through <see cref="ShareDocumentCodec.TryRead"/>, which cleans text and
    /// then runs <see cref="ShareDocumentValidator.Validate"/>. Nothing here is a script, a key or a
    /// setting: values only.</para>
    /// </summary>
    public sealed class ShareDocument
    {
        [JsonPropertyName("format")] public string Format { get; set; } = ShareWords.FormatName;
        [JsonPropertyName("version")] public int Version { get; set; } = ShareWords.CurrentVersion;
        [JsonPropertyName("id")] public string Id { get; set; } = "";
        [JsonPropertyName("owner")] public ShareOwner? Owner { get; set; }
        [JsonPropertyName("changedAt")] public long ChangedAt { get; set; }
        [JsonPropertyName("source")] public ShareSource? Source { get; set; }
        [JsonPropertyName("instrument")] public ShareInstrument? Instrument { get; set; }
        [JsonPropertyName("view")] public ShareView? View { get; set; }
        [JsonPropertyName("bars")] public ShareBars? Bars { get; set; }
        [JsonPropertyName("series")] public List<ShareSeries>? Series { get; set; } = new();
        [JsonPropertyName("drawings")] public List<ShareDrawing>? Drawings { get; set; } = new();

        /// <summary>App-only data, which other readers ignore. Counts toward the size cap.</summary>
        [JsonPropertyName("app")] public JsonElement? App { get; set; }
    }

    public sealed class ShareOwner
    {
        [JsonPropertyName("name")] public string Name { get; set; } = "";
    }

    public sealed class ShareSource
    {
        [JsonPropertyName("kind")] public string Kind { get; set; } = ShareWords.SourceDesktop;
        [JsonPropertyName("appVersion")] public string AppVersion { get; set; } = "";
        [JsonPropertyName("ownerOnline")] public bool OwnerOnline { get; set; } = true;
    }

    public sealed class ShareInstrument
    {
        [JsonPropertyName("market")] public string Market { get; set; } = "";
        [JsonPropertyName("provider")] public string Provider { get; set; } = "";
        [JsonPropertyName("symbol")] public string Symbol { get; set; } = "";
        [JsonPropertyName("timeframe")] public string Timeframe { get; set; } = "";
        /// <summary>Whether the website can load this provider itself (no key of the sharer's).</summary>
        [JsonPropertyName("websiteLoadable")] public bool WebsiteLoadable { get; set; }
    }

    public sealed class ShareView
    {
        [JsonPropertyName("chartType")] public string ChartType { get; set; } = ShareWords.ChartCandles;
        [JsonPropertyName("heikinAshi")] public bool HeikinAshi { get; set; }
        [JsonPropertyName("bricks")] public ShareBricks? Bricks { get; set; }
        [JsonPropertyName("scale")] public ShareScale? Scale { get; set; }
        [JsonPropertyName("paneHeights")] public List<double>? PaneHeights { get; set; } = new();
    }

    public sealed class ShareBricks
    {
        /// <summary>One of the brick chart types in <see cref="ShareWords.BrickChartTypes"/>.</summary>
        [JsonPropertyName("type")] public string Type { get; set; } = "";
        [JsonPropertyName("boxSize")] public double BoxSize { get; set; }
    }

    public sealed class ShareScale
    {
        [JsonPropertyName("mode")] public string Mode { get; set; } = ShareWords.ScaleRegular;
        [JsonPropertyName("log")] public bool Log { get; set; }
        [JsonPropertyName("inverted")] public bool Inverted { get; set; }
    }

    /// <summary>The price bars as columns. Every column has the length of <see cref="Time"/>.</summary>
    public sealed class ShareBars
    {
        [JsonPropertyName("time")] public long[]? Time { get; set; } = [];
        [JsonPropertyName("open")] public double[]? Open { get; set; } = [];
        [JsonPropertyName("high")] public double[]? High { get; set; } = [];
        [JsonPropertyName("low")] public double[]? Low { get; set; } = [];
        [JsonPropertyName("close")] public double[]? Close { get; set; } = [];
        [JsonPropertyName("volume")] public double[]? Volume { get; set; } = [];
    }

    public sealed class ShareSeries
    {
        [JsonPropertyName("id")] public string Id { get; set; } = "";
        [JsonPropertyName("name")] public string Name { get; set; } = "";
        [JsonPropertyName("kind")] public string Kind { get; set; } = ShareWords.KindBuiltIn;
        /// <summary>0 is the price pane; 1 and up are the panes below it.</summary>
        [JsonPropertyName("pane")] public int Pane { get; set; }
        [JsonPropertyName("outputs")] public List<ShareOutput>? Outputs { get; set; } = new();
        [JsonPropertyName("levels")] public List<double>? Levels { get; set; }
    }

    public sealed class ShareOutput
    {
        [JsonPropertyName("name")] public string Name { get; set; } = "";
        [JsonPropertyName("style")] public string Style { get; set; } = ShareWords.StyleLine;
        [JsonPropertyName("color")] public string? Color { get; set; }
        /// <summary>One value per bar, <c>null</c> where the indicator has none.</summary>
        [JsonPropertyName("values")] public double?[]? Values { get; set; } = [];
    }

    public sealed class ShareDrawing
    {
        [JsonPropertyName("id")] public string Id { get; set; } = "";
        [JsonPropertyName("type")] public string Type { get; set; } = "";
        [JsonPropertyName("color")] public string? Color { get; set; }
        [JsonPropertyName("label")] public string? Label { get; set; }
        [JsonPropertyName("points")] public List<SharePoint>? Points { get; set; } = new();
    }

    public sealed class SharePoint
    {
        [JsonPropertyName("time")] public long Time { get; set; }
        [JsonPropertyName("price")] public double Price { get; set; }
    }
}
