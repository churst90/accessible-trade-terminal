namespace AccessibleTrader.Core.Services.Accessibility.Canute
{
    /// <summary>
    /// The Canute 360's serial protocol, as BRLTTY's Canute driver documents it
    /// (Drivers/Braille/Canute/brldefs-cn.h and braille.c, by Dave Mielke, LGPL
    /// 2.1 or later). This is our own code written from that description.
    ///
    /// The Canute 360, by Bristol Braille Technology, is nine lines of forty
    /// six-dot cells. A packet is a command byte and its data, followed by a
    /// CRC-16/ISO-HDLC of both, low byte first. On the wire it is framed by 0x7E
    /// bytes, and any 0x7E or 0x7D inside the frame (the CRC included) is sent as
    /// 0x7D followed by the byte XOR 0x20:
    /// <code>
    ///   7E | escaped( command | data... | crc low | crc high ) | 7E
    /// </code>
    /// A request is the command byte alone. Its reply starts with the same command
    /// byte and a 16 bit little endian result (a count, a flag set, or 0 for done);
    /// the firmware version reply carries text instead.
    ///
    /// UNVERIFIED ON HARDWARE: nothing built here has been sent to a real Canute
    /// (2026-11-28). The tests pin the bytes to what BRLTTY's code produces.
    /// </summary>
    public static class CanuteProtocol
    {
        public const byte ColumnCount = 0x00;
        public const byte RowCount = 0x01;
        public const byte ProtocolVersion = 0x03;
        public const byte SendRow = 0x06;
        public const byte ResetCells = 0x07;
        public const byte LowerRows = 0x09;
        public const byte PressedKeys = 0x0A;
        public const byte FirmwareVersion = 0x0B;
        public const byte DeviceStatus = 0x0D;
        public const byte SetRow = 0x0E;

        public const byte FramingByte = 0x7E;
        public const byte EscapeByte = 0x7D;
        public const byte EscapeBit = 0x20;

        /// <summary>The status flag set while the pins are still moving.</summary>
        public const ushort StatusMotorsActive = 0x01;

        /// <summary>A Canute 360's size; the driver asks the device rather than trusting these.</summary>
        public const int DefaultColumns = 40;
        public const int DefaultRows = 9;

        // The navigation keys: bit n of the PRESSED_KEYS result is key n.
        public const int KeyHelp = 0;
        public const int KeyLine1 = 1; // Line1..Line9 are 1..9, the buttons beside each line
        public const int KeyLine9 = 9;
        public const int KeyRefresh = 10;
        public const int KeyBack = 11;
        public const int KeyMenu = 12;
        public const int KeyForward = 13;

        public static string KeyName(int key) => key switch
        {
            KeyHelp => "Help",
            >= KeyLine1 and <= KeyLine9 => $"Line{key}",
            KeyRefresh => "Refresh",
            KeyBack => "Back",
            KeyMenu => "Menu",
            KeyForward => "Forward",
            _ => $"Key{key}",
        };

        /// <summary>
        /// CRC-16/ISO-HDLC (also called X.25): polynomial 0x1021 reflected (0x8408),
        /// initial value 0xFFFF, final XOR 0xFFFF. Its check value, the CRC of the
        /// ASCII digits 1 to 9, is 0x906E.
        /// </summary>
        public static ushort Crc(ReadOnlySpan<byte> bytes)
        {
            ushort crc = 0xFFFF;
            foreach (byte b in bytes)
            {
                crc ^= b;
                for (int bit = 0; bit < 8; bit++)
                    crc = (crc & 1) != 0 ? (ushort)((crc >> 1) ^ 0x8408) : (ushort)(crc >> 1);
            }
            return (ushort)(crc ^ 0xFFFF);
        }

        /// <summary>A packet as it goes on the wire: framed, with its CRC, escaped.</summary>
        public static byte[] Frame(ReadOnlySpan<byte> packet)
        {
            ushort crc = Crc(packet);
            var wire = new List<byte>(packet.Length * 2 + 6) { FramingByte };
            foreach (byte b in packet) AddEscaped(wire, b);
            AddEscaped(wire, (byte)(crc & 0xFF));
            AddEscaped(wire, (byte)(crc >> 8));
            wire.Add(FramingByte);
            return wire.ToArray();
        }

        private static void AddEscaped(List<byte> wire, byte b)
        {
            if (b is EscapeByte or FramingByte)
            {
                wire.Add(EscapeByte);
                b ^= EscapeBit;
            }
            wire.Add(b);
        }

        /// <summary>A request with no data: the command byte alone.</summary>
        public static byte[] Request(byte command) => Frame(new[] { command });

        /// <summary>
        /// SEND_ROW: the row number (0 is the top line) and one byte per cell, dot n
        /// in bit n-1 (ISO 11548-1, the order Unicode braille uses).
        /// </summary>
        public static byte[] SendRowPacket(int row, ReadOnlySpan<byte> cells)
        {
            var packet = new byte[2 + cells.Length];
            packet[0] = SendRow;
            packet[1] = (byte)row;
            cells.CopyTo(packet.AsSpan(2));
            return Frame(packet);
        }

        /// <summary>A reply's 16 bit little endian result, after the command byte.</summary>
        public static ushort Result(ReadOnlySpan<byte> packet) =>
            packet.Length >= 3 ? (ushort)(packet[1] | (packet[2] << 8)) : (ushort)0;

        /// <summary>A reply: the command byte, then the result.</summary>
        public static byte[] Reply(byte command, ushort result) =>
            Frame(new[] { command, (byte)(result & 0xFF), (byte)(result >> 8) });

        /// <summary>The keys in a PRESSED_KEYS result, lowest first.</summary>
        public static IEnumerable<int> Keys(ushort mask)
        {
            for (int key = 0; key < 16; key++)
                if ((mask & (1 << key)) != 0) yield return key;
        }

        /// <summary>
        /// One line of six-dot cells from a window of a pin canvas, two pins wide
        /// and three tall per cell: the left column is dots 1, 2, 3 from the top, the
        /// right column dots 4, 5, 6.
        /// </summary>
        public static byte[] CellsForLine(bool[,] canvas, int startX, int startY, int line, int columns)
        {
            var cells = new byte[columns];
            for (int c = 0; c < columns; c++)
            {
                byte cell = 0;
                for (int dy = 0; dy < 3; dy++)
                {
                    if (Pin(canvas, startX + c * 2, startY + line * 3 + dy)) cell |= (byte)(1 << dy);
                    if (Pin(canvas, startX + c * 2 + 1, startY + line * 3 + dy)) cell |= (byte)(1 << (dy + 3));
                }
                cells[c] = cell;
            }
            return cells;
        }

        private static bool Pin(bool[,] canvas, int x, int y) =>
            x >= 0 && y >= 0 && x < canvas.GetLength(0) && y < canvas.GetLength(1) && canvas[x, y];
    }

    /// <summary>A packet out of a frame, unescaped, with its CRC removed.</summary>
    public sealed record CanutePacket(byte[] Bytes, bool CrcOk)
    {
        public byte Command => Bytes.Length > 0 ? Bytes[0] : (byte)0xFF;
        public ushort Result => CanuteProtocol.Result(Bytes);
        public override string ToString() =>
            $"{Convert.ToHexString(Bytes)}{(CrcOk ? "" : " (bad CRC)")}";
    }

    /// <summary>
    /// Pulls packets out of a byte stream the way BRLTTY's Canute driver reads
    /// them: bytes before an opening 0x7E are dropped; the next 0x7E closes the
    /// frame; a frame that ends on an escape, holds two escapes in a row, or is
    /// shorter than a command byte and a CRC is dropped. Frames whose CRC does not
    /// match come back with CrcOk false, so the virtual Canute can complain about
    /// them; the driver ignores them as BRLTTY does.
    /// </summary>
    public sealed class CanuteFrameReader
    {
        private readonly List<byte> _frame = new();
        private bool _started;
        private bool _escaped;
        private bool _broken;

        /// <summary>Bytes thrown away: outside any frame, or in a frame that was dropped.</summary>
        public int DiscardedBytes { get; private set; }

        /// <summary>Frames dropped for bad escaping or for being too short.</summary>
        public int MalformedFrames { get; private set; }

        public List<CanutePacket> Feed(ReadOnlySpan<byte> bytes)
        {
            var packets = new List<CanutePacket>();
            foreach (byte b in bytes)
            {
                if (b == CanuteProtocol.FramingByte)
                {
                    if (!_started) { _started = true; continue; }
                    var packet = Close();
                    if (packet != null) packets.Add(packet);
                    continue;
                }
                if (!_started) { DiscardedBytes++; continue; }
                if (_broken) { _frame.Add(b); continue; }
                if (b == CanuteProtocol.EscapeByte)
                {
                    if (_escaped) _broken = true;
                    _escaped = true;
                    continue;
                }
                _frame.Add(_escaped ? (byte)(b ^ CanuteProtocol.EscapeBit) : b);
                _escaped = false;
            }
            return packets;
        }

        private CanutePacket? Close()
        {
            byte[] bytes = _frame.ToArray();
            bool bad = _broken || _escaped || bytes.Length < 3;
            _frame.Clear();
            _started = false;
            _escaped = false;
            _broken = false;
            if (bad)
            {
                MalformedFrames++;
                DiscardedBytes += bytes.Length;
                return null;
            }
            var packet = bytes[..^2];
            ushort expected = (ushort)(bytes[^2] | (bytes[^1] << 8));
            return new CanutePacket(packet, CanuteProtocol.Crc(packet) == expected);
        }
    }
}
