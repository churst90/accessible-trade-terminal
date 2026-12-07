using System.Globalization;
using AccessibleTrader.Core.Services.Accessibility.Dotpad;
using AccessibleTrader.Core.Services.Accessibility.Dotpad.Serial;
using Microsoft.Extensions.Logging;

namespace AccessibleTrader.Core.Services.Accessibility.Canute
{
    /// <summary>How long the driver waits for things. The defaults are BRLTTY's; the tests shrink them.</summary>
    public sealed record CanuteTimings
    {
        public TimeSpan ProbeResponseTimeout { get; init; } = TimeSpan.FromMilliseconds(1000);
        public TimeSpan CommandResponseTimeout { get; init; } = TimeSpan.FromMilliseconds(10000);
        public TimeSpan KeysPollInterval { get; init; } = TimeSpan.FromMilliseconds(100);
        public TimeSpan MotorsPollInterval { get; init; } = TimeSpan.FromMilliseconds(400);
        public TimeSpan RowUpdateTime { get; init; } = TimeSpan.FromMilliseconds(1200);
        public TimeSpan CellsResetTime { get; init; } = TimeSpan.FromMilliseconds(14000);
        public TimeSpan UpdateRetryDelay { get; init; } = TimeSpan.FromMilliseconds(5000);

        public static CanuteTimings Brltty { get; } = new();
    }

    /// <summary>
    /// ITactileDriver for a Canute 360 (Bristol Braille Technology) over its USB
    /// serial port, written from BRLTTY's Canute driver (see
    /// <see cref="CanuteProtocol"/>). Linux only; UNVERIFIED ON HARDWARE.
    ///
    /// The Canute has no graphic area, so the chart is drawn in braille cells: the
    /// top eight lines are a grid of pins two wide and three tall per cell (80 by
    /// 24 pins on a Canute 360), and the ninth line is the text strip. The gaps
    /// between cells make it a coarser picture than a Dot Pad's.
    ///
    /// It talks the way BRLTTY's driver does: one command at a time, a PRESSED_KEYS
    /// poll every 100 ms, and after each poll at most one more command, either the
    /// next changed row or, while the pins are moving, a DEVICE_STATUS. A row that
    /// replaces a row already shown keeps the motors busy for about 1.2 seconds and
    /// a full reset for 14, so a whole new chart takes ten seconds or more to come
    /// up. Rows are sent newest first wins: a chart drawn while an older one is
    /// still going out replaces the rows not yet sent.
    ///
    /// Keys (a first guess, for Cody to decide): Back and Forward pan left and
    /// right; the buttons beside lines 1 to 4 are F1 to F4; Refresh resets every
    /// cell and draws everything again. Keys are reported when they are let go.
    /// </summary>
    public sealed class CanuteTactileDriver : ITactileDriver, IDisposable
    {
        public const string Name = "Canute 360";

        private static readonly HashSet<string> PortsInUse = new(StringComparer.Ordinal);

        private readonly Func<string, IDotPadTransport> _openTransport;
        private readonly LinuxCanutePorts _ports;
        private readonly CanuteTimings _timings;
        private readonly ILogger _logger;
        private readonly bool _available;
        private readonly object _gate = new();
        private Session? _session;

        public event EventHandler<TactileKeyEvent>? KeyPressed;
        public event EventHandler<TactileConnectionEvent>? ConnectionChanged;

        /// <summary>The app's driver: real serial ports at 9600 baud, BRLTTY's timings.</summary>
        public CanuteTactileDriver(ILogger<CanuteTactileDriver> logger)
            : this(port => new SerialPortDotPadTransport(port, baudRate: 9600, readTimeoutMs: 50),
                   new LinuxCanutePorts(), CanuteTimings.Brltty, logger, OperatingSystem.IsLinux())
        {
        }

        public CanuteTactileDriver(Func<string, IDotPadTransport> openTransport, LinuxCanutePorts ports,
                                   CanuteTimings timings, ILogger logger, bool available = true)
        {
            _openTransport = openTransport;
            _ports = ports;
            _timings = timings;
            _logger = logger;
            _available = available;
        }

        public bool IsAvailable => _available;
        public bool IsConnected { get { lock (_gate) return _session != null; } }
        public string DeviceName => Name;
        public int DisplayWidth { get { lock (_gate) return _session == null ? 0 : _session.Columns * 2; } }
        public int DisplayHeight { get { lock (_gate) return _session == null ? 0 : (_session.Rows - 1) * 3; } }
        public int BrailleCellCount { get { lock (_gate) return _session?.Columns ?? 0; } }

        /// <summary>The firmware's version text, once connected.</summary>
        public string? FirmwareVersion { get { lock (_gate) return _session?.Firmware; } }

        public Task ConnectAsync() => Task.Run(Connect);

        private void Connect()
        {
            if (!_available || IsConnected) return;
            IReadOnlyList<string> ports;
            try { ports = _ports.FindPorts(); }
            catch (Exception ex)
            {
                Log($"port search failed: {ex.GetType().Name}: {ex.Message}");
                return;
            }
            if (ports.Count == 0)
            {
                string? why = null;
                try { why = _ports.ExplainMissingPort(); } catch { /* best effort */ }
                if (why != null) Log(why);
                return;
            }

            foreach (string port in ports)
            {
                if (!_ports.MayOpen(port))
                {
                    Log($"not opening '{port}': it is not a Canute's USB serial port.");
                    continue;
                }
                lock (PortsInUse)
                {
                    if (!PortsInUse.Add(port))
                    {
                        Log($"'{port}' is already in use by another tab or window of this app.");
                        continue;
                    }
                }
                IDotPadTransport? transport = null;
                try
                {
                    transport = _openTransport(port);
                    var identity = Probe(transport);
                    if (identity == null)
                    {
                        Log($"no Canute answered on '{port}'.");
                        Release(port, transport);
                        continue;
                    }
                    var session = new Session(this, port, transport, identity.Value);
                    lock (_gate) _session = session;
                    Log($"connected on '{port}': {identity.Value.Columns} columns, {identity.Value.Rows} rows, " +
                        $"protocol {identity.Value.Protocol}, firmware '{identity.Value.Firmware}'.");
                    session.Start();
                    RaiseConnectionChanged(true);
                    return;
                }
                catch (Exception ex)
                {
                    Log($"could not use '{port}': {ex.GetType().Name}: {ex.Message}");
                    Release(port, transport);
                }
            }
        }

        private static void Release(string port, IDotPadTransport? transport)
        {
            try { transport?.Dispose(); } catch { /* already gone */ }
            lock (PortsInUse) PortsInUse.Remove(port);
        }

        internal readonly record struct Identity(int Columns, int Rows, ushort Protocol, string Firmware, ushort Status);

        /// <summary>
        /// BRLTTY's probe: column count, row count, protocol version, firmware
        /// version, device status, each answered before the next is asked.
        /// </summary>
        private Identity? Probe(IDotPadTransport transport)
        {
            var reader = new CanuteFrameReader();
            var buffer = new byte[256];

            CanutePacket? Ask(byte command)
            {
                transport.Write(CanuteProtocol.Request(command));
                var deadline = DateTime.UtcNow + _timings.ProbeResponseTimeout;
                while (DateTime.UtcNow < deadline)
                {
                    int n = transport.Read(buffer, 0, buffer.Length);
                    foreach (var packet in reader.Feed(buffer.AsSpan(0, n)))
                        if (packet.CrcOk && packet.Command == command) return packet;
                }
                return null;
            }

            var columns = Ask(CanuteProtocol.ColumnCount);
            if (columns == null) return null;
            var rows = Ask(CanuteProtocol.RowCount);
            if (rows == null) return null;
            var protocol = Ask(CanuteProtocol.ProtocolVersion);
            if (protocol == null) return null;
            var firmware = Ask(CanuteProtocol.FirmwareVersion);
            if (firmware == null) return null;
            var status = Ask(CanuteProtocol.DeviceStatus);
            if (status == null) return null;

            int c = columns.Result, r = rows.Result;
            if (c < 1 || c > 254 || r < 2 || r > 64)
            {
                Log($"a device answered with {c} columns and {r} rows, which is not a display this driver can use.");
                return null;
            }
            string text = System.Text.Encoding.ASCII.GetString(firmware.Bytes, 1, firmware.Bytes.Length - 1);
            return new Identity(c, r, protocol.Result, text, status.Result);
        }

        public Task DisconnectAsync()
        {
            Session? session;
            lock (_gate) { session = _session; _session = null; }
            session?.Stop(); // app-initiated: no ConnectionChanged, as ITactileDriver asks
            return Task.CompletedTask;
        }

        public Task RenderViewportAsync(bool[,] virtualCanvas, int startX, int startY)
        {
            Session? session;
            lock (_gate) session = _session;
            if (session == null) return Task.CompletedTask;
            for (int line = 0; line < session.Rows - 1; line++)
                session.Want(line, CanuteProtocol.CellsForLine(virtualCanvas, startX, startY, line, session.Columns));
            return Task.CompletedTask;
        }

        public Task RenderBrailleTextAsync(string text)
        {
            Session? session;
            lock (_gate) session = _session;
            if (session == null) return Task.CompletedTask;
            var cells = new byte[session.Columns];
            var translated = DotPadBraille.TranslateGrade1(text ?? "");
            for (int i = 0; i < cells.Length && i < translated.Length; i++) cells[i] = (byte)(DotPadBraille.ToIso(translated[i]) & 0x3F);
            session.Want(session.Rows - 1, cells);
            return Task.CompletedTask;
        }

        private void OnSessionLost(Session session, string why)
        {
            bool wasCurrent;
            lock (_gate)
            {
                wasCurrent = ReferenceEquals(_session, session);
                if (wasCurrent) _session = null;
            }
            if (!wasCurrent) return;
            Log($"lost the Canute: {why}");
            RaiseConnectionChanged(false);
        }

        private void RaiseConnectionChanged(bool connected)
        {
            try { ConnectionChanged?.Invoke(this, new TactileConnectionEvent(connected, Name)); }
            catch (Exception ex) { _logger.LogWarning(ex, "Canute connection handler failed."); }
        }

        private void RaiseKey(int key)
        {
            var tactile = key switch
            {
                CanuteProtocol.KeyBack => TactileKey.PanLeft,
                CanuteProtocol.KeyForward => TactileKey.PanRight,
                1 => TactileKey.Function1,
                2 => TactileKey.Function2,
                3 => TactileKey.Function3,
                4 => TactileKey.Function4,
                _ => TactileKey.Other,
            };
            try { KeyPressed?.Invoke(this, new TactileKeyEvent(tactile, CanuteProtocol.KeyName(key))); }
            catch (Exception ex) { _logger.LogWarning(ex, "Canute key handler failed."); }
        }

        private void Log(string message)
        {
            DotPadDiagnostics.Log("Canute: " + message);
            _logger.LogInformation("Canute: {Message}", message);
        }

        public void Dispose() => DisconnectAsync();

        /// <summary>
        /// One open Canute: a thread that reads replies, polls the keys, and sends
        /// rows, all on its own so the state below needs no lock except the rows
        /// the app asks for.
        /// </summary>
        private sealed class Session
        {
            private readonly CanuteTactileDriver _owner;
            private readonly string _port;
            private readonly IDotPadTransport _transport;
            private readonly CanuteTimings _t;
            private readonly CanuteFrameReader _reader = new();
            private readonly Thread _thread;
            private volatile bool _stopping;

            public int Columns { get; }
            public int Rows { get; }
            public string Firmware { get; }

            // What the app wants shown (under _wantedGate), and what was last sent.
            private readonly object _wantedGate = new();
            private readonly byte[]?[] _wanted;
            private bool _resetWanted;
            private readonly byte[]?[] _sent;      // what each row shows, as far as we know; null = not known
            private readonly bool[] _haveOld;       // BRLTTY's haveOldCells: drawn since connecting or the last reset

            // BRLTTY's state, touched only by the thread.
            private bool _waiting;
            private byte _waitingFor;
            private DateTime _responseDeadline;
            private int _lastRowSent = -1;
            private ushort _statusFlags;
            private DateTime _statusDelayUntil;
            private DateTime _retryUntil;
            private ushort _pressed;
            private DateTime _nextKeysPoll;

            public Session(CanuteTactileDriver owner, string port, IDotPadTransport transport, Identity identity)
            {
                _owner = owner;
                _port = port;
                _transport = transport;
                _t = owner._timings;
                Columns = identity.Columns;
                Rows = identity.Rows;
                Firmware = identity.Firmware;
                _statusFlags = identity.Status;
                _wanted = new byte[]?[Rows];
                _sent = new byte[]?[Rows];
                _haveOld = new bool[Rows];
                _thread = new Thread(Run) { IsBackground = true, Name = "Canute serial" };
            }

            public void Start() => _thread.Start();

            public void Stop()
            {
                _stopping = true;
                if (Thread.CurrentThread != _thread) _thread.Join(TimeSpan.FromSeconds(2));
                Release(_port, _transport);
            }

            /// <summary>Asks for a row to show these cells; the newest wish for a row wins.</summary>
            public void Want(int row, byte[] cells)
            {
                lock (_wantedGate) _wanted[row] = cells;
            }

            private void Run()
            {
                var buffer = new byte[512];
                try
                {
                    while (!_stopping)
                    {
                        int n = _transport.Read(buffer, 0, buffer.Length);
                        foreach (var packet in _reader.Feed(buffer.AsSpan(0, n)))
                            if (packet.CrcOk) Handle(packet);
                        var now = DateTime.UtcNow;
                        if (now >= _nextKeysPoll)
                        {
                            _nextKeysPoll = now + _t.KeysPollInterval;
                            PollKeys(now);
                        }
                    }
                }
                catch (Exception ex) // IOException or ObjectDisposedException when unplugged; anything else must not kill the app
                {
                    if (_stopping) return;
                    Release(_port, _transport);
                    _owner.OnSessionLost(this, $"{ex.GetType().Name}: {ex.Message}");
                }
            }

            private void Send(byte[] wire, byte command)
            {
                _transport.Write(wire);
                _waiting = true;
                _waitingFor = command;
                _responseDeadline = DateTime.UtcNow + _t.CommandResponseTimeout;
            }

            private void SendCommand(byte command) => Send(CanuteProtocol.Request(command), command);

            /// <summary>BRLTTY's keys poller.</summary>
            private void PollKeys(DateTime now)
            {
                if (!_waiting)
                {
                    SendCommand(CanuteProtocol.PressedKeys);
                    return;
                }
                if (now < _responseDeadline) return;
                _owner.Log(string.Create(CultureInfo.InvariantCulture, $"no answer to command {_waitingFor:X2} in {_t.CommandResponseTimeout.TotalSeconds:0} seconds."));
                if (_waitingFor == CanuteProtocol.SendRow) ResendLastRow();
                else if (_waitingFor == CanuteProtocol.ResetCells) lock (_wantedGate) _resetWanted = true;
                SendCommand(CanuteProtocol.DeviceStatus);
            }

            /// <summary>
            /// Sends the last row again. (BRLTTY marks it changed, but then skips it when
            /// it had old cells, because its copy of them already matches; this sends it.)
            /// </summary>
            private void ResendLastRow()
            {
                if (_lastRowSent < 0) return;
                lock (_wantedGate) _wanted[_lastRowSent] ??= _sent[_lastRowSent];
                _sent[_lastRowSent] = null;
            }

            private void Handle(CanutePacket packet)
            {
                _waiting = false;
                ushort result = packet.Result;
                var motorsTime = TimeSpan.Zero;
                switch (packet.Command)
                {
                    case CanuteProtocol.PressedKeys:
                        UpdateKeys(result);
                        StartNextCommand();
                        return;
                    case CanuteProtocol.DeviceStatus:
                        _statusFlags = result;
                        return;
                    case CanuteProtocol.SendRow:
                        if (_lastRowSent < 0) return;
                        if (_haveOld[_lastRowSent]) motorsTime = _t.RowUpdateTime;
                        else _haveOld[_lastRowSent] = true;
                        break;
                    case CanuteProtocol.ResetCells:
                        motorsTime = _t.CellsResetTime;
                        break;
                    default:
                        return;
                }

                if (result != 0)
                {
                    _owner.Log(string.Create(CultureInfo.InvariantCulture, $"command {packet.Command:X2} failed with {result:X4}; trying again in {_t.UpdateRetryDelay.TotalSeconds:0} seconds."));
                    if (packet.Command == CanuteProtocol.SendRow) ResendLastRow();
                    else lock (_wantedGate) _resetWanted = true;
                    _retryUntil = DateTime.UtcNow + _t.UpdateRetryDelay;
                }
                else if (motorsTime > TimeSpan.Zero)
                {
                    _statusFlags |= CanuteProtocol.StatusMotorsActive;
                    _statusDelayUntil = DateTime.UtcNow + motorsTime;
                }
            }

            private void UpdateKeys(ushort mask)
            {
                ushort released = (ushort)(_pressed & ~mask);
                _pressed = mask;
                foreach (int key in CanuteProtocol.Keys(released))
                {
                    if (key == CanuteProtocol.KeyRefresh) lock (_wantedGate) _resetWanted = true;
                    else _owner.RaiseKey(key);
                }
            }

            /// <summary>BRLTTY's startNextCommand: a row when the pins are still, else a status poll.</summary>
            private void StartNextCommand()
            {
                var now = DateTime.UtcNow;
                if ((_statusFlags & CanuteProtocol.StatusMotorsActive) == 0)
                {
                    StartUpdate(now);
                }
                else if (now >= _statusDelayUntil)
                {
                    _statusDelayUntil = now + _t.MotorsPollInterval;
                    SendCommand(CanuteProtocol.DeviceStatus);
                }
            }

            private void StartUpdate(DateTime now)
            {
                if (now < _retryUntil) return;
                lock (_wantedGate)
                {
                    if (_resetWanted)
                    {
                        _resetWanted = false;
                        for (int r = 0; r < Rows; r++)
                        {
                            // Everything is drawn again after a reset, the blank rows included.
                            _wanted[r] ??= _sent[r] ?? new byte[Columns];
                            _sent[r] = null;
                            _haveOld[r] = false;
                        }
                        SendCommand(CanuteProtocol.ResetCells);
                        return;
                    }
                    for (int r = 0; r < Rows; r++)
                    {
                        var cells = _wanted[r];
                        if (cells == null) continue;
                        _wanted[r] = null;
                        if (_sent[r] != null && _sent[r]!.AsSpan().SequenceEqual(cells)) continue;
                        Send(CanuteProtocol.SendRowPacket(r, cells), CanuteProtocol.SendRow);
                        _sent[r] = cells;
                        _lastRowSent = r;
                        return;
                    }
                }
            }
        }
    }
}
