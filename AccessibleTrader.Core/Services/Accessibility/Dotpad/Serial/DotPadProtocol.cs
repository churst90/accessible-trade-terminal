namespace AccessibleTrader.Core.Services.Accessibility.Dotpad.Serial
{
    /// <summary>
    /// The Dot Pad's serial protocol, as BRLTTY's Dot Pad driver documents it
    /// (Drivers/Braille/DotPad/brldefs-dp.h and braille.c, by Dave Mielke, LGPL
    /// 2.1 or later, shipped since BRLTTY 6.6). This is our own code written from
    /// that description; nothing here comes from Dot Inc's SDK, whose licence
    /// forbids reverse engineering it.
    ///
    /// A packet on the wire:
    /// <code>
    ///   AA 55 | length (2, big endian) | destination | command (2, big endian) | seq | data... | checksum
    /// </code>
    /// length counts from the destination byte through the checksum, so a packet
    /// with no data has length 5. The checksum is 0xA5 XORed with every byte from
    /// the destination through the end of the data. Requests carry seq 0.
    ///
    /// UNVERIFIED ON HARDWARE: no packet built here has been sent to a real Dot Pad
    /// yet (2026-11-28). The tests pin the bytes to what BRLTTY's code produces.
    /// </summary>
    public static class DotPadProtocol
    {
        public const byte Sync1 = 0xAA;
        public const byte Sync2 = 0x55;
        public const byte ChecksumSeed = 0xA5;

        /// <summary>Bytes in front of the length's range: the two sync bytes and the two length bytes.</summary>
        public const int PreambleSize = 4;

        /// <summary>destination + command (2) + seq: the bytes between the length and the data.</summary>
        public const int HeaderSize = 4;

        /// <summary>The length of a packet with no data: the header plus the checksum.</summary>
        public const int EmptyLength = HeaderSize + 1;

        /// <summary>BRLTTY's DP_MAXIMUM_TEXT_COLUMNS: no line is longer than this many cells.</summary>
        public const int MaximumLineCells = 80;

        // Commands (DP_Command).
        public const ushort ReqFirmwareVersion = 0x0000;
        public const ushort RspFirmwareVersion = 0x0001;
        public const ushort ReqDeviceName = 0x0100;
        public const ushort RspDeviceName = 0x0101;
        public const ushort ReqBoardInformation = 0x0110;
        public const ushort RspBoardInformation = 0x0111;
        public const ushort ReqDisplayLine = 0x0200;
        public const ushort RspDisplayLine = 0x0201;
        public const ushort NtfDisplayLine = 0x0202;
        public const ushort ReqDisplayCursor = 0x0210;
        public const ushort RspDisplayCursor = 0x0211;
        public const ushort NtfDisplayCursor = 0x0212;
        public const ushort NtfKeysScroll = 0x0302;
        public const ushort NtfKeysPerkins = 0x0312;
        public const ushort NtfKeysRouting = 0x0322;
        public const ushort NtfKeysFunction = 0x0332;
        public const ushort NtfError = 0x9902;

        // Feature bits in the board information (DP_Features).
        public const byte HasGraphicDisplay = 0x80;
        public const byte HasTextDisplay = 0x40;
        public const byte HasPerkinsKeys = 0x20;
        public const byte HasRoutingKeys = 0x10;
        public const byte HasNavigationKeys = 0x08;
        public const byte HasPanningKeys = 0x04;
        public const byte HasFunctionKeys = 0x02;

        // The first data byte of a display-line response (DP_DisplayResponseCode).
        public const byte DisplayAck = 0;
        public const byte DisplayNack = 1;
        public const byte DisplayWait = 2;
        public const byte DisplayChecksum = 3;

        // The data byte of an error notification (DP_ErrorCode).
        public const byte ErrorLength = 1;
        public const byte ErrorCommand = 2;
        public const byte ErrorChecksum = 3;
        public const byte ErrorParameter = 4;
        public const byte ErrorTimeout = 5;

        // Key numbers inside each key group's bit field (DP_ScrollKey, DP_PerkinsKey).
        public const int ScrollLeftNext = 28;
        public const int ScrollLeftPrev = 29;
        public const int ScrollRightNext = 30;
        public const int ScrollRightPrev = 31;
        public const int PerkinsPanLeft = 13;
        public const int PerkinsPanRight = 14;

        /// <summary>The sizes of the key fields BRLTTY expects in each key notification.</summary>
        public const int ScrollKeyBytes = 4;
        public const int PerkinsKeyBytes = 4;
        public const int RoutingKeyBytes = 8;
        public const int FunctionKeyBytes = 4;

        /// <summary>The checksum over a packet's destination-through-data bytes.</summary>
        public static byte Checksum(ReadOnlySpan<byte> destinationThroughData)
        {
            byte checksum = ChecksumSeed;
            foreach (byte b in destinationThroughData) checksum ^= b;
            return checksum;
        }

        /// <summary>Builds a request packet the way BRLTTY's writeRequest does: seq 0.</summary>
        public static byte[] BuildRequest(ushort command, byte destination, ReadOnlySpan<byte> data = default)
            => BuildPacket(command, destination, seq: 0, data);

        /// <summary>Builds any packet. The virtual Dot Pad uses this for its replies.</summary>
        public static byte[] BuildPacket(ushort command, byte destination, byte seq, ReadOnlySpan<byte> data)
        {
            int length = EmptyLength + data.Length;
            if (length > ushort.MaxValue) throw new ArgumentException("Packet data too long.", nameof(data));

            var packet = new byte[PreambleSize + length];
            packet[0] = Sync1;
            packet[1] = Sync2;
            packet[2] = (byte)(length >> 8);
            packet[3] = (byte)length;
            packet[4] = destination;
            packet[5] = (byte)(command >> 8);
            packet[6] = (byte)command;
            packet[7] = seq;
            data.CopyTo(packet.AsSpan(PreambleSize + HeaderSize));
            packet[^1] = Checksum(packet.AsSpan(PreambleSize, length - 1));
            return packet;
        }

        /// <summary>
        /// One display line, as BRLTTY's writeCells sends it: a zero (the first
        /// cell to write) and then the cells, to the line's destination. The text
        /// strip is destination 0; graphic rows follow it.
        /// </summary>
        public static byte[] BuildDisplayLine(byte destination, ReadOnlySpan<byte> cells)
        {
            if (cells.Length > MaximumLineCells)
                throw new ArgumentException($"A display line holds at most {MaximumLineCells} cells.", nameof(cells));
            var data = new byte[1 + cells.Length];
            cells.CopyTo(data.AsSpan(1));
            return BuildRequest(ReqDisplayLine, destination, data);
        }

        /// <summary>
        /// Whether a key is down in a key notification's data. Bit 7 of the first
        /// byte is key 0: BRLTTY reverses each byte's bits before reading key n
        /// from bit n, so on the wire key n sits at byte n/8, mask 0x80 >> (n % 8).
        /// </summary>
        public static bool IsKeyDown(ReadOnlySpan<byte> keyData, int key)
        {
            int index = key / 8;
            if (index >= keyData.Length) return false;
            return (keyData[index] & (0x80 >> (key % 8))) != 0;
        }

        /// <summary>The inverse of <see cref="IsKeyDown"/>, for the virtual Dot Pad.</summary>
        public static byte[] KeyData(int byteCount, IEnumerable<int> keysDown)
        {
            var data = new byte[byteCount];
            foreach (int key in keysDown)
            {
                if (key < 0 || key / 8 >= byteCount) throw new ArgumentOutOfRangeException(nameof(keysDown));
                data[key / 8] |= (byte)(0x80 >> (key % 8));
            }
            return data;
        }
    }

    /// <summary>One packet as read off the wire, with what was wrong with it, if anything.</summary>
    public sealed record DotPadPacket(byte Destination, ushort Command, byte Seq, byte[] Data, bool ChecksumOk)
    {
        public override string ToString()
            => $"cmd {Command:X4} dest {Destination} seq {Seq:X2} data [{Convert.ToHexString(Data)}]{(ChecksumOk ? "" : " BAD CHECKSUM")}";
    }

    /// <summary>
    /// Pulls packets out of a byte stream the way BRLTTY's verifyPacket does:
    /// skip bytes until AA 55, read the length, take that many more bytes. A bad
    /// checksum is reported on the packet rather than dropped, so a caller can
    /// log it and a test can see it.
    /// </summary>
    public sealed class DotPadPacketReader
    {
        private readonly List<byte> _buffer = new();

        /// <summary>Bytes skipped while looking for a sync pair. Grows; never reset.</summary>
        public int DiscardedBytes { get; private set; }

        public IReadOnlyList<DotPadPacket> Feed(ReadOnlySpan<byte> bytes)
        {
            foreach (byte b in bytes) _buffer.Add(b);

            var packets = new List<DotPadPacket>();
            while (true)
            {
                // Resynchronise on AA 55.
                int start = 0;
                while (start < _buffer.Count &&
                       !(_buffer[start] == DotPadProtocol.Sync1 &&
                         (start + 1 == _buffer.Count || _buffer[start + 1] == DotPadProtocol.Sync2)))
                {
                    start++;
                }
                if (start > 0)
                {
                    DiscardedBytes += start;
                    _buffer.RemoveRange(0, start);
                }
                if (_buffer.Count < DotPadProtocol.PreambleSize) break;

                int length = (_buffer[2] << 8) | _buffer[3];
                if (length < DotPadProtocol.EmptyLength)
                {
                    // Not a packet we can frame: drop the sync byte and look again.
                    DiscardedBytes += 1;
                    _buffer.RemoveAt(0);
                    continue;
                }

                int total = DotPadProtocol.PreambleSize + length;
                if (_buffer.Count < total) break;

                byte[] raw = _buffer.GetRange(0, total).ToArray();
                _buffer.RemoveRange(0, total);

                var body = raw.AsSpan(DotPadProtocol.PreambleSize, length - 1);
                bool checksumOk = DotPadProtocol.Checksum(body) == raw[^1];
                packets.Add(new DotPadPacket(
                    Destination: raw[4],
                    Command: (ushort)((raw[5] << 8) | raw[6]),
                    Seq: raw[7],
                    Data: raw.AsSpan(DotPadProtocol.PreambleSize + DotPadProtocol.HeaderSize,
                                     length - DotPadProtocol.EmptyLength).ToArray(),
                    ChecksumOk: checksumOk));
            }
            return packets;
        }
    }

    /// <summary>One display area's shape (BRLTTY's DP_DisplayDescriptor).</summary>
    public readonly record struct DotPadDisplayDescriptor(byte RowCount, byte ColumnCount, byte DividedLine, byte RefreshTime)
    {
        /// <summary>Refresh time is reported in tenths of a second.</summary>
        public TimeSpan Refresh => TimeSpan.FromMilliseconds(RefreshTime * 100);
    }

    /// <summary>The board information a Dot Pad sends back (BRLTTY's DP_BoardInformation, 12 bytes).</summary>
    public sealed record DotPadBoardInformation(
        byte Features,
        byte DotsPerCell,
        byte DistanceBetweenPins,
        byte FunctionKeyCount,
        DotPadDisplayDescriptor Text,
        DotPadDisplayDescriptor Graphic)
    {
        public const int Size = 12;

        public bool HasGraphic => (Features & DotPadProtocol.HasGraphicDisplay) != 0;
        public bool HasText => (Features & DotPadProtocol.HasTextDisplay) != 0;

        /// <summary>
        /// The destination of the first graphic row. As BRLTTY's useGraphicDisplay:
        /// after the text rows when there is a text display, otherwise 1.
        /// </summary>
        public byte FirstGraphicDestination => HasText ? Text.RowCount : (byte)1;

        /// <summary>The longest refresh either area reports.</summary>
        public TimeSpan Refresh => Text.Refresh > Graphic.Refresh ? Text.Refresh : Graphic.Refresh;

        public static DotPadBoardInformation? Parse(ReadOnlySpan<byte> data)
        {
            if (data.Length < Size) return null;
            byte features = data[0];
            byte functionKeys = data[3];
            // BRLTTY assumes four when a display says it has function keys but not how many.
            if ((features & DotPadProtocol.HasFunctionKeys) != 0 && functionKeys == 0) functionKeys = 4;
            return new DotPadBoardInformation(
                features, data[1], data[2], functionKeys,
                new DotPadDisplayDescriptor(data[4], data[5], data[6], data[7]),
                new DotPadDisplayDescriptor(data[8], data[9], data[10], data[11]));
        }

        public byte[] ToBytes() => new[]
        {
            Features, DotsPerCell, DistanceBetweenPins, FunctionKeyCount,
            Text.RowCount, Text.ColumnCount, Text.DividedLine, Text.RefreshTime,
            Graphic.RowCount, Graphic.ColumnCount, Graphic.DividedLine, Graphic.RefreshTime,
        };

        /// <summary>
        /// What we expect a Dot Pad 2nd gen to report: a 20-cell text strip over a
        /// 30-by-10-cell graphic area (60 by 40 pins), panning and four function
        /// keys. These are the sizes the Windows SDK reports; the feature byte and
        /// refresh times are our guesses until a real one answers.
        /// </summary>
        public static DotPadBoardInformation SecondGenerationGuess { get; } = new(
            (byte)(DotPadProtocol.HasGraphicDisplay | DotPadProtocol.HasTextDisplay |
                   DotPadProtocol.HasPanningKeys | DotPadProtocol.HasFunctionKeys),
            DotsPerCell: 1, DistanceBetweenPins: 25, FunctionKeyCount: 4,
            Text: new DotPadDisplayDescriptor(1, 20, 0, 5),
            Graphic: new DotPadDisplayDescriptor(10, 30, 0, 20));
    }
}
