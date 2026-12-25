namespace AccessibleTrader.Sdk.Models
{
    /// <summary>
    /// Metadata for a single output component of an indicator.
    /// Providers may populate the optional Default* and Audio* fields to declare their own
    /// preferred visual and sonic appearance. When set, these values are applied directly
    /// by <c>IndicatorModelFactory</c> instead of
    /// falling back to the role-based defaults in <c>IStylingService</c>.
    /// All optional fields are nullable — null means "use the global role/type-based default".
    /// </summary>
    public class IndicatorComponentMetadata
    {
        public string Name { get; set; } = string.Empty;
        /// <summary>Human-readable label spoken/displayed in the UI. Defaults to Name when null.</summary>
        public string? DisplayName { get; set; }
        public ComponentRole Role { get; set; } = ComponentRole.None;
        public ComponentDisplayType DisplayType { get; set; } = ComponentDisplayType.Line;
        public string? DataMapping { get; set; }

        /// <summary>
        /// Shape-specific text: the letter inside a <see cref="ComponentDisplayType.TriangleUpRing"/>;
        /// for <see cref="ComponentDisplayType.ValueLabel"/>, a suffix printed after the number on
        /// the chart and in the status line. The suffix is visual only and is not spoken.
        /// </summary>
        public string? MarkerText { get; set; }

        /// <summary>For a plotshape whose display type is an approximation (flag, labelup and
        /// labeldown draw as dots for now): the Pine shape/style name the script asked for. A record
        /// only: speech names the marker through <c>PineFallbackName</c>. Null = not a substituted shape.</summary>
        public string? ShapeName { get; set; }

        /// <summary>Wick colour for a script candle (Pine plotcandle's wickcolor). Null = theme.</summary>
        public string? DefaultWickColorHex { get; set; }
        /// <summary>Border colour for a script candle or OHLC bar (Pine plotcandle's bordercolor). Null = theme.</summary>
        public string? DefaultBorderColorHex { get; set; }

        /// <summary>
        /// What this component's <see cref="ComponentCompanions.Path"/> picture is called ("cycle
        /// arc"), said when the user lands on the component ("Window, with the cycle arc") and
        /// used for the Appearance switch ("Draw the cycle arc"). Null = it draws no path.
        /// </summary>
        public string? PathName { get; set; }

        /// <summary>
        /// The ribbon this line belongs to ("ribbon"). Lines that share a name narrate as ONE band
        /// on the bar close: price entering it, leaving it above or below, or crossing straight
        /// through it, instead of one "Price crossed" per line. Null = a line of its own.
        /// </summary>
        public string? RibbonName { get; set; }

        /// <summary>Opacity (0-255) of the <see cref="ComponentCompanions.BoxEnd"/> boxes this
        /// component writes (Cipher C's translation box per cycle, its live timing window).
        /// 0 = it draws none.</summary>
        public int BoxAlpha { get; set; }

        /// <summary>Opacity (0-255) of a dotted vertical line through the pane at each bar this
        /// component has a value on (Cipher C's lines at its cycle lows and tops). 0 = none.</summary>
        public int MarkLineAlpha { get; set; }

        /// <summary>The colour of this component's <see cref="ComponentCompanions.Path"/> when it
        /// is not the component's own (a yellow level wave on a green window). Null = its own.</summary>
        public string? PathColorHex { get; set; }

        /// <summary>A sibling marker this one is drawn beyond on a bar both mark, so the two do
        /// not overlap: a weekly low's mark under the daily low's mark on the same bar.</summary>
        public string? MarkerStacksUnder { get; set; }

        /// <summary>Where a below-bar or above-bar marker sits in its indicator's stack on a bar
        /// several of them mark: 1 nearest the bar, then 2 beyond it, and so on; only the marks
        /// actually on that bar take room, and equal slots share a place. 0 = not stacked.</summary>
        public int MarkerStackSlot { get; set; }

        /// <summary>A below-bar or above-bar marker drawn touching the bar, a couple of pixels
        /// clear of its low or high (a label pointing at the price), instead of padded off it by
        /// a share of the bar's range. False = padded.</summary>
        public bool MarkerTouchesBar { get; set; }

        /// <summary>The words a <see cref="ComponentCompanions.BadgeWord"/> companion picks from,
        /// separated by '|' ("LOW|MID|HIGH|Start"), printed under the marker. Visual only.</summary>
        public string? BadgeWords { get; set; }

        /// <summary>
        /// For a <see cref="ComponentCausality.Lookahead"/> marker (a low painted on the bar it
        /// happened on, found later): the causal component that marks the bar it was confirmed on.
        /// New-bar narration then says the two as one sentence when the confirmation closes —
        /// "Daily cycle low confirmed, on Tuesday, October 13, 2026 at 412.30, 9 bars ago" — and
        /// never says the mark before it is confirmed. Null = the mark is said, with its date,
        /// on the first bar close it is found.
        /// </summary>
        public string? ConfirmedBy { get; set; }

        /// <summary>
        /// The value is a count — a cycle's day number, a score — and is printed and said as a
        /// whole number ("day 47"), not with a price's decimals ("47.00").
        /// </summary>
        public bool IsCount { get; set; }

        /// <summary>
        /// Whether this component's value at a bar uses any later bar. Null = inherit the
        /// indicator's <see cref="IndicatorMetadata.Causality"/>, which is the normal case;
        /// set it only on the components that differ from their indicator.
        /// <see cref="ComponentCausality.Causal"/> is what makes a component available as a
        /// strategy leaf — see <see cref="CausalityContract"/>.
        /// </summary>
        public ComponentCausality? Causality { get; set; }
        /// <summary>For Cloud display type: name of the upper boundary component within the same series.</summary>
        public string? UpperComponentName { get; set; }
        /// <summary>For Cloud display type: name of the lower boundary component within the same series.</summary>
        public string? LowerComponentName { get; set; }
        /// <summary>Whether this component is visible by default. Defaults to true.</summary>
        public bool IsVisible { get; set; } = true;

        // ── Visual hints (null = use role/type-based StylingService default) ──────────────

        /// <summary>Primary (bullish/positive) color hex. Overrides role-based color default when set.</summary>
        public string? DefaultColorHex { get; set; }
        /// <summary>Secondary (bearish/negative) color hex. Overrides role-based secondary color default when set.</summary>
        public string? DefaultColorHexSecondary { get; set; }
        /// <summary>Stroke/shape size in logical pixels. Overrides display-type thickness default when set.</summary>
        public float? DefaultThickness { get; set; }
        /// <summary>Zero-crossing threshold for directional bar/histogram coloring. Overrides global default (0) when set. Example: 50 for MFI.</summary>
        public double? ColorBaseline { get; set; }
        /// <summary>
        /// Vertical anchoring for marker shapes. Defaults to <see cref="MarkerAnchor.Value"/>.
        /// Set BelowBar/AboveBar on event markers so they track the DISPLAYED candle rather than a
        /// raw-OHLC price, which keeps them aligned when Heikin-Ashi is on.
        /// </summary>
        public MarkerAnchor? DefaultMarkerAnchor { get; set; }

        /// <summary>Dash pattern for line components. Overrides Solid default when set.</summary>
        public DashStyle? DefaultDashStyle { get; set; }
        /// <summary>Color source logic (Value sign vs PriceAction direction). Overrides role-based default when set.</summary>
        public ColorSource? DefaultColorSource { get; set; }

        // ── Audio hints (null = use display-type SonificationProfileProvider default) ─────

        /// <summary>Base waveform type: "sine", "square", "triangle", "sawtooth", "noise". Overrides profile default when set.</summary>
        public string? DefaultWaveform { get; set; }
        /// <summary>Envelope type: "Sustain" (gliding tone) or "Ping" (transient click). Overrides profile default when set.</summary>
        public string? DefaultEnvelopeType { get; set; }
        /// <summary>Pink-noise blend amount [0,1]. 0 = pure waveform. Overrides 0 default when set.</summary>
        public float? DefaultNoiseAmount { get; set; }
        /// <summary>How component amplitude maps to data values. Overrides profile default when set.</summary>
        public AmplitudeMapping? DefaultAmplitudeMapping { get; set; }
        /// <summary>How pitch frequency maps to data values. Overrides profile default when set.</summary>
        public PitchMapping? DefaultPitchMapping { get; set; }
        /// <summary>Base frequency in Hz. Overrides profile default (440 Hz) when set.</summary>
        public double? DefaultBaseFrequency { get; set; }
        /// <summary>
        /// Frequency multiplier applied to the base oscillator pitch.
        /// Null = use profile default (1.0). Example: 1.3 = raise pitch 30% for a "leading" feel.
        /// </summary>
        public double? DefaultFreqMultiplier { get; set; }
        /// <summary>
        /// Waveform used when the component value is above its reference level (typically 0).
        /// Null = use profile default. Overrides <see cref="DefaultWaveform"/> for above-zero region.
        /// Example: "triangle" above / "sawtooth" below for the WT1 cutter character.
        /// </summary>
        public string? DefaultAboveWaveform { get; set; }
        /// <summary>
        /// Waveform used when the component value is below its reference level (typically 0).
        /// Null = use profile default. Overrides <see cref="DefaultWaveform"/> for below-zero region.
        /// </summary>
        public string? DefaultBelowWaveform { get; set; }
        /// <summary>
        /// Bullish (positive/rising) pitch frequency in Hz for Direction pitch mapping.
        /// Null = use ComponentConfig default (440 Hz). Meaningful only when DefaultPitchMapping = Direction.
        /// </summary>
        public double? DefaultBullishFrequency { get; set; }
        /// <summary>
        /// Bearish (negative/falling) pitch frequency in Hz for Direction pitch mapping.
        /// Null = use ComponentConfig default (220 Hz). Meaningful only when DefaultPitchMapping = Direction.
        /// </summary>
        public double? DefaultBearishFrequency { get; set; }

        // ── Bell synthesis hints (null = use SoundPatchRegistry defaults) ──────

        /// <summary>
        /// Default bell decay in milliseconds for Ping-envelope voices.
        /// Applied as Layer 1 default; overridden by ComponentConfig.DecayMs (user edit) or patch DefaultDecayMs.
        /// Null = use patch DefaultDecayMs or existing envelope defaults.
        /// </summary>
        public int? DefaultDecayMs { get; set; }

        /// <summary>
        /// Playback layer controlling voice volume scaling during multi-series playback.
        /// Null = use Midground default.
        /// </summary>
        public PlaybackLayer? DefaultPlaybackLayer { get; set; }

        /// <summary>
        /// Optional ID of a SoundPatch to assign on component creation.
        /// Applied in <c>IndicatorModelFactory.CreateComponentConfigFromMeta</c>.
        /// Null = no patch assignment (component uses per-field waveform/envelope settings).
        /// </summary>
        public string? DefaultSoundPatchId { get; set; }

        /// <summary>
        /// When true, navigation speech produces qualitative momentum language
        /// ("strong bullish momentum", "neutral momentum", etc.) instead of a raw value.
        /// Intended for gradient-dot components whose numeric value is an oscillator level
        /// that is more meaningfully expressed as a direction + intensity description.
        /// </summary>
        public bool UsesGradientSpeech { get; set; } = false;

        /// <summary>Pine output kind ("plot", "shape", "fill", "background", "barcolor", ...). Null for built-ins.</summary>
        public string? PineKind { get; set; }
        /// <summary>Script line for the first-arrival detail and the Properties description.</summary>
        public string? ScriptLine { get; set; }
        /// <summary>TradingView's own output name ("Shapes", "Chars", "Arrows"), kept for Properties.</summary>
        public string? ScriptOutputName { get; set; }
        /// <summary>A Pine <c>alertcondition</c>'s message, when the script gave one: what the alerts
        /// dialog fills its Message field with. Null for every other output.</summary>
        public string? PineAlertMessage { get; set; }
        /// <summary>Raw Pine title, before marker naming rules.</summary>
        public string? PineTitle { get; set; }
        /// <summary>Tidied Pine marker text, if the script gave one.</summary>
        public string? PineText { get; set; }
        /// <summary>Fallback spoken name for a Pine marker with no title or text.</summary>
        public string? PineFallbackName { get; set; }
        /// <summary>Pine format name ("price", "percent", "volume").</summary>
        public string? PineFormat { get; set; }
        /// <summary>Pine precision, when the script set one.</summary>
        public int? PinePrecision { get; set; }
        /// <summary>True when a Pine plot's colour is a smooth gradient.</summary>
        public bool PineIsGradient { get; set; }
        /// <summary>True for a Pine Dot/Cross plot that is dense enough to be a continuous line, not a signal.</summary>
        public bool PineIsContinuous { get; set; }
        /// <summary>Default for "Say colour changes" from the noise gate.</summary>
        public bool DefaultSayColourChanges { get; set; }
        /// <summary>Gate/density note for the Properties description.</summary>
        public string? SpeechNote { get; set; }
        /// <summary>Spoken name of a Pine fill's upper bound.</summary>
        public string? PineFillUpperName { get; set; }
        /// <summary>Spoken name of a Pine fill's lower bound.</summary>
        public string? PineFillLowerName { get; set; }

        /// <summary>
        /// When true, this component is a carry-forward zone line (e.g. Resistance Zone, Support Zone).
        /// Zone proximity is conveyed by SPEECH only — the nearest support below and resistance above
        /// the cursor bar are named as you move — and no proximity tone is played (see
        /// NavigationSonifier.CheckAndPlayZoneProximity, which says so). The narration ladder gives
        /// zone lines the full support/resistance vocabulary: broken, tested, approached, crossed.
        /// Propagated to <see cref="AccessibleTrader.Sdk.Models.ComponentConfig.IsZoneLine"/>.
        /// </summary>
        public bool DefaultIsZoneLine { get; set; } = false;

        /// <summary>
        /// False = the component is heard, not painted (its data, navigation stop, speech and
        /// narration stay; the chart draws nothing for it and it never stretches an axis).
        /// Propagated to <see cref="AccessibleTrader.Sdk.Models.ComponentConfig.IsDrawn"/> on every
        /// load. Null = drawn.
        /// </summary>
        public bool? DefaultIsDrawn { get; set; }

        /// <summary>
        /// False = the component is left out until the user includes it (Properties → Include):
        /// not drawn, not heard, not a navigation stop, not spoken or narrated, as if the indicator
        /// had no such part. Propagated to <see cref="AccessibleTrader.Sdk.Models.ComponentConfig.IsEnabled"/>
        /// when the component is first built; after that it is the user's choice, saved with the chart.
        /// Null = included.
        /// </summary>
        public bool? DefaultIsEnabled { get; set; }


        /// <summary>
        /// When set on a marker-type component, used instead of the generic speech template
        /// when the component has a non-NaN value at the current bar (signal IS present).
        /// When the value IS NaN, <c>SpeechFormatter</c> returns an empty string (no speech).
        /// Supports <c>{price}</c> (formats the signal value as an integer price) and <c>{name}</c> tokens.
        /// Propagated to <see cref="AccessibleTrader.Sdk.Models.ComponentConfig.SignalSpeechTemplate"/>.
        /// </summary>
        public string? DefaultSignalSpeechTemplate { get; set; }

        /// <summary>
        /// Speech template for continuous line/oscillator components.
        /// Supports {name}, {type}, {value}, {value:Fn} (any number of decimals), {value:price}, {trend},
        /// {zone} and {gradient_speech} tokens. There is no date token.
        /// When null, SpeechFormatter uses its generic fallback.
        /// Separate from DefaultSignalSpeechTemplate, which is for marker/dot signal events only.
        /// </summary>
        public string? SpeechTemplate { get; set; }

        /// <summary>
        /// When true, a transient click earcon fires each time the component value crosses its ReferenceLevel.
        /// Overrides the display-type profile default when set.
        /// Null = use the sonification profile's TriggerBoundaryClick value.
        /// </summary>
        public bool? DefaultTriggerBoundaryClick { get; set; }

        /// <summary>
        /// Explicit reference level for this component (e.g. -80 for Cipher B Money Flow Histogram).
        /// When set, takes priority over the StylingService hard-code and the Oscillator/ZeroArea 0.0 fallback.
        /// Null = use the existing chain (StylingService → type default → null).
        /// </summary>
        public double? DefaultReferenceLevel { get; set; }

        /// <summary>
        /// Maximum expected deviation from ReferenceLevel, used as the denominator when
        /// <see cref="AccessibleTrader.Sdk.Models.AmplitudeMapping.ReferenceDeviation"/> is active.
        /// Without this, the denominator is computed from the viewport range, which causes
        /// components whose value range is much smaller than the pane range to sound nearly silent.
        /// Example: Money Flow has values in −100..−60 anchored at −80, so max deviation is 20.
        ///   Set DefaultDeviationNorm = 20.0 → deviation 20/20 = full volume at extremes.
        /// Null = compute denominator from viewport range (default, correct for full-range oscillators).
        /// </summary>
        public double? DefaultDeviationNorm { get; set; }

        /// <summary>
        /// Whether this component renders as an area fill (shaded region between the line and its reference level).
        /// Null = defer to StylingService role/type default.
        /// </summary>
        public bool? DefaultIsAreaFill { get; set; }

        /// <summary>
        /// Whether this component's color flips based on value polarity (above/below reference level).
        /// Null = defer to StylingService role/type default.
        /// </summary>
        public bool? DefaultUsePolarityColoring { get; set; }

        /// <summary>
        /// The colour an area fill is painted in, when it differs from the line drawn along its
        /// edge. Null = the line's own colour. An 8-digit #AARRGGBB value carries its opacity and
        /// that opacity is used as-is (see <c>StandardRenderers.FillColor</c>).
        /// </summary>
        public string? DefaultFillColorHex { get; set; }

        /// <summary>
        /// A histogram drawn as an area (<see cref="DefaultIsAreaFill"/>) also strokes its edge — the
        /// value side, not the baseline — in the area's own colour, so the rim reads about half as
        /// solid again as the body: Market Cipher B's money flow. Width is the component's thickness.
        /// Null or false = no edge.
        /// </summary>
        public bool? DefaultAreaEdge { get; set; }

        /// <summary>
        /// A filled line or oscillator painted exactly as a filled histogram is: one area per run
        /// on each side of <see cref="ColorBaseline"/>, from its reference level, in
        /// <see cref="DefaultColorHex"/> above and <see cref="DefaultColorHexSecondary"/> below,
        /// with no line along it unless <see cref="DefaultAreaEdge"/>; unfilled, its line. For a
        /// component whose <see cref="OtherForm"/> is a histogram: the picture is the same in
        /// both forms. Null or false = drawn as a line.
        /// </summary>
        public bool? DefaultAreaBySign { get; set; }

        /// <summary>
        /// Another way this component can be shown, chosen per chart in Properties → Appearance →
        /// "Read as" (<c>ComponentConfig.UserDisplayType</c>): the same values under the same
        /// <see cref="Name"/>, with its own <see cref="DisplayType"/> (which must differ from this
        /// one's), sound and speech template. Only what the screen reader is given: the picture
        /// is always THIS declaration's, and the other form's drawing fields are never read
        /// (<c>IndicatorModelFactory.BuildForm</c>). Null = shown one way only. Cipher B's Money
        /// Flow and Wave Gap: a wave by default, a histogram as the other form (Cody, 2026-10-30:
        /// "the toggle … shouldn't change what is visually shown, only what component type the
        /// screen reader sees and navigates on").
        /// </summary>
        public IndicatorComponentMetadata? OtherForm { get; set; }

        /// <summary>What the "Read as" choice calls this form ("wave", "histogram"). Null = the
        /// display type's spoken word.</summary>
        public string? FormName { get; set; }

        /// <summary>
        /// Paint order within the series: lower draws first. Null = 0. Only the DRAWING order —
        /// components keep their declared order everywhere else (keyboard navigation, speech,
        /// sonification, the status line). Lets an indicator put a wave behind a histogram it
        /// declares first without moving a navigation stop.
        /// </summary>
        public int? DefaultDrawOrder { get; set; }

        /// <summary>
        /// Whether the component starts muted (drawn, navigable and spoken on request, but not
        /// sonified and not auto-narrated). Null = false. For plots added to match a reference look
        /// that should not add a voice the user did not ask for.
        /// </summary>
        public bool? DefaultIsMuted { get; set; }

        /// <summary>
        /// Whether this component's newest value is printed as a label on its pane's value axis
        /// (TradingView's "labels on the price scale"). Null = true. Declare false for a line that
        /// is one of a crowd near the same values — Cipher A's ribbon of eight EMAs within a few
        /// percent of price — whose labels would stack along the axis and push every tag, its
        /// own and its neighbours', away from the line it names. The line is still drawn, spoken
        /// and sounded; only the axis label is left off. The user can turn it back on per chart
        /// in Properties → Appearance → "Value label on the axis", and that choice is kept across
        /// restarts; a chart whose user never changed it follows this declaration, so changing
        /// the default here reaches charts that already exist.
        /// Propagated to <see cref="AccessibleTrader.Sdk.Models.ComponentConfig.ShowAxisLabel"/>.
        /// </summary>
        public bool? DefaultShowAxisLabel { get; set; }

        /// <summary>
        /// A two-colour line coloured by its relation to ANOTHER component of the same series
        /// instead of to a constant: <see cref="DefaultColorHex"/> where this value is at or below
        /// the named component's value, <see cref="DefaultColorHexSecondary"/> where it is above.
        /// Null = not used.
        /// </summary>
        public string? DefaultColorAboveComponent { get; set; }

        // ── Background tint (null = off) ─────────────────────────────────────────────────

        /// <summary>
        /// Whether this component shades the chart background behind each bar from its value, and
        /// where: <see cref="BackgroundTint.ThisPane"/> (its own pane or sub-pane strip) or
        /// <see cref="BackgroundTint.PriceChart"/>. Null = <see cref="BackgroundTint.Off"/>. The
        /// user can change it per chart in Properties → Appearance → Background tint, and that
        /// choice is kept across restarts; a chart whose user never changed it follows this
        /// declaration, so changing the default here reaches charts that already exist.
        /// Independent of <see cref="IsVisible"/>: a hidden data component can still tint.
        /// </summary>
        public BackgroundTint? DefaultBackgroundTint { get; set; }

        /// <summary>
        /// The tint painted where the value is at or above <see cref="DefaultTintMidline"/>.
        /// #RRGGBB or #AARRGGBB; the alpha is the tint's strength and is used as-is, so declare
        /// a low one (0x16–0x20 is a whisper). An alpha of 00 paints nothing on this side.
        /// Null = <see cref="DefaultColorHex"/> at alpha 0x16.
        /// </summary>
        public string? DefaultTintColorAboveHex { get; set; }

        /// <summary>The tint below the midline. Null = <see cref="DefaultColorHexSecondary"/> at
        /// alpha 0x16; an alpha of 00 paints nothing below. See <see cref="DefaultTintColorAboveHex"/>.</summary>
        public string? DefaultTintColorBelowHex { get; set; }

        /// <summary>
        /// The value that divides the two tint colours (at or above = the above colour). Null =
        /// the component's <see cref="ColorBaseline"/>, the line its own bar and polarity colours
        /// already split at, so a histogram's tint agrees with its bars.
        /// </summary>
        public double? DefaultTintMidline { get; set; }

        /// <summary>
        /// Null = every tinted bar at the colour's full alpha. Set, the strength ramps with the
        /// distance from the midline: 20% of the colour's alpha at the midline, 100% at this value
        /// (and beyond). Top/Bottom Detector's Distribution Confidence declares midline 0.5, full
        /// at 1.0 — the tint deepens as the topping case builds.
        /// </summary>
        public double? DefaultTintFullAt { get; set; }

        /// <summary>
        /// Per-bar conditional color rules. Applied in order — first matching rule wins.
        /// Null or empty = no conditional coloring (use DefaultColorHex for all bars).
        /// When set, these rules are copied into <see cref="AccessibleTrader.Sdk.Models.ComponentConfig.ColorRules"/>
        /// by <c>IndicatorModelFactory</c> at component creation time.
        /// </summary>
        public List<ColorRule>? DefaultColorRules { get; init; }

        /// <summary>
        /// Names of the series-level reference lines (LevelConfig.Name) that this component
        /// subscribes to for OB/OS zone noise and boundary earcons.
        /// Null = subscribe to all levels (default for most oscillators).
        /// Empty list = subscribe to none — no zone noise or crossing earcons for this component.
        /// Use this to prevent histogram or sub-range components from inheriting the parent
        /// series' OB/OS levels when their value range doesn't map to those thresholds.
        /// </summary>
        public IReadOnlyList<string>? SubscribedLevelNames { get; init; }
    }

    public class IndicatorMetadata
    {
        public string Name { get; set; } = string.Empty;
        public string Code { get; set; } = string.Empty; // Method name in Skender

        /// <summary>
        /// When true, RecalculateLastAsync will run a full recalculation instead of the
        /// scalar incremental path. Required for pivot-based indicators that write values
        /// to historical bar indices (e.g. Cipher SR, divergence detectors).
        /// </summary>
        public bool RequiresFullRecalcOnTick { get; set; } = false;
        public string Category { get; set; } = "General";

        /// <summary>
        /// Retired indicators: hidden from the Add Indicator dialog but still fully
        /// functional, so saved workspaces and strategy specs that reference the
        /// code keep working. Set with a Description note explaining the retirement.
        /// </summary>
        public bool IsDeprecated { get; set; } = false;

        /// <summary>
        /// The causality every component of this indicator inherits unless it declares its own.
        /// Defaults to <see cref="ComponentCausality.Undeclared"/>, which publishes nothing —
        /// an indicator has to say. See <see cref="ComponentCausality"/> for why the default is
        /// refusal rather than optimism.
        /// </summary>
        public ComponentCausality Causality { get; set; } = ComponentCausality.Undeclared;

        public string Description { get; set; } = string.Empty;
        public List<IndicatorParameterMetadata> Parameters { get; set; } = new();

        /// <summary>
        /// The parameters a trader names an instance BY — spoken in the instance name whether or
        /// not anything else on the chart could be confused with it. "The 50 EMA", "the 21 EMA":
        /// for a moving average the period is not a setting, it is the name, and an EMA alone on
        /// a chart called just "EMA" has lost the one fact the person who added it wanted to hear.
        ///
        /// <para>
        /// Empty for almost everything. A Cipher B has eight parameters and none of them is its
        /// name; an RSI is "RSI" to the people who use it. Declared here by the indicator rather
        /// than kept as a list in the speech layer, because which parameter is the name is a fact
        /// about the indicator — the author knows it and the namer does not. Parameter names, in
        /// the order they should be spoken; each must match an entry in <see cref="Parameters"/>.
        /// See <c>IndicatorInstanceName</c> for how these combine with the cohort rule.
        /// </para>
        /// </summary>
        public List<string> NamedByParameters { get; set; } = new();
        public List<IndicatorComponentMetadata> Components { get; set; } = new();
        /// <summary>
        /// Default cloud fills created with the series (separate from Components so they are
        /// visual-only and never appear in navigation or sonification).
        /// </summary>
        public List<CloudFillConfig> DefaultCloudFills { get; set; } = new();
        /// <summary>
        /// Default zone bands created with the series — thin horizontal shaded regions around
        /// a carry-forward level value (e.g. S/R zones). Visual-only, not navigable or audible.
        /// </summary>
        public List<ZoneBandConfig> DefaultZoneBands { get; set; } = new();
        public string DefaultPane { get; set; } = "Main";

        /// <summary>
        /// The NATURAL BOUNDS of the indicator's values, when it has them — RSI is 0–100 by
        /// construction, Williams %R is −100–0, Cipher B's wave trend lives in ±100.
        ///
        /// <para>
        /// <b>Or declare <see cref="RangeMin"/> alone</b>, as a one-sided FLOOR, for a quantity
        /// with a bottom and no top: ATR, standard deviation, historical volatility and the Ulcer
        /// Index are all ≥ 0 by construction and unbounded above. The axis then auto-fits as
        /// usual, except that the buffer may not drag it below the floor. Never
        /// <c>RangeMax</c> alone — nothing in this repo has a ceiling and no floor, and allowing
        /// it would make a typo indistinguishable from a declaration.
        /// </para>
        ///
        /// <para>
        /// When declared, the indicator's pane axis covers <i>at least</i> this range, with no
        /// buffer — the way every charting package draws RSI on a fixed 0–100 — instead of
        /// auto-fitting the visible values. For a sighted user that is the familiar picture; for
        /// a listener it is the difference between RSI 70 being the same note on every chart at
        /// every zoom and a note that drifts with whatever else is in the window. Cody,
        /// 2026-09-12: <i>"if the declared bounds rule will make the sonification more precise no
        /// matter the zoom level, yes."</i> Values outside the bounds still expand the axis, so a
        /// mis-declared bound never hides data.
        /// </para>
        ///
        /// <para>
        /// Leave null for anything unbounded — MACD, ATR, OBV, CCI — which keeps auto-fit. Copied
        /// onto <c>SeriesConfig.RangeMin</c>/<c>RangeMax</c> by the model factory; read by
        /// <c>ViewportRangeCalculator</c>.
        /// </para>
        /// </summary>
        public double? RangeMin { get; set; }

        /// <summary>The upper natural bound. See <see cref="RangeMin"/>.</summary>
        public double? RangeMax { get; set; }

        public override string ToString() => Name;
    }

    public class IndicatorParameterMetadata
    {
        public string Name { get; set; } = string.Empty;
        public string DisplayName { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public Type DataType { get; set; } = typeof(int);
        public object DefaultValue { get; set; } = 0;

        /// <summary>Minimum allowed value (null = no lower bound).</summary>
        public double? MinValue { get; set; }
        /// <summary>Maximum allowed value (null = no upper bound).</summary>
        public double? MaxValue { get; set; }
        /// <summary>Step increment for numeric inputs (null = use default step).</summary>
        public double? Step { get; set; }

        /// <summary>
        /// True = a setting the original indicator has no input for — one of ours, such as Cipher
        /// B's legacy money flow or its gated buy dot. Properties shows it on the Advanced tab
        /// instead of General (Cody, 2026-10-23), so General holds what the original offers.
        /// Its default should give the original's behaviour.
        /// </summary>
        public bool IsAdvanced { get; set; }

        /// <summary>
        /// Set only for a script's own inputs (Pine Script <c>input.*</c>): "int", "float", "bool",
        /// "string", "text_area", "color", "source", "timeframe", "symbol", "session", "price",
        /// "time" or "enum". Null for built-in parameters, which keep their own controls.
        /// </summary>
        public string? InputKind { get; set; }
        /// <summary>The values the script allows, as text (its <c>options</c>, or an enum's titles).</summary>
        public IReadOnlyList<string>? Options { get; set; }
        /// <summary>The script's <c>group</c>: inputs that share one are shown together under it.</summary>
        public string? Group { get; set; }
        /// <summary>The script's <c>inline</c>: inputs that share one sit on one visual row.</summary>
        public string? Inline { get; set; }
        /// <summary>False when the script marks the input <c>active=false</c> (shown, not used now).</summary>
        public bool IsActive { get; set; } = true;
        /// <summary>The script asks for this input when it is added (<c>confirm=true</c>).</summary>
        public bool Confirm { get; set; }

        public override string ToString() => DisplayName;
    }
}
