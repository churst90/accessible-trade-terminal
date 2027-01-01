using System.Reactive.Subjects;
using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Accessibility;
using AccessibleTrader.Core.Services.Accessibility.Canute;
using AccessibleTrader.Core.Services.Accessibility.Dotpad;
using AccessibleTrader.Core.Services.Accessibility.Dotpad.Serial;
using AccessibleTrader.Core.Services.Input;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Tests.Mocks;
using Microsoft.Extensions.Logging.Abstractions;
using Newtonsoft.Json.Linq;
using NSubstitute;

namespace AccessibleTrader.Tests
{
    /// <summary>
    /// The Canute 360 driver (CanuteTactileDriver), written from BRLTTY's Canute
    /// driver (Drivers/Braille/Canute). No real Canute has seen these packets;
    /// what these tests pin is that the bytes are the ones BRLTTY's code would
    /// send, that the driver paces itself the way BRLTTY does, and that the
    /// terminal, the driver and the virtual Canute agree end to end.
    ///
    /// The golden frames were worked out from brldefs-cn.h and braille.c:
    ///   writePacket: 7E, escaped(packet, crc low, crc high), 7E;
    ///   addByteToPacket: 7D and 7E go as 7D, byte XOR 20;
    ///   the CRC is CRC-16/ISO-HDLC (check value 906E).
    /// </summary>
    public class CanuteTests
    {
        // ── Packets ───────────────────────────────────────────────────────────

        [Fact]
        public void Crc_IsIsoHdlc_ByItsCheckValueAndResidue()
        {
            var digits = "123456789"u8.ToArray();
            Assert.Equal(0x906E, CanuteProtocol.Crc(digits));
            // Run over the data and its CRC (low byte first), the register is left at the
            // residue F0B8; after the final XOR with FFFF that reads 0F47.
            Assert.Equal(0x0F47, CanuteProtocol.Crc(digits.Concat(new byte[] { 0x6E, 0x90 }).ToArray()));
        }

        [Fact]
        public void Requests_AreTheBytesBrlttySends()
        {
            Assert.Equal(Convert.FromHexString("7E0078F07E"), CanuteProtocol.Request(CanuteProtocol.ColumnCount));
            Assert.Equal(Convert.FromHexString("7E01F1E17E"), CanuteProtocol.Request(CanuteProtocol.RowCount));
            Assert.Equal(Convert.FromHexString("7E03E3C27E"), CanuteProtocol.Request(CanuteProtocol.ProtocolVersion));
            Assert.Equal(Convert.FromHexString("7E07C7847E"), CanuteProtocol.Request(CanuteProtocol.ResetCells));
            Assert.Equal(Convert.FromHexString("7E0A225F7E"), CanuteProtocol.Request(CanuteProtocol.PressedKeys));
            Assert.Equal(Convert.FromHexString("7E0BAB4E7E"), CanuteProtocol.Request(CanuteProtocol.FirmwareVersion));
            Assert.Equal(Convert.FromHexString("7E0D9D2B7E"), CanuteProtocol.Request(CanuteProtocol.DeviceStatus));
        }

        [Fact]
        public void SendRow_IsTheRowNumberThenTheCells_WithFramingBytesEscaped()
        {
            // Cells 01 7E 7D 3F for row 2: 7E goes as 7D 5E and 7D as 7D 5D. (A real row
            // never holds 7E or 7D, which have dot 7; the escaping is the point here.)
            Assert.Equal(Convert.FromHexString("7E0602017D5E7D5D3F4DFC7E"),
                CanuteProtocol.SendRowPacket(2, new byte[] { 0x01, 0x7E, 0x7D, 0x3F }));
        }

        [Fact]
        public void TheCrcIsEscapedToo()
        {
            // SEND_ROW's reply with result 3 has a CRC of 3A7D: its low byte 7D goes as 7D 5D.
            Assert.Equal(Convert.FromHexString("7E0603007D5D3A7E"), CanuteProtocol.Reply(CanuteProtocol.SendRow, 3));
            Assert.Equal(Convert.FromHexString("7E003E007D5EEA7E"), CanuteProtocol.Reply(CanuteProtocol.ColumnCount, 62));
        }

        [Fact]
        public void Reader_SkipsGarbage_JoinsSplitFrames_AndDropsBrokenOnes()
        {
            var reader = new CanuteFrameReader();
            byte[] reply = CanuteProtocol.Reply(CanuteProtocol.ColumnCount, 62); // has an escape in its CRC
            var first = reader.Feed(new byte[] { 0x01, 0x02 }.Concat(reply[..4]).ToArray());
            Assert.Empty(first);
            var packet = Assert.Single(reader.Feed(reply[4..]));
            Assert.True(packet.CrcOk);
            Assert.Equal(CanuteProtocol.ColumnCount, packet.Command);
            Assert.Equal(62, packet.Result);
            Assert.Equal(2, reader.DiscardedBytes);

            // A changed byte fails the CRC.
            var bad = CanuteProtocol.Reply(CanuteProtocol.RowCount, 9);
            bad[2] ^= 0x01;
            Assert.False(Assert.Single(reader.Feed(bad)).CrcOk);

            // Two escapes in a row, an escape just before the closing 7E, and a frame too
            // short for a command and a CRC are all dropped, and the next frame still reads.
            Assert.Empty(reader.Feed(Convert.FromHexString("7E007D7D5E00007E")));
            Assert.Empty(reader.Feed(Convert.FromHexString("7E00F07D7E")));
            Assert.Empty(reader.Feed(Convert.FromHexString("7E00F07E")));
            Assert.Equal(3, reader.MalformedFrames);
            Assert.True(Assert.Single(reader.Feed(CanuteProtocol.Reply(CanuteProtocol.RowCount, 9))).CrcOk);
        }

        [Fact]
        public void Cells_AreTwoPinsWideAndThreeTall_InIsoDotOrder()
        {
            // Left column top to bottom is dots 1, 2, 3 (bits 0, 1, 2); the right column
            // is dots 4, 5, 6 (bits 3, 4, 5). Cell 1 of line 2 starts at pin (2, 3).
            var canvas = new bool[4, 6];
            canvas[2, 3] = true; // dot 1
            canvas[2, 5] = true; // dot 3
            canvas[3, 4] = true; // dot 5
            var cells = CanuteProtocol.CellsForLine(canvas, 0, 0, line: 1, columns: 2);
            Assert.Equal(new byte[] { 0x00, 0b010101 }, cells);
            Assert.Equal(DotPadBraille.ToIso(DotPadBraille.Cell(1, 3, 5)), cells[1]);
            // The window moves with startX and startY.
            Assert.Equal(new byte[] { 0b010101, 0x00 }, CanuteProtocol.CellsForLine(canvas, 2, 3, line: 0, columns: 2));
        }

        [Fact]
        public void KeyBits_NameBrlttysKeys()
        {
            ushort mask = (1 << CanuteProtocol.KeyBack) | (1 << 4) | (1 << CanuteProtocol.KeyHelp);
            Assert.Equal(new[] { 0, 4, 11 }, CanuteProtocol.Keys(mask));
            Assert.Equal(new[] { "Help", "Line4", "Back" }, CanuteProtocol.Keys(mask).Select(CanuteProtocol.KeyName));
            Assert.Equal("Forward", CanuteProtocol.KeyName(13));
            Assert.Equal("Refresh", CanuteProtocol.KeyName(10));
        }

        // ── Ports ─────────────────────────────────────────────────────────────

        [Fact]
        public void Ports_OnlyACanutesUsbSerialPortIsACandidate()
        {
            if (!OperatingSystem.IsLinux()) return; // symbolic links in the fake sysfs
            string root = TestTemp.NewDir("att-canute-sysfs-");
            MakeAcm(root, "ttyACM0", "1-1", "16c0", "05e1", "bristolbraille.co.uk", "Canute 360");
            MakeAcm(root, "ttyACM1", "1-2", "16c0", "05e1", "someone.example", "A hobby board"); // the shared ID
            MakeAcm(root, "ttyACM2", "1-3", "2341", "0043", "Arduino (www.arduino.cc)", "Uno");
            MakeAcm(root, "ttyACM3", "1-4", "16c0", "05e1", "someone.example", "Canute 360");      // one string wrong
            MakeAcm(root, "ttyACM4", "1-5", "16c0", "05e1", "bristolbraille.co.uk", "Canute 720"); // the other
            var ports = new LinuxCanutePorts(root, "/dev", Path.Combine(root, "proc"), _ => null);

            Assert.Equal(new[] { "/dev/ttyACM0" }, ports.FindPorts());
            Assert.True(ports.MayOpen("/dev/ttyACM0"));
            Assert.False(ports.MayOpen("/dev/ttyACM1"));
            Assert.False(ports.MayOpen("/dev/ttyACM2"));
            Assert.False(ports.MayOpen("/dev/ttyACM3"));
            Assert.False(ports.MayOpen("/dev/ttyACM4"));
            Assert.False(ports.MayOpen("/dev/ttyS0"));
        }

        [Fact]
        public void Ports_TheOverrideIsTheOnlyPortAllowed()
        {
            var ports = new LinuxCanutePorts("/nonexistent", "/dev", "/nonexistent",
                name => name == LinuxCanutePorts.PortOverrideVariable ? "/dev/pts/7" : null);
            Assert.Equal(new[] { "/dev/pts/7" }, ports.FindPorts());
            Assert.True(ports.MayOpen("/dev/pts/7"));
            Assert.False(ports.MayOpen("/dev/ttyACM0"));
        }

        [Fact]
        public void Ports_ExplainAClaimedCanute_WhenBrlttyIsRunning()
        {
            if (!OperatingSystem.IsLinux()) return;
            string root = TestTemp.NewDir("att-canute-claimed-");
            // The USB device is there but has no tty: BRLTTY took it through libusb.
            string device = Directory.CreateDirectory(Path.Combine(root, "devices", "usb1", "1-1")).FullName;
            File.WriteAllText(Path.Combine(device, "idVendor"), "16c0\n");
            File.WriteAllText(Path.Combine(device, "idProduct"), "05e1\n");
            File.WriteAllText(Path.Combine(device, "manufacturer"), "bristolbraille.co.uk\n");
            File.WriteAllText(Path.Combine(device, "product"), "Canute 360\n");
            string bus = Directory.CreateDirectory(Path.Combine(root, "bus", "usb", "devices")).FullName;
            Directory.CreateSymbolicLink(Path.Combine(bus, "1-1"), Path.GetRelativePath(bus, device));
            string proc = Directory.CreateDirectory(Path.Combine(root, "proc", "4242")).FullName;
            File.WriteAllText(Path.Combine(proc, "comm"), "brltty\n");

            var ports = new LinuxCanutePorts(root, "/dev", Path.Combine(root, "proc"), _ => null);
            Assert.Empty(ports.FindPorts());
            Assert.True(ports.IsCanuteUsbDevicePresent());
            Assert.Contains("BRLTTY has probably claimed it", ports.ExplainMissingPort());
        }

        // ── The driver against the virtual Canute ─────────────────────────────

        /// <summary>Timings a hundred times shorter than BRLTTY's, so a test takes moments.</summary>
        private static readonly CanuteTimings Fast = new()
        {
            ProbeResponseTimeout = TimeSpan.FromMilliseconds(300),
            CommandResponseTimeout = TimeSpan.FromMilliseconds(400),
            KeysPollInterval = TimeSpan.FromMilliseconds(5),
            MotorsPollInterval = TimeSpan.FromMilliseconds(10),
            RowUpdateTime = TimeSpan.FromMilliseconds(12),
            CellsResetTime = TimeSpan.FromMilliseconds(40),
            UpdateRetryDelay = TimeSpan.FromMilliseconds(50),
        };

        private sealed class Rig : IDisposable
        {
            public VirtualCanute Canute { get; }
            public VirtualCanuteTransport Transport { get; }
            public CanuteTactileDriver Driver { get; }

            public Rig(VirtualCanute? canute = null, TimeSpan? replyDelay = null, CanuteTimings? timings = null,
                       string port = "virtual-canute")
            {
                Canute = canute ?? new VirtualCanute(rowUpdateTime: TimeSpan.FromMilliseconds(30),
                                                    cellsResetTime: TimeSpan.FromMilliseconds(60));
                Transport = new VirtualCanuteTransport(Canute) { ReplyDelay = replyDelay ?? TimeSpan.Zero };
                Driver = new CanuteTactileDriver(_ => Transport, Override(port), timings ?? Fast,
                                                 NullLogger.Instance);
            }

            public void Dispose() => Driver.Dispose();
        }

        private static LinuxCanutePorts Override(string port) =>
            new("/nonexistent", "/dev", "/nonexistent", name => name == LinuxCanutePorts.PortOverrideVariable ? port : null);

        [Fact]
        public async Task Driver_ProbesAsBrlttyDoes_AndTakesItsSizeFromTheDevice()
        {
            using var rig = new Rig(new VirtualCanute(columns: 40, rows: 9));
            await rig.Driver.ConnectAsync();

            Assert.True(rig.Driver.IsConnected);
            Assert.Equal("Canute 360", rig.Driver.DeviceName);
            Assert.Equal(80, rig.Driver.DisplayWidth);   // 40 cells, two pins each
            Assert.Equal(24, rig.Driver.DisplayHeight);  // lines 1 to 8, three pins each
            Assert.Equal(40, rig.Driver.BrailleCellCount); // line 9
            Assert.Equal("VIRTUAL1", rig.Driver.FirmwareVersion);
            Assert.Equal(new byte[] { 0x00, 0x01, 0x03, 0x0B, 0x0D },
                rig.Canute.Received.Take(5).Select(p => p.Command));
            Assert.Empty(rig.Canute.Problems);
        }

        [Fact]
        public async Task Driver_DrawsTheChartOnLinesOneToEight_AndTheStripOnLineNine()
        {
            using var rig = new Rig();
            await rig.Driver.ConnectAsync();
            var canvas = SampleChart(80, 24);
            await rig.Driver.RenderViewportAsync(canvas, 0, 0);
            await rig.Driver.RenderBrailleTextAsync("BTC 43,210.5 up 2%");

            byte[] strip = new byte[40];
            DotPadBraille.TranslateGrade1("BTC 43,210.5 up 2%").Select(DotPadBraille.ToIso).Take(40).ToArray().CopyTo(strip, 0);
            await WaitUntil(() => Matches(rig.Canute, canvas) && rig.Canute.TextCells.SequenceEqual(strip));

            // By hand, in ISO order (dot n in bit n-1): d is dots 1 4 5, o is 1 3 5, g is 1 2 4 5.
            await rig.Driver.RenderBrailleTextAsync("dog");
            await WaitUntil(() => rig.Canute.TextCells[0] != strip[0]);
            Assert.Equal(new byte[] { 0b011001, 0b010101, 0b011011, 0 }, rig.Canute.TextCells[..4]);
            Assert.StartsWith("line 9: \u2819\u2815\u281B\u2800", rig.Canute.RenderBraille().Split('\n')[8]);
            Assert.Empty(rig.Canute.Problems);
        }

        [Fact]
        public async Task NoRowIsSentWhileThePinsAreMoving()
        {
            // Chart A, then chart B over it: every row of B replaces a row of A, so each
            // one sets the motors going and the next must wait for them.
            using var rig = new Rig();
            await rig.Driver.ConnectAsync();
            await rig.Driver.RenderViewportAsync(SampleChart(80, 24), 0, 0);
            await WaitUntil(() => Matches(rig.Canute, SampleChart(80, 24)));
            var b = SampleChart(80, 24, flip: true);
            await rig.Driver.RenderViewportAsync(b, 0, 0);
            await WaitUntil(() => Matches(rig.Canute, b));

            Assert.Empty(rig.Canute.Problems);
            // It asked whether the pins had stopped while it waited (the probe's one ask is the fifth packet).
            Assert.Contains(rig.Canute.Received.Skip(5), p => p.Command == CanuteProtocol.DeviceStatus && p.CrcOk);
        }

        [Fact]
        public async Task OneCommandAtATime_EvenWhenTheDeviceIsSlowToAnswer()
        {
            using var rig = new Rig(replyDelay: TimeSpan.FromMilliseconds(15));
            await rig.Driver.ConnectAsync();
            var canvas = SampleChart(80, 24);
            await rig.Driver.RenderViewportAsync(canvas, 0, 0);
            await rig.Driver.RenderBrailleTextAsync("ETH");
            await WaitUntil(() => Matches(rig.Canute, canvas));
            await Task.Delay(100); // some key polls while idle too

            Assert.Equal(0, rig.Transport.CommandsSentBeforeAnswer);
            Assert.Empty(rig.Canute.Problems);
        }

        [Fact]
        public async Task OnlyChangedRowsAreSent()
        {
            using var rig = new Rig();
            await rig.Driver.ConnectAsync();
            var canvas = SampleChart(80, 24);
            await rig.Driver.RenderViewportAsync(canvas, 0, 0);
            await WaitUntil(() => Matches(rig.Canute, canvas));
            int rowsBefore = RowsSent(rig.Canute);

            var changed = (bool[,])canvas.Clone();
            changed[5, 22] = !changed[5, 22]; // line 8 only
            await rig.Driver.RenderViewportAsync(changed, 0, 0);
            await WaitUntil(() => Matches(rig.Canute, changed));
            await Task.Delay(60);

            var after = rig.Canute.Received.Where(p => p.Command == CanuteProtocol.SendRow).Skip(rowsBefore).ToList();
            Assert.Equal(new[] { 7 }, after.Select(p => (int)p.Bytes[1]));
        }

        [Fact]
        public async Task TheNewestChartWins_WhenOneIsDrawnWhileAnotherIsGoingOut()
        {
            using var rig = new Rig(new VirtualCanute(rowUpdateTime: TimeSpan.FromMilliseconds(40)));
            await rig.Driver.ConnectAsync();
            await rig.Driver.RenderViewportAsync(SampleChart(80, 24), 0, 0);
            await WaitUntil(() => Matches(rig.Canute, SampleChart(80, 24)));
            await rig.Driver.RenderViewportAsync(SampleChart(80, 24, flip: true), 0, 0);
            await Task.Delay(30);
            var last = SampleChart(80, 24, shift: 7);
            await rig.Driver.RenderViewportAsync(last, 0, 0);
            await WaitUntil(() => Matches(rig.Canute, last));
            Assert.Empty(rig.Canute.Problems);
        }

        [Fact]
        public async Task AFailedRow_IsSentAgainAfterTheRetryDelay()
        {
            using var rig = new Rig();
            await rig.Driver.ConnectAsync();
            rig.Canute.FailRowsWith = 1;
            var canvas = SampleChart(80, 24);
            for (int x = 0; x < 80; x += 2) canvas[x, 0] = true; // line 1 has pins, so its loss would show
            await rig.Driver.RenderViewportAsync(canvas, 0, 0);

            // The device refuses line 1 every time: the driver must keep sending line 1
            // (not move on to line 2) and wait the retry delay (50 ms) between tries.
            int LineOneTries() => rig.Canute.Received.Count(p => p.Command == CanuteProtocol.SendRow && p.Bytes[1] == 0);
            await WaitUntil(() => LineOneTries() >= 1);
            var firstTry = DateTime.UtcNow;
            await WaitUntil(() => LineOneTries() >= 3);
            var elapsed = DateTime.UtcNow - firstTry;
            Assert.True(elapsed >= TimeSpan.FromMilliseconds(80), $"three tries in {elapsed.TotalMilliseconds:0} ms: no retry delay");
            Assert.All(rig.Canute.Received.Where(p => p.Command == CanuteProtocol.SendRow),
                p => Assert.Equal(0, p.Bytes[1])); // nothing else was sent meanwhile
            // ... and the row alone: no reset (which would also bring it back, in 14 seconds).
            Assert.DoesNotContain(rig.Canute.Received, p => p.Command == CanuteProtocol.ResetCells);

            rig.Canute.FailRowsWith = 0;
            await WaitUntil(() => Matches(rig.Canute, canvas));
            Assert.DoesNotContain(rig.Canute.Received, p => p.Command == CanuteProtocol.ResetCells);
        }

        [Fact]
        public async Task Keys_AreReportedWhenLetGo_AsTheTerminalsKeys()
        {
            using var rig = new Rig();
            var keys = new List<TactileKeyEvent>();
            rig.Driver.KeyPressed += (_, e) => { lock (keys) keys.Add(e); };
            await rig.Driver.ConnectAsync();

            rig.Canute.PressKeys(CanuteProtocol.KeyBack);
            await Task.Delay(60);
            lock (keys) Assert.Empty(keys); // still held
            rig.Canute.ReleaseKeys();
            await WaitUntil(() => { lock (keys) return keys.Count == 1; });

            foreach (int key in new[] { CanuteProtocol.KeyForward, 1, 2, 3, 4, CanuteProtocol.KeyHelp })
            {
                rig.Canute.PressKeys(key);
                await WaitUntil(() => rig.Canute.Received.Count(p => p.Command == CanuteProtocol.PressedKeys) > 0);
                await Task.Delay(30);
                rig.Canute.ReleaseKeys();
                int expected;
                lock (keys) expected = keys.Count + 1;
                await WaitUntil(() => { lock (keys) return keys.Count == expected; });
            }

            lock (keys)
            {
                Assert.Equal(new[] { TactileKey.PanLeft, TactileKey.PanRight, TactileKey.Function1, TactileKey.Function2,
                                     TactileKey.Function3, TactileKey.Function4, TactileKey.Other },
                    keys.Select(k => k.Key));
                Assert.Equal(new[] { "Back", "Forward", "Line1", "Line2", "Line3", "Line4", "Help" }, keys.Select(k => k.RawCode));
            }
        }

        [Fact]
        public async Task TheRefreshKey_ResetsEveryCellAndDrawsEverythingAgain()
        {
            using var rig = new Rig();
            var keys = new List<TactileKeyEvent>();
            rig.Driver.KeyPressed += (_, e) => keys.Add(e);
            await rig.Driver.ConnectAsync();
            var canvas = SampleChart(80, 24);
            await rig.Driver.RenderViewportAsync(canvas, 0, 0);
            await WaitUntil(() => Matches(rig.Canute, canvas));

            // Held until the driver has polled the keys at least once since the press: a fixed 30 ms
            // was missed whenever the driver's loop stalled longer than that (CI, 2027-01-01).
            int pollsBefore = rig.Canute.Received.Count(p => p.Command == CanuteProtocol.PressedKeys);
            rig.Canute.PressKeys(CanuteProtocol.KeyRefresh);
            await WaitUntil(() => rig.Canute.Received.Count(p => p.Command == CanuteProtocol.PressedKeys) > pollsBefore);
            await Task.Delay(30);
            rig.Canute.ReleaseKeys();
            await WaitUntil(() => rig.Canute.Received.Any(p => p.Command == CanuteProtocol.ResetCells));
            await WaitUntil(() => Matches(rig.Canute, canvas)); // drawn again after the reset blanked it
            Assert.Empty(keys); // the driver's own key, not the terminal's
            Assert.Empty(rig.Canute.Problems);
        }

        [Fact]
        public async Task ASerialDeviceThatIsNotACanute_IsLetGo()
        {
            var canute = new VirtualCanute { Answers = false };
            using var rig = new Rig(canute, port: "silent-port");
            await rig.Driver.ConnectAsync();
            Assert.False(rig.Driver.IsConnected);

            // The port was given back: a second driver may open it.
            canute.Answers = true;
            using var again = new Rig(canute, port: "silent-port");
            await again.Driver.ConnectAsync();
            Assert.True(again.Driver.IsConnected);
        }

        [Fact]
        public async Task Unplugging_RaisesDisconnected()
        {
            using var rig = new Rig();
            var events = new List<TactileConnectionEvent>();
            rig.Driver.ConnectionChanged += (_, e) => { lock (events) events.Add(e); };
            await rig.Driver.ConnectAsync();
            rig.Transport.Unplug();
            await WaitUntil(() => !rig.Driver.IsConnected);
            await WaitUntil(() => { lock (events) return events.Count == 2; });
            lock (events)
            {
                Assert.True(events[0].Connected);
                Assert.False(events[1].Connected);
                Assert.Equal("Canute 360", events[1].DeviceName);
            }
        }

        [Fact]
        public async Task APortIsHeldByOneDriverAtATime()
        {
            using var first = new Rig(port: "shared-canute-port");
            await first.Driver.ConnectAsync();
            using var second = new Rig(port: "shared-canute-port");
            await second.Driver.ConnectAsync();
            Assert.True(first.Driver.IsConnected);
            Assert.False(second.Driver.IsConnected);
            await first.Driver.DisconnectAsync();
            await second.Driver.ConnectAsync();
            Assert.True(second.Driver.IsConnected);
        }

        // ── Whichever display is plugged in ───────────────────────────────────

        private sealed class FakeDisplay : ITactileDriver
        {
            private readonly bool _present;
            public FakeDisplay(string name, bool present, bool available = true) { DeviceName = name; _present = present; IsAvailable = available; }
            public bool IsAvailable { get; }
            public bool IsConnected { get; private set; }
            public string DeviceName { get; }
            public int DisplayWidth => IsConnected ? 60 : 0;
            public int DisplayHeight => IsConnected ? 40 : 0;
            public int BrailleCellCount => IsConnected ? 20 : 0;
            public int ConnectCalls { get; private set; }
            public List<string> Strip { get; } = new();
            public event EventHandler<TactileKeyEvent>? KeyPressed;
            public event EventHandler<TactileConnectionEvent>? ConnectionChanged;
            public Task ConnectAsync()
            {
                ConnectCalls++;
                if (_present) { IsConnected = true; ConnectionChanged?.Invoke(this, new(true, DeviceName)); }
                return Task.CompletedTask;
            }
            public Task DisconnectAsync() { IsConnected = false; return Task.CompletedTask; }
            public void Unplug() { IsConnected = false; ConnectionChanged?.Invoke(this, new(false, DeviceName)); }
            public void Press(TactileKey key) => KeyPressed?.Invoke(this, new(key));
            public Task RenderViewportAsync(bool[,] virtualCanvas, int startX, int startY) => Task.CompletedTask;
            public Task RenderBrailleTextAsync(string text) { Strip.Add(text); return Task.CompletedTask; }
        }

        [Fact]
        public async Task TheFirstDisplayThatAnswers_IsTheOneUsed()
        {
            var dotPad = new FakeDisplay("Dot Pad", present: false);
            var canute = new FakeDisplay("Canute 360", present: true);
            var any = new FirstConnectedTactileDriver(new ITactileDriver[] { dotPad, canute });
            var events = new List<string>();
            var keys = new List<TactileKey>();
            any.ConnectionChanged += (_, e) => events.Add($"{e.DeviceName} {(e.Connected ? "on" : "off")}");
            any.KeyPressed += (_, e) => keys.Add(e.Key);

            Assert.False(any.IsConnected);
            Assert.Equal(0, any.DisplayWidth);
            await any.ConnectAsync();

            Assert.True(any.IsConnected);
            Assert.Equal("Canute 360", any.DeviceName);
            Assert.Equal(60, any.DisplayWidth);
            Assert.Equal(new[] { "Canute 360 on" }, events);
            await any.RenderBrailleTextAsync("hello");
            Assert.Equal(new[] { "hello" }, canute.Strip);
            Assert.Empty(dotPad.Strip);

            dotPad.Press(TactileKey.PanLeft); // not the display in use
            canute.Press(TactileKey.PanRight);
            Assert.Equal(new[] { TactileKey.PanRight }, keys);

            canute.Unplug();
            Assert.False(any.IsConnected);
            Assert.Equal(new[] { "Canute 360 on", "Canute 360 off" }, events);
            await any.ConnectAsync(); // tries them all again
            Assert.Equal(2, dotPad.ConnectCalls);
        }

        [Fact]
        public async Task AnUnavailableDriverIsSkipped_AndNoneAvailableMeansNotAvailable()
        {
            var off = new FakeDisplay("Dot Pad", present: true, available: false);
            var on = new FakeDisplay("Canute 360", present: true);
            var any = new FirstConnectedTactileDriver(new ITactileDriver[] { off, on });
            Assert.True(any.IsAvailable);
            await any.ConnectAsync();
            Assert.Equal(0, off.ConnectCalls);
            Assert.Equal("Canute 360", any.DeviceName);

            Assert.False(new FirstConnectedTactileDriver(new ITactileDriver[] { off }).IsAvailable);
        }

        // ── The terminal, end to end ──────────────────────────────────────────

        [Fact]
        public async Task TheTerminal_FindsTheCanuteBehindTheDotPad_DrawsOnIt_AndItsKeysPan()
        {
            // As the Linux app is wired: the Dot Pad driver first (it finds no Dot Pad
            // here), then the Canute.
            var canute = new VirtualCanute(rowUpdateTime: TimeSpan.FromMilliseconds(20), cellsResetTime: TimeSpan.FromMilliseconds(40));
            var transport = new VirtualCanuteTransport(canute);
            var noDotPad = new SerialDotPadNative(_ => throw new IOException("no port"),
                new LinuxDotPadPorts("/nonexistent", "/dev", "/nonexistent", _ => null));
            var any = new FirstConnectedTactileDriver(new ITactileDriver[]
            {
                new DotpadTactileDriver(noDotPad, NullLogger<DotpadTactileDriver>.Instance),
                new CanuteTactileDriver(_ => transport, Override("terminal-canute"), Fast, NullLogger.Instance),
            });

            var settings = Substitute.For<ISettingsManager>();
            settings.GetSetting(TactileCanvasCoordinator.BrailleEnabledKey, Arg.Any<JToken?>()).Returns(JToken.FromObject(true));
            var store = Substitute.For<IWorkspaceStore>();
            var stream = new BehaviorSubject<WorkspaceState>(WorkspaceState.Initial);
            store.StateStream.Returns(stream);
            store.State.Returns(_ => stream.Value);
            var spoken = new List<string>();
            var speech = Substitute.For<ISpeechFeedbackRouter>();
            speech.When(s => s.Speak(Arg.Any<string>(), Arg.Any<bool>(), Arg.Any<SpeechChannel>()))
                  .Do(c => { lock (spoken) spoken.Add(c.ArgAt<string>(0)); });
            var dispatcher = Substitute.For<ICommandDispatcher>();

            using var coord = new TactileCanvasCoordinator(any, store, speech, dispatcher, settings, new SpyEventBus(),
                NullLogger<TactileCanvasCoordinator>.Instance);

            await WaitUntil(() => any.IsConnected);
            await WaitUntil(() => { lock (spoken) return spoken.Contains("Canute 360 connected."); });
            Assert.Equal(80, any.DisplayWidth);
            Assert.Equal(40, any.BrailleCellCount);

            // With no chart open the terminal still writes its strip message on line 9.
            await WaitUntil(() => canute.TextCells.Any(c => c != 0));

            canute.PressKeys(CanuteProtocol.KeyBack);
            await Task.Delay(30);
            canute.ReleaseKeys();
            await WaitUntil(() => dispatcher.ReceivedCalls().Any());
            dispatcher.Received(1).Dispatch(SystemCommand.PanLeft);

            canute.PressKeys(CanuteProtocol.KeyForward);
            await Task.Delay(30);
            canute.ReleaseKeys();
            await WaitUntil(() => dispatcher.ReceivedCalls().Count() >= 2);
            dispatcher.Received(1).Dispatch(SystemCommand.PanRight);

            Assert.Empty(canute.Problems);
            any.Dispose();
        }

        // ── Helpers ───────────────────────────────────────────────────────────

        private static int RowsSent(VirtualCanute canute) => canute.Received.Count(p => p.Command == CanuteProtocol.SendRow);

        /// <summary>A rising line with a dip over a baseline; flip turns it upside down, shift moves it right.</summary>
        private static bool[,] SampleChart(int width, int height, bool flip = false, int shift = 0)
        {
            var canvas = new bool[width, height];
            for (int x = 0; x < width; x++)
            {
                double t = ((x + shift) % width) / (double)(width - 1);
                double value = 0.15 + 0.7 * t - 0.25 * Math.Exp(-Math.Pow((t - 0.55) / 0.08, 2));
                int y = (int)Math.Round((height - 2) * (1 - value));
                if (flip) y = height - 2 - y;
                canvas[x, Math.Clamp(y, 0, height - 1)] = true;
                canvas[x, height - 1] = true;
            }
            return canvas;
        }

        private static bool Matches(VirtualCanute canute, bool[,] canvas)
        {
            for (int y = 0; y < canvas.GetLength(1); y++)
                for (int x = 0; x < canvas.GetLength(0); x++)
                    if (canvas[x, y] != canute.IsPinUp(x, y)) return false;
            return true;
        }

        private static async Task WaitUntil(Func<bool> condition, TimeSpan? timeout = null)
        {
            var deadline = DateTime.UtcNow + (timeout ?? TimeSpan.FromSeconds(15));
            while (!condition())
            {
                if (DateTime.UtcNow > deadline) throw new TimeoutException("The condition never came true.");
                await Task.Delay(10);
            }
        }

        private static void MakeAcm(string root, string tty, string usbDevice, string vendor, string product,
                                    string manufacturerString, string productString)
        {
            // Real layout: class/tty/ttyACMn -> devices/.../<dev>/<dev>:1.0/tty/ttyACMn, and that
            // directory's "device" -> ../.. (the USB interface, under the USB device).
            string deviceDir = Directory.CreateDirectory(Path.Combine(root, "devices", "usb1", usbDevice)).FullName;
            File.WriteAllText(Path.Combine(deviceDir, "idVendor"), vendor + "\n");
            File.WriteAllText(Path.Combine(deviceDir, "idProduct"), product + "\n");
            File.WriteAllText(Path.Combine(deviceDir, "manufacturer"), manufacturerString + "\n");
            File.WriteAllText(Path.Combine(deviceDir, "product"), productString + "\n");
            string interfaceDir = Directory.CreateDirectory(Path.Combine(deviceDir, $"{usbDevice}:1.0")).FullName;
            File.WriteAllText(Path.Combine(interfaceDir, "bInterfaceNumber"), "00\n");
            string ttyDir = Directory.CreateDirectory(Path.Combine(interfaceDir, "tty", tty)).FullName;
            Directory.CreateSymbolicLink(Path.Combine(ttyDir, "device"), Path.Combine("..", ".."));

            string ttyClass = Directory.CreateDirectory(Path.Combine(root, "class", "tty")).FullName;
            Directory.CreateSymbolicLink(Path.Combine(ttyClass, tty), Path.GetRelativePath(ttyClass, ttyDir));
        }
    }
}
