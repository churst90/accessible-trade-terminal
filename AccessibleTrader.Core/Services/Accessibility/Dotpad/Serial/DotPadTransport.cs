using System.IO.Ports;

namespace AccessibleTrader.Core.Services.Accessibility.Dotpad.Serial
{
    /// <summary>
    /// The byte pipe the serial driver talks through: a real serial port, or the
    /// virtual Dot Pad in tests.
    /// </summary>
    public interface IDotPadTransport : IDisposable
    {
        void Write(byte[] bytes);

        /// <summary>
        /// Reads what has arrived, waiting a short while for something. Returns 0
        /// when nothing came in time. Throws IOException or ObjectDisposedException
        /// when the port has gone away (the device was unplugged or closed).
        /// </summary>
        int Read(byte[] buffer, int offset, int count);
    }

    /// <summary>
    /// A Dot Pad's USB serial port, set up as BRLTTY sets it: 115200 baud,
    /// 8 data bits, no parity, one stop bit.
    /// </summary>
    public sealed class SerialPortDotPadTransport : IDotPadTransport
    {
        public const int BaudRate = 115200;
        private readonly SerialPort _port;

        public SerialPortDotPadTransport(string portName)
        {
            _port = new SerialPort(portName, BaudRate, Parity.None, 8, StopBits.One)
            {
                Handshake = Handshake.None,
                ReadTimeout = 200,
                WriteTimeout = 2000,
            };
            _port.Open();
            try { _port.DiscardInBuffer(); } catch { /* nothing stale to drop */ }
        }

        public void Write(byte[] bytes) => _port.Write(bytes, 0, bytes.Length);

        public int Read(byte[] buffer, int offset, int count)
        {
            try { return _port.Read(buffer, offset, count); }
            catch (TimeoutException) { return 0; }
        }

        public void Dispose()
        {
            try { _port.Close(); } catch { /* already gone */ }
            _port.Dispose();
        }
    }

    /// <summary>
    /// Finds Dot Pad serial ports on Linux. BRLTTY identifies every Dot Pad by
    /// its USB chip, an FTDI FT2232 (vendor 0403, product 6010), on the chip's
    /// first interface; the kernel's ftdi_sio driver makes that a /dev/ttyUSB
    /// port. The same chip is in other gadgets (JTAG and serial adapters), so a
    /// match is only a candidate: the driver then asks it for its board
    /// information and gives up if no Dot Pad answers.
    ///
    /// Only matching ports are ever opened. The Windows path falls back to
    /// probing every COM port; here that would write to modems and other serial
    /// devices, so it does not.
    /// </summary>
    public sealed class LinuxDotPadPorts
    {
        public const string DotPadVendorId = "0403";
        public const string DotPadProductId = "6010";

        /// <summary>
        /// Set this to a port path to use that port and nothing else, skipping
        /// the USB check: for a Dot Pad behind an unusual adapter, or the virtual
        /// Dot Pad tool's pseudo-terminal.
        /// </summary>
        public const string PortOverrideVariable = "ATT_DOTPAD_PORT";

        private readonly string _sysfsRoot;
        private readonly string _devRoot;
        private readonly string _procRoot;
        private readonly Func<string, string?> _environment;

        public LinuxDotPadPorts(string sysfsRoot = "/sys", string devRoot = "/dev", string procRoot = "/proc",
                                Func<string, string?>? environment = null)
        {
            _sysfsRoot = sysfsRoot;
            _devRoot = devRoot;
            _procRoot = procRoot;
            _environment = environment ?? Environment.GetEnvironmentVariable;
        }

        public string? PortOverride
        {
            get
            {
                string? value = _environment(PortOverrideVariable);
                return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
            }
        }

        /// <summary>The ports worth asking, in name order.</summary>
        public IReadOnlyList<string> FindPorts()
        {
            if (PortOverride is { } overridden) return new[] { overridden };

            var ports = new List<string>();
            string ttyClass = Path.Combine(_sysfsRoot, "class", "tty");
            if (!Directory.Exists(ttyClass)) return ports;

            foreach (string entry in Directory.GetFileSystemEntries(ttyClass, "ttyUSB*").Order(StringComparer.Ordinal))
            {
                if (IsDotPadInterface(entry)) ports.Add(Path.Combine(_devRoot, Path.GetFileName(entry)));
            }
            return ports;
        }

        /// <summary>Whether this port may be opened: it is the override, or it passes the USB check.</summary>
        public bool MayOpen(string portName)
        {
            if (PortOverride is { } overridden) return string.Equals(portName, overridden, StringComparison.Ordinal);
            string name = Path.GetFileName(portName);
            if (!name.StartsWith("ttyUSB", StringComparison.Ordinal)) return false;
            return IsDotPadInterface(Path.Combine(_sysfsRoot, "class", "tty", name));
        }

        /// <summary>
        /// /sys/class/tty/ttyUSBn/device leads to the USB serial port; walking up
        /// from it reaches the USB interface (bInterfaceNumber) and then the USB
        /// device (idVendor, idProduct).
        /// </summary>
        private bool IsDotPadInterface(string ttyClassEntry)
        {
            // Resolve one link at a time. .NET resolves a relative link target
            // against the link's path as written, so resolving class/tty/ttyUSB0/device
            // in one go would apply its "../../.." to class/tty instead of to the
            // real directory class/tty/ttyUSB0 points at.
            string? entry = ResolveDirectory(ttyClassEntry);
            string? dir = entry == null ? null : ResolveDirectory(Path.Combine(entry, "device")) ?? entry;
            string? interfaceNumber = null;
            for (int depth = 0; dir != null && depth < 6; depth++, dir = Path.GetDirectoryName(dir))
            {
                interfaceNumber ??= ReadAttribute(dir, "bInterfaceNumber");
                string? vendor = ReadAttribute(dir, "idVendor");
                if (vendor == null) continue;
                return string.Equals(vendor, DotPadVendorId, StringComparison.OrdinalIgnoreCase)
                    && string.Equals(ReadAttribute(dir, "idProduct"), DotPadProductId, StringComparison.OrdinalIgnoreCase)
                    && (interfaceNumber == null || interfaceNumber == "00");
            }
            return false;
        }

        /// <summary>
        /// Whether a Dot Pad's USB chip is plugged in, serial port or not. When it
        /// is but <see cref="FindPorts"/> finds nothing, something has taken the
        /// chip away from the serial driver; usually BRLTTY, which claims it
        /// through libusb.
        /// </summary>
        public bool IsDotPadUsbDevicePresent()
        {
            string devices = Path.Combine(_sysfsRoot, "bus", "usb", "devices");
            if (!Directory.Exists(devices)) return false;
            foreach (string device in Directory.GetFileSystemEntries(devices))
            {
                string? dir = ResolveDirectory(device) ?? device;
                if (string.Equals(ReadAttribute(dir, "idVendor"), DotPadVendorId, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(ReadAttribute(dir, "idProduct"), DotPadProductId, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        /// <summary>Whether a brltty process is running. It may own the Dot Pad.</summary>
        public bool IsBrlttyRunning()
        {
            if (!Directory.Exists(_procRoot)) return false;
            foreach (string dir in Directory.GetDirectories(_procRoot))
            {
                if (!int.TryParse(Path.GetFileName(dir), out _)) continue;
                if (ReadAttribute(dir, "comm") == "brltty") return true;
            }
            return false;
        }

        /// <summary>
        /// What to tell someone whose Dot Pad was not found, or null when nothing
        /// is known to be wrong. Logged to the Dot Pad diagnostics file.
        /// </summary>
        public string? ExplainMissingPort()
        {
            if (PortOverride != null) return null;
            bool usbPresent = IsDotPadUsbDevicePresent();
            bool brltty = IsBrlttyRunning();
            if (usbPresent && brltty)
                return "A Dot Pad's USB chip is plugged in but has no serial port, and BRLTTY is running. " +
                       "BRLTTY has probably claimed it. Stop BRLTTY (for example: sudo systemctl stop brltty) " +
                       "or tell it not to use the Dot Pad, then unplug the Dot Pad and plug it back in.";
            if (usbPresent)
                return "A Dot Pad's USB chip is plugged in but has no serial port. Check that the ftdi_sio " +
                       "kernel module is loaded and that no other program has claimed the device.";
            if (brltty)
                return "No Dot Pad was found. BRLTTY is running; if the Dot Pad is plugged in, BRLTTY may be using it.";
            return null;
        }

        private static string? ResolveDirectory(string path)
        {
            try
            {
                var info = new DirectoryInfo(path);
                if (!info.Exists) return null;
                return info.ResolveLinkTarget(returnFinalTarget: true)?.FullName ?? info.FullName;
            }
            catch { return null; }
        }

        private static string? ReadAttribute(string dir, string name)
        {
            try
            {
                string path = Path.Combine(dir, name);
                return File.Exists(path) ? File.ReadAllText(path).Trim() : null;
            }
            catch { return null; }
        }
    }
}
