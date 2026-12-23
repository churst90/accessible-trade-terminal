using System.Globalization;
using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Accessibility;
using AccessibleTrader.Sdk.Models;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;

namespace AccessibleTrader.BlazorClient.Components;

/// <summary>
/// Phase 6: a Pine script's inputs as controls. Shared with phase 7's "Set inputs" dialog:
/// it knows nothing about PropertiesModal, a series or Apply. Validation and reset speech go
/// through the event bus; the host only owns the values and whether they are applied.
/// </summary>
public partial class PineInputList : ComponentBase
{
    [Parameter] public IReadOnlyList<IndicatorParameterMetadata> Inputs { get; set; } =
        Array.Empty<IndicatorParameterMetadata>();
    [Parameter] public IDictionary<string, double> Numbers { get; set; } =
        new Dictionary<string, double>();
    [Parameter] public IDictionary<string, string> Texts { get; set; } =
        new Dictionary<string, string>();
    [Parameter] public EventCallback OnChanged { get; set; }
    [Parameter] public string IdPrefix { get; set; } = "pine-in";
    /// <summary>Where focus goes after a reset when no input can take it (every input is
    /// inactive, so disabled): the host's own element, such as its Inputs tab.</summary>
    [Parameter] public string? FallbackFocusId { get; set; }
    /// <summary>Optional host hook for Enter / Ctrl+Enter on a field. The tuple says whether the
    /// key may act here (not a select or button) and whether Ctrl is required (textarea).</summary>
    [Parameter] public EventCallback<(KeyboardEventArgs Args, bool CtrlRequired, bool Allowed)> OnFieldKeyDown { get; set; }

    [Inject] private IEventBus EventBus { get; set; } = default!;
    [Inject] private IJSRuntime JSRuntime { get; set; } = default!;

    private sealed record FieldError(string Message, string Label, string TargetId);

    private readonly Dictionary<string, FieldError> _errors = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _rawEdits = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _customText = new(StringComparer.Ordinal);
    private readonly HashSet<string> _customForced = new(StringComparer.Ordinal);
    private IDictionary<string, double>? _seenNumbers;
    private IDictionary<string, string>? _seenTexts;

    protected override void OnParametersSet()
    {
        // A host replacing its dictionaries (Reset to Defaults, another series) starts clean.
        if (!ReferenceEquals(_seenNumbers, Numbers) || !ReferenceEquals(_seenTexts, Texts))
        {
            _seenNumbers = Numbers;
            _seenTexts = Texts;
            _errors.Clear();
            _rawEdits.Clear();
            _customText.Clear();
            _customForced.Clear();
            _keyCommitted.Clear();
        }
    }

    // ── public API ───────────────────────────────────────────────────────────

    private void FieldKeyDown(KeyboardEventArgs e, bool ctrlRequired, bool allowed) =>
        _ = OnFieldKeyDown.InvokeAsync((e, ctrlRequired, allowed));

    // A typed field commits on change, and the browser fires that change AFTER the keydown of
    // the Enter that commits it; Ctrl+Enter in a textarea fires no change at all. Measured in
    // Chromium 2026-12-22 (keydown:Enter, then change). So the Add dialog's Enter used to read
    // the value from before the typing: type 20 over Length 14, press Enter, and the script was
    // added at 14. The Enter that acts now reads the field's live value and commits it first,
    // quietly: the dialog's "Not added." sentence names an invalid entry, so it is said once.
    // The Enter awaits that read, and the change the browser sent behind it can be handled
    // during the wait, so the change must not judge the text either way round: one arriving
    // while the Enter is pending is left to the Enter's commit (kept in case the read fails),
    // and one arriving after it with the text the Enter committed is skipped. Any other key in
    // the field, or a reset, forgets what the Enter committed, so a later edit always counts.
    private readonly Dictionary<string, string> _keyCommitted = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string?> _enterPending = new(StringComparer.Ordinal);
    private bool _quietCommit;

    private async Task TextFieldKeyDown(KeyboardEventArgs e, string elementId, bool ctrlRequired,
        Func<string?, Task> commit)
    {
        if (e.Key == "Enter" && (!ctrlRequired || e.CtrlKey) && OnFieldKeyDown.HasDelegate)
        {
            _enterPending[elementId] = null;
            string? raw = null;
            try { raw = await JSRuntime.InvokeAsync<string?>("accessibleTrader.getElementValue", elementId); }
            catch { }
            _enterPending.Remove(elementId, out var heldChange);
            raw ??= heldChange;
            if (raw != null)
            {
                _keyCommitted[elementId] = raw;
                _quietCommit = true;
                try { await commit(raw); }
                finally { _quietCommit = false; }
            }
        }
        else
        {
            _keyCommitted.Remove(elementId);
        }
        await OnFieldKeyDown.InvokeAsync((e, ctrlRequired, true));
    }

    private Task TextFieldChange(string elementId, string? raw, Func<string?, Task> commit)
    {
        if (_enterPending.ContainsKey(elementId))
        {
            _enterPending[elementId] = raw ?? "";
            return Task.CompletedTask;
        }
        if (_keyCommitted.Remove(elementId, out var done) && done == (raw ?? "")) return Task.CompletedTask;
        return commit(raw);
    }

    /// <summary>Validates every active field, shows every error and returns the first invalid
    /// field id in script order, or null. Never speaks: Apply owns the "Not applied" sentence.</summary>
    public string? Validate()
    {
        _errors.Clear();
        string? first = null;
        for (int i = 0; i < Inputs.Count; i++)
        {
            var meta = Inputs[i];
            if (!meta.IsActive) continue;
            var error = ValidateField(i, meta);
            if (error == null) continue;
            _errors[FieldId(i)] = error;
            first ??= FieldId(i);
        }
        StateHasChanged();
        return first;
    }

    public int InvalidCount => _errors.Count;

    public string? FirstErrorText
    {
        get
        {
            for (int i = 0; i < Inputs.Count; i++)
            {
                if (_errors.TryGetValue(FieldId(i), out var e))
                    return $"{e.Label}: {e.Message}";
            }
            return null;
        }
    }

    public async Task FocusField(string id)
    {
        string target = ResolveFocusTarget(id);
        try { await JSRuntime.InvokeVoidAsync("accessibleTrader.focusElement", target); }
        catch { /* best-effort focus, as everywhere else */ }
    }

    // ── ids and values ───────────────────────────────────────────────────────

    private string FieldId(int index) => $"{IdPrefix}-{index}";

    private static string? AriaDisabledAttr(bool active) => active ? null : "true";

    private string LabelFor(int index, IndicatorParameterMetadata meta) =>
        string.IsNullOrWhiteSpace(meta.DisplayName) ? $"Input {index + 1}" : meta.DisplayName;

    private double NumberValue(int index)
    {
        var meta = Inputs[index];
        return Numbers.TryGetValue(meta.Name, out var v) ? v : PineInputFormat.DefaultNumber(meta);
    }

    private string TextValue(int index)
    {
        var meta = Inputs[index];
        if (Texts.TryGetValue(meta.Name, out var v)) return v ?? "";
        return PineInputFormat.DefaultText(meta);
    }

    private string NumberText(int index, IndicatorParameterMetadata meta)
    {
        string id = FieldId(index);
        if (_rawEdits.TryGetValue(id, out var raw)) return raw;
        return PineInputFormat.FormatNumber(NumberValue(index));
    }

    private string TimeText(int index)
    {
        string id = FieldId(index);
        if (_rawEdits.TryGetValue(id, out var raw)) return raw;
        return PineInputFormat.FormatTimeUtc(NumberValue(index));
    }

    private string OpacityText(int index)
    {
        string id = FieldId(index) + "-opacity";
        if (_rawEdits.TryGetValue(id, out var raw)) return raw;
        var (_, _, _, a) = PineInputFormat.SplitPineColour(TextValue(index));
        return PineInputFormat.FormatNumber(PineInputFormat.OpacityPercent(a));
    }

    private bool IsChoice(IndicatorParameterMetadata meta)
    {
        string kind = meta.InputKind ?? "";
        if (kind == "enum") return true;
        if (kind is "timeframe" or "source" or "color") return false;
        return meta.Options is { Count: > 0 };
    }

    private bool IsRadio(IndicatorParameterMetadata meta) =>
        IsChoice(meta) && (meta.Options?.Count ?? 0) <= 5;

    // ── values on screen ─────────────────────────────────────────────────────

    private string ChoiceValueText(int index, IndicatorParameterMetadata meta)
    {
        if (PineInputFormat.UsesNumbers(meta) && meta.InputKind != "bool")
            return PineInputFormat.FormatNumber(NumberValue(index));
        return TextValue(index);
    }

    private List<(string Value, string Label)> ChoiceOptions(int index, IndicatorParameterMetadata meta)
    {
        var list = new List<(string Value, string Label)>();
        string current = ChoiceValueText(index, meta);
        var declared = meta.Options ?? Array.Empty<string>();
        bool found = false;
        foreach (var opt in declared)
            if (opt == current) { found = true; break; }
        if (!found) list.Add((current, $"Custom: {current}"));
        foreach (var opt in declared) list.Add((opt, opt));
        return list;
    }

    private string TimeframeSelectValue(int index, IndicatorParameterMetadata meta)
    {
        string id = FieldId(index);
        if (_customForced.Contains(id)) return "__custom__";
        string stored = TextValue(index);
        if (stored.Length == 0) return "";
        var options = TimeframeOptions(meta);
        return options.Contains(stored) ? stored : "__custom__";
    }

    private bool IsCustomTimeframe(int index, IndicatorParameterMetadata meta) =>
        TimeframeSelectValue(index, meta) == "__custom__";

    private IReadOnlyList<string> TimeframeOptions(IndicatorParameterMetadata meta) =>
        meta.Options is { Count: > 0 } ? meta.Options : PineInputFormat.StandardTimeframes;

    private string CustomTimeframeText(int index, IndicatorParameterMetadata meta)
    {
        string id = FieldId(index);
        if (_customText.TryGetValue(id, out var text)) return text;
        string stored = TextValue(index);
        return TimeframeOptions(meta).Contains(stored) || stored.Length == 0 ? "" : stored;
    }

    private string CustomTimeframeLabel(int index, IndicatorParameterMetadata meta)
    {
        string stored = TextValue(index);
        var options = TimeframeOptions(meta);
        if (IsCustomTimeframe(index, meta) && stored.Length > 0 && !options.Contains(stored))
            return $"Custom: {stored}";
        // Choosing it shows a text field after the list; focus is not moved there, since a closed
        // select fires change on every arrow key and would throw the user out of the list.
        return "Custom, typed in the next field";
    }

    private string ColorFieldValue(int index) =>
        PineInputFormat.ToColorField(TextValue(index));

    private string SourceValue(int index) => TextValue(index);

    private List<(string Value, string Label)> SourceList(int index)
    {
        var list = new List<(string Value, string Label)>();
        string current = SourceValue(index);
        bool found = false;
        foreach (var (value, _) in PineInputFormat.SourceOptions)
            if (value == current) { found = true; break; }
        if (!found) list.Add((current, $"Custom: {current}"));
        foreach (var opt in PineInputFormat.SourceOptions) list.Add(opt);
        return list;
    }

    // ── descriptions, hints, errors ──────────────────────────────────────────

    private string? DescriptionFor(IndicatorParameterMetadata meta)
    {
        var lines = new List<string>();
        if (!meta.IsActive) lines.Add("Not used right now.");
        switch (meta.InputKind)
        {
            case "price":
                lines.Add("A price. No chart picking in this version.");
                break;
            case "symbol":
                lines.Add("Symbol, for example BINANCE:BTCUSDT.");
                break;
            case "session":
                lines.Add("Session in 24 hour time, for example 0930-1600.");
                break;
        }
        if (!string.IsNullOrWhiteSpace(meta.Description)) lines.Add(meta.Description);
        if (meta.InputKind == "color" && !PineInputFormat.HasOpacity(meta))
            lines.Add("Opacity is not used by this script.");
        return lines.Count == 0 ? null : string.Join("\n", lines);
    }

    private string? HintFor(IndicatorParameterMetadata meta)
    {
        if (meta.InputKind == "time") return "Date and time, like 2026-12-22 14:30, in UTC.";
        if (meta.InputKind is "int" or "float" or "price" && !IsChoice(meta))
            return PineInputFormat.RangeHint(meta);
        return null;
    }

    private string? DescribedBy(int index, IndicatorParameterMetadata meta, string? controlId)
    {
        string id = FieldId(index);
        var parts = new List<string>();
        if (_errors.TryGetValue(id, out var err) && (controlId == null || err.TargetId == controlId))
            parts.Add($"{id}-err");
        if (DescriptionFor(meta) != null) parts.Add($"{id}-desc");
        if (HintFor(meta) != null) parts.Add($"{id}-hint");
        return parts.Count == 0 ? null : string.Join(" ", parts);
    }

    private string? InvalidAttr(int index, string controlId) =>
        _errors.TryGetValue(FieldId(index), out var err) && err.TargetId == controlId ? "true" : null;

    private string InvalidBool(int index, string controlId) =>
        _errors.TryGetValue(FieldId(index), out var err) && err.TargetId == controlId ? "true" : "false";

    private FieldError? ErrorFor(int index) =>
        _errors.TryGetValue(FieldId(index), out var err) ? err : null;

    // ── reset visibility and labels ──────────────────────────────────────────

    private bool ShowReset(int index, IndicatorParameterMetadata meta) => !IsDefault(index, meta);

    private bool IsDefault(int index, IndicatorParameterMetadata meta)
    {
        // Rejected text on screen counts as a change even when the stored value is the default,
        // or the field would show an error with no Reset to clear it.
        string id = FieldId(index);
        if (_errors.ContainsKey(id) || _rawEdits.Keys.Any(k => k == id || k.StartsWith(id + "-", StringComparison.Ordinal)))
            return false;
        if (meta.InputKind == "timeframe" && _customForced.Contains(id)) return false;
        string kind = meta.InputKind ?? "";
        if (kind == "bool")
            return (NumberValue(index) != 0) == PineInputFormat.DefaultBool(meta);
        if (PineInputFormat.UsesNumbers(meta))
            return NumberValue(index) == PineInputFormat.DefaultNumber(meta);
        if (kind == "color")
        {
            string? a = PineInputFormat.NormalisePineColour(TextValue(index));
            string? b = PineInputFormat.NormalisePineColour(PineInputFormat.DefaultText(meta));
            return a != null && a == b;
        }
        return string.Equals(TextValue(index), PineInputFormat.DefaultText(meta), StringComparison.Ordinal);
    }

    private string ResetAriaLabel(int index, IndicatorParameterMetadata meta) =>
        $"Reset {LabelFor(index, meta)} to {PineInputFormat.DefaultTextForField(meta)}";

    private int ChangedCount()
    {
        int count = 0;
        for (int i = 0; i < Inputs.Count; i++)
            if (!IsDefault(i, Inputs[i])) count++;
        return count;
    }

    // ── change handlers ──────────────────────────────────────────────────────

    private void Speak(FeedbackType type, string text)
    {
        if (_quietCommit) return;
        EventBus.Publish(new FeedbackRequestEvent(type, text, Channel: SpeechChannel.Interface));
    }

    private void InvalidChange(int index, IndicatorParameterMetadata meta, string label, string targetId,
        string message, string? raw)
    {
        string id = FieldId(index);
        _rawEdits[targetId == id ? id : targetId] = raw ?? "";
        _errors[id] = new FieldError(message, label, targetId);
        Speak(FeedbackType.Error, $"{label}: {message}");
        StateHasChanged();
    }

    private void ClearField(int index, IndicatorParameterMetadata meta, string targetId)
    {
        string id = FieldId(index);
        _rawEdits.Remove(id);
        _rawEdits.Remove(targetId);
        if (targetId != id) _rawEdits.Remove(id);
        _rawEdits.Remove(id + "-opacity");
        _errors.Remove(id);
    }

    private async Task Changed()
    {
        await OnChanged.InvokeAsync();
        StateHasChanged();
    }

    private async Task OnNumberChange(int index, IndicatorParameterMetadata meta, string? raw)
    {
        if (!meta.IsActive) return;
        string id = FieldId(index);
        string? err = PineInputFormat.NumberError(meta, raw, PineInputFormat.IsWholeNumber(meta));
        if (err != null)
        {
            InvalidChange(index, meta, LabelFor(index, meta), id, err, raw);
            return;
        }
        PineInputFormat.TryParseNumber(raw, out double v);
        Numbers[meta.Name] = v;
        ClearField(index, meta, id);
        await Changed();
    }

    private async Task OnTimeChange(int index, IndicatorParameterMetadata meta, string? raw)
    {
        if (!meta.IsActive) return;
        string id = FieldId(index);
        string? err = null;
        if (string.IsNullOrWhiteSpace(raw)) err = "cannot be empty";
        else if (!PineInputFormat.TryParseTimeUtc(raw, out _)) err = "use a date like 2026-12-22 14:30";
        if (err != null)
        {
            InvalidChange(index, meta, LabelFor(index, meta), id, err, raw);
            return;
        }
        PineInputFormat.TryParseTimeUtc(raw, out double ms);
        Numbers[meta.Name] = ms;
        ClearField(index, meta, id);
        await Changed();
    }

    private async Task OnTextChange(int index, IndicatorParameterMetadata meta, string? raw)
    {
        if (!meta.IsActive) return;
        string id = FieldId(index);
        string value = raw ?? "";
        string? err = null;
        bool requiredByDefault = !string.IsNullOrWhiteSpace(PineInputFormat.DefaultText(meta));
        switch (meta.InputKind)
        {
            case "session":
                if (string.IsNullOrWhiteSpace(value)) err = "cannot be empty";
                else if (!PineInputFormat.ValidSession(value)) err = "use hours and minutes like 0930-1600";
                break;
            case "string":
            case "text_area":
            case "symbol":
                if (string.IsNullOrWhiteSpace(value) && requiredByDefault) err = "cannot be empty";
                break;
        }
        if (err != null)
        {
            InvalidChange(index, meta, LabelFor(index, meta), id, err, value);
            return;
        }
        Texts[meta.Name] = value;
        ClearField(index, meta, id);
        await Changed();
    }

    private async Task OnBoolChange(int index, IndicatorParameterMetadata meta, bool value)
    {
        if (!meta.IsActive) return;
        Numbers[meta.Name] = value ? 1 : 0;
        ClearField(index, meta, FieldId(index));
        await Changed();
    }

    private async Task OnChoiceChange(int index, IndicatorParameterMetadata meta, string? value)
    {
        if (!meta.IsActive) return;
        string chosen = value ?? "";
        if (PineInputFormat.UsesNumbers(meta) && meta.InputKind != "bool")
        {
            if (PineInputFormat.TryParseNumber(chosen, out double v)) Numbers[meta.Name] = v;
        }
        else
        {
            Texts[meta.Name] = chosen;
        }
        ClearField(index, meta, FieldId(index));
        await Changed();
    }

    private async Task OnSourceChange(int index, IndicatorParameterMetadata meta, string? value)
    {
        if (!meta.IsActive) return;
        string id = FieldId(index);
        string chosen = value ?? "";
        if (!PineInputFormat.SourceOptions.Any(o => o.Value == chosen))
        {
            InvalidChange(index, meta, LabelFor(index, meta), id, "must be a source like close", chosen);
            return;
        }
        Texts[meta.Name] = chosen;
        ClearField(index, meta, id);
        await Changed();
    }

    private async Task OnTimeframeSelectChange(int index, IndicatorParameterMetadata meta, string? value)
    {
        if (!meta.IsActive) return;
        string id = FieldId(index);
        string chosen = value ?? "";
        if (chosen == "__custom__")
        {
            _customForced.Add(id);
            if (!_customText.ContainsKey(id))
                _customText[id] = CustomTimeframeText(index, meta);
            _rawEdits.Remove(id);
            _errors.Remove(id);
            StateHasChanged();
            return;
        }
        _customForced.Remove(id);
        _customText.Remove(id);
        Texts[meta.Name] = chosen;
        ClearField(index, meta, id);
        await Changed();
    }

    private async Task OnCustomTimeframeChange(int index, IndicatorParameterMetadata meta, string? raw)
    {
        if (!meta.IsActive) return;
        string id = FieldId(index);
        string customId = id + "-custom";
        string value = (raw ?? "").Trim();
        string label = $"{LabelFor(index, meta)}, custom timeframe";
        string? err = null;
        if (value.Length == 0) err = "cannot be empty";
        else if (!PineInputFormat.TryParseTimeframe(value)) err = "use a timeframe like 60 or 1D";
        if (err != null)
        {
            _customText[id] = raw ?? "";
            InvalidChange(index, meta, label, customId, err, raw);
            return;
        }
        _customText[id] = value;
        Texts[meta.Name] = value;
        ClearField(index, meta, customId);
        await Changed();
    }

    private async Task OnColorChange(int index, IndicatorParameterMetadata meta, string? argb)
    {
        if (!meta.IsActive) return;
        string id = FieldId(index);
        var current = PineInputFormat.SplitPineColour(TextValue(index));
        byte alpha = PineInputFormat.HasOpacity(meta) ? current.A : (byte)255;
        string pine = PineInputFormat.NormalisePineColour(PineInputFormat.FromColorField(argb, alpha)) ?? "";
        if (pine.Length == 0)
        {
            InvalidChange(index, meta, LabelFor(index, meta), id, "must be a colour like #FF9800", argb);
            return;
        }
        Texts[meta.Name] = pine;
        ClearField(index, meta, id);
        await Changed();
    }

    private async Task OnOpacityChange(int index, IndicatorParameterMetadata meta, string? raw)
    {
        if (!meta.IsActive) return;
        string id = FieldId(index);
        string opacityId = id + "-opacity";
        string label = $"{LabelFor(index, meta)} opacity";
        string? err = PineInputFormat.OpacityError(meta, raw);
        if (err != null)
        {
            _rawEdits[opacityId] = raw ?? "";
            _errors[id] = new FieldError(err, label, opacityId);
            Speak(FeedbackType.Error, $"{label}: {err}");
            StateHasChanged();
            return;
        }
        PineInputFormat.TryParseNumber(raw, out double pctValue);
        int pct = (int)Math.Round(pctValue);
        var (r, g, b, _) = PineInputFormat.SplitPineColour(TextValue(index));
        byte alpha = PineInputFormat.AlphaFromOpacity(pct);
        Texts[meta.Name] = $"#{r:X2}{g:X2}{b:X2}{alpha:X2}";
        _rawEdits.Remove(opacityId);
        _errors.Remove(id);
        await Changed();
    }

    // ── reset ────────────────────────────────────────────────────────────────

    private void SetToDefault(int index, IndicatorParameterMetadata meta)
    {
        string id = FieldId(index);
        if (PineInputFormat.UsesNumbers(meta)) Numbers[meta.Name] = PineInputFormat.DefaultNumber(meta);
        else Texts[meta.Name] = PineInputFormat.DefaultText(meta);
        _rawEdits.Remove(id);
        _rawEdits.Remove(id + "-opacity");
        _rawEdits.Remove(id + "-custom");
        _errors.Remove(id);
        _customForced.Remove(id);
        _customText.Remove(id);
        _keyCommitted.Remove(id);
        _keyCommitted.Remove(id + "-opacity");
        _keyCommitted.Remove(id + "-custom");
    }

    private async Task ResetOne(int index)
    {
        var meta = Inputs[index];
        SetToDefault(index, meta);
        string text = PineInputFormat.DefaultTextForField(meta);
        Speak(FeedbackType.StateChange, $"{LabelFor(index, meta)} reset to {text}");
        await Changed();
        await Task.Yield();
        await FocusAfterReset(index);
    }

    // A disabled control (an inactive input) cannot take focus, and the Reset button that had it is
    // gone: the next input that can, else the first, else the host's fallback.
    private async Task FocusAfterReset(int from)
    {
        for (int step = 0; step < Inputs.Count; step++)
        {
            int i = (from + step) % Inputs.Count;
            if (Inputs[i].IsActive) { await FocusField(FieldId(i)); return; }
        }
        if (FallbackFocusId != null)
        {
            try { await JSRuntime.InvokeVoidAsync("accessibleTrader.focusElement", FallbackFocusId); }
            catch { /* best-effort focus, as everywhere else */ }
        }
    }

    private async Task ResetAll()
    {
        int count = 0;
        for (int i = 0; i < Inputs.Count; i++)
        {
            if (IsDefault(i, Inputs[i])) continue;
            SetToDefault(i, Inputs[i]);
            count++;
        }
        if (count == 0) return;
        _errors.Clear();
        Speak(FeedbackType.StateChange, count == 1 ? "1 input reset" : $"{count} inputs reset");
        await Changed();
        await Task.Yield();
        if (Inputs.Count > 0) await FocusAfterReset(0);
    }

    // ── validation ───────────────────────────────────────────────────────────

    private FieldError? ValidateField(int index, IndicatorParameterMetadata meta)
    {
        string id = FieldId(index);
        string kind = meta.InputKind ?? "";
        string label = LabelFor(index, meta);
        string? raw = _rawEdits.TryGetValue(id, out var r) ? r : null;

        if (IsChoice(meta)) return null;

        switch (kind)
        {
            case "bool":
                return null;
            case "int":
            case "float":
            case "price":
            {
                string text = raw ?? NumberText(index, meta);
                string? err = PineInputFormat.NumberError(meta, text, PineInputFormat.IsWholeNumber(meta));
                return err == null ? null : new FieldError(err, label, id);
            }
            case "time":
            {
                string text = raw ?? TimeText(index);
                if (string.IsNullOrWhiteSpace(text)) return new FieldError("cannot be empty", label, id);
                if (!PineInputFormat.TryParseTimeUtc(text, out _))
                    return new FieldError("use a date like 2026-12-22 14:30", label, id);
                return null;
            }
            case "string":
            case "text_area":
            case "symbol":
            {
                string text = raw ?? TextValue(index);
                if (string.IsNullOrWhiteSpace(text) && !string.IsNullOrWhiteSpace(PineInputFormat.DefaultText(meta)))
                    return new FieldError("cannot be empty", label, id);
                return null;
            }
            case "session":
            {
                string text = raw ?? TextValue(index);
                if (string.IsNullOrWhiteSpace(text)) return new FieldError("cannot be empty", label, id);
                if (!PineInputFormat.ValidSession(text))
                    return new FieldError("use hours and minutes like 0930-1600", label, id);
                return null;
            }
            case "color":
            {
                if (PineInputFormat.NormalisePineColour(TextValue(index)) == null)
                    return new FieldError("must be a colour like #FF9800", label, id);
                if (PineInputFormat.HasOpacity(meta))
                {
                    string opacityId = id + "-opacity";
                    string opacityRaw = _rawEdits.TryGetValue(opacityId, out var or) ? or : OpacityText(index);
                    string? err = PineInputFormat.OpacityError(meta, opacityRaw);
                    if (err != null)
                        return new FieldError(err, $"{label} opacity", opacityId);
                }
                return null;
            }
            case "source":
            {
                string text = TextValue(index);
                if (!PineInputFormat.SourceOptions.Any(o => o.Value == text))
                    return new FieldError("must be a source like close", label, id);
                return null;
            }
            case "timeframe":
            {
                if (!IsCustomTimeframe(index, meta)) return null;
                string customId = id + "-custom";
                string text = _rawEdits.TryGetValue(customId, out var cr) ? cr : CustomTimeframeText(index, meta);
                if (string.IsNullOrWhiteSpace(text))
                    return new FieldError("cannot be empty", $"{label}, custom timeframe", customId);
                if (!PineInputFormat.TryParseTimeframe(text))
                    return new FieldError("use a timeframe like 60 or 1D", $"{label}, custom timeframe", customId);
                return null;
            }
            default:
                return null;
        }
    }

    // ── focus ────────────────────────────────────────────────────────────────

    private string ResolveFocusTarget(string id)
    {
        int index = -1;
        for (int i = 0; i < Inputs.Count; i++)
            if (FieldId(i) == id) { index = i; break; }
        if (index < 0) return id;
        var meta = Inputs[index];
        if (_errors.TryGetValue(id, out var err)) return err.TargetId;
        if (IsRadio(meta))
        {
            var options = ChoiceOptions(index, meta);
            string current = ChoiceValueText(index, meta);
            int selected = 0;
            for (int j = 0; j < options.Count; j++)
                if (options[j].Value == current) { selected = j; break; }
            return $"{id}-{selected}";
        }
        return id;
    }

    // ── layout blocks ────────────────────────────────────────────────────────

    private sealed record Block(string? Group, IReadOnlyList<int> Indices);

    private List<Block> Blocks()
    {
        var ungrouped = new List<int>();
        var order = new List<string>();
        var groups = new Dictionary<string, List<int>>(StringComparer.Ordinal);
        for (int i = 0; i < Inputs.Count; i++)
        {
            string? group = Inputs[i].Group;
            if (string.IsNullOrEmpty(group))
            {
                ungrouped.Add(i);
                continue;
            }
            if (!groups.TryGetValue(group, out var list))
            {
                list = new List<int>();
                groups[group] = list;
                order.Add(group);
            }
            list.Add(i);
        }
        var blocks = new List<Block>();
        if (ungrouped.Count > 0) blocks.Add(new Block(null, ungrouped));
        foreach (string group in order) blocks.Add(new Block(group, groups[group]));
        return blocks;
    }

    private List<List<int>> InlineRows(IReadOnlyList<int> indices)
    {
        var rows = new List<List<int>>();
        string? lastInline = null;
        foreach (int index in indices)
        {
            string? inline = Inputs[index].Inline;
            bool join = !string.IsNullOrEmpty(inline) && rows.Count > 0 && inline == lastInline;
            if (join)
            {
                rows[^1].Add(index);
            }
            else
            {
                rows.Add(new List<int> { index });
            }
            lastInline = string.IsNullOrEmpty(inline) ? null : inline;
        }
        return rows;
    }

    private string LegendFor(Block block)
    {
        if (block.Group == null) return "";
        return block.Indices.Count >= 2 ? $"{block.Group}, {block.Indices.Count} inputs" : block.Group;
    }

    private string RowClass(IReadOnlyList<int> row) =>
        row.Count > 1 ? "pine-inline-row" : "pine-row";

    private IReadOnlyList<IndicatorParameterMetadata> InputsOrEmpty =>
        Inputs ?? Array.Empty<IndicatorParameterMetadata>();
}
