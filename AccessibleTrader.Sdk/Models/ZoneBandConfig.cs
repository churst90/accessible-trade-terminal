namespace AccessibleTrader.Sdk.Models
{
    /// <summary>
    /// Defines a horizontal coloured band rendered in the pane background. Two modes:
    ///
    /// 1. Component-centred (S/R zones, legacy): set <see cref="ComponentName"/> and
    ///    <see cref="BandWidthPct"/>. Band follows the component's carry-forward level
    ///    value with half-width expressed as a percentage of price.
    /// 2. Fixed-value (OB/OS zones, oscillator panes): leave <see cref="ComponentName"/>
    ///    empty and set <see cref="FixedTop"/> and <see cref="FixedBottom"/> to absolute
    ///    Y values in pane coordinates. Band spans the full viewport width between those
    ///    two values.
    ///
    /// Stored in <see cref="SeriesConfig.ZoneBands"/> — purely visual, not navigable or audible.
    /// </summary>
    public class ZoneBandConfig
    {
        /// <summary>Name of the component whose carry-forward value is the band centre price. Empty in fixed mode.</summary>
        public string ComponentName { get; set; } = "";
        /// <summary>Band fill color in #RRGGBB or #AARRGGBB (SkiaSharp alpha-first 8-hex) format.</summary>
        public string ColorHex { get; set; } = "#50808080";
        /// <summary>
        /// Half-width of the band expressed as a percentage of the centre price.
        /// Only used when <see cref="ComponentName"/> is set (component-centred mode).
        /// </summary>
        public float BandWidthPct { get; set; } = 0.3f;
        /// <summary>Top Y value of the band in pane coordinates. NaN = not set (component mode).</summary>
        public double FixedTop { get; set; } = double.NaN;
        /// <summary>Bottom Y value of the band in pane coordinates. NaN = not set (component mode).</summary>
        public double FixedBottom { get; set; } = double.NaN;
        /// <summary>Whether this band is currently rendered.</summary>
        public bool IsVisible { get; set; } = true;
        /// <summary>Label shown in Properties → Levels (moved off Appearance 2026-09-12).</summary>
        public string DisplayName { get; set; } = "";

        /// <summary>
        /// Fixed mode only: name of a component whose SIGN colours the band bar by bar —
        /// <see cref="ColorHex"/> where it is at or above zero, <see cref="NegativeColorHex"/>
        /// below, nothing where it has no value. Empty = one colour across the whole band.
        /// Cipher B's Money Flow bar (a strip along the bottom of the pane, as Market Cipher B draws it).
        /// </summary>
        public string SignComponentName { get; set; } = "";
        /// <summary>Colour for bars where <see cref="SignComponentName"/> is negative.</summary>
        public string NegativeColorHex { get; set; } = "";
        /// <summary>Optional component carrying a per-bar ARGB colour in its _argb companion
        /// (used by Pine fills between two hlines).</summary>
        public string? ColorComponentName { get; set; }

        /// <summary>
        /// Fixed mode only: the indicator parameter the band is placed by, or empty for a band that
        /// stays put. The band keeps its height and moves with the parameter: it sits at
        /// <see cref="FixedTop"/> / <see cref="FixedBottom"/> while the parameter equals
        /// <see cref="AnchorValue"/>. Cipher B's Money Flow Bar spans Trigger 2 − 40 to Trigger 2 − 50,
        /// as Market Cipher B's does (2026-10-31). See <see cref="ParameterBinding"/>.
        /// </summary>
        public string AnchorParameter { get; set; } = "";
        /// <summary>The value of <see cref="AnchorParameter"/> the band's top and bottom are for.</summary>
        public double AnchorValue { get; set; } = double.NaN;

        /// <summary>True when both <see cref="FixedTop"/> and <see cref="FixedBottom"/> are set to real values.</summary>
        public bool IsFixedMode =>
            !double.IsNaN(FixedTop) && !double.IsNaN(FixedBottom);

        public ZoneBandConfig Clone() => new ZoneBandConfig
        {
            ComponentName = ComponentName,
            ColorHex      = ColorHex,
            BandWidthPct  = BandWidthPct,
            FixedTop      = FixedTop,
            FixedBottom   = FixedBottom,
            IsVisible     = IsVisible,
            DisplayName   = DisplayName,
            SignComponentName = SignComponentName,
            NegativeColorHex  = NegativeColorHex,
            ColorComponentName = ColorComponentName,
            AnchorParameter   = AnchorParameter,
            AnchorValue       = AnchorValue,
        };
    }
}
