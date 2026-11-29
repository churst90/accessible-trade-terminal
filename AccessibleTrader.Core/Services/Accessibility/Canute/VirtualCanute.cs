using System.Text;
using AccessibleTrader.Core.Services.Accessibility.Dotpad.Serial;

namespace AccessibleTrader.Core.Services.Accessibility.Canute
{
    /// <summary>
    /// A pretend Canute 360: the device side of <see cref="CanuteProtocol"/>. Feed
    /// it what a driver writes and it answers the way BRLTTY's Canute driver
    /// expects, sets the cells each SEND_ROW describes, and writes down anything a
    /// real Canute would object to.
    ///
    /// The pins of a Canute move slowly. Following what BRLTTY's driver assumes,
    /// a row that replaces a row already shown keeps the motors busy for
    /// <see cref="RowUpdateTime"/>, and RESET_CELLS for <see cref="CellsResetTime"/>;
    /// DEVICE_STATUS says so while they run. A row or a reset sent while they run
    /// is a problem. (A row's first drawing since connecting or resetting is
    /// assumed to cost nothing, because BRLTTY does not wait for one.)
    ///
    /// It is built from the same reading of BRLTTY's source as our driver, so it
    /// proves the two agree with that reading, not that a real Canute agrees.
    /// </summary>
    public sealed class VirtualCanute
    {
        private readonly CanuteFrameReader _reader = new();
        private readonly object _gate = new();
        private readonly byte[][] _rows;
        private readonly bool[] _shown;
        private readonly Func<DateTime> _now;
        private DateTime _motorsUntil = DateTime.MinValue;
        private ushort _pressed;

        public int Columns { get; }
        public int RowCount { get; }
        public ushort ProtocolVersionNumber { get; }
        public string FirmwareVersion { get; }
        public TimeSpan RowUpdateTime { get; }
        public TimeSpan CellsResetTime { get; }

        /// <summary>False makes it a serial device that is not a Canute: it answers nothing.</summary>
        public bool Answers { get; set; } = true;

        /// <summary>A non-zero value makes every SEND_ROW fail with that result, as a jammed row would.</summary>
        public ushort FailRowsWith { get; set; }

        private readonly List<string> _problems = new();
        private readonly List<CanutePacket> _received = new();

        /// <summary>Everything wrong with what the driver sent, in order. Empty is good. A snapshot.</summary>
        public IReadOnlyList<string> Problems { get { lock (_gate) return _problems.ToList(); } }

        /// <summary>Every packet the driver sent, in order. A snapshot.</summary>
        public IReadOnlyList<CanutePacket> Received { get { lock (_gate) return _received.ToList(); } }

        /// <summary>Raised after a row has been drawn, with its number.</summary>
        public event Action<int>? RowDisplayed;

        public VirtualCanute(int columns = CanuteProtocol.DefaultColumns, int rows = CanuteProtocol.DefaultRows,
                             TimeSpan? rowUpdateTime = null, TimeSpan? cellsResetTime = null,
                             string firmwareVersion = "VIRTUAL1", ushort protocolVersion = 1,
                             Func<DateTime>? clock = null)
        {
            Columns = columns;
            RowCount = rows;
            RowUpdateTime = rowUpdateTime ?? TimeSpan.FromMilliseconds(1200);
            CellsResetTime = cellsResetTime ?? TimeSpan.FromMilliseconds(14000);
            FirmwareVersion = firmwareVersion;
            ProtocolVersionNumber = protocolVersion;
            _now = clock ?? (() => DateTime.UtcNow);
            _rows = new byte[rows][];
            for (int r = 0; r < rows; r++) _rows[r] = new byte[columns];
            _shown = new bool[rows];
        }

        /// <summary>Whether the pins are still moving.</summary>
        public bool MotorsActive { get { lock (_gate) return _now() < _motorsUntil; } }

        /// <summary>Takes bytes from the driver and returns the device's replies.</summary>
        public byte[] Receive(ReadOnlySpan<byte> fromHost)
        {
            var replies = new List<byte>();
            var drawn = new List<int>();
            lock (_gate)
            {
                int malformed = _reader.MalformedFrames;
                foreach (var packet in _reader.Feed(fromHost))
                {
                    _received.Add(packet);
                    if (Answers) replies.AddRange(Handle(packet, drawn));
                }
                if (_reader.MalformedFrames > malformed)
                    _problems.Add($"A frame with bad escaping, or too short for a command and a CRC ({_reader.MalformedFrames} so far).");
                if (_reader.DiscardedBytes > 0 && !_problems.Any(p => p.StartsWith("Stray bytes", StringComparison.Ordinal)))
                    _problems.Add($"Stray bytes outside any frame: {_reader.DiscardedBytes}.");
            }
            foreach (int row in drawn) RowDisplayed?.Invoke(row);
            return replies.ToArray();
        }

        private IEnumerable<byte> Handle(CanutePacket packet, List<int> drawn)
        {
            if (!packet.CrcOk)
            {
                _problems.Add($"Bad CRC: {packet}");
                return Array.Empty<byte>(); // BRLTTY's side ignores such a frame; a device would too
            }
            byte command = packet.Command;
            if (command != CanuteProtocol.SendRow && packet.Bytes.Length != 1)
                _problems.Add($"A request with {packet.Bytes.Length - 1} bytes of data; BRLTTY sends the command alone: {packet}");

            switch (command)
            {
                case CanuteProtocol.ColumnCount: return CanuteProtocol.Reply(command, (ushort)Columns);
                case CanuteProtocol.RowCount: return CanuteProtocol.Reply(command, (ushort)RowCount);
                case CanuteProtocol.ProtocolVersion: return CanuteProtocol.Reply(command, ProtocolVersionNumber);
                case CanuteProtocol.FirmwareVersion:
                    {
                        var reply = new List<byte> { command };
                        reply.AddRange(Encoding.ASCII.GetBytes(FirmwareVersion));
                        return CanuteProtocol.Frame(reply.ToArray());
                    }
                case CanuteProtocol.DeviceStatus:
                    return CanuteProtocol.Reply(command, _now() < _motorsUntil ? CanuteProtocol.StatusMotorsActive : (ushort)0);
                case CanuteProtocol.PressedKeys: return CanuteProtocol.Reply(command, _pressed);
                case CanuteProtocol.ResetCells:
                    if (_now() < _motorsUntil) _problems.Add("RESET_CELLS sent while the motors were still moving.");
                    for (int r = 0; r < RowCount; r++) { Array.Clear(_rows[r]); _shown[r] = false; drawn.Add(r); }
                    _motorsUntil = _now() + CellsResetTime;
                    return CanuteProtocol.Reply(command, 0);
                case CanuteProtocol.SendRow:
                    return HandleRow(packet, drawn);
                default:
                    _problems.Add($"A command BRLTTY never sends: {packet}");
                    return Array.Empty<byte>();
            }
        }

        private IEnumerable<byte> HandleRow(CanutePacket packet, List<int> drawn)
        {
            var bytes = packet.Bytes;
            if (bytes.Length < 2)
            {
                _problems.Add($"SEND_ROW with no row number: {packet}");
                return CanuteProtocol.Reply(CanuteProtocol.SendRow, 1);
            }
            int row = bytes[1];
            int cells = bytes.Length - 2;
            if (row >= RowCount)
            {
                _problems.Add($"SEND_ROW for row {row}; the display has {RowCount}: {packet}");
                return CanuteProtocol.Reply(CanuteProtocol.SendRow, 1);
            }
            if (cells != Columns)
                _problems.Add($"SEND_ROW for row {row} with {cells} cells; a row is {Columns}: {packet}");
            for (int i = 2; i < bytes.Length; i++)
                if (bytes[i] > 0x3F)
                {
                    _problems.Add($"SEND_ROW for row {row} has a cell with dot 7 or 8 ({bytes[i]:X2}); the Canute's cells have six dots.");
                    break;
                }
            if (_now() < _motorsUntil)
                _problems.Add($"Row {row} was sent while the motors were still moving.");
            if (FailRowsWith != 0) return CanuteProtocol.Reply(CanuteProtocol.SendRow, FailRowsWith);

            Array.Clear(_rows[row]);
            bytes.AsSpan(2, Math.Min(cells, Columns)).CopyTo(_rows[row]);
            for (int c = 0; c < Columns; c++) _rows[row][c] &= 0x3F;
            if (_shown[row]) _motorsUntil = _now() + RowUpdateTime;
            _shown[row] = true;
            drawn.Add(row);
            return CanuteProtocol.Reply(CanuteProtocol.SendRow, 0);
        }

        /// <summary>Holds these keys down (key numbers from <see cref="CanuteProtocol"/>) until <see cref="ReleaseKeys"/>.</summary>
        public void PressKeys(params int[] keys)
        {
            lock (_gate) foreach (int key in keys) _pressed |= (ushort)(1 << key);
        }

        public void ReleaseKeys()
        {
            lock (_gate) _pressed = 0;
        }

        /// <summary>The cells of one row, a copy.</summary>
        public byte[] Row(int row) { lock (_gate) return _rows[row].ToArray(); }

        /// <summary>
        /// Whether a pin of the graphic area is up, reading the top RowCount - 1
        /// rows as a grid two pins wide and three tall per cell, the layout our
        /// driver draws a chart in.
        /// </summary>
        public bool IsPinUp(int x, int y)
        {
            if (x < 0 || y < 0 || x >= Columns * 2 || y >= (RowCount - 1) * 3) return false;
            byte cell;
            lock (_gate) cell = _rows[y / 3][x / 2];
            int bit = (y % 3) + (x % 2 == 0 ? 0 : 3);
            return (cell & (1 << bit)) != 0;
        }

        public int GraphicPinWidth => Columns * 2;
        public int GraphicPinHeight => (RowCount - 1) * 3;

        /// <summary>The bottom row, the text line.</summary>
        public byte[] TextCells => Row(RowCount - 1);

        /// <summary>Every row as Unicode braille, top first, numbered as the Canute's line keys are.</summary>
        public string RenderBraille()
        {
            var sb = new StringBuilder();
            for (int r = 0; r < RowCount; r++)
                // The Canute's cells are already in ISO order, which is the Unicode block's.
                sb.Append($"line {r + 1}: ").AppendLine(new string(Row(r).Select(c => (char)(0x2800 + c)).ToArray()));
            return sb.ToString();
        }

        /// <summary>The graphic rows as a grid of '#' (up) and '.' (down) pins.</summary>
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

        /// <summary>A sentence per pin row that has pins up, for a screen reader.</summary>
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
            sb.AppendLine($"{raised} pins up in all, on lines 1 to {RowCount - 1}.");
            return sb.ToString();
        }
    }

    /// <summary>
    /// The byte pipe between the Canute driver and a <see cref="VirtualCanute"/>,
    /// in memory: what the driver writes goes straight to the device, and the
    /// device's replies wait here to be read, after <see cref="ReplyDelay"/> if one
    /// is set. A command written while an earlier one's reply has not been read
    /// yet is counted in <see cref="CommandsSentBeforeAnswer"/>: BRLTTY's driver
    /// never has two commands outstanding.
    /// </summary>
    public sealed class VirtualCanuteTransport : IDotPadTransport
    {
        private readonly object _gate = new();
        private readonly Queue<byte> _toHost = new();
        private readonly Queue<(DateTime Due, byte[] Bytes)> _pending = new();
        private volatile bool _closed;
        private volatile bool _unplugged;
        private int _sentBeforeAnswer;

        public VirtualCanute Device { get; }

        /// <summary>How long the device takes to answer. Zero answers at once.</summary>
        public TimeSpan ReplyDelay { get; set; }

        public int CommandsSentBeforeAnswer { get { lock (_gate) return _sentBeforeAnswer; } }

        public VirtualCanuteTransport(VirtualCanute device) => Device = device;

        public void Write(byte[] bytes)
        {
            if (_closed) throw new ObjectDisposedException(nameof(VirtualCanuteTransport));
            if (_unplugged) throw new IOException("The virtual Canute was unplugged.");
            lock (_gate)
            {
                if (Device.Answers && (_pending.Count > 0 || _toHost.Count > 0)) _sentBeforeAnswer++;
            }
            byte[] reply = Device.Receive(bytes);
            if (reply.Length == 0) return;
            lock (_gate)
            {
                _pending.Enqueue((DateTime.UtcNow + ReplyDelay, reply));
                Monitor.PulseAll(_gate);
            }
        }

        public int Read(byte[] buffer, int offset, int count)
        {
            var deadline = DateTime.UtcNow + TimeSpan.FromMilliseconds(20);
            lock (_gate)
            {
                while (true)
                {
                    if (_closed) throw new ObjectDisposedException(nameof(VirtualCanuteTransport));
                    if (_unplugged) throw new IOException("The virtual Canute was unplugged.");
                    var now = DateTime.UtcNow;
                    while (_pending.Count > 0 && _pending.Peek().Due <= now)
                        foreach (byte b in _pending.Dequeue().Bytes) _toHost.Enqueue(b);
                    if (_toHost.Count > 0) break;
                    var wait = deadline - now;
                    if (_pending.Count > 0 && _pending.Peek().Due - now < wait) wait = _pending.Peek().Due - now;
                    if (wait <= TimeSpan.Zero) return 0;
                    Monitor.Wait(_gate, wait);
                }
                int n = 0;
                while (n < count && _toHost.Count > 0) buffer[offset + n++] = _toHost.Dequeue();
                return n;
            }
        }

        /// <summary>The next read and write fail as a pulled USB cable does.</summary>
        public void Unplug() => _unplugged = true;

        public void Dispose() => _closed = true;
    }
}
