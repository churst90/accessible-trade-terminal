using System.Globalization;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using AccessibleTrader.Core.PineScript.Runtime;
using AccessibleTrader.Core.PineScript.Semantics;
using AccessibleTrader.Core.PineScript.Syntax;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Sdk.Interfaces;
using AccessibleTrader.Sdk.Models;

namespace AccessibleTrader.Core.PineScript.Host;

/// <summary>
/// One imported Pine script as an <see cref="IIndicatorProvider"/>. Built from source text,
/// probes once for metadata, and keeps a runner per chart for live updates.
/// </summary>
public sealed partial class PineIndicatorProvider : IIndicatorProvider
{
    public const string CodePrefix = "PINE_";

    private readonly string _source;
    private readonly PineBoundScript _bound;
    private readonly List<PineDiagnostic> _diagnostics;
    private readonly List<PineUnsupported> _unsupported;
    private readonly List<IndicatorMetadata> _metadata = new();
    private readonly List<LevelDescriptor> _levels = new();
    private readonly List<OutputBinding> _bindings = new();
    private readonly bool _lookahead;
    // The script calls alert() somewhere (PineIndicatorProvider.Alerts.cs).
    private readonly bool _callsAlert;
    // The kinds of drawing the script makes, as plural words in a fixed order (Script drawings, Alt+Y, lists them).
    private readonly IReadOnlyList<string> _drawnKinds = Array.Empty<string>();
    private IReadOnlyList<string> _otherSymbols = Array.Empty<string>();
    private IReadOnlyList<PineCurrencyNeed> _conversions = Array.Empty<PineCurrencyNeed>();
    // The script only draws, so its one part is the hidden, empty DrawingsComponent.
    private bool _drawingsOnly;
    internal const string DrawingsComponent = "drawings";
    internal const string DrawingsKind = "drawings";
    internal const string DrawingsDisplayName = "Drawings";
    private readonly string[] _sourceLines;
    private string? _infoFormat;
    private int? _infoPrecision;
    internal bool IsOverlay { get; private set; }
    private readonly PineRuntimeOptions? _optionTemplate;
    private readonly IEventBus? _eventBus;
    private readonly IJournalService? _journal;
    private readonly PineScriptLog? _log;
    private readonly PineLowerBarSource? _lowerBars;
    private readonly Dictionary<string, ChartState> _charts = new(StringComparer.Ordinal);
    private readonly object _sync = new();
    internal object SyncRoot => _sync; // tests hold it to prove every entry point waits
    private readonly HashSet<string> _reportedCauses = new(StringComparer.Ordinal);

    public PineIndicatorProvider(string? source = null,
        IEventBus? eventBus = null,
        IJournalService? journal = null,
        PineRuntimeOptions? options = null,
        string? scriptId = null,
        PineScriptLog? log = null,
        IPineLibrarySource? libraries = null,
        PineLowerBarSource? lowerBars = null)
    {
        if (scriptId is not null && !IsValidScriptId(scriptId))
            throw new ArgumentException("A script id is 4 to 32 capital letters or digits.", nameof(scriptId));
        _source = source ?? string.Empty;
        _sourceLines = _source.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        _eventBus = eventBus;
        _journal = journal;
        _log = log;
        _lowerBars = lowerBars;
        _optionTemplate = options;
        // A saved script keeps its id when its source is edited, so the charts using it keep
        // finding it; only an unsaved check falls back to a hash of the text.
        Code = CodePrefix + (scriptId ?? Hash(_source));
        _bound = PineCompiler.Check(_source, libraries);
        var parseDiagnostics = ParseDiagnostics(_source);
        _diagnostics = parseDiagnostics.Count > 0 ? parseDiagnostics : _bound.Diagnostics.ToList();
        _unsupported = new List<PineUnsupported>();
        Title = FindDeclarationTitle(_bound);
        if (_diagnostics.Count > 0 || string.IsNullOrWhiteSpace(_source))
            return;

        var used = CollectUsedNames(_bound);
        _lookahead = LookaheadNames.Any(used.Contains);
        _callsAlert = used.Contains("alert");
        _drawnKinds = DrawingConstructors.Where(d => used.Contains(d.Name)).Select(d => d.Words).ToList();

        var probe = PineRunner.Create(_bound, ProbeOptions());
        _unsupported = probe.Unsupported.ToList();
        if (_unsupported.Count == 0)
        {
            probe.RunHistory(ProbeBars());
            _otherSymbols = probe.RequestedSymbols.ToList();
            _conversions = probe.RequestedCurrencies.ToList();
            var info = probe.Indicator;
            Title = !string.IsNullOrWhiteSpace(info.Title) ? info.Title
                  : !string.IsNullOrWhiteSpace(info.ShortTitle) ? info.ShortTitle
                  : Title ?? "Pine Script";
            _infoFormat = info.Format;
            _infoPrecision = info.Precision;
            IsOverlay = info.Overlay;
            BuildMetadata(probe, info);
        }
    }

    public string Code { get; }
    /// <summary>The script's own //@version line, 5 when it has none the parser accepted.</summary>
    public int Version => _bound.Version;
    /// <summary>True when the script parsed, bound, uses nothing the terminal lacks and drew in
    /// the probe: the only state in which it may be added to a chart or saved.</summary>
    public bool CanRun => _diagnostics.Count == 0 && _unsupported.Count == 0 && _metadata.Count > 0;

    public static bool IsValidScriptId(string id) =>
        id.Length is >= 4 and <= 32 && id.All(c => c is (>= 'A' and <= 'Z') or (>= '0' and <= '9'));
    public string Name => Title ?? "Pine Script";
    public string? Title { get; private set; }
    public string Source => _source;
    public IReadOnlyList<PineDiagnostic> Diagnostics => _diagnostics;
    public IReadOnlyList<PineUnsupported> Unsupported => _unsupported;
    internal IReadOnlyList<OutputBinding> Bindings => _bindings;
    public bool IsLookahead => _lookahead;
    public IReadOnlyList<string> DrawnKinds => _drawnKinds;
    /// <summary>
    /// The other symbols the script's requests name, as written, found by the trial run with the default
    /// inputs: a symbol an input or an untaken branch chooses can be missing.
    /// </summary>
    public IReadOnlyList<string> OtherSymbols => _otherSymbols;
    /// <summary>The currencies the trial run's requests convert into (currency= and request.currency_rate).</summary>
    public IReadOnlyList<PineCurrencyNeed> Conversions => _conversions;
    public int PlotCount => _bindings.Count(b => !b.IsFill);
    public int LevelCount => _levels.Count;

    public List<IndicatorMetadata> GetIndicators() => _metadata.ToList();

    public static string CompileErrorSentence(string? title, IReadOnlyList<PineDiagnostic> diagnostics)
    {
        if (diagnostics.Count == 0) return "";
        var first = diagnostics.OrderBy(d => d.Span.Line).ThenBy(d => d.Span.Column).First();
        string name = string.IsNullOrWhiteSpace(title) ? "The script" : title!.Trim();
        string message = first.Message.TrimEnd().TrimEnd('.');
        return $"{name} has {diagnostics.Count} {(diagnostics.Count == 1 ? "error" : "errors")}. " +
               $"First, line {first.Span.Line}: {message}.";
    }

    /// <summary>What adding a script says: counts with their own plural, then the key that starts
    /// its narration, since a new series is not narrated until it is picked with N.</summary>
    public static string AddedSentence(string name, int plots, int levels)
    {
        static string Count(int n, string one) => n switch
        {
            0 => "no " + one + "s",
            1 => "1 " + one,
            _ => n.ToString(CultureInfo.InvariantCulture) + " " + one + "s",
        };
        return $"Added {name}: {Count(plots, "plot")}, {Count(levels, "level")}. Press N on it to narrate it.";
    }

    public static string DiagnosticLine(PineDiagnostic d) =>
        $"Line {d.Span.Line}, column {d.Span.Column}: {d.Message}";

    public List<LevelDescriptor> GetDefaultLevels(string code)
    {
        if (!string.Equals(code, Code, StringComparison.OrdinalIgnoreCase) || _metadata.Count == 0) return new();
        return _levels.ToList();
    }

    internal static string Hash(string source)
    {
        byte[] bytes = SHA256.HashData(Encoding.UTF8.GetBytes(source ?? string.Empty));
        return Convert.ToHexString(bytes, 0, 4);
    }

    private static List<PineDiagnostic> ParseDiagnostics(string source)
    {
        if (string.IsNullOrWhiteSpace(source)) return new();
        var tree = PineParser.Parse(source);
        return tree.Diagnostics.ToList();
    }

    private static readonly (string Name, string Words)[] DrawingConstructors =
    {
        ("line.new", "lines"), ("label.new", "labels"), ("box.new", "boxes"),
        ("linefill.new", "fills between lines"), ("polyline.new", "polylines"), ("table.new", "tables"),
    };

    private static readonly string[] LookaheadNames =
    {
        "last_bar_index", "last_bar_time", "timenow", "barstate.islast", "barstate.islastconfirmedhistory",
        // request.security with lookahead on shows a higher-timeframe bar's close before it happens.
        "barmerge.lookahead_on",
    };

    internal static HashSet<string> CollectUsedNames(PineBoundScript bound)
    {
        var used = new HashSet<string>(StringComparer.Ordinal);
        var seen = new HashSet<object>(ReferenceEqualityComparer.Instance);
        var stack = new Stack<object>();
        stack.Push(bound.Tree);
        // What runs of a library: its needed globals, functions and types (never its own plots).
        foreach (var library in bound.Libraries)
        {
            foreach (var statement in library.NeededGlobals) stack.Push(statement);
            foreach (var statement in library.Tree.Statements)
                if (statement is PineFunctionDeclaration or PineTypeDeclaration) stack.Push(statement);
        }
        while (stack.Count > 0)
        {
            object? current = stack.Pop();
            if (current is null || current is string || current is SourceSpan) continue;
            if (current is PineNode node)
            {
                var symbol = bound.SymbolOf(node);
                if (symbol?.BuiltinFunction is { } fn) used.Add(fn.Name);
                if (symbol?.BuiltinValue is { } val) used.Add(val.Name);
            }
            if (!seen.Add(current)) continue;
            if (current is System.Collections.IEnumerable seq)
            {
                foreach (var item in seq)
                    if (item is PineNode) stack.Push(item);
                continue;
            }
            Type type = current.GetType();
            if (!type.Namespace?.StartsWith("AccessibleTrader.Core.PineScript", StringComparison.Ordinal) ?? true)
                continue;
            foreach (var prop in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                if (prop.GetIndexParameters().Length != 0) continue;
                object? value;
                try { value = prop.GetValue(current); }
                catch { continue; }
                if (value is PineNode) stack.Push(value);
                else if (value is System.Collections.IEnumerable items && value is not string)
                    foreach (var item in items)
                        if (item is PineNode) stack.Push(item);
            }
        }
        return used;
    }

    private static string? FindDeclarationTitle(PineBoundScript bound)
    {
        var seen = new HashSet<object>(ReferenceEqualityComparer.Instance);
        var stack = new Stack<object>();
        stack.Push(bound.Tree);
        while (stack.Count > 0)
        {
            object? current = stack.Pop();
            if (current is null || current is string || current is SourceSpan) continue;
            if (current is PineCallExpression call && call.Callee is PineNameExpression n && n.Name == "indicator")
            {
                foreach (var arg in call.Arguments)
                {
                    if (arg.Name == "title")
                    {
                        if (arg.Value is PineLiteralExpression { Kind: PineLiteralKind.String, Value: string s }) return s;
                    }
                    else if (arg.Name is null && arg.Value is PineLiteralExpression { Kind: PineLiteralKind.String, Value: string s2 })
                        return s2;
                }
            }
            if (!seen.Add(current)) continue;
            if (current is System.Collections.IEnumerable seq)
            {
                foreach (var item in seq)
                    if (item is PineNode) stack.Push(item);
                continue;
            }
            Type type = current.GetType();
            if (!type.Namespace?.StartsWith("AccessibleTrader.Core.PineScript", StringComparison.Ordinal) ?? true)
                continue;
            foreach (var prop in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                if (prop.GetIndexParameters().Length != 0) continue;
                object? value;
                try { value = prop.GetValue(current); }
                catch { continue; }
                if (value is PineNode) stack.Push(value);
                else if (value is System.Collections.IEnumerable items && value is not string)
                    foreach (var item in items)
                        if (item is PineNode) stack.Push(item);
            }
        }
        return null;
    }

    private PineRuntimeOptions ProbeOptions() => new()
    {
        CancellationToken = _optionTemplate?.CancellationToken ?? CancellationToken.None,
        DisableFastPaths = _optionTemplate?.DisableFastPaths ?? false,
        RequestsInline = true,
    };

    private const int ProbeBarCount = 64;

    private static List<PineBar> ProbeBars()
    {
        var list = new List<PineBar>(ProbeBarCount);
        long start = 1_700_000_000_000;
        double prev = 100;
        for (int i = 0; i < ProbeBarCount; i++)
        {
            double open = prev;
            double close = 100 + Math.Sin(i * 0.4) * 4 + i * 0.05;
            double high = Math.Max(open, close) + 0.6;
            double low = Math.Min(open, close) - 0.6;
            list.Add(new PineBar(start + i * 3_600_000L, open, high, low, close, 1000 + i));
            prev = close;
        }
        return list;
    }

    private static string Hex(uint colour) => "#" + colour.ToString("X8", CultureInfo.InvariantCulture);

    private static string? StaticColour(PinePlotSeries plot)
    {
        if (!plot.HasColour) return null;
        uint? only = null;
        foreach (var c in plot.Colours)
        {
            if (c is null) return null;
            if (only is null) only = c;
            else if (only != c) return null;
        }
        return only is { } value ? Hex(value) : null;
    }

    private static ComponentDisplayType MapDisplayType(PinePlotKind kind, PineOutputStyle style) => kind switch
    {
        PinePlotKind.Shape => MapShape(style.Shape),
        PinePlotKind.Character => ComponentDisplayType.Dot,
        PinePlotKind.Arrow => ComponentDisplayType.Arrow,
        PinePlotKind.AlertCondition => ComponentDisplayType.Line,
        PinePlotKind.Background => ComponentDisplayType.BackgroundColor,
        PinePlotKind.BarColour => ComponentDisplayType.BarColor,
        PinePlotKind.Candle => ComponentDisplayType.Candle,
        PinePlotKind.OhlcBar => ComponentDisplayType.OhlcBar,
        _ => MapPlotStyle(style.PlotStyle),
    };

    private static ComponentDisplayType MapPlotStyle(string? style) => style switch
    {
        "stepline" or "stepline_diamond" => ComponentDisplayType.StepLine,
        "area" or "areabr" => ComponentDisplayType.Area,
        "histogram" => ComponentDisplayType.Histogram,
        "columns" => ComponentDisplayType.Bar,
        "circles" => ComponentDisplayType.Dot,
        "cross" => ComponentDisplayType.Cross,
        _ => ComponentDisplayType.Line,
    };

    private static ComponentDisplayType MapShape(string? shape) => shape switch
    {
        "triangleup" => ComponentDisplayType.TriangleUp,
        "triangledown" => ComponentDisplayType.TriangleDown,
        "diamond" => ComponentDisplayType.Diamond,
        "square" => ComponentDisplayType.Square,
        "xcross" or "cross" => ComponentDisplayType.Cross,
        "circle" => ComponentDisplayType.Dot,
        "arrowup" or "arrowdown" => ComponentDisplayType.Arrow,
        "flag" or "labelup" or "labeldown" => ComponentDisplayType.Dot,
        _ => ComponentDisplayType.Cross,
    };

    private static MarkerAnchor MapAnchor(string? location) => location switch
    {
        "abovebar" => MarkerAnchor.AboveBar,
        "belowbar" => MarkerAnchor.BelowBar,
        "top" => MarkerAnchor.TopOfPane,
        "bottom" => MarkerAnchor.BottomOfPane,
        _ => MarkerAnchor.Value,
    };

    private static float? MapSize(string? size) => size switch
    {
        "tiny" or "small" => 1.5f,
        "large" or "huge" => 5f,
        _ => null,
    };

    private static string UniqueDisplayName(string? title, HashSet<string> used)
    {
        string baseName = string.IsNullOrWhiteSpace(title) ? PineOutputDefaults.PlotTitle : title!.Trim();
        string candidate = baseName;
        int n = 2;
        while (!used.Add(candidate))
            candidate = baseName + " " + n++.ToString(CultureInfo.InvariantCulture);
        return candidate;
    }

    private string ScriptLineLabel(int line)
    {
        if (line <= 0 || line > _sourceLines.Length) return "";
        string code = string.Join(" ", _sourceLines[line - 1].Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        string label = $"Line {line}: {code}";
        return label.Length <= 80 ? label : label[..77] + "...";
    }

    private bool PlotUsesGradient(PinePlotSeries plot)
    {
        if (plot.Style.Line > 0 && plot.Style.Line <= _sourceLines.Length)
        {
            string line = _sourceLines[plot.Style.Line - 1];
            if (line.Contains("from_gradient", StringComparison.Ordinal)) return true;
        }
        return false;
    }

    private static Dictionary<int, int> PlotOrdinals(PineRunner probe)
    {
        var ordinals = new Dictionary<int, int>();
        int n = 0;
        for (int i = 0; i < probe.Plots.Count; i++)
            if (probe.Plots[i].Kind == PinePlotKind.Line)
                ordinals[i] = ++n;
        return ordinals;
    }

    private string MarkerDisplayName(PinePlotSeries plot)
    {
        if (plot.HasTitle && !string.IsNullOrWhiteSpace(plot.Title)) return PineSpeech.TidyText(plot.Title);
        string text = PineSpeech.TidyText(plot.Style.Text);
        if (PineSpeech.IsSpokenMarkerText(text)) return text;
        string fallback = plot.Kind switch
        {
            PinePlotKind.Arrow => "Arrow",
            PinePlotKind.Character => PineSpeech.FallbackMarkerName(null, plot.Style.Location, plot.Style.Char),
            _ => PineSpeech.FallbackMarkerName(plot.Style.Shape, plot.Style.Location),
        };
        return fallback;
    }

    private static string PineKindName(PinePlotKind kind) => kind switch
    {
        PinePlotKind.Shape => "shape",
        PinePlotKind.Character => "char",
        PinePlotKind.Arrow => "arrow",
        PinePlotKind.AlertCondition => "alert",
        PinePlotKind.Background => "bgcolor",
        PinePlotKind.BarColour => "barcolor",
        PinePlotKind.Candle => "candle",
        PinePlotKind.OhlcBar => "ohlcbar",
        _ => "plot",
    };

    private bool LooksZeroToHundred(PineRunner probe)
    {
        bool saw = false;
        double min = double.PositiveInfinity, max = double.NegativeInfinity;
        foreach (var p in probe.Plots)
            foreach (var v in p.Values)
                if (!double.IsNaN(v)) { saw = true; min = Math.Min(min, v); max = Math.Max(max, v); }
        foreach (var l in probe.Levels)
            if (!double.IsNaN(l.Price)) { saw = true; min = Math.Min(min, l.Price); max = Math.Max(max, l.Price); }
        return saw && min >= -1e-9 && max <= 100 + 1e-9 && max >= 50;
    }

    private void BuildMetadata(PineRunner probe, PineIndicatorInfo info)
    {
        var fragments = new List<Fragment>();
        for (int i = 0; i < probe.Plots.Count; i++)
        {
            var s = probe.Plots[i];
            if (s.Values.Count == 0 && s.Open.Count == 0 && s.Colours.Count == 0) continue;
            fragments.Add(new Fragment(s.Style.Line, 0, i, s, null));
        }
        for (int i = 0; i < probe.Fills.Count; i++)
        {
            var f = probe.Fills[i];
            if (!f.Captured) continue;
            fragments.Add(new Fragment(f.Line, 1, i, null, f));
        }
        fragments.Sort((a, b) =>
        {
            int c = a.Line.CompareTo(b.Line);
            if (c != 0) return c;
            c = a.Order.CompareTo(b.Order);
            return c != 0 ? c : a.Id.CompareTo(b.Id);
        });

        var usedDisplay = new HashSet<string>(StringComparer.Ordinal);
        var plotOrdinals = PlotOrdinals(probe);
        var components = new List<IndicatorComponentMetadata>(fragments.Count);
        var plotNames = new Dictionary<int, string>();
        var plotDisplay = new Dictionary<int, string>();
        var levelNames = new Dictionary<int, string>();
        var fillConfigs = new List<CloudFillConfig>();
        var bands = new List<ZoneBandConfig>();
        var bindingByComponent = new List<OutputBinding>();

        bool zeroHundred = LooksZeroToHundred(probe);
        foreach (var lvl in probe.Levels)
        {
            string levelName = lvl.HasTitle && !string.IsNullOrWhiteSpace(lvl.Title)
                ? PineSpeech.TidyText(lvl.Title)
                : "Level " + lvl.Price.ToString("0.####", CultureInfo.InvariantCulture);
            levelNames[lvl.Id] = levelName;
            string color = lvl.Colour is { } c ? Hex(c) : "";
            var role = LevelRole.Auto;
            if (Math.Abs(lvl.Price) < 1e-9) role = LevelRole.Neutral;
            else if (zeroHundred && Math.Abs(lvl.Price - 50) < 1e-9) role = LevelRole.Neutral;
            _levels.Add(new LevelDescriptor(
                levelName,
                lvl.Price,
                color,
                lvl.LineStyle switch
                {
                    "solid" => DashStyle.Solid,
                    "dotted" => DashStyle.Dot,
                    "dashed" => DashStyle.Dash,
                    _ => DashStyle.Dash,
                },
                IsDrawn: (lvl.Display & PineDisplay.Pane) != 0,
                Thickness: lvl.LineWidth,
                Role: role));
        }

        for (int index = 0; index < fragments.Count; index++)
        {
            string compName = "p" + index.ToString(CultureInfo.InvariantCulture);
            var fragment = fragments[index];
            if (fragment.Plot is { } plot)
            {
                plotNames[fragment.Id] = compName;
                var meta = BuildPlotMetadata(index, fragment.Id, compName, plot, usedDisplay, probe,
                    plotOrdinals, out var binding);
                plotDisplay[fragment.Id] = meta.DisplayName ?? compName;
                components.Add(meta);
                bindingByComponent.Add(binding);
            }
            else if (fragment.Fill is { } fill)
            {
                var meta = BuildFillMetadata(index, compName, fragment.Id, fill, usedDisplay, probe,
                    plotNames, plotDisplay, levelNames, fillConfigs, bands, out var binding);
                components.Add(meta);
                bindingByComponent.Add(binding);
            }
        }

        // A script that calls alert() gets one hidden part, which the alerts dialog offers as
        // "Any alert() call": 1 on a bar whose run called it, 0 on one that did not. The messages
        // themselves travel apart (PineAlertCallEvent), because a part's line holds numbers.
        if (_callsAlert)
        {
            components.Add(new IndicatorComponentMetadata
            {
                Name = AlertCallsComponent,
                DisplayName = UniqueDisplayName(AlertCallsDisplayName, usedDisplay),
                Role = ComponentRole.Signal,
                DisplayType = ComponentDisplayType.Line,
                Causality = ComponentCausality.Causal,
                PineKind = AlertCallsKind,
                ScriptOutputName = "alert()",
                IsVisible = false,
                DefaultIsMuted = true,
                DefaultIsDrawn = false,
            });
        }

        // A script that only draws (labels, lines, boxes, tables) has no plot to hang its run on, so it gets one hidden,
        // empty part; its drawings ride on the series (ScriptDrawingStamp) like any other script's.
        if (components.Count == 0 && _drawnKinds.Count > 0)
        {
            _drawingsOnly = true;
            components.Add(new IndicatorComponentMetadata
            {
                Name = DrawingsComponent,
                DisplayName = DrawingsDisplayName,
                Role = ComponentRole.Signal,
                DisplayType = ComponentDisplayType.Line,
                Causality = ComponentCausality.Causal,
                PineKind = DrawingsKind,
                ScriptOutputName = "drawings",
                IsVisible = false,
                DefaultIsMuted = true,
                DefaultIsDrawn = false,
            });
        }

        string pane = info.Overlay ? "Main" : PaneAssignmentService.OwnPaneKey(Code);
        _bindings.AddRange(bindingByComponent);
        _metadata.Add(new IndicatorMetadata
        {
            Code = Code,
            Name = Name,
            Category = "Pine Script",
            DefaultPane = pane,
            Causality = _lookahead ? ComponentCausality.Lookahead : ComponentCausality.Causal,
            Components = components,
            Parameters = InputParameters(probe.Inputs),
            DefaultCloudFills = fillConfigs,
            DefaultZoneBands = bands,
        });
    }

    private IndicatorComponentMetadata BuildPlotMetadata(int index, int plotId, string compName, PinePlotSeries plot,
        HashSet<string> usedDisplay, PineRunner probe, Dictionary<int, int> plotOrdinals, out OutputBinding binding)
    {
        var kind = plot.Kind;
        var style = plot.Style;
        bool marker = kind is PinePlotKind.Shape or PinePlotKind.Character or PinePlotKind.Arrow;
        string baseName;
        if (marker) baseName = MarkerDisplayName(plot);
        else if (kind == PinePlotKind.Background) baseName = plot.HasTitle && !string.IsNullOrWhiteSpace(plot.Title)
            ? PineSpeech.TidyText(plot.Title) : "Background tint";
        else if (kind == PinePlotKind.BarColour) baseName = plot.HasTitle && !string.IsNullOrWhiteSpace(plot.Title)
            ? PineSpeech.TidyText(plot.Title) : "Bar colour";
        else if (plot.HasTitle && !string.IsNullOrWhiteSpace(plot.Title)) baseName = PineSpeech.TidyText(plot.Title);
        else if (kind == PinePlotKind.Line) baseName = "Plot " +
            (plotOrdinals.TryGetValue(plotId, out int ordinal) ? ordinal : plotId + 1).ToString(CultureInfo.InvariantCulture);
        else baseName = PineOutputDefaults.TitleFor(kind);
        string displayName = UniqueDisplayName(baseName, usedDisplay);

        var meta = new IndicatorComponentMetadata
        {
            Name = compName,
            DisplayName = displayName,
            Role = ComponentRole.Signal,
            DisplayType = MapDisplayType(kind, style),
            Causality = (_lookahead || style.Offset < 0) ? ComponentCausality.Lookahead : ComponentCausality.Causal,
            PineKind = PineKindName(kind),
            ScriptLine = ScriptLineLabel(style.Line),
            ScriptOutputName = PineOutputDefaults.TitleFor(kind),
            PineTitle = plot.HasTitle && !string.IsNullOrWhiteSpace(plot.Title) ? PineSpeech.TidyText(plot.Title) : null,
            PineText = PineSpeech.TidyText(style.Text) is { Length: > 0 } text ? text : null,
            PineFallbackName = marker ? (kind switch
            {
                PinePlotKind.Arrow => "Arrow",
                PinePlotKind.Character => PineSpeech.FallbackMarkerName(null, style.Location, style.Char),
                _ => PineSpeech.FallbackMarkerName(style.Shape, style.Location),
            }) : null,
            PineFormat = style.Format ?? _infoFormat,
            PinePrecision = style.Precision ?? _infoPrecision,
        };
        if (marker)
            meta.DefaultSignalSpeechTemplate = "{name} at {price}.";
        if ((style.Display & PineDisplay.Pane) == 0 || kind == PinePlotKind.AlertCondition)
        {
            meta.IsVisible = false;
            meta.DefaultIsMuted = true;
        }
        if (kind == PinePlotKind.AlertCondition)
        {
            meta.DefaultIsDrawn = false;
            // TradingView's stand-in for a missing message says nothing; the alert says "condition met".
            meta.PineAlertMessage = plot.AlertMessage is { Length: > 0 } message
                && message != PineOutputDefaults.AlertMessage ? message : null;
        }

        string? staticColour = StaticColour(plot);
        meta.DefaultColorHex = staticColour;
        if (kind == PinePlotKind.Arrow)
        {
            meta.DefaultColorHex = Hex(style.ColourUp ?? PineOutputDefaults.ArrowUpColour);
            meta.DefaultColorHexSecondary = Hex(style.ColourDown ?? PineOutputDefaults.ArrowDownColour);
        }
        if (kind == PinePlotKind.Character)
            meta.MarkerText = string.IsNullOrEmpty(style.Char) ? PineOutputDefaults.Char : style.Char;
        if (kind == PinePlotKind.Shape)
        {
            string shape = style.Shape ?? PineOutputDefaults.ShapeStyle;
            if (shape is "flag" or "labelup" or "labeldown")
            {
                meta.DisplayType = ComponentDisplayType.Dot;
                meta.ShapeName = shape;
            }
            meta.DefaultMarkerAnchor = MapAnchor(style.Location);
        }
        else if (kind == PinePlotKind.Character)
        {
            meta.DefaultMarkerAnchor = MapAnchor(style.Location);
        }
        else if (kind == PinePlotKind.Arrow)
        {
            meta.DefaultMarkerAnchor = MarkerAnchor.Value;
        }

        if (kind is not (PinePlotKind.Shape or PinePlotKind.Character or PinePlotKind.Arrow))
            meta.DefaultThickness = style.LineWidth > 0 ? style.LineWidth : 1;
        else if (MapSize(style.Size) is { } size)
            meta.DefaultThickness = size;

        if (kind == PinePlotKind.Candle)
        {
            meta.DefaultWickColorHex = Hex(style.WickColour ?? PineOutputDefaults.CandleWickColour);
            meta.DefaultBorderColorHex = Hex(style.BorderColour ?? PineOutputDefaults.CandleBorderColour);
        }
        else if (kind == PinePlotKind.OhlcBar && style.BorderColour is { } border)
        {
            meta.DefaultBorderColorHex = Hex(border);
        }

        bool continuous = false;
        bool zeroMeansNoDraw = kind == PinePlotKind.Arrow
            || ((kind is PinePlotKind.Shape or PinePlotKind.Character) && style.Location != "absolute");
        if (marker)
        {
            int pct = PineSpeech.MarkerDensityPercent(plot.Values, zeroMeansNoDraw: zeroMeansNoDraw);
            // Defaults before this chart has data only; the narration gate itself is measured on
            // the loaded bars (PineSpeech.IsQuietByDensity), and a dense marker is never muted.
            if (pct > PineSpeech.MarkerDensityPct)
                meta.SpeechNote = $"Fires on {pct}% of bars, so it is not narrated at bar close until you pick it with N.";
        }
        else
        {
            var colours = ToNullableColours(plot.Colours);
            var gate = PineSpeech.ComputeColourGate(plot.Values, colours, PlotUsesGradient(plot));
            // Gradient here means the script asked for one; a sweep of many names is measured on
            // the chart's loaded bars (PineSpeech.IsSmooth).
            meta.PineIsGradient = PlotUsesGradient(plot);
            meta.DefaultSayColourChanges = gate.On;
            if (kind is PinePlotKind.Line or PinePlotKind.Candle or PinePlotKind.OhlcBar or PinePlotKind.Background or PinePlotKind.BarColour)
                meta.SpeechNote = gate.Description;
            if (kind == PinePlotKind.Line && meta.DisplayType is ComponentDisplayType.Dot or ComponentDisplayType.Cross)
            {
                int valuePct = PineSpeech.MarkerDensityPercent(plot.Values);
                if (valuePct > PineSpeech.MarkerDensityPct)
                {
                    continuous = true;
                    meta.PineIsContinuous = true;
                }
            }
        }

        binding = new OutputBinding
        {
            ComponentIndex = index,
            Name = compName,
            IsFill = false,
            OutputId = plotId,
            Kind = kind,
            Offset = style.Offset,
            HasColour = plot.HasColour,
            StaticColour = staticColour,
            ArrowUp = style.ColourUp,
            ArrowDown = style.ColourDown,
            ZeroMeansNoDraw = zeroMeansNoDraw,
            IsContinuous = continuous,
        };
        return meta;
    }

    private static double?[] ToNullableColours(IReadOnlyList<uint?> colours)
    {
        var result = new double?[colours.Count];
        for (int i = 0; i < colours.Count; i++)
            result[i] = colours[i] is { } c ? c : null;
        return result;
    }

    private IndicatorComponentMetadata BuildFillMetadata(int index, string compName, int fillId, PineFill fill,
        HashSet<string> usedDisplay, PineRunner probe, Dictionary<int, string> plotNames,
        Dictionary<int, string> plotDisplay, Dictionary<int, string> levelNames,
        List<CloudFillConfig> fillConfigs, List<ZoneBandConfig> bands, out OutputBinding binding)
    {
        string upper = "", lower = "";
        bool levels = fill.First?.Kind == PineOutputHandleKind.Level
                   && fill.Second?.Kind == PineOutputHandleKind.Level;
        if (levels)
        {
            if (fill.First != null && levelNames.TryGetValue(fill.First.Id, out var u)) upper = u;
            if (fill.Second != null && levelNames.TryGetValue(fill.Second.Id, out var l)) lower = l;
        }
        else
        {
            if (fill.First is { Kind: PineOutputHandleKind.Plot } h1)
            {
                if (plotDisplay.TryGetValue(h1.Id, out var ud)) upper = ud;
                else if (plotNames.TryGetValue(h1.Id, out var un)) upper = un;
            }
            if (fill.Second is { Kind: PineOutputHandleKind.Plot } h2)
            {
                if (plotDisplay.TryGetValue(h2.Id, out var ld)) lower = ld;
                else if (plotNames.TryGetValue(h2.Id, out var ln)) lower = ln;
            }
        }
        string baseName = fill.HasTitle && !string.IsNullOrWhiteSpace(fill.Title)
            ? PineSpeech.TidyText(fill.Title)
            : $"Fill between {upper} and {lower}".Trim();
        string displayName = UniqueDisplayName(baseName, usedDisplay);

        var meta = new IndicatorComponentMetadata
        {
            Name = compName,
            DisplayName = displayName,
            Role = ComponentRole.None,
            DisplayType = ComponentDisplayType.Line,
            Causality = _lookahead ? ComponentCausality.Lookahead : ComponentCausality.Causal,
            IsVisible = (fill.Display & PineDisplay.Pane) != 0,
            DefaultIsDrawn = false,
            DefaultIsMuted = false,
            PineKind = "fill",
            ScriptLine = ScriptLineLabel(fill.Line),
            ScriptOutputName = levels ? PineOutputDefaults.LevelFillTitle : PineOutputDefaults.PlotFillTitle,
            PineFillUpperName = upper,
            PineFillLowerName = lower,
        };
        var gateColours = fill.IsGradient
            ? Array.Empty<double?>()
            : ToNullableColours(fill.Colours);
        var gate = PineSpeech.ComputeColourGate(gateColours, fill.IsGradient);
        meta.PineIsGradient = fill.IsGradient;
        meta.DefaultSayColourChanges = gate.On;
        meta.SpeechNote = gate.Description;

        if (levels)
        {
            var first = probe.Levels.FirstOrDefault(l => l.Id == fill.First!.Id);
            var second = probe.Levels.FirstOrDefault(l => l.Id == fill.Second!.Id);
            if (first != null && second != null)
            {
                uint? firstColour = fill.HasColour && fill.Colours.Count > 0 ? fill.Colours[0] : null;
                string colour = firstColour is { } c ? Hex(c) : Hex(PineOutputDefaults.FillColour);
                bands.Add(new ZoneBandConfig
                {
                    FixedTop = Math.Max(first.Price, second.Price),
                    FixedBottom = Math.Min(first.Price, second.Price),
                    ColorHex = colour,
                    ColorComponentName = compName,
                    DisplayName = displayName,
                    IsVisible = (fill.Display & PineDisplay.Pane) != 0,
                });
            }
        }
        else
        {
            string upperComp = fill.First is { Kind: PineOutputHandleKind.Plot } h1
                && plotNames.TryGetValue(h1.Id, out var n1) ? n1 : "";
            string lowerComp = fill.Second is { Kind: PineOutputHandleKind.Plot } h2
                && plotNames.TryGetValue(h2.Id, out var n2) ? n2 : "";
            uint? firstColour = fill.HasColour && !fill.IsGradient && fill.Colours.Count > 0 ? fill.Colours[0] : null;
            string colour = firstColour is { } c ? Hex(c) : Hex(PineOutputDefaults.FillColour);
            fillConfigs.Add(new CloudFillConfig
            {
                UpperComponentName = upperComp,
                LowerComponentName = lowerComp,
                BullishColorHex = colour,
                BearishColorHex = colour,
                IsVisible = (fill.Display & PineDisplay.Pane) != 0,
                ColorComponentName = compName,
                IsGradient = fill.IsGradient,
                DisplayName = displayName,
            });
        }

        binding = new OutputBinding
        {
            ComponentIndex = index,
            Name = compName,
            IsFill = true,
            OutputId = fillId,
            Kind = PinePlotKind.Line,
            HasColour = fill.HasColour,
            IsGradient = fill.IsGradient,
            FillTitle = fill.Title,
            IsContinuous = false,
        };
        return meta;
    }

    private readonly struct Fragment
    {
        public Fragment(int line, int order, int id, PinePlotSeries? plot, PineFill? fill)
        { Line = line; Order = order; Id = id; Plot = plot; Fill = fill; }
        public int Line { get; }
        public int Order { get; }
        public int Id { get; }
        public PinePlotSeries? Plot { get; }
        public PineFill? Fill { get; }
    }

    internal sealed class OutputBinding
    {
        public int ComponentIndex { get; init; }
        public string Name { get; init; } = "";
        public bool IsFill { get; init; }
        public int OutputId { get; init; }
        public PinePlotKind Kind { get; init; }
        public int Offset { get; init; }
        public bool HasColour { get; init; }
        public string? StaticColour { get; init; }
        public uint? ArrowUp { get; init; }
        public uint? ArrowDown { get; init; }
        public bool IsGradient { get; init; }
        public string? FillTitle { get; init; }
        public bool ZeroMeansNoDraw { get; init; }
        public bool IsContinuous { get; set; }
    }

    // A script's inputs as parameters, named by input id (in_0, in_1, ...) so two inputs with one
    // title stay apart; a later duplicate title reads "Length (2)". Numbers, bools and times are
    // stored as numbers, everything else as text.
    internal static List<IndicatorParameterMetadata> InputParameters(IReadOnlyList<PineInputInfo> inputs)
    {
        var seen = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var list = new List<IndicatorParameterMetadata>(inputs.Count);
        foreach (var input in inputs)
        {
            // An input with no title and no variable or function to borrow a name from is "Input N"
            // (its place in the script, from 1), not "untitled".
            string label = input.Title is null && input.Name == "untitled"
                ? "Input " + (input.Id + 1).ToString(CultureInfo.InvariantCulture)
                : input.Name;
            int count = seen.TryGetValue(label, out int n) ? n + 1 : 1;
            seen[label] = count;
            Type type = input.Kind switch
            {
                "int" => typeof(int),
                "float" or "price" or "time" => typeof(double),
                "bool" => typeof(bool),
                _ => typeof(string),
            };
            object fallback = type == typeof(string) ? "" : type == typeof(bool) ? false : 0.0;
            list.Add(new IndicatorParameterMetadata
            {
                Name = input.Key,
                DisplayName = count == 1 ? label : $"{label} ({count})",
                Description = input.Tooltip ?? "",
                DataType = type,
                DefaultValue = input.DefaultValue ?? fallback,
                MinValue = input.MinValue,
                MaxValue = input.MaxValue,
                Step = input.Step,
                InputKind = input.Kind,
                Options = input.Options,
                Group = input.Group,
                Inline = input.Inline,
                IsActive = input.Active,
                Confirm = input.Confirm,
            });
        }
        return list;
    }

    internal sealed class ChartState
    {
        public long LastUsed;
        public PineRunner? Runner;
        public int SeenCount;
        public DateTime FirstBarDate;
        public bool Stopped;
        public string? StopReason;
        public int StopBarIndex;
        public bool HasStopped;
        // alert() delivery (PineIndicatorProvider.Alerts.cs): survives a full recalculation.
        public bool AlertsPrimed;
        public long LastClosedAlertBar = long.MinValue;
        public readonly HashSet<(int Line, long BarTime)> FiredOncePerBar = new();
        public readonly Dictionary<string, (DateTimeOffset Said, int Held)> SaidAll = new(StringComparer.Ordinal);
        // Drawings (TryGetDrawings): taken after every run, replaced whole.
        public ScriptDrawings ClosedDrawings = ScriptDrawings.Empty;
        public ScriptDrawings CurrentDrawings = ScriptDrawings.Empty;
    }
}
