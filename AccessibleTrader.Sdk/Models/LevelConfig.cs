using CommunityToolkit.Mvvm.ComponentModel;

namespace AccessibleTrader.Sdk.Models
{
    /// <summary>
    /// Which side of a reference level counts as "beyond" it, and therefore which crossings the
    /// audio layer reports.
    ///
    /// <para>
    /// This exists because the crossing monitor used to decide by <b>sniffing the level's name</b>
    /// for "Overbought" / "Oversold", and silently ignored every level whose name did not match. A
    /// user who added their own level and ticked "Play Earcon on Crossing" got nothing, with no way
    /// to find out why — the checkbox was live, the code path was not.
    /// </para>
    /// </summary>
    public enum LevelCrossDirection
    {
        /// <summary>
        /// Infer from the level's name, preserving the historical behaviour for provider-declared
        /// levels: "Overbought"/"Extreme OB" watch above, "Oversold"/"Extreme OS" watch below, and
        /// anything else watches <b>both</b> sides. This is the default so that workspaces saved
        /// before the field existed keep working, and so that a provider adding a level need not
        /// think about it.
        /// </summary>
        Auto = 0,

        /// <summary>Beyond means above the level — an overbought line.</summary>
        Above,

        /// <summary>Beyond means below the level — an oversold line.</summary>
        Below,

        /// <summary>
        /// Either crossing counts. The right default for a level a person placed by hand: they care
        /// that price reached their line, not which way it was travelling.
        /// </summary>
        Both,
    }

    /// <summary>
    /// What a reference line MEANS on its pane, as opposed to what it is called.
    ///
    /// <para>
    /// This exists for the same reason <see cref="LevelCrossDirection"/> does, and it is the same
    /// bug one layer up. Sixteen providers declare the line a bounded oscillator swings about, and
    /// they spell it four different ways — <c>Zero</c> (7), <c>Midpoint</c> (5), <c>Neutral</c> (3),
    /// <c>Midline</c> (1). <c>IndicatorCrossingEngine</c> matched the literal string "Zero", so
    /// Ctrl+Left/Right could reach the midline of seven indicators and not of the other nine.
    /// RSI is the clearest case: it declares <c>Midpoint</c> at 50 with an earcon that fires, and
    /// the navigation could never jump to it.
    /// </para>
    ///
    /// <para>
    /// Roles are also what the <c>0</c> key needs. "Add a reference level" used to mean literal
    /// zero on any pane that was not the price pane — which put a line at the floor of every
    /// 0–100 oscillator, a value RSI never visits. A role says which line is the meaningful
    /// constant without anyone having to parse a name.
    /// </para>
    /// </summary>
    public enum LevelRole
    {
        /// <summary>
        /// Infer from the name, so that the roughly sixty provider level declarations and every workspace
        /// saved before this field existed keep their behaviour without being rewritten. See
        /// <see cref="LevelConfig.EffectiveRole"/> for the inference.
        /// </summary>
        Auto = 0,

        /// <summary>The line the value oscillates about: zero, the midpoint, 50.</summary>
        Neutral,

        /// <summary>An upper extreme — overbought.</summary>
        Overbought,

        /// <summary>A lower extreme — oversold.</summary>
        Oversold,

        /// <summary>
        /// A declared line with no navigational meaning — "Fear", "Trending", "Long Crowded".
        /// Explicit rather than absent so a provider can say "this is not a midline" and stop
        /// the name inference guessing.
        /// </summary>
        None,
    }

    public partial class LevelConfig : ObservableObject
    {
        public string Name { get; set; } = "";
        [ObservableProperty] private double _value;
        [ObservableProperty] private string _colorHex = "#888888";
        [ObservableProperty] private float _thickness = 1.0f;
        [ObservableProperty] private DashStyle _dashStyle = DashStyle.Dash;
        [ObservableProperty] private bool _isVisible = true;
        /// <summary>
        /// False = heard but not drawn (see LevelDescriptor.IsDrawn). <see cref="IsVisible"/> still
        /// switches the level off entirely; this only stops it being painted.
        /// </summary>
        [ObservableProperty] private bool _isDrawn = true;

        /// <summary>
        /// What the INDICATOR declared for this level when it was last injected or restored — the
        /// baseline that tells a value the user changed from one the indicator has changed since.
        /// A saved chart restores its levels as saved (they are per-instance and the Properties
        /// dialog edits them), so without this nothing an indicator later changed about a level
        /// ever reached a chart that already existed: Cody, 2026-10-17, restored a Cipher B saved
        /// before its 80/20 levels and its louder ±53 texture existed, and heard neither.
        /// On restore, a field still equal to this baseline takes the indicator's current value;
        /// a field the user changed is kept. Null on levels saved before 2026-10-17.
        /// </summary>
        public LevelDefaults? ProviderDefaults { get; set; }

        /// <summary>The parameter whose value this level is (see <see cref="LevelDescriptor.ValueParameter"/>);
        /// null for a fixed level. Always the indicator's (no dialog edits it).</summary>
        public string? ValueParameter { get; set; }

        // ── Per-level audio behavior ─────────────────────────────────────────
        /// <summary>When true, crossing this level fires an earcon click.</summary>
        [ObservableProperty] private bool _playEarcon = false;
        /// <summary>Volume of the earcon click [0,1].</summary>
        [ObservableProperty] private float _earconVolume = 0.7f;
        /// <summary>Additive noise amount applied while value is in the zone beyond this level [0,1].</summary>
        [ObservableProperty] private float _zoneNoiseAmount = 0f;
        /// <summary>Noise colour: "white", "pink", or "brown".</summary>
        [ObservableProperty] private string _zoneNoiseType = "pink";

        /// <summary>
        /// Which crossings of this level the audio layer reports. See <see cref="LevelCrossDirection"/>
        /// — <c>Auto</c> reproduces the old name-based behaviour and is the safe default for
        /// deserialised workspaces.
        /// </summary>
        [ObservableProperty] private LevelCrossDirection _crossDirection = LevelCrossDirection.Auto;

        /// <summary>
        /// True when a person added this level rather than the indicator declaring it. Purely
        /// informational — it drives wording ("your level at …") and lets the Properties dialog show
        /// user levels as removable while provider defaults are restored rather than deleted.
        /// </summary>
        [ObservableProperty] private bool _isUserDefined;

        /// <summary>
        /// What this line means on its pane. See <see cref="LevelRole"/>; <c>Auto</c> infers from
        /// the name, which is what every existing declaration relies on.
        /// </summary>
        [ObservableProperty] private LevelRole _role = LevelRole.Auto;

        /// <summary>
        /// What being ABOVE this line means, spoken by the <c>{zone}</c> token. See
        /// <see cref="LevelDescriptor.AboveLabel"/> for why band edges need this and
        /// overbought/oversold lines do not.
        /// </summary>
        [ObservableProperty] private string? _aboveLabel;

        /// <summary>What being BELOW this line means. See <see cref="AboveLabel"/>.</summary>
        [ObservableProperty] private string? _belowLabel;

        /// <summary>
        /// Resolves <see cref="LevelRole.Auto"/> against the level's name. The four spellings of
        /// the midline are collapsed here, in one place, rather than at each of the readers that
        /// used to sniff for one of them.
        /// </summary>
        public LevelRole EffectiveRole
        {
            get
            {
                if (Role != LevelRole.Auto) return Role;

                string n = Name ?? string.Empty;
                if (n.Contains("Overbought", StringComparison.OrdinalIgnoreCase) ||
                    n.Contains("Extreme OB", StringComparison.OrdinalIgnoreCase))
                    return LevelRole.Overbought;
                if (n.Contains("Oversold", StringComparison.OrdinalIgnoreCase) ||
                    n.Contains("Extreme OS", StringComparison.OrdinalIgnoreCase))
                    return LevelRole.Oversold;

                // The four spellings, and only as WHOLE names: "Zero Lag EMA" is not a midline,
                // and a Contains() check would have said it was.
                if (n.Equals("Zero", StringComparison.OrdinalIgnoreCase) ||
                    n.Equals("Midpoint", StringComparison.OrdinalIgnoreCase) ||
                    n.Equals("Midline", StringComparison.OrdinalIgnoreCase) ||
                    n.Equals("Neutral", StringComparison.OrdinalIgnoreCase))
                    return LevelRole.Neutral;

                return LevelRole.None;
            }
        }

        /// <summary>
        /// Resolves <see cref="LevelCrossDirection.Auto"/> against the level's name.
        ///
        /// <para>
        /// The crucial line is the last one. The old code returned "no direction" here and the
        /// caller skipped the level entirely; returning <see cref="LevelCrossDirection.Both"/> is
        /// what makes a hand-placed level audible at all.
        /// </para>
        /// </summary>
        public LevelCrossDirection EffectiveCrossDirection
        {
            get
            {
                if (CrossDirection != LevelCrossDirection.Auto) return CrossDirection;

                string n = Name ?? string.Empty;
                if (n.Contains("Overbought", StringComparison.OrdinalIgnoreCase) ||
                    n.Contains("Extreme OB", StringComparison.OrdinalIgnoreCase))
                    return LevelCrossDirection.Above;
                if (n.Contains("Oversold", StringComparison.OrdinalIgnoreCase) ||
                    n.Contains("Extreme OS", StringComparison.OrdinalIgnoreCase))
                    return LevelCrossDirection.Below;

                return LevelCrossDirection.Both;
            }
        }

        public LevelConfig Clone()
        {
            return new LevelConfig
            {
                Name            = Name,
                Value           = Value,
                ColorHex        = ColorHex,
                Thickness       = Thickness,
                DashStyle       = DashStyle,
                IsVisible       = IsVisible,
                IsDrawn         = IsDrawn,
                PlayEarcon      = PlayEarcon,
                EarconVolume    = EarconVolume,
                ZoneNoiseAmount = ZoneNoiseAmount,
                ZoneNoiseType   = ZoneNoiseType,
                CrossDirection  = CrossDirection,
                IsUserDefined   = IsUserDefined,
                Role            = Role,
                AboveLabel      = AboveLabel,
                BelowLabel      = BelowLabel,
                ProviderDefaults = ProviderDefaults?.Copy(),
                ValueParameter  = ValueParameter,
            };
        }
    }

    /// <summary>
    /// The indicator's declaration of one level, as last seen — see <see cref="LevelConfig.ProviderDefaults"/>.
    /// Every field is nullable: a null field is UNKNOWN (a pre-2026-10-17 save) and is never taken
    /// as "unchanged by the user".
    /// </summary>
    public sealed class LevelDefaults
    {
        public double? Value { get; set; }
        public string? ColorHex { get; set; }
        public DashStyle? Dash { get; set; }
        public bool? PlayEarcon { get; set; }
        public float? EarconVolume { get; set; }
        public float? ZoneNoiseAmount { get; set; }
        public string? ZoneNoiseType { get; set; }
        /// <summary>Null on a baseline recorded before levels declared a width (2026-10-31), when every
        /// provider level was drawn 1 pixel wide.</summary>
        public float? Thickness { get; set; }
        /// <summary>False when the band labels are unknown (pre-2026-10-17); they may be null when known.</summary>
        public bool LabelsKnown { get; set; }
        public string? AboveLabel { get; set; }
        public string? BelowLabel { get; set; }
        public LevelRole? Role { get; set; }

        public static LevelDefaults From(LevelDescriptor d) => new()
        {
            Value = d.Value, ColorHex = d.ColorHex, Dash = d.Dash, PlayEarcon = d.PlayEarcon,
            EarconVolume = d.EarconVolume, ZoneNoiseAmount = d.ZoneNoiseAmount, ZoneNoiseType = d.ZoneNoiseType,
            Thickness = d.Thickness,
            LabelsKnown = true, AboveLabel = d.AboveLabel, BelowLabel = d.BelowLabel,
            Role = d.Role,
        };

        public LevelDefaults Copy() => (LevelDefaults)MemberwiseClone();
    }
}
