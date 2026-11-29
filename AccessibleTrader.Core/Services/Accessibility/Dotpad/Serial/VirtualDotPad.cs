using System.Collections.Concurrent;
using System.Text;

namespace AccessibleTrader.Core.Services.Accessibility.Dotpad.Serial
{
    /// <summary>
    /// A pretend Dot Pad: the device side of <see cref="DotPadProtocol"/>. Feed it
    /// what a driver writes and it answers the way BRLTTY's driver expects a Dot
    /// Pad to answer, raises the pins each display line describes, and writes
    /// down anything about a packet that a real device would object to.
    ///
    /// It is built from the same reading of BRLTTY's source as the serial
    /// driver, so it proves the two agree with that reading, not that a real Dot
    /// Pad agrees. The tests use it in memory; tools/DotPadSimulator puts it
    /// behind a pseudo-terminal so the app can open it like a serial port.
    /// </summary>
    public sealed class VirtualDotPad
    {
        private readonly DotPadPacketReader _reader = new();
        private readonly object _gate = new();
        private readonly byte[][] _lines;

        public DotPadBoardInformation Board { get; }
        public string DeviceName { get; }
        public string FirmwareVersion { get; }

        /// <summary>False makes it a serial device that is not a Dot Pad: it answers nothing.</summary>
        public bool Answers { get; set; } = true;

        private readonly List<string> _problems = new();
        private readonly List<DotPadPacket> _received = new();

        /// <summary>Everything wrong with what the driver sent, in order. Empty is good. A snapshot.</summary>
        public IReadOnlyList<string> Problems { get { lock (_gate) return _problems.ToList(); } }

        /// <summary>Every packet the driver sent, in order. A snapshot.</summary>
        public IReadOnlyList<DotPadPacket> Received { get { lock (_gate) return _received.ToList(); } }

        /// <summary>Raised after a display line has changed the pins.</summary>
        public event Action<byte>? LineDisplayed;

        public VirtualDotPad(DotPadBoardInformation? board = null, string deviceName = "DotPad320A", string firmwareVersion = "VIRTUAL1")
        {
            Board = board ?? DotPadBoardInformation.SecondGenerationGuess;
            DeviceName = deviceName;
            FirmwareVersion = firmwareVersion;
            int lineCount = Board.FirstGraphicDestination + (Board.HasGraphic ? Board.Graphic.RowCount : 0);
            _lines = new byte[Math.Max(lineCount, 1)][];
            for (int d = 0; d < _lines.Length; d++) _lines[d] = new byte[ColumnsOf((byte)d)];
        }

        /// <summary>Takes bytes from the driver and returns the device's replies.</summary>
        public byte[] Receive(ReadOnlySpan<byte> fromHost)
        {
            var replies = new List<byte>();
            lock (_gate)
            {
                foreach (var packet in _reader.Feed(fromHost))
                {
                    _received.Add(packet);
                    if (Answers) replies.AddRange(Handle(packet));
                }
                if (_reader.DiscardedBytes > 0 && !_problems.Any(p => p.StartsWith("Stray bytes", StringComparison.Ordinal)))
                    _problems.Add($"Stray bytes outside any packet: {_reader.DiscardedBytes}.");
            }
            return replies.ToArray();
        }

        private IEnumerable<byte> Handle(DotPadPacket packet)
        {
            if (!packet.ChecksumOk)
            {
                _problems.Add($"Bad checksum: {packet}");
                return Error(DotPadProtocol.ErrorChecksum);
            }
            if (packet.Seq != 0) _problems.Add($"A request with seq {packet.Seq:X2}; BRLTTY always sends 0: {packet}");

            switch (packet.Command)
            {
                case DotPadProtocol.ReqBoardInformation:
                    ExpectNoData(packet);
                    return DotPadProtocol.BuildPacket(DotPadProtocol.RspBoardInformation, 0, 0, Board.ToBytes());

                case DotPadProtocol.ReqFirmwareVersion:
                    ExpectNoData(packet);
                    return DotPadProtocol.BuildPacket(DotPadProtocol.RspFirmwareVersion, 0, 0, Field(FirmwareVersion, 8));

                case DotPadProtocol.ReqDeviceName:
                    ExpectNoData(packet);
                    return DotPadProtocol.BuildPacket(DotPadProtocol.RspDeviceName, 0, 0, Field(DeviceName, 10));

                case DotPadProtocol.ReqDisplayLine:
                    return DisplayLine(packet);

                default:
                    _problems.Add($"Unknown command: {packet}");
                    return Error(DotPadProtocol.ErrorCommand);
            }
        }

        private IEnumerable<byte> DisplayLine(DotPadPacket packet)
        {
            byte destination = packet.Destination;
            int columns = destination < _lines.Length ? _lines[destination].Length : 0;
            if (columns == 0)
            {
                _problems.Add($"A display line for destination {destination}, which this Dot Pad does not have: {packet}");
                return Error(DotPadProtocol.ErrorParameter);
            }
            if (packet.Data.Length < 1)
            {
                _problems.Add($"A display line with no start cell: {packet}");
                return Error(DotPadProtocol.ErrorLength);
            }

            int start = packet.Data[0];
            int count = packet.Data.Length - 1;
            if (start + count > columns)
            {
                _problems.Add($"A display line of {count} cells from cell {start} on a line of {columns}: {packet}");
                return Error(DotPadProtocol.ErrorParameter);
            }
            if (start != 0 || count != columns)
                _problems.Add($"A partial display line ({count} cells from cell {start} of {columns}); BRLTTY always sends whole lines: {packet}");
            if (destination == 0 && Board.HasText && Board.DotsPerCell == 0 && packet.Data.Skip(1).Any(c => (c & 0x88) != 0))
                _problems.Add($"Dots 7 or 8 on a six-dot text strip: {packet}");

            Array.Copy(packet.Data, 1, _lines[destination], start, count);
            LineDisplayed?.Invoke(destination);

            return DotPadProtocol.BuildPacket(DotPadProtocol.RspDisplayLine, destination, 0, new[] { DotPadProtocol.DisplayAck })
                .Concat(DotPadProtocol.BuildPacket(DotPadProtocol.NtfDisplayLine, destination, 0, new byte[] { 0 }));
        }

        private void ExpectNoData(DotPadPacket packet)
        {
            if (packet.Data.Length != 0) _problems.Add($"A request that should carry no data carries {packet.Data.Length} bytes: {packet}");
        }

        private static byte[] Error(byte code) => DotPadProtocol.BuildPacket(DotPadProtocol.NtfError, 0, 0, new[] { code });

        private static byte[] Field(string text, int size)
        {
            var bytes = Enumerable.Repeat((byte)' ', size).ToArray();
            Encoding.ASCII.GetBytes(text, 0, Math.Min(text.Length, size), bytes, 0);
            return bytes;
        }

        private int ColumnsOf(byte destination)
        {
            if (Board.HasText && destination < Board.Text.RowCount) return Board.Text.ColumnCount;
            int row = destination - Board.FirstGraphicDestination;
            if (Board.HasGraphic && row >= 0 && row < Board.Graphic.RowCount) return Board.Graphic.ColumnCount;
            return 0;
        }

        // ── Keys ──────────────────────────────────────────────────────────────

        /// <summary>
        /// The notifications for pressing these keys together and letting go:
        /// one with the keys down, then one per group with nothing down.
        /// </summary>
        public byte[] PressKeys(ushort command, params int[] keys)
        {
            int size = command switch
            {
                DotPadProtocol.NtfKeysScroll => DotPadProtocol.ScrollKeyBytes,
                DotPadProtocol.NtfKeysPerkins => DotPadProtocol.PerkinsKeyBytes,
                DotPadProtocol.NtfKeysRouting => DotPadProtocol.RoutingKeyBytes,
                DotPadProtocol.NtfKeysFunction => DotPadProtocol.FunctionKeyBytes,
                _ => throw new ArgumentOutOfRangeException(nameof(command)),
            };
            return DotPadProtocol.BuildPacket(command, 0, 0, DotPadProtocol.KeyData(size, keys))
                .Concat(DotPadProtocol.BuildPacket(command, 0, 0, new byte[size]))
                .ToArray();
        }

        // ── What the pins show ────────────────────────────────────────────────

        /// <summary>The cells on one line (0 is the text strip).</summary>
        public byte[] Line(byte destination)
        {
            lock (_gate) return (byte[])_lines[destination].Clone();
        }

        /// <summary>The text strip's cells, or nothing when there is no strip.</summary>
        public byte[] TextCells => Board.HasText ? Line(0) : Array.Empty<byte>();

        /// <summary>The graphic area's cells, row-major, the layout DisplayGraphicData takes.</summary>
        public byte[] GraphicCells
        {
            get
            {
                if (!Board.HasGraphic) return Array.Empty<byte>();
                var cells = new List<byte>();
                for (int row = 0; row < Board.Graphic.RowCount; row++)
                    cells.AddRange(Line((byte)(Board.FirstGraphicDestination + row)));
                return cells.ToArray();
            }
        }

        /// <summary>
        /// Whether one pin of the graphic area is up. x runs 0 to two pins per
        /// cell across, y 0 to four pins per cell down, from the top left.
        /// </summary>
        public bool IsPinUp(int x, int y)
        {
            if (x < 0 || y < 0 || x >= GraphicPinWidth || y >= GraphicPinHeight) return false;
            byte cell = Line((byte)(Board.FirstGraphicDestination + y / 4))[x / 2];
            int bit = (y % 4) + (x % 2) * 4;
            return (cell & (1 << bit)) != 0;
        }

        public int GraphicPinWidth => Board.Graphic.ColumnCount * 2;
        public int GraphicPinHeight => Board.Graphic.RowCount * 4;

        /// <summary>
        /// The whole display in Unicode braille, a cell per character and a row
        /// of cells per line: the strip first, then the graphic area. On a
        /// braille display or in a braille font this shows the same dots the pins
        /// would.
        /// </summary>
        public string RenderBraille()
        {
            var sb = new StringBuilder();
            if (Board.HasText) sb.Append("strip: ").AppendLine(DotPadBraille.ToUnicode(TextCells));
            if (Board.HasGraphic)
                for (int row = 0; row < Board.Graphic.RowCount; row++)
                    sb.AppendLine(DotPadBraille.ToUnicode(Line((byte)(Board.FirstGraphicDestination + row))));
            return sb.ToString();
        }

        /// <summary>The graphic area pin by pin: '#' for a raised pin, '.' for a lowered one.</summary>
        public string RenderPins()
        {
            var sb = new StringBuilder();
            for (int y = 0; y < GraphicPinHeight; y++)
            {
                for (int x = 0; x < GraphicPinWidth; x++) sb.Append(IsPinUp(x, y) ? '#' : '.');
                sb.AppendLine();
            }
            return sb.ToString();
        }

        /// <summary>A sentence per non-blank graphic row, for a screen reader: which pins are up.</summary>
        public string DescribePins()
        {
            var sb = new StringBuilder();
            int raised = 0;
            for (int y = 0; y < GraphicPinHeight; y++)
            {
                var up = Enumerable.Range(0, GraphicPinWidth).Where(x => IsPinUp(x, y)).ToList();
                raised += up.Count;
                if (up.Count > 0) sb.AppendLine($"Pin row {y + 1}: {up.Count} up, at columns {string.Join(", ", up.Select(x => x + 1))}.");
            }
            sb.Insert(0, $"{raised} of {GraphicPinWidth * GraphicPinHeight} pins up.{Environment.NewLine}");
            return sb.ToString();
        }
    }

    /// <summary>The virtual Dot Pad as a transport, for running the serial driver against it in memory.</summary>
    public sealed class VirtualDotPadTransport : IDotPadTransport
    {
        private readonly BlockingCollection<byte> _toHost = new();
        private volatile bool _closed;
        private volatile bool _unplugged;

        public VirtualDotPad Device { get; }

        public VirtualDotPadTransport(VirtualDotPad device) => Device = device;

        public void Write(byte[] bytes)
        {
            if (_closed) throw new ObjectDisposedException(nameof(VirtualDotPadTransport));
            if (_unplugged) throw new IOException("The virtual Dot Pad was unplugged.");
            Inject(Device.Receive(bytes));
        }

        /// <summary>Sends bytes to the driver as if the device had (key presses, for one).</summary>
        public void Inject(byte[] bytes)
        {
            foreach (byte b in bytes) _toHost.Add(b);
        }

        public int Read(byte[] buffer, int offset, int count)
        {
            if (_closed) throw new ObjectDisposedException(nameof(VirtualDotPadTransport));
            if (_unplugged) throw new IOException("The virtual Dot Pad was unplugged.");
            if (!_toHost.TryTake(out byte first, 50)) return 0;
            buffer[offset] = first;
            int n = 1;
            while (n < count && _toHost.TryTake(out byte next)) buffer[offset + n++] = next;
            return n;
        }

        /// <summary>The next read and write fail as a pulled USB cable does.</summary>
        public void Unplug() => _unplugged = true;

        public void Dispose() => _closed = true;
    }
}
