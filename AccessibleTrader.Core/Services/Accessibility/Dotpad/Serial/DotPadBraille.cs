using System.Text;

namespace AccessibleTrader.Core.Services.Accessibility.Dotpad.Serial
{
    /// <summary>
    /// Text to braille cells for the serial driver's text strip. The Windows SDK
    /// translates with LibLouis (contracted UEB); the serial driver has no SDK, so
    /// this is a small uncontracted (grade 1) UEB translator covering what the
    /// strip shows: letters, digits, prices and common punctuation. Anything it
    /// does not know becomes a blank cell rather than a guess.
    ///
    /// Cells are returned in the Dot Pad's own bit order, which BRLTTY's
    /// DP_DisplayDots gives: dots 1, 2, 3, 7 in bits 0 to 3 (the left column, top
    /// to bottom) and dots 4, 5, 6, 8 in bits 4 to 7 (the right column). That is
    /// the same columnar layout DotpadTactileDriver.PackViewport uses for the
    /// graphic area.
    /// </summary>
    public static class DotPadBraille
    {
        /// <summary>Standard dot numbers (1 to 8) to the Dot Pad's bit for that dot.</summary>
        private static readonly byte[] DotBit = { 0, 0x01, 0x02, 0x04, 0x10, 0x20, 0x40, 0x08, 0x80 };

        /// <summary>A cell from its dot numbers, e.g. Cell(1, 4, 5) is the letter d.</summary>
        public static byte Cell(params int[] dots)
        {
            byte cell = 0;
            foreach (int dot in dots) cell |= DotBit[dot];
            return cell;
        }

        /// <summary>The dot numbers raised in a Dot Pad cell, lowest first.</summary>
        public static IEnumerable<int> Dots(byte cell)
        {
            for (int dot = 1; dot <= 8; dot++)
                if ((cell & DotBit[dot]) != 0) yield return dot;
        }

        /// <summary>A cell as the Unicode braille pattern a braille display or font shows (U+2800 block).</summary>
        public static char ToUnicode(byte cell) => (char)(0x2800 + ToIso(cell));

        /// <summary>
        /// A cell in ISO 11548-1 bit order (dot n in bit n-1), the order most
        /// other displays take, the Canute 360 among them.
        /// </summary>
        public static byte ToIso(byte cell)
        {
            int pattern = 0;
            foreach (int dot in Dots(cell)) pattern |= 1 << (dot - 1);
            return (byte)pattern;
        }

        private static readonly Dictionary<char, byte> Letters = new()
        {
            ['a'] = Cell(1), ['b'] = Cell(1, 2), ['c'] = Cell(1, 4), ['d'] = Cell(1, 4, 5),
            ['e'] = Cell(1, 5), ['f'] = Cell(1, 2, 4), ['g'] = Cell(1, 2, 4, 5), ['h'] = Cell(1, 2, 5),
            ['i'] = Cell(2, 4), ['j'] = Cell(2, 4, 5), ['k'] = Cell(1, 3), ['l'] = Cell(1, 2, 3),
            ['m'] = Cell(1, 3, 4), ['n'] = Cell(1, 3, 4, 5), ['o'] = Cell(1, 3, 5), ['p'] = Cell(1, 2, 3, 4),
            ['q'] = Cell(1, 2, 3, 4, 5), ['r'] = Cell(1, 2, 3, 5), ['s'] = Cell(2, 3, 4), ['t'] = Cell(2, 3, 4, 5),
            ['u'] = Cell(1, 3, 6), ['v'] = Cell(1, 2, 3, 6), ['w'] = Cell(2, 4, 5, 6), ['x'] = Cell(1, 3, 4, 6),
            ['y'] = Cell(1, 3, 4, 5, 6), ['z'] = Cell(1, 3, 5, 6),
        };

        private static readonly Dictionary<char, byte[]> Symbols = new()
        {
            ['.'] = new[] { Cell(2, 5, 6) },
            [','] = new[] { Cell(2) },
            [':'] = new[] { Cell(2, 5) },
            [';'] = new[] { Cell(2, 3) },
            ['?'] = new[] { Cell(2, 3, 6) },
            ['!'] = new[] { Cell(2, 3, 5) },
            ['\''] = new[] { Cell(3) },
            ['-'] = new[] { Cell(3, 6) },
            ['/'] = new[] { Cell(4, 5, 6), Cell(3, 4) },
            ['%'] = new[] { Cell(4, 6), Cell(3, 5, 6) },
            ['$'] = new[] { Cell(4), Cell(2, 3, 4) },
            ['+'] = new[] { Cell(5), Cell(2, 3, 5) },
            ['='] = new[] { Cell(5), Cell(2, 3, 5, 6) },
            ['('] = new[] { Cell(5), Cell(1, 2, 6) },
            [')'] = new[] { Cell(5), Cell(3, 4, 5) },
            ['*'] = new[] { Cell(5), Cell(3, 5) },
            ['&'] = new[] { Cell(4), Cell(1, 2, 3, 4, 6) },
            ['@'] = new[] { Cell(4), Cell(1) },
            ['#'] = new[] { Cell(4, 5, 6), Cell(1, 4, 5, 6) },
        };

        private static readonly byte NumericIndicator = Cell(3, 4, 5, 6);
        private static readonly byte CapitalIndicator = Cell(6);
        private static readonly byte Grade1Indicator = Cell(5, 6);

        /// <summary>
        /// Uncontracted UEB: a capital sign before a capital letter (two before a
        /// word of capitals), a number sign before a run of digits, which carries
        /// on through a decimal point or a thousands comma, and a grade 1 sign
        /// when a letter a to j would otherwise read as a digit.
        /// </summary>
        public static byte[] TranslateGrade1(string text)
        {
            var cells = new List<byte>();
            bool numeric = false;

            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];

                if (char.IsAsciiDigit(c))
                {
                    if (!numeric) { cells.Add(NumericIndicator); numeric = true; }
                    cells.Add(Letters[c == '0' ? 'j' : (char)('a' + (c - '1'))]);
                    continue;
                }

                if (numeric && (c == '.' || c == ',') && i + 1 < text.Length && char.IsAsciiDigit(text[i + 1]))
                {
                    cells.Add(c == '.' ? Cell(2, 5, 6) : Cell(2));
                    continue;
                }

                if (char.IsAsciiLetter(c))
                {
                    char lower = char.ToLowerInvariant(c);
                    if (numeric && lower <= 'j') cells.Add(Grade1Indicator);
                    numeric = false;

                    if (char.IsAsciiLetterUpper(c))
                    {
                        if (IsStartOfCapitalWord(text, i)) { cells.Add(CapitalIndicator); cells.Add(CapitalIndicator); }
                        else if (!IsInsideCapitalWord(text, i)) cells.Add(CapitalIndicator);
                    }
                    cells.Add(Letters[lower]);
                    continue;
                }

                numeric = false;
                if (c == ' ' || char.IsWhiteSpace(c)) { cells.Add(0); continue; }
                if (Symbols.TryGetValue(c, out var symbol)) { cells.AddRange(symbol); continue; }
                cells.Add(0);
            }
            return cells.ToArray();
        }

        // A capital word is two or more capital letters in a row.
        private static bool IsStartOfCapitalWord(string text, int i)
            => (i == 0 || !char.IsAsciiLetterUpper(text[i - 1]))
               && i + 1 < text.Length && char.IsAsciiLetterUpper(text[i + 1]);

        private static bool IsInsideCapitalWord(string text, int i)
            => i > 0 && char.IsAsciiLetterUpper(text[i - 1]);

        /// <summary>
        /// North American braille ASCII: each printable character from space to
        /// underscore stands for one six-dot cell. Lower case reads as upper case.
        /// Index = the cell's dots as bits, dot 1 = bit 0 through dot 6 = bit 5.
        /// </summary>
        private const string BrailleAsciiTable =
            " A1B'K2L@CIF/MSP\"E3H9O6R^DJG>NTQ,*5<-U8V.%[$+X!&;:4\\0Z7(_?W]#Y)=";

        public static byte[] FromBrailleAscii(string brailleAscii)
        {
            var cells = new byte[brailleAscii.Length];
            for (int i = 0; i < brailleAscii.Length; i++)
            {
                int pattern = BrailleAsciiTable.IndexOf(char.ToUpperInvariant(brailleAscii[i]));
                if (pattern < 0) continue;
                byte cell = 0;
                for (int dot = 1; dot <= 6; dot++)
                    if ((pattern & (1 << (dot - 1))) != 0) cell |= DotBit[dot];
                cells[i] = cell;
            }
            return cells;
        }

        /// <summary>A row of cells as Unicode braille, for logs and the virtual Dot Pad.</summary>
        public static string ToUnicode(ReadOnlySpan<byte> cells)
        {
            var sb = new StringBuilder(cells.Length);
            foreach (byte cell in cells) sb.Append(ToUnicode(cell));
            return sb.ToString();
        }
    }
}
