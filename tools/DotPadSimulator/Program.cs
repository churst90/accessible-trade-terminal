using System.Runtime.InteropServices;
using AccessibleTrader.Core.Services.Accessibility;
using AccessibleTrader.Core.Services.Accessibility.Canute;
using AccessibleTrader.Core.Services.Accessibility.Dotpad;
using AccessibleTrader.Core.Services.Accessibility.Dotpad.Serial;
using Microsoft.Extensions.Logging.Abstractions;

namespace AccessibleTrader.Tools.DotPadSimulator
{
    /// <summary>
    /// A virtual Dot Pad (a 30 by 10 cell graphic area and a 20 cell strip, the
    /// size of a second generation Dot Pad) that speaks BRLTTY's Dot Pad
    /// protocol, for trying the serial driver with no device.
    ///
    ///   DotPadSimulator            Make a pseudo-terminal that acts as a Dot Pad.
    ///                              Start the app with ATT_DOTPAD_PORT set to the path
    ///                              it prints, press F4 there, and each frame the app
    ///                              draws is printed here. Type a key name (pan-left,
    ///                              pan-right, f1 to f4) and Enter to press that key.
    ///   DotPadSimulator --demo     Draw a sample chart through the real driver, in
    ///                              this process, and print it.
    ///   DotPadSimulator --self-test  The same through a pseudo-terminal and .NET's
    ///                              serial port, the path the app takes. Exit code 0
    ///                              when the pins came out as drawn.
    ///
    /// Each frame is printed three ways: a sentence per pin row (for a screen
    /// reader), the cells as Unicode braille (for a braille display), and a grid
    /// of '#' and '.' pins. --pins-only, --braille-only and --words-only pick one.
    ///
    /// --device canute makes it a virtual Canute 360 instead (40 cells by 9 lines,
    /// BRLTTY's Canute protocol; the app looks for it on ATT_CANUTE_PORT). Its pins
    /// take as long as a real Canute's: a line that replaces another takes about
    /// 1.2 seconds, so a whole new chart takes about ten. Its keys are back,
    /// forward, line1 to line9, help, menu and refresh.
    /// </summary>
    internal static class Program
    {
        private enum Output { All, Words, Braille, Pins }

        private static int Main(string[] args)
        {
            var output = args.Contains("--words-only") ? Output.Words
                       : args.Contains("--braille-only") ? Output.Braille
                       : args.Contains("--pins-only") ? Output.Pins
                       : Output.All;
            int deviceAt = Array.IndexOf(args, "--device");
            string device = deviceAt >= 0 && deviceAt + 1 < args.Length ? args[deviceAt + 1].ToLowerInvariant() : "dotpad";
            if (device is not ("dotpad" or "canute"))
            {
                Console.Error.WriteLine($"No device called '{device}'. Try --device dotpad or --device canute.");
                return 2;
            }
            bool canute = device == "canute";
            try
            {
                if (args.Contains("--demo")) return canute ? CanuteDemo(output) : Demo(output);
                if (!OperatingSystem.IsLinux())
                {
                    Console.Error.WriteLine("The pseudo-terminal modes need Linux. --demo works anywhere.");
                    return 2;
                }
                if (args.Contains("--self-test")) return canute ? CanuteSelfTest(output) : SelfTest(output);
                return canute ? CanuteServe(output) : Serve(output);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"DotPadSimulator: {ex.Message}");
                return 1;
            }
        }

        // ── --demo ────────────────────────────────────────────────────────────

        private static int Demo(Output output)
        {
            var pad = new VirtualDotPad();
            string port = "virtual";
            var ports = new LinuxDotPadPorts("/nonexistent", "/dev", "/nonexistent",
                name => name == LinuxDotPadPorts.PortOverrideVariable ? port : null);
            using var native = new SerialDotPadNative(_ => new VirtualDotPadTransport(pad), ports);
            return DrawAndCheck(native, pad, output);
        }

        // ── --self-test ───────────────────────────────────────────────────────

        private static int SelfTest(Output output)
        {
            using var pty = PseudoTerminal.Open();
            var pad = new VirtualDotPad();
            using var serve = new CancellationTokenSource();
            var server = Task.Run(() => pty.Serve(pad.Receive, serve.Token));

            Environment.SetEnvironmentVariable(LinuxDotPadPorts.PortOverrideVariable, pty.SlavePath);
            using var native = new SerialDotPadNative(); // the app's own constructor: real serial port
            int result = DrawAndCheck(native, pad, output);
            serve.Cancel();
            return result;
        }

        private static int DrawAndCheck(IDotPadNative native, VirtualDotPad pad, Output output) =>
            DrawAndCheck(new DotpadTactileDriver(native, NullLogger<DotpadTactileDriver>.Instance),
                canvas => Matches(pad, canvas), () => pad.Problems, () => Print(pad, output));

        private static int DrawAndCheck(ITactileDriver driver, Func<bool[,], bool> matches,
                                        Func<IReadOnlyList<string>> problems, Action print,
                                        Func<bool>? stripShown = null)
        {
            stripShown ??= () => true;
            driver.ConnectAsync().GetAwaiter().GetResult();
            if (!driver.IsConnected)
            {
                Console.Error.WriteLine("The driver did not connect to the virtual display.");
                return 1;
            }
            Console.WriteLine($"Connected: {driver.DeviceName}, {driver.DisplayWidth} by {driver.DisplayHeight} pins, {driver.BrailleCellCount} strip cells.");

            var canvas = SampleChart(driver.DisplayWidth, driver.DisplayHeight);
            driver.RenderViewportAsync(canvas, 0, 0).GetAwaiter().GetResult();
            driver.RenderBrailleTextAsync("BTC 43,210.5 up 2%").GetAwaiter().GetResult();
            // A Canute moves its pins a line at a time, about a second each, with the strip last.
            SpinWait.SpinUntil(() => matches(canvas) && stripShown(), TimeSpan.FromSeconds(30));

            print();
            bool drawn = matches(canvas), strip = stripShown();
            bool ok = drawn && strip && problems().Count == 0;
            foreach (var problem in problems()) Console.WriteLine($"Problem: {problem}");
            Console.WriteLine(ok ? "Every pin came out as drawn, and every packet was well formed."
                            : !drawn ? "The pins do not match the drawing."
                            : !strip ? "The braille text never reached the strip."
                            : "Some packets were not well formed.");
            return ok ? 0 : 1;
        }

        /// <summary>A rising line with a dip, over a baseline: a small price chart.</summary>
        private static bool[,] SampleChart(int width, int height)
        {
            var canvas = new bool[width, height];
            for (int x = 0; x < width; x++)
            {
                double t = x / (double)(width - 1);
                double value = 0.15 + 0.7 * t - 0.25 * Math.Exp(-Math.Pow((t - 0.55) / 0.08, 2));
                int y = (int)Math.Round((height - 2) * (1 - value));
                canvas[x, Math.Clamp(y, 0, height - 1)] = true;
                canvas[x, height - 1] = true;
            }
            return canvas;
        }

        private static bool Matches(VirtualDotPad pad, bool[,] canvas)
        {
            for (int y = 0; y < canvas.GetLength(1); y++)
                for (int x = 0; x < canvas.GetLength(0); x++)
                    if (canvas[x, y] != pad.IsPinUp(x, y)) return false;
            return true;
        }

        private static void Print(VirtualDotPad pad, Output output)
        {
            if (output is Output.All or Output.Words) Console.Write(pad.DescribePins());
            if (pad.Board.HasText && output is Output.All or Output.Words)
                Console.WriteLine($"Strip, as braille: {DotPadBraille.ToUnicode(pad.TextCells).TrimEnd('⠀')}");
            if (output is Output.All or Output.Braille) Console.Write(pad.RenderBraille());
            if (output is Output.All or Output.Pins) Console.Write(pad.RenderPins());
        }

        // ── a Canute 360 ──────────────────────────────────────────────────────

        private static int CanuteDemo(Output output)
        {
            var canute = new VirtualCanute();
            var ports = new LinuxCanutePorts("/nonexistent", "/dev", "/nonexistent",
                name => name == LinuxCanutePorts.PortOverrideVariable ? "virtual" : null);
            using var driver = new CanuteTactileDriver(_ => new VirtualCanuteTransport(canute), ports,
                CanuteTimings.Brltty, NullLogger.Instance);
            return CanuteDrawAndCheck(driver, canute, output);
        }

        private static int CanuteSelfTest(Output output)
        {
            using var pty = PseudoTerminal.Open();
            var canute = new VirtualCanute();
            using var serve = new CancellationTokenSource();
            var server = Task.Run(() => pty.Serve(canute.Receive, serve.Token));

            Environment.SetEnvironmentVariable(LinuxCanutePorts.PortOverrideVariable, pty.SlavePath);
            // The app's own constructor: .NET's serial port, BRLTTY's timings.
            using var driver = new CanuteTactileDriver(NullLogger<CanuteTactileDriver>.Instance);
            int result = CanuteDrawAndCheck(driver, canute, output);
            serve.Cancel();
            return result;
        }

        private static int CanuteDrawAndCheck(CanuteTactileDriver driver, VirtualCanute canute, Output output) =>
            DrawAndCheck(driver, canvas => Matches(canute, canvas), () => canute.Problems, () => Print(canute, output),
                stripShown: () => canute.TextCells.Any(cell => cell != 0));

        private static bool Matches(VirtualCanute canute, bool[,] canvas)
        {
            for (int y = 0; y < canvas.GetLength(1); y++)
                for (int x = 0; x < canvas.GetLength(0); x++)
                    if (canvas[x, y] != canute.IsPinUp(x, y)) return false;
            return true;
        }

        private static void Print(VirtualCanute canute, Output output)
        {
            if (output is Output.All or Output.Words)
            {
                Console.Write(canute.DescribePins());
                Console.WriteLine($"Line {canute.RowCount}, as braille: {new string(canute.TextCells.Select(c => (char)(0x2800 + c)).ToArray()).TrimEnd('⠀')}");
            }
            if (output is Output.All or Output.Braille) Console.Write(canute.RenderBraille());
            if (output is Output.All or Output.Pins) Console.Write(canute.RenderPins());
        }

        private static int CanuteServe(Output output)
        {
            using var pty = PseudoTerminal.Open();
            var canute = new VirtualCanute();
            Console.WriteLine($"A virtual Canute 360 is on {pty.SlavePath}.");
            Console.WriteLine($"Start the app with {LinuxCanutePorts.PortOverrideVariable}={pty.SlavePath} and press F4 in a chart.");
            Console.WriteLine("Its pins take as long as a real Canute's: about 1.2 seconds a line, about ten seconds for a new chart.");
            Console.WriteLine("Type back, forward, line1 to line9, help, menu or refresh and Enter to press a key; q and Enter to quit.");

            // Print once the app has stopped drawing for two seconds: lines come 1.2 seconds apart.
            using var settled = new Timer(_ => Print(canute, output));
            canute.RowDisplayed += _ => settled.Change(2000, Timeout.Infinite);

            using var stop = new CancellationTokenSource();
            var server = Task.Run(() => pty.Serve(canute.Receive, stop.Token));
            string? line;
            while ((line = Console.ReadLine()) != null)
            {
                string key = line.Trim().ToLowerInvariant();
                if (key is "q" or "quit") break;
                if (key == "") continue;
                int number = key switch
                {
                    "help" => CanuteProtocol.KeyHelp,
                    "refresh" => CanuteProtocol.KeyRefresh,
                    "back" => CanuteProtocol.KeyBack,
                    "menu" => CanuteProtocol.KeyMenu,
                    "forward" => CanuteProtocol.KeyForward,
                    _ when key.StartsWith("line") && int.TryParse(key[4..], out int n) && n is >= 1 and <= 9 => n,
                    _ => -1,
                };
                if (number < 0) { Console.WriteLine($"No key called '{key}'."); continue; }
                // The app asks for the pressed keys ten times a second and acts when one is let go.
                canute.PressKeys(number);
                Thread.Sleep(300);
                canute.ReleaseKeys();
                Console.WriteLine($"Pressed {key}.");
            }
            stop.Cancel();
            return 0;
        }

        // ── serve ─────────────────────────────────────────────────────────────

        private static int Serve(Output output)
        {
            using var pty = PseudoTerminal.Open();
            var pad = new VirtualDotPad();
            Console.WriteLine($"A virtual Dot Pad is on {pty.SlavePath}.");
            Console.WriteLine($"Start the app with {LinuxDotPadPorts.PortOverrideVariable}={pty.SlavePath} and press F4 in a chart.");
            Console.WriteLine("Type pan-left, pan-right, f1, f2, f3 or f4 and Enter to press a key; q and Enter to quit.");

            // Print once the app has stopped drawing for half a second: a frame is many lines.
            using var settled = new Timer(_ => Print(pad, output));
            pad.LineDisplayed += _ => settled.Change(500, Timeout.Infinite);

            using var stop = new CancellationTokenSource();
            var server = Task.Run(() => pty.Serve(pad.Receive, stop.Token));
            string? line;
            while ((line = Console.ReadLine()) != null)
            {
                string key = line.Trim().ToLowerInvariant();
                if (key is "q" or "quit") break;
                byte[]? press = key switch
                {
                    "pan-left" => pad.PressKeys(DotPadProtocol.NtfKeysPerkins, DotPadProtocol.PerkinsPanLeft),
                    "pan-right" => pad.PressKeys(DotPadProtocol.NtfKeysPerkins, DotPadProtocol.PerkinsPanRight),
                    "f1" => pad.PressKeys(DotPadProtocol.NtfKeysFunction, 0),
                    "f2" => pad.PressKeys(DotPadProtocol.NtfKeysFunction, 1),
                    "f3" => pad.PressKeys(DotPadProtocol.NtfKeysFunction, 2),
                    "f4" => pad.PressKeys(DotPadProtocol.NtfKeysFunction, 3),
                    "" => null,
                    _ => Array.Empty<byte>(),
                };
                if (press == null) continue;
                if (press.Length == 0) { Console.WriteLine($"No key called '{key}'."); continue; }
                pty.Write(press);
                Console.WriteLine($"Pressed {key}.");
            }
            stop.Cancel();
            return 0;
        }
    }

    /// <summary>A Linux pseudo-terminal: the app opens the slave as its serial port; we are the master.</summary>
    internal sealed class PseudoTerminal : IDisposable
    {
        private const int O_RDWR = 0x2;
        private const int O_NOCTTY = 0x100;
        private const int EINTR = 4;
        private const int EAGAIN = 11;
        private const int EIO = 5;

        private readonly int _master;
        private readonly int _slaveHold;
        public string SlavePath { get; }

        private PseudoTerminal(int master, int slaveHold, string slavePath)
        {
            _master = master; _slaveHold = slaveHold; SlavePath = slavePath;
        }

        public static PseudoTerminal Open()
        {
            int master = posix_openpt(O_RDWR | O_NOCTTY);
            if (master < 0) throw new IOException($"posix_openpt failed, errno {Marshal.GetLastPInvokeError()}.");
            if (grantpt(master) != 0 || unlockpt(master) != 0)
                throw new IOException($"Could not unlock the pseudo-terminal, errno {Marshal.GetLastPInvokeError()}.");
            var name = new byte[128];
            if (ptsname_r(master, name, name.Length) != 0) throw new IOException("ptsname_r failed.");
            string slavePath = System.Text.Encoding.ASCII.GetString(name, 0, Array.IndexOf(name, (byte)0));

            // Raw, so the line discipline passes 0x0A, 0x0D and every other byte through
            // untouched before the app's serial port opens it; and hold the slave open so
            // the master does not read EIO while the app has it closed.
            var stty = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("stty", $"-F {slavePath} raw -echo")
            { UseShellExecute = false, RedirectStandardError = true })!;
            stty.WaitForExit();
            if (stty.ExitCode != 0) throw new IOException($"stty could not set {slavePath} raw.");
            int hold = open(slavePath, O_RDWR | O_NOCTTY);
            return new PseudoTerminal(master, hold, slavePath);
        }

        /// <summary>What a virtual device answers to the bytes the app wrote.</summary>
        public delegate byte[] Device(ReadOnlySpan<byte> fromApp);

        public void Serve(Device device, CancellationToken stop)
        {
            var buffer = new byte[4096];
            while (!stop.IsCancellationRequested)
            {
                if (!WaitReadable(200)) continue;
                long n = read(_master, buffer, buffer.Length);
                if (n < 0)
                {
                    int errno = Marshal.GetLastPInvokeError();
                    if (errno is EINTR or EAGAIN or EIO) { Thread.Sleep(50); continue; }
                    throw new IOException($"Reading the pseudo-terminal failed, errno {errno}.");
                }
                if (n == 0) continue;
                Write(device(buffer.AsSpan(0, (int)n)));
            }
        }

        public void Write(byte[] bytes)
        {
            lock (this)
            {
                int done = 0;
                while (done < bytes.Length)
                {
                    long n = write(_master, bytes[done..], bytes.Length - done);
                    if (n < 0)
                    {
                        if (Marshal.GetLastPInvokeError() == EINTR) continue;
                        throw new IOException("Writing the pseudo-terminal failed.");
                    }
                    done += (int)n;
                }
            }
        }

        private bool WaitReadable(int milliseconds)
        {
            var fds = new PollFd[] { new() { fd = _master, events = 1 /* POLLIN */ } };
            return poll(fds, 1, milliseconds) > 0 && (fds[0].revents & 1) != 0;
        }

        public void Dispose()
        {
            if (_slaveHold >= 0) close(_slaveHold);
            close(_master);
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct PollFd { public int fd; public short events; public short revents; }

        [DllImport("libc", SetLastError = true)] private static extern int posix_openpt(int flags);
        [DllImport("libc", SetLastError = true)] private static extern int grantpt(int fd);
        [DllImport("libc", SetLastError = true)] private static extern int unlockpt(int fd);
        [DllImport("libc", SetLastError = true)] private static extern int ptsname_r(int fd, byte[] buffer, nint length);
        [DllImport("libc", SetLastError = true)] private static extern int open([MarshalAs(UnmanagedType.LPUTF8Str)] string path, int flags);
        [DllImport("libc", SetLastError = true)] private static extern long read(int fd, byte[] buffer, nint count);
        [DllImport("libc", SetLastError = true)] private static extern long write(int fd, byte[] buffer, nint count);
        [DllImport("libc", SetLastError = true)] private static extern int close(int fd);
        [DllImport("libc", SetLastError = true)] private static extern int poll([In, Out] PollFd[] fds, ulong count, int timeout);
    }
}
