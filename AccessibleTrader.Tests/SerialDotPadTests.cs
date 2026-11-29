using AccessibleTrader.Core.Services.Accessibility;
using AccessibleTrader.Core.Services.Accessibility.Dotpad;
using AccessibleTrader.Core.Services.Accessibility.Dotpad.Serial;
using Microsoft.Extensions.Logging.Abstractions;

namespace AccessibleTrader.Tests
{
    /// <summary>
    /// The serial Dot Pad driver (SerialDotPadNative), written from BRLTTY's Dot
    /// Pad driver (Drivers/Braille/DotPad). No real Dot Pad has seen these
    /// packets; what these tests pin is that the bytes are the ones BRLTTY's code
    /// would send, and that the driver and the virtual Dot Pad agree end to end.
    ///
    /// The golden packets below were worked out by hand from braille.c:
    ///   writeRequest: length = (checksum - &amp;destination) + 1, seq = 0;
    ///   makePacketChecksum: 0xA5 XOR every byte from destination to the checksum;
    ///   writeCells: data = 0x00 (first cell) followed by the cells.
    /// </summary>
    public class SerialDotPadTests
    {
        // ── Packets ───────────────────────────────────────────────────────────

        [Fact]
        public void BoardInformationRequest_IsTheBytesBrlttySends()
        {
            // length 5 (dest + cmd 2 + seq + checksum); checksum A5^00^01^10^00 = B4.
            Assert.Equal(Convert.FromHexString("AA550005000110" + "00" + "B4"),
                DotPadProtocol.BuildRequest(DotPadProtocol.ReqBoardInformation, 0));
        }

        [Fact]
        public void FirmwareAndNameRequests_AreTheBytesBrlttySends()
        {
            Assert.Equal(Convert.FromHexString("AA55000500000000A5"),
                DotPadProtocol.BuildRequest(DotPadProtocol.ReqFirmwareVersion, 0));
            // A5^01 = A4.
            Assert.Equal(Convert.FromHexString("AA55000500010000A4"),
                DotPadProtocol.BuildRequest(DotPadProtocol.ReqDeviceName, 0));
        }

        [Fact]
        public void DisplayLine_IsStartCellZeroThenTheCells()
        {
            // dest 1, cmd 0200, seq 0, data 00 FF 01: length 8;
            // checksum A5^01^02^00^00^00^FF^01 = 58.
            Assert.Equal(Convert.FromHexString("AA5500080102000000FF0158"),
                DotPadProtocol.BuildDisplayLine(1, new byte[] { 0xFF, 0x01 }));
        }

        [Fact]
        public void TextStripLine_GoesToDestinationZero()
        {
            // A 20-cell strip with dot 1 in the first cell: length 5 + 21 = 26 (0x1A).
            var cells = new byte[20];
            cells[0] = 0x01;
            var packet = DotPadProtocol.BuildDisplayLine(0, cells);
            Assert.Equal(new byte[] { 0xAA, 0x55, 0x00, 0x1A, 0x00, 0x02, 0x00, 0x00, 0x00, 0x01 }, packet[..10]);
            Assert.Equal(30, packet.Length);
            // A5 ^ 02 (command high byte) ^ 01 (the one raised cell); every other byte is zero.
            Assert.Equal(0xA5 ^ 0x02 ^ 0x01, packet[^1]);
        }

        [Fact]
        public void EveryLineLength_CountsDestinationThroughChecksum()
        {
            for (int cells = 0; cells <= DotPadProtocol.MaximumLineCells; cells++)
            {
                var packet = DotPadProtocol.BuildDisplayLine(3, new byte[cells]);
                int length = (packet[2] << 8) | packet[3];
                Assert.Equal(5 + 1 + cells, length);
                Assert.Equal(4 + length, packet.Length);
            }
            Assert.Throws<ArgumentException>(() => DotPadProtocol.BuildDisplayLine(0, new byte[DotPadProtocol.MaximumLineCells + 1]));
        }

        [Fact]
        public void Reader_SkipsGarbage_JoinsSplitPackets_AndFlagsBadChecksums()
        {
            var reader = new DotPadPacketReader();
            var good = DotPadProtocol.BuildDisplayLine(2, new byte[] { 0x11, 0x22 });
            var bad = (byte[])good.Clone();
            bad[^1] ^= 0xFF;

            var stream = new byte[] { 0x00, 0xAA, 0x13 }.Concat(good).Concat(bad).ToArray();
            var first = reader.Feed(stream.AsSpan(0, 7));
            var rest = reader.Feed(stream.AsSpan(7));
            var packets = first.Concat(rest).ToList();

            Assert.Equal(2, packets.Count);
            Assert.Equal(3, reader.DiscardedBytes);
            Assert.True(packets[0].ChecksumOk);
            Assert.Equal(DotPadProtocol.ReqDisplayLine, packets[0].Command);
            Assert.Equal(2, packets[0].Destination);
            Assert.Equal(new byte[] { 0x00, 0x11, 0x22 }, packets[0].Data);
            Assert.False(packets[1].ChecksumOk);
        }

        [Fact]
        public void KeyBits_AreMostSignificantFirst_AsBrlttyReversesThem()
        {
            // BRLTTY reverses each byte's bits, then reads key n from bit n: key 0 is 0x80 of byte 0.
            Assert.True(DotPadProtocol.IsKeyDown(new byte[] { 0x80, 0, 0, 0 }, 0));
            Assert.False(DotPadProtocol.IsKeyDown(new byte[] { 0x01, 0, 0, 0 }, 0));
            // Pan left is key 13: byte 1, mask 0x80 >> 5 = 0x04.
            Assert.Equal(new byte[] { 0x00, 0x04, 0x00, 0x00 }, DotPadProtocol.KeyData(4, new[] { DotPadProtocol.PerkinsPanLeft }));
            // Scroll "left next" is key 28: byte 3, mask 0x80 >> 4 = 0x08.
            Assert.Equal(new byte[] { 0x00, 0x00, 0x00, 0x08 }, DotPadProtocol.KeyData(4, new[] { DotPadProtocol.ScrollLeftNext }));
        }

        [Fact]
        public void BoardInformation_ParsesBrlttysLayout()
        {
            // features, dots per cell, pin distance, function keys, text {rows, cols, divided, refresh}, graphic {...}
            var board = DotPadBoardInformation.Parse(Convert.FromHexString("C6011900" + "01140005" + "0A1E0014"))!;
            Assert.True(board.HasGraphic);
            Assert.True(board.HasText);
            Assert.Equal(4, board.FunctionKeyCount); // BRLTTY's default when the count is 0
            Assert.Equal(20, board.Text.ColumnCount);
            Assert.Equal(30, board.Graphic.ColumnCount);
            Assert.Equal(10, board.Graphic.RowCount);
            Assert.Equal(1, board.FirstGraphicDestination); // after the one text row
            Assert.Equal(TimeSpan.FromSeconds(2), board.Refresh);

            var graphicOnly = DotPadBoardInformation.Parse(Convert.FromHexString("80010000" + "00000000" + "0A1E0014"))!;
            Assert.Equal(1, graphicOnly.FirstGraphicDestination); // BRLTTY uses 1 when there is no text display
            Assert.Null(DotPadBoardInformation.Parse(new byte[11]));
        }

        // ── Braille text ──────────────────────────────────────────────────────

        [Fact]
        public void Cells_UseTheDotPadsDotBits()
        {
            // BRLTTY's DP_DisplayDots: 1,2,3 = 0x01,0x02,0x04; 4,5,6 = 0x10,0x20,0x40; 7 = 0x08; 8 = 0x80.
            Assert.Equal(0x01, DotPadBraille.Cell(1));
            Assert.Equal(0x04, DotPadBraille.Cell(3));
            Assert.Equal(0x10, DotPadBraille.Cell(4));
            Assert.Equal(0x40, DotPadBraille.Cell(6));
            Assert.Equal(0x08, DotPadBraille.Cell(7));
            Assert.Equal(0x80, DotPadBraille.Cell(8));
            Assert.Equal('⣿', DotPadBraille.ToUnicode((byte)0xFF));
            Assert.Equal('⠙', DotPadBraille.ToUnicode(DotPadBraille.Cell(1, 4, 5))); // d
        }

        [Theory]
        [InlineData("BTC 1.5", "⠠⠠⠃⠞⠉⠀⠼⠁⠲⠑")]
        [InlineData("Hello", "⠠⠓⠑⠇⠇⠕")]
        [InlineData("1a", "⠼⠁⠰⠁")]
        [InlineData("1,234", "⠼⠁⠂⠃⠉⠙")]
        [InlineData("up 5%", "⠥⠏⠀⠼⠑⠨⠴")]
        [InlineData("$12", "⠈⠎⠼⠁⠃")]
        public void Grade1_TranslatesStripText(string text, string braille)
        {
            Assert.Equal(braille, DotPadBraille.ToUnicode(DotPadBraille.TranslateGrade1(text)));
        }

        [Fact]
        public void BrailleAscii_MapsTheNorthAmericanTable()
        {
            Assert.Equal("⠁⠉⠼⠀", DotPadBraille.ToUnicode(DotPadBraille.FromBrailleAscii("ac# ")));
        }

        // ── Ports ─────────────────────────────────────────────────────────────

        [Fact]
        public void Ports_OnlyTheFt2232sFirstInterfaceIsACandidate()
        {
            if (!OperatingSystem.IsLinux()) return; // sysfs and symlinks are a Linux layout
            string root = Directory.CreateTempSubdirectory("att-dotpad-sysfs").FullName;
            try
            {
                MakeUsbSerial(root, "ttyUSB0", "1-2", "1.0", "0403", "6010", "00"); // Dot Pad, first interface
                MakeUsbSerial(root, "ttyUSB1", "1-2", "1.1", "0403", "6010", "01"); // same chip, second interface
                MakeUsbSerial(root, "ttyUSB2", "1-3", "1.0", "0403", "6001", "00"); // a different FTDI chip
                MakeUsbSerial(root, "ttyUSB3", "1-4", "1.0", "10c4", "ea60", "00"); // not FTDI

                var ports = new LinuxDotPadPorts(root, "/dev", Path.Combine(root, "proc"), _ => null);
                Assert.Equal(new[] { "/dev/ttyUSB0" }, ports.FindPorts());
                Assert.True(ports.MayOpen("/dev/ttyUSB0"));
                Assert.False(ports.MayOpen("/dev/ttyUSB1"));
                Assert.False(ports.MayOpen("/dev/ttyUSB3"));
                Assert.False(ports.MayOpen("/dev/ttyS0"));
            }
            finally { Directory.Delete(root, recursive: true); }
        }

        [Fact]
        public void Ports_ExplainAClaimedDotPad_WhenBrlttyIsRunning()
        {
            string root = Directory.CreateTempSubdirectory("att-dotpad-sysfs").FullName;
            try
            {
                // The chip is on the USB bus but has no ttyUSB: libusb (BRLTTY) took it.
                string device = Directory.CreateDirectory(Path.Combine(root, "bus", "usb", "devices", "1-2")).FullName;
                File.WriteAllText(Path.Combine(device, "idVendor"), "0403\n");
                File.WriteAllText(Path.Combine(device, "idProduct"), "6010\n");
                string brltty = Directory.CreateDirectory(Path.Combine(root, "proc", "4321")).FullName;
                File.WriteAllText(Path.Combine(brltty, "comm"), "brltty\n");

                var ports = new LinuxDotPadPorts(root, "/dev", Path.Combine(root, "proc"), _ => null);
                Assert.Empty(ports.FindPorts());
                Assert.True(ports.IsBrlttyRunning());
                Assert.Contains("BRLTTY has probably claimed it", ports.ExplainMissingPort());
            }
            finally { Directory.Delete(root, recursive: true); }
        }

        [Fact]
        public void Ports_TheOverrideIsTheOnlyPortAllowed()
        {
            var ports = new LinuxDotPadPorts("/nonexistent", "/dev", "/nonexistent",
                name => name == LinuxDotPadPorts.PortOverrideVariable ? "/dev/pts/7" : null);
            Assert.Equal(new[] { "/dev/pts/7" }, ports.FindPorts());
            Assert.True(ports.MayOpen("/dev/pts/7"));
            Assert.False(ports.MayOpen("/dev/ttyUSB0"));
        }

        [Fact]
        public void ConnectSerial_NeverOpensAPortThatIsNotADotPads()
        {
            int opened = 0;
            var ports = new LinuxDotPadPorts("/nonexistent", "/dev", "/nonexistent", _ => null);
            using var native = new SerialDotPadNative(_ => { opened++; throw new IOException("must not open"); }, ports);
            native.ConnectSerial("/dev/ttyS0");
            Thread.Sleep(200);
            Assert.Equal(0, opened);
        }

        [Fact]
        public void APortIsHeldByOneDriverAtATime()
        {
            // The WebHost makes a driver per browser tab; two on one port would mix their packets.
            string port = $"/dev/virtual-dotpad-{Guid.NewGuid():N}";
            var ports = new LinuxDotPadPorts("/nonexistent", "/dev", "/nonexistent",
                name => name == LinuxDotPadPorts.PortOverrideVariable ? port : null);
            var pad = new VirtualDotPad();
            int secondOpened = 0;
            using var first = new SerialDotPadNative(_ => new VirtualDotPadTransport(pad), ports);
            using var second = new SerialDotPadNative(_ => { secondOpened++; return new VirtualDotPadTransport(pad); }, ports);

            first.ConnectSerial(port);
            SpinWait.SpinUntil(() => first.GetConnectedDeviceCount() == 1, TimeSpan.FromSeconds(10));
            Assert.Equal(1, first.GetConnectedDeviceCount());
            second.ConnectSerial(port);
            Thread.Sleep(300);
            Assert.Equal(0, secondOpened);

            // Let go, and the port is free again.
            first.Disconnect(SerialDotPadNative.DeviceHandle);
            second.ConnectSerial(port);
            SpinWait.SpinUntil(() => second.GetConnectedDeviceCount() == 1, TimeSpan.FromSeconds(10));
            Assert.Equal(1, secondOpened);
        }

        [Fact]
        public void OffWindows_TheDriverNeverFallsBackToEverySerialPort()
        {
            // When the native scan finds nothing, Windows tries every COM port (the SDK's
            // way); elsewhere that would write to modems and other serial devices.
            var all = () => new[] { "/dev/ttyS0", "/dev/ttyACM0" };
            Assert.Empty(DotpadTactileDriver.FallbackPorts(isWindows: false, all));
            Assert.Equal(new[] { "/dev/ttyACM0", "/dev/ttyS0" }, DotpadTactileDriver.FallbackPorts(isWindows: true, all));
        }

        // ── Against the virtual Dot Pad ───────────────────────────────────────

        [Fact]
        public async Task Driver_ConnectsDrawsAndWritesTheStrip_ThroughTheVirtualDotPad()
        {
            var (driver, native, pad) = MakeDriver(out _);
            using (native)
            {
                await driver.ConnectAsync();
                Assert.True(driver.IsConnected);
                Assert.Equal(60, driver.DisplayWidth);
                Assert.Equal(40, driver.DisplayHeight);
                Assert.Equal(20, driver.BrailleCellCount);
                await WaitUntil(() => driver.DeviceName == "DotPad320A" && driver.FirmwareVersion == "VIRTUAL1");

                // A diagonal, a box corner and a stray pin in the far corner.
                var canvas = new bool[60, 40];
                for (int i = 0; i < 40; i++) canvas[i, i] = true;
                for (int x = 40; x < 60; x++) canvas[x, 0] = true;
                canvas[59, 39] = true;

                await driver.RenderViewportAsync(canvas, 0, 0);
                await WaitUntil(() => PinsMatch(pad, canvas));
                for (int y = 0; y < 40; y++)
                    for (int x = 0; x < 60; x++)
                        Assert.True(canvas[x, y] == pad.IsPinUp(x, y), $"pin ({x},{y})");

                await driver.RenderBrailleTextAsync("BTC 1.5");
                var expected = DotPadBraille.TranslateGrade1("BTC 1.5").Concat(new byte[20]).Take(20).ToArray();
                await WaitUntil(() => pad.TextCells.SequenceEqual(expected));

                Assert.Empty(pad.Problems);
                Assert.All(pad.Received, p => Assert.True(p.ChecksumOk));
            }
        }

        [Fact]
        public async Task Keys_ArriveAsTheSdksCodes_WhenLetGo()
        {
            var (_, native, pad) = MakeDriver(out var transport);
            using (native)
            {
                // Listen at the native layer (this replaces the driver's own key callback).
                var codes = new List<DotPadKeyCode>();
                native.RegisterKeyCallback((_, code, _) => { lock (codes) codes.Add(code); });

                native.ConnectSerial(transport.PortName);
                await WaitUntil(() => native.GetConnectedDeviceCount() == 1);

                transport.Inner.Inject(pad.PressKeys(DotPadProtocol.NtfKeysPerkins, DotPadProtocol.PerkinsPanLeft));
                transport.Inner.Inject(pad.PressKeys(DotPadProtocol.NtfKeysFunction, 0, 1));
                transport.Inner.Inject(pad.PressKeys(DotPadProtocol.NtfKeysScroll, DotPadProtocol.ScrollRightNext));
                await WaitUntil(() => { lock (codes) return codes.Count == 3; });

                Assert.Equal(new[] { DotPadKeyCode.PanningLeft, DotPadKeyCode.Function12, DotPadKeyCode.Else }, codes);
            }
        }

        [Fact]
        public async Task Driver_TranslatesThePanKeys()
        {
            var (driver, native, pad) = MakeDriver(out var transport);
            using (native)
            {
                var keys = new List<TactileKey>();
                driver.KeyPressed += (_, e) => { lock (keys) keys.Add(e.Key); };
                await driver.ConnectAsync();
                Assert.True(driver.IsConnected);

                transport.Inner.Inject(pad.PressKeys(DotPadProtocol.NtfKeysPerkins, DotPadProtocol.PerkinsPanRight));
                transport.Inner.Inject(pad.PressKeys(DotPadProtocol.NtfKeysFunction, 3));
                await WaitUntil(() => { lock (keys) return keys.Count == 2; });
                Assert.Equal(new[] { TactileKey.PanRight, TactileKey.Function4 }, keys);
            }
        }

        [Fact]
        public async Task ASerialDeviceThatIsNotADotPad_IsLetGo()
        {
            var (_, native, pad) = MakeDriver(out var transport);
            using (native)
            {
                pad.Answers = false;
                bool connected = false;
                native.RegisterMessageCallback((_, code, _) => { if (code == DotPadDataCode.Connected) connected = true; });
                native.ConnectSerial(transport.PortName);
                await WaitUntil(() => transport.Disposed, TimeSpan.FromSeconds(6));
                Assert.False(connected);
                Assert.Equal(0, native.GetConnectedDeviceCount());
                // Three tries at the board information, as BRLTTY's probe makes.
                Assert.Equal(3, pad.Received.Count(p => p.Command == DotPadProtocol.ReqBoardInformation));
                Assert.All(pad.Received, p => Assert.Equal(DotPadProtocol.ReqBoardInformation, p.Command));
            }
        }

        [Fact]
        public async Task Unplugging_RaisesDisconnected()
        {
            var (_, native, _) = MakeDriver(out var transport);
            using (native)
            {
                bool disconnected = false;
                native.RegisterMessageCallback((_, code, _) => { if (code == DotPadDataCode.Disconnected) disconnected = true; });
                native.ConnectSerial(transport.PortName);
                await WaitUntil(() => native.GetConnectedDeviceCount() == 1);

                transport.Inner.Unplug();
                await WaitUntil(() => disconnected);
                Assert.Equal(0, native.GetConnectedDeviceCount());
            }
        }

        [Fact]
        public async Task TheDeviceIsGivenOneLineAtATime()
        {
            var (_, native, pad) = MakeDriver(out var transport);
            using (native)
            {
                native.ConnectSerial(transport.PortName);
                await WaitUntil(() => native.GetConnectedDeviceCount() == 1);

                // Hold the device's answers back: with no "line done", only one line may go.
                transport.HoldReplies = true;
                int before = pad.Received.Count(p => p.Command == DotPadProtocol.ReqDisplayLine);
                Assert.True(native.DisplayGraphicData(SerialDotPadNative.DeviceHandle, new byte[300]));
                await Task.Delay(300);
                Assert.Equal(before + 1, pad.Received.Count(p => p.Command == DotPadProtocol.ReqDisplayLine));

                transport.HoldReplies = false;
                await WaitUntil(() => pad.Received.Count(p => p.Command == DotPadProtocol.ReqDisplayLine) == before + 10,
                                TimeSpan.FromSeconds(10));
            }
        }

        // ── Helpers ───────────────────────────────────────────────────────────

        private static (DotpadTactileDriver driver, SerialDotPadNative native, VirtualDotPad pad) MakeDriver(out TestTransport transport)
        {
            var pad = new VirtualDotPad();
            // A port name of its own per test: the driver allows one holder per port per process.
            string port = $"/dev/virtual-dotpad-{Guid.NewGuid():N}";
            var made = new TestTransport(new VirtualDotPadTransport(pad), port);
            transport = made;
            var ports = new LinuxDotPadPorts("/nonexistent", "/dev", "/nonexistent",
                name => name == LinuxDotPadPorts.PortOverrideVariable ? port : null);
            var native = new SerialDotPadNative(_ => made, ports);
            var driver = new DotpadTactileDriver(native, NullLogger<DotpadTactileDriver>.Instance);
            return (driver, native, pad);
        }

        /// <summary>The virtual transport, with a way to hold the device's replies back.</summary>
        private sealed class TestTransport : IDotPadTransport
        {
            private readonly List<byte[]> _held = new();
            private bool _hold;
            public VirtualDotPadTransport Inner { get; }
            public string PortName { get; }
            public bool Disposed { get; private set; }

            public TestTransport(VirtualDotPadTransport inner, string portName) { Inner = inner; PortName = portName; }

            public bool HoldReplies
            {
                get => _hold;
                set
                {
                    lock (_held)
                    {
                        _hold = value;
                        if (value) return;
                        foreach (var bytes in _held) Inner.Inject(bytes);
                        _held.Clear();
                    }
                }
            }

            public void Write(byte[] bytes)
            {
                lock (_held)
                {
                    if (!_hold) { Inner.Write(bytes); return; }
                    _held.Add(Inner.Device.Receive(bytes));
                }
            }

            public int Read(byte[] buffer, int offset, int count) => Inner.Read(buffer, offset, count);
            public void Dispose() { Disposed = true; Inner.Dispose(); }
        }

        private static bool PinsMatch(VirtualDotPad pad, bool[,] canvas)
        {
            for (int y = 0; y < 40; y++)
                for (int x = 0; x < 60; x++)
                    if (canvas[x, y] != pad.IsPinUp(x, y)) return false;
            return true;
        }

        private static async Task WaitUntil(Func<bool> condition, TimeSpan? timeout = null)
        {
            var deadline = DateTime.UtcNow + (timeout ?? TimeSpan.FromSeconds(15));
            while (!condition())
            {
                if (DateTime.UtcNow > deadline) throw new TimeoutException("The condition never came true.");
                await Task.Delay(20);
            }
        }

        private static void MakeUsbSerial(string root, string tty, string usbDevice, string config, string vendor, string product, string interfaceNumber)
        {
            // Real layout: class/tty/ttyUSBn -> devices/.../<dev>/<dev>:<cfg>/ttyUSBn/tty/ttyUSBn,
            // and that directory's "device" -> ../../../ttyUSBn (the usb-serial port).
            string deviceDir = Directory.CreateDirectory(Path.Combine(root, "devices", "usb1", usbDevice)).FullName;
            File.WriteAllText(Path.Combine(deviceDir, "idVendor"), vendor + "\n");
            File.WriteAllText(Path.Combine(deviceDir, "idProduct"), product + "\n");
            string interfaceDir = Directory.CreateDirectory(Path.Combine(deviceDir, $"{usbDevice}:{config}")).FullName;
            File.WriteAllText(Path.Combine(interfaceDir, "bInterfaceNumber"), interfaceNumber + "\n");
            string portDir = Directory.CreateDirectory(Path.Combine(interfaceDir, tty)).FullName;
            string ttyDir = Directory.CreateDirectory(Path.Combine(portDir, "tty", tty)).FullName;
            Directory.CreateSymbolicLink(Path.Combine(ttyDir, "device"), Path.Combine("..", "..", "..", tty));

            string ttyClass = Directory.CreateDirectory(Path.Combine(root, "class", "tty")).FullName;
            Directory.CreateSymbolicLink(Path.Combine(ttyClass, tty),
                Path.GetRelativePath(ttyClass, ttyDir));
        }
    }
}
