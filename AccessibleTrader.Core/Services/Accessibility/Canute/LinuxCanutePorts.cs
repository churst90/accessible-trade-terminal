namespace AccessibleTrader.Core.Services.Accessibility.Canute
{
    /// <summary>
    /// Finds Canute 360 serial ports on Linux. BRLTTY knows a Canute by USB vendor
    /// 16C0 and product 05E1 together with the manufacturer string
    /// "bristolbraille.co.uk" and the product string "Canute 360": 16C0:05E1 is a
    /// shared, free-for-hobbyists ID that other gadgets use too, so the strings
    /// are what make it a Canute. The Canute is a USB serial (CDC) device, which
    /// Linux's cdc_acm driver makes a /dev/ttyACM port.
    ///
    /// Only matching ports are ever opened; then the driver asks the device for
    /// its size and gives up if no Canute answers.
    /// </summary>
    public sealed class LinuxCanutePorts
    {
        public const string CanuteVendorId = "16c0";
        public const string CanuteProductId = "05e1";
        public const string CanuteManufacturer = "bristolbraille.co.uk";
        public const string CanuteProduct = "Canute 360";

        /// <summary>
        /// Set this to a port path to use that port and nothing else, skipping the
        /// USB check: for the virtual Canute tool's pseudo-terminal, or a Canute
        /// that reports other strings.
        /// </summary>
        public const string PortOverrideVariable = "ATT_CANUTE_PORT";

        private readonly string _sysfsRoot;
        private readonly string _devRoot;
        private readonly string _procRoot;
        private readonly Func<string, string?> _environment;

        public LinuxCanutePorts(string sysfsRoot = "/sys", string devRoot = "/dev", string procRoot = "/proc",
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

            foreach (string entry in Directory.GetFileSystemEntries(ttyClass, "ttyACM*").Order(StringComparer.Ordinal))
            {
                if (IsCanutePort(entry)) ports.Add(Path.Combine(_devRoot, Path.GetFileName(entry)));
            }
            return ports;
        }

        /// <summary>Whether this port may be opened: it is the override, or it passes the USB check.</summary>
        public bool MayOpen(string portName)
        {
            if (PortOverride is { } overridden) return string.Equals(portName, overridden, StringComparison.Ordinal);
            string name = Path.GetFileName(portName);
            if (!name.StartsWith("ttyACM", StringComparison.Ordinal)) return false;
            return IsCanutePort(Path.Combine(_sysfsRoot, "class", "tty", name));
        }

        /// <summary>
        /// /sys/class/tty/ttyACMn/device is the USB interface; its parent is the USB
        /// device, which holds idVendor, idProduct, manufacturer and product. (The
        /// interface is the control one, 00, though BRLTTY talks to data interface 01
        /// through libusb; both belong to the one ttyACM port, so the number is not
        /// checked.)
        /// </summary>
        private bool IsCanutePort(string ttyClassEntry)
        {
            string? entry = LinuxSysfs.ResolveDirectory(ttyClassEntry);
            string? dir = entry == null ? null : LinuxSysfs.ResolveDirectory(Path.Combine(entry, "device")) ?? entry;
            for (int depth = 0; dir != null && depth < 6; depth++, dir = Path.GetDirectoryName(dir))
            {
                if (LinuxSysfs.ReadAttribute(dir, "idVendor") == null) continue;
                return IsCanuteUsbDevice(dir);
            }
            return false;
        }

        private static bool IsCanuteUsbDevice(string dir) =>
            string.Equals(LinuxSysfs.ReadAttribute(dir, "idVendor"), CanuteVendorId, StringComparison.OrdinalIgnoreCase)
            && string.Equals(LinuxSysfs.ReadAttribute(dir, "idProduct"), CanuteProductId, StringComparison.OrdinalIgnoreCase)
            && string.Equals(LinuxSysfs.ReadAttribute(dir, "manufacturer"), CanuteManufacturer, StringComparison.Ordinal)
            && string.Equals(LinuxSysfs.ReadAttribute(dir, "product"), CanuteProduct, StringComparison.Ordinal);

        /// <summary>
        /// Whether a Canute is plugged in, serial port or not. When it is but
        /// <see cref="FindPorts"/> finds nothing, something has taken it from the
        /// cdc_acm driver; usually BRLTTY, which claims it through libusb.
        /// </summary>
        public bool IsCanuteUsbDevicePresent()
        {
            string devices = Path.Combine(_sysfsRoot, "bus", "usb", "devices");
            if (!Directory.Exists(devices)) return false;
            foreach (string device in Directory.GetFileSystemEntries(devices))
            {
                if (IsCanuteUsbDevice(LinuxSysfs.ResolveDirectory(device) ?? device)) return true;
            }
            return false;
        }

        /// <summary>Whether a brltty process is running. It may own the Canute.</summary>
        public bool IsBrlttyRunning() => LinuxSysfs.IsProcessRunning(_procRoot, "brltty");

        /// <summary>
        /// What to tell someone whose Canute was not found, or null when nothing is
        /// known to be wrong. Logged to the braille diagnostics file.
        /// </summary>
        public string? ExplainMissingPort()
        {
            if (PortOverride != null) return null;
            bool usbPresent = IsCanuteUsbDevicePresent();
            bool brltty = IsBrlttyRunning();
            if (usbPresent && brltty)
                return "A Canute 360 is plugged in but has no serial port, and BRLTTY is running. " +
                       "BRLTTY has probably claimed it. Stop BRLTTY (for example: sudo systemctl stop brltty) " +
                       "or tell it not to use the Canute, then unplug the Canute and plug it back in.";
            if (usbPresent)
                return "A Canute 360 is plugged in but has no serial port. Check that the cdc_acm " +
                       "kernel module is loaded and that no other program has claimed the device.";
            return null;
        }
    }
}
