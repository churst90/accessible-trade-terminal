using System.Globalization;
using System.Text;

namespace AccessibleTrader.Core.Services.Accessibility.Dotpad.Serial
{
    /// <summary>
    /// A Dot Pad driver in managed code that speaks the device's serial protocol
    /// directly (see <see cref="DotPadProtocol"/>), for platforms without Dot
    /// Inc's SDK. It stands behind the same IDotPadNative the Windows SDK binding
    /// does, so DotpadTactileDriver drives both the same way; Windows keeps the
    /// SDK, which has been tried on a real Dot Pad.
    ///
    /// What it does, following BRLTTY's Dot Pad driver:
    ///  * Connect: open the port at 115200 baud and ask for the board information
    ///    (three tries, a second each). The answer gives the sizes of the text
    ///    strip and the graphic area; then it asks for the firmware version and
    ///    the device name.
    ///  * Display: one "display line" request per row: the strip is destination
    ///    0, graphic rows follow. One line is in flight at a time; the next goes
    ///    when the device says the line is done (or rejects it, or a timeout of
    ///    the reported refresh time plus a second passes, as BRLTTY waits). A
    ///    newer image for a row that has not been sent yet replaces the older one.
    ///  * Keys: the device reports which keys are down; a press is reported when
    ///    every key is up again, with all the keys that were down together, as
    ///    braille displays usually work.
    ///
    /// UNVERIFIED ON HARDWARE (2026-11-28). Tested only against
    /// <see cref="VirtualDotPad"/>, which is built from the same reading of
    /// BRLTTY's source. Open questions: whether a Dot Pad answers these packets
    /// at all from a program other than BRLTTY; whether the SDK's key codes and
    /// the device's agree on what is a press; whether the Dot Pad X uses the same
    /// chip and protocol.
    /// </summary>
    public sealed class SerialDotPadNative : IDotPadNative
    {
        /// <summary>The one device this driver can have open.</summary>
        public static readonly IntPtr DeviceHandle = new(1);

        private const int ProbeAttempts = 3;
        private static readonly TimeSpan ProbeTimeout = TimeSpan.FromSeconds(1);
        private static readonly TimeSpan LineTimeoutSlack = TimeSpan.FromSeconds(1);

        private readonly Func<string, IDotPadTransport> _openTransport;
        private readonly LinuxDotPadPorts _ports;
        private readonly object _gate = new();
        private readonly object _writeGate = new();

        private Action<IntPtr, DotPadDataCode, string?>? _onMessage;
        private Action<IntPtr, DotPadKeyCode, string?>? _onKey;
        private Action<IntPtr>? _onDisplayComplete;

        private Session? _session;
        private bool _disposed;

        // The WebHost makes one of these per browser tab. Only one may hold a port;
        // two would interleave their packets on the same wire.
        private static readonly HashSet<string> PortsInUse = new(StringComparer.Ordinal);

        public SerialDotPadNative()
            : this(port => new SerialPortDotPadTransport(port), new LinuxDotPadPorts()) { }

        public SerialDotPadNative(Func<string, IDotPadTransport> openTransport, LinuxDotPadPorts ports)
        {
            _openTransport = openTransport;
            _ports = ports;
        }

        public bool IsAvailable => !_disposed;

        /// <summary>The board information of the connected device, or null.</summary>
        public DotPadBoardInformation? BoardInformation => _session?.Board;

        public void SetLanguage(DotPadLanguage language, DotPadBrailleGrade grade) { }

        public void StartUsbScan(Action<string> onPortDiscovered)
        {
            IReadOnlyList<string> ports;
            try { ports = _ports.FindPorts(); }
            catch (Exception ex)
            {
                DotPadDiagnostics.Log($"Serial Dot Pad: port search failed: {ex.GetType().Name}: {ex.Message}");
                return;
            }

            if (ports.Count == 0)
            {
                string? why = null;
                try { why = _ports.ExplainMissingPort(); } catch { /* diagnosis only */ }
                DotPadDiagnostics.Log("Serial Dot Pad: no Dot Pad serial port found" + (why == null ? "." : ". " + why));
            }
            foreach (string port in ports) onPortDiscovered(port);
        }

        public void StartBleScan(Action<string> onDeviceDiscovered) { }
        public void StopBleScan() { }
        public void ConnectBle(string deviceName) =>
            DotPadDiagnostics.Log("Serial Dot Pad: Bluetooth is not supported; connect the Dot Pad by USB.");

        /// <summary>
        /// Starts connecting in the background, as the SDK does; success is the
        /// Connected message. Ports that are not a Dot Pad's are refused unopened.
        /// </summary>
        public void ConnectSerial(string portName)
        {
            if (_disposed) return;
            if (!_ports.MayOpen(portName))
            {
                DotPadDiagnostics.Log($"Serial Dot Pad: not opening '{portName}': it is not a Dot Pad's USB serial port.");
                return;
            }
            _ = Task.Run(() => Connect(portName));
        }

        private void Connect(string portName)
        {
            lock (_gate)
            {
                if (_session != null) return;
            }

            lock (PortsInUse)
            {
                if (!PortsInUse.Add(portName))
                {
                    DotPadDiagnostics.Log($"Serial Dot Pad: '{portName}' is already in use by another tab or window of this app.");
                    return;
                }
            }

            IDotPadTransport transport;
            try { transport = _openTransport(portName); }
            catch (Exception ex)
            {
                ReleasePort(portName);
                DotPadDiagnostics.Log($"Serial Dot Pad: could not open '{portName}': {ex.GetType().Name}: {ex.Message}");
                return;
            }

            var session = new Session(this, portName, transport);
            lock (_gate)
            {
                if (_session != null || _disposed) { transport.Dispose(); ReleasePort(portName); return; }
                _session = session;
            }
            session.Start();

            DotPadBoardInformation? board = null;
            for (int attempt = 1; attempt <= ProbeAttempts && board == null; attempt++)
            {
                if (!session.Send(DotPadProtocol.BuildRequest(DotPadProtocol.ReqBoardInformation, 0))) break;
                board = session.WaitForBoard(ProbeTimeout);
            }

            if (board == null || (!board.HasGraphic && !board.HasText))
            {
                DotPadDiagnostics.Log(board == null
                    ? $"Serial Dot Pad: no board information from '{portName}' after {ProbeAttempts} tries; not a Dot Pad, or it is busy."
                    : $"Serial Dot Pad: '{portName}' reports neither a graphic nor a text display.");
                EndSession(session, deviceGone: false);
                return;
            }

            DotPadDiagnostics.Log(
                FormattableString.Invariant($"Serial Dot Pad on '{portName}': features {board.Features:X2}, text {board.Text.RowCount}x{board.Text.ColumnCount}, ") +
                FormattableString.Invariant($"graphic {board.Graphic.RowCount}x{board.Graphic.ColumnCount}, refresh {board.Refresh.TotalMilliseconds:F0} ms."));
            session.BeginWriting(board);
            Raise(DotPadDataCode.Connected, null);
            Raise(DotPadDataCode.BoardInfo, Convert.ToHexString(board.ToBytes()));
            session.Send(DotPadProtocol.BuildRequest(DotPadProtocol.ReqFirmwareVersion, 0));
            session.Send(DotPadProtocol.BuildRequest(DotPadProtocol.ReqDeviceName, 0));
        }

        public bool Disconnect(IntPtr deviceHandle)
        {
            Session? session;
            lock (_gate) { session = _session; }
            if (session == null) return false;
            if (deviceHandle != IntPtr.Zero && deviceHandle != DeviceHandle) return false;
            EndSession(session, deviceGone: false);
            return true;
        }

        private void EndSession(Session session, bool deviceGone)
        {
            bool wasCurrent;
            lock (_gate)
            {
                wasCurrent = ReferenceEquals(_session, session);
                if (wasCurrent) _session = null;
            }
            session.Stop();
            // Only an unplug is reported; an app-initiated disconnect is not, which
            // is what DotpadTactileDriver expects.
            if (wasCurrent && deviceGone && session.Board != null) Raise(DotPadDataCode.Disconnected, null);
        }

        private static void ReleasePort(string portName)
        {
            lock (PortsInUse) PortsInUse.Remove(portName);
        }

        public int GetConnectedDeviceCount() => ConnectedSession() == null ? 0 : 1;

        public bool TryGetConnectedDeviceHandle(int index, out IntPtr deviceHandle)
        {
            deviceHandle = index == 0 && ConnectedSession() != null ? DeviceHandle : IntPtr.Zero;
            return deviceHandle != IntPtr.Zero;
        }

        /// <summary>Width and height in cells of the graphic area, and the text strip's cells.</summary>
        public bool TryGetDisplayInfo(IntPtr deviceHandle, out int width, out int height, out int brailleCellCount)
        {
            width = height = brailleCellCount = 0;
            var board = SessionFor(deviceHandle)?.Board;
            if (board == null) return false;
            if (board.HasGraphic) { width = board.Graphic.ColumnCount; height = board.Graphic.RowCount; }
            if (board.HasText) brailleCellCount = board.Text.ColumnCount;
            return true;
        }

        /// <summary>
        /// Row-major cell bytes for the graphic area, one byte per cell in the
        /// columnar dot layout. Each row of cells goes out as one display line.
        /// </summary>
        public bool DisplayGraphicData(IntPtr deviceHandle, byte[] data)
        {
            var session = SessionFor(deviceHandle);
            var board = session?.Board;
            if (session == null || board == null || !board.HasGraphic || data == null) return false;

            int columns = board.Graphic.ColumnCount;
            int rows = board.Graphic.RowCount;
            if (columns == 0 || rows == 0) return false;

            for (int row = 0; row < rows; row++)
            {
                var line = new byte[columns];
                int from = row * columns;
                if (from < data.Length) Array.Copy(data, from, line, 0, Math.Min(columns, data.Length - from));
                session.QueueLine((byte)(board.FirstGraphicDestination + row), line);
            }
            return true;
        }

        public bool DisplayGraphicFile(IntPtr deviceHandle, string dtmFilePath)
        {
            DotPadDiagnostics.Log("Serial Dot Pad: .dtm graphic files are an SDK format and are not supported.");
            return false;
        }

        public bool ResetDisplay(IntPtr deviceHandle)
        {
            var board = SessionFor(deviceHandle)?.Board;
            if (board == null || !board.HasGraphic) return false;
            return DisplayGraphicData(deviceHandle, new byte[board.Graphic.ColumnCount * board.Graphic.RowCount]);
        }

        public bool DisplayBrailleText(IntPtr deviceHandle, string text, DotPadLanguage language, DotPadBrailleGrade grade)
        {
            if (language != DotPadLanguage.English || text == null) return false;
            // Uncontracted whatever the grade asked for: see DotPadBraille.
            return DisplayBrailleData(deviceHandle, DotPadBraille.TranslateGrade1(text));
        }

        public bool DisplayBrailleData(IntPtr deviceHandle, byte[] brailleCells)
        {
            var session = SessionFor(deviceHandle);
            var board = session?.Board;
            if (session == null || board == null || !board.HasText || brailleCells == null) return false;

            // The whole strip every time, blanks after the text: a shorter line
            // would leave the end of the previous one raised.
            var line = new byte[Math.Min(board.Text.ColumnCount, (byte)DotPadProtocol.MaximumLineCells)];
            Array.Copy(brailleCells, line, Math.Min(line.Length, brailleCells.Length));
            session.QueueLine(0, line);
            return true;
        }

        public bool DisplayBrailleAscii(IntPtr deviceHandle, string brailleAscii)
            => brailleAscii != null && DisplayBrailleData(deviceHandle, DotPadBraille.FromBrailleAscii(brailleAscii));

        public bool ResetBrailleDisplay(IntPtr deviceHandle) => DisplayBrailleData(deviceHandle, Array.Empty<byte>());

        public bool RequestDeviceName(IntPtr deviceHandle)
            => SessionFor(deviceHandle)?.Send(DotPadProtocol.BuildRequest(DotPadProtocol.ReqDeviceName, 0)) ?? false;

        public bool RequestFirmwareVersion(IntPtr deviceHandle)
            => SessionFor(deviceHandle)?.Send(DotPadProtocol.BuildRequest(DotPadProtocol.ReqFirmwareVersion, 0)) ?? false;

        /// <summary>BRLTTY knows no hardware-version request.</summary>
        public bool RequestHardwareVersion(IntPtr deviceHandle) => false;

        public void RegisterMessageCallback(Action<IntPtr, DotPadDataCode, string?> callback) => _onMessage = callback;
        public void RegisterKeyCallback(Action<IntPtr, DotPadKeyCode, string?> callback) => _onKey = callback;
        public void RegisterDisplayCompleteCallback(Action<IntPtr> callback) => _onDisplayComplete = callback;

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            Session? session;
            lock (_gate) { session = _session; _session = null; }
            session?.Stop();
        }

        private Session? ConnectedSession()
        {
            lock (_gate) { return _session?.Board != null ? _session : null; }
        }

        private Session? SessionFor(IntPtr deviceHandle)
            => deviceHandle == DeviceHandle ? ConnectedSession() : null;

        private void Raise(DotPadDataCode code, string? message)
        {
            try { _onMessage?.Invoke(DeviceHandle, code, message); }
            catch (Exception ex) { DotPadDiagnostics.Log($"Serial Dot Pad: message callback threw: {ex.GetType().Name}: {ex.Message}"); }
        }

        private void RaiseKey(DotPadKeyCode code, string keys)
        {
            DotPadDiagnostics.Log($"Serial Dot Pad: keys {keys} -> {code}");
            try { _onKey?.Invoke(DeviceHandle, code, keys); }
            catch (Exception ex) { DotPadDiagnostics.Log($"Serial Dot Pad: key callback threw: {ex.GetType().Name}: {ex.Message}"); }
        }

        private void RaiseDisplayComplete()
        {
            try { _onDisplayComplete?.Invoke(DeviceHandle); }
            catch (Exception ex) { DotPadDiagnostics.Log($"Serial Dot Pad: display-complete callback threw: {ex.GetType().Name}: {ex.Message}"); }
        }

        // ── Keys ──────────────────────────────────────────────────────────────

        /// <summary>
        /// Turns the keys that were down together into the SDK's key codes, which
        /// is what DotpadTactileDriver maps: the two panning keys and the four
        /// function keys, alone or in the SDK's pairs. Everything else is Else,
        /// with the keys named in the message.
        /// </summary>
        public static DotPadKeyCode MapChord(IReadOnlyCollection<string> keys)
        {
            bool Only(params string[] names) => keys.Count == names.Length && names.All(keys.Contains);

            if (Only("PanLeft")) return DotPadKeyCode.PanningLeft;
            if (Only("PanRight")) return DotPadKeyCode.PanningRight;
            if (Only("PanLeft", "PanRight")) return DotPadKeyCode.PanningAll;
            if (Only("F1")) return DotPadKeyCode.Function1;
            if (Only("F2")) return DotPadKeyCode.Function2;
            if (Only("F3")) return DotPadKeyCode.Function3;
            if (Only("F4")) return DotPadKeyCode.Function4;
            if (Only("F1", "F2")) return DotPadKeyCode.Function12;
            if (Only("F1", "F3")) return DotPadKeyCode.Function13;
            if (Only("F1", "F4")) return DotPadKeyCode.Function14;
            if (Only("F2", "F3")) return DotPadKeyCode.Function23;
            if (Only("F2", "F4")) return DotPadKeyCode.Function24;
            if (Only("F3", "F4")) return DotPadKeyCode.Function34;
            return DotPadKeyCode.Else;
        }

        private static readonly Dictionary<int, string> PerkinsKeyNames = new()
        {
            [3] = "Dot1", [2] = "Dot2", [1] = "Dot3", [4] = "Dot4", [5] = "Dot5", [6] = "Dot6", [0] = "Dot7", [7] = "Dot8",
            [8] = "Space", [9] = "LeftShift", [10] = "LeftControl", [11] = "RightShift", [12] = "RightControl",
            [DotPadProtocol.PerkinsPanLeft] = "PanLeft", [DotPadProtocol.PerkinsPanRight] = "PanRight",
            [16] = "NavCenter", [17] = "NavUp", [18] = "NavRight", [19] = "NavDown", [20] = "NavLeft",
        };

        private static readonly Dictionary<int, string> ScrollKeyNames = new()
        {
            [DotPadProtocol.ScrollLeftNext] = "LeftNext", [DotPadProtocol.ScrollLeftPrev] = "LeftPrev",
            [DotPadProtocol.ScrollRightNext] = "RightNext", [DotPadProtocol.ScrollRightPrev] = "RightPrev",
        };

        /// <summary>The names of the keys down in one key notification.</summary>
        internal static IEnumerable<string> KeyNames(ushort command, ReadOnlySpan<byte> data)
        {
            var names = new List<string>();
            for (int key = 0; key < data.Length * 8; key++)
            {
                if (!DotPadProtocol.IsKeyDown(data, key)) continue;
                switch (command)
                {
                    case DotPadProtocol.NtfKeysFunction: names.Add($"F{key + 1}"); break;
                    case DotPadProtocol.NtfKeysRouting: names.Add($"Routing{key + 1}"); break;
                    case DotPadProtocol.NtfKeysPerkins:
                        names.Add(PerkinsKeyNames.TryGetValue(key, out var p) ? p : $"Perkins{key}"); break;
                    case DotPadProtocol.NtfKeysScroll:
                        names.Add(ScrollKeyNames.TryGetValue(key, out var s) ? s : $"Scroll{key}"); break;
                }
            }
            return names;
        }

        // ── One open port ─────────────────────────────────────────────────────

        private sealed class Session
        {
            private readonly SerialDotPadNative _owner;
            private readonly string _portName;
            private readonly IDotPadTransport _transport;
            private readonly DotPadPacketReader _reader = new();
            private readonly CancellationTokenSource _stop = new();
            private readonly TaskCompletionSource<DotPadBoardInformation> _board = new(TaskCreationOptions.RunContinuationsAsynchronously);

            // Lines waiting to go, oldest first; a newer image for a waiting row replaces its older one.
            private readonly List<byte> _order = new();
            private readonly Dictionary<byte, byte[]> _pending = new();
            private readonly SemaphoreSlim _lineQueued = new(0);
            private readonly SemaphoreSlim _lineAnswered = new(0);
            private byte? _inFlight;

            // Keys down in each group, and every key down since all were last up.
            private readonly Dictionary<ushort, HashSet<string>> _down = new();
            private readonly HashSet<string> _chord = new();

            public DotPadBoardInformation? Board { get; private set; }

            public Session(SerialDotPadNative owner, string portName, IDotPadTransport transport)
            {
                _owner = owner;
                _portName = portName;
                _transport = transport;
            }

            public void Start()
            {
                var thread = new Thread(ReadLoop) { IsBackground = true, Name = "Dot Pad serial reader" };
                thread.Start();
            }

            public DotPadBoardInformation? WaitForBoard(TimeSpan timeout)
            {
                try { return _board.Task.Wait(timeout) ? _board.Task.Result : null; }
                catch { return null; }
            }

            public void BeginWriting(DotPadBoardInformation board)
            {
                Board = board;
                _ = Task.Run(WriteLoop);
            }

            public bool Send(byte[] packet)
            {
                if (_stop.IsCancellationRequested) return false;
                try
                {
                    lock (_owner._writeGate) _transport.Write(packet);
                    return true;
                }
                catch (Exception ex)
                {
                    DotPadDiagnostics.Log($"Serial Dot Pad: write to '{_portName}' failed: {ex.GetType().Name}: {ex.Message}");
                    _owner.EndSession(this, deviceGone: true);
                    return false;
                }
            }

            public void QueueLine(byte destination, byte[] cells)
            {
                lock (_order)
                {
                    if (!_pending.ContainsKey(destination)) _order.Add(destination);
                    _pending[destination] = cells;
                }
                _lineQueued.Release();
            }

            public void Stop()
            {
                if (_stop.IsCancellationRequested) return;
                _stop.Cancel();
                try { _transport.Dispose(); } catch { /* already closed */ }
                ReleasePort(_portName);
            }

            private async Task WriteLoop()
            {
                var token = _stop.Token;
                try
                {
                    while (!token.IsCancellationRequested)
                    {
                        await _lineQueued.WaitAsync(token).ConfigureAwait(false);

                        byte destination;
                        byte[]? cells;
                        lock (_order)
                        {
                            if (_order.Count == 0) continue; // a replaced line's extra signal
                            destination = _order[0];
                            _order.RemoveAt(0);
                            _pending.Remove(destination, out cells);
                        }
                        if (cells == null) continue;

                        while (_lineAnswered.CurrentCount > 0) _lineAnswered.Wait(0); // drop stale answers
                        _inFlight = destination;
                        if (!Send(DotPadProtocol.BuildDisplayLine(destination, cells))) return;

                        var timeout = (Board?.Refresh ?? TimeSpan.Zero) + LineTimeoutSlack;
                        if (!await _lineAnswered.WaitAsync(timeout, token).ConfigureAwait(false))
                            DotPadDiagnostics.Log(string.Create(CultureInfo.InvariantCulture, $"Serial Dot Pad: no answer for line {destination} within {timeout.TotalMilliseconds:F0} ms; going on."));
                        _inFlight = null;
                    }
                }
                catch (OperationCanceledException) { }
                catch (Exception ex)
                {
                    DotPadDiagnostics.Log($"Serial Dot Pad: writer stopped: {ex.GetType().Name}: {ex.Message}");
                }
            }

            private void ReadLoop()
            {
                var buffer = new byte[256];
                while (!_stop.IsCancellationRequested)
                {
                    int count;
                    try { count = _transport.Read(buffer, 0, buffer.Length); }
                    catch (Exception ex) when (ex is IOException or ObjectDisposedException or InvalidOperationException or UnauthorizedAccessException)
                    {
                        if (!_stop.IsCancellationRequested)
                        {
                            DotPadDiagnostics.Log($"Serial Dot Pad: '{_portName}' closed: {ex.GetType().Name}: {ex.Message}");
                            _owner.EndSession(this, deviceGone: true);
                        }
                        return;
                    }
                    if (count <= 0) continue;

                    foreach (var packet in _reader.Feed(buffer.AsSpan(0, count)))
                    {
                        try { Handle(packet); }
                        catch (Exception ex) { DotPadDiagnostics.Log($"Serial Dot Pad: handling {packet} threw: {ex.GetType().Name}: {ex.Message}"); }
                    }
                }
            }

            private void Handle(DotPadPacket packet)
            {
                if (!packet.ChecksumOk)
                {
                    DotPadDiagnostics.Log($"Serial Dot Pad: dropped a packet with a bad checksum: {packet}");
                    return;
                }

                switch (packet.Command)
                {
                    case DotPadProtocol.RspBoardInformation:
                        if (DotPadBoardInformation.Parse(packet.Data) is { } board) _board.TrySetResult(board);
                        else DotPadDiagnostics.Log($"Serial Dot Pad: board information too short: {packet}");
                        break;

                    case DotPadProtocol.RspFirmwareVersion:
                        _owner.Raise(DotPadDataCode.DeviceFwVersion, Text(packet.Data));
                        break;

                    case DotPadProtocol.RspDeviceName:
                        _owner.Raise(DotPadDataCode.DeviceName, Text(packet.Data));
                        break;

                    case DotPadProtocol.RspDisplayLine:
                    {
                        byte code = packet.Data.Length > 0 ? packet.Data[0] : DotPadProtocol.DisplayNack;
                        if (code == DotPadProtocol.DisplayAck)
                        {
                            _owner.Raise(DotPadDataCode.ResponseDisplayLineAck, packet.Destination.ToString());
                        }
                        else
                        {
                            // BRLTTY logs a rejected line and moves on; so do we.
                            DotPadDiagnostics.Log($"Serial Dot Pad: line {packet.Destination} rejected: {DisplayCodeName(code)}");
                            _owner.Raise(DotPadDataCode.ResponseDisplayLineNonAck, DisplayCodeName(code));
                            AnswerLine(packet.Destination);
                        }
                        break;
                    }

                    case DotPadProtocol.NtfDisplayLine:
                        _owner.Raise(DotPadDataCode.ResponseDisplayLineComplete, packet.Destination.ToString());
                        AnswerLine(packet.Destination);
                        _owner.RaiseDisplayComplete();
                        break;

                    case DotPadProtocol.NtfKeysScroll:
                    case DotPadProtocol.NtfKeysPerkins:
                    case DotPadProtocol.NtfKeysRouting:
                    case DotPadProtocol.NtfKeysFunction:
                        UpdateKeys(packet.Command, packet.Data);
                        break;

                    case DotPadProtocol.NtfError:
                    {
                        string reason = ErrorName(packet.Data.Length > 0 ? packet.Data[0] : (byte)0);
                        DotPadDiagnostics.Log($"Serial Dot Pad: the device rejected a request: {reason}");
                        _owner.Raise(DotPadDataCode.CommandError, reason);
                        // A rejected display line will get no completion; do not wait for one.
                        if (_inFlight is byte inFlight) AnswerLine(inFlight);
                        break;
                    }

                    default:
                        DotPadDiagnostics.Log($"Serial Dot Pad: unexpected packet: {packet}");
                        break;
                }
            }

            private void AnswerLine(byte destination)
            {
                if (_inFlight == destination) _lineAnswered.Release();
            }

            private void UpdateKeys(ushort command, byte[] data)
            {
                string[] down = KeyNames(command, data).ToArray();
                string? chord = null;
                DotPadKeyCode code = DotPadKeyCode.Else;
                lock (_down)
                {
                    _down[command] = new HashSet<string>(down);
                    _chord.UnionWith(down);
                    if (_chord.Count > 0 && _down.Values.All(set => set.Count == 0))
                    {
                        chord = string.Join("+", _chord.Order(StringComparer.Ordinal));
                        code = MapChord(_chord);
                        _chord.Clear();
                    }
                }
                if (chord != null) _owner.RaiseKey(code, chord);
            }

            private static string Text(byte[] data) => Encoding.ASCII.GetString(data).TrimEnd(' ', '\0');

            private static string DisplayCodeName(byte code) => code switch
            {
                DotPadProtocol.DisplayNack => "negative acknowledgement",
                DotPadProtocol.DisplayWait => "wait",
                DotPadProtocol.DisplayChecksum => "incorrect checksum",
                _ => $"code {code}",
            };

            private static string ErrorName(byte code) => code switch
            {
                DotPadProtocol.ErrorLength => "unexpected length",
                DotPadProtocol.ErrorCommand => "unrecognized command",
                DotPadProtocol.ErrorChecksum => "incorrect checksum",
                DotPadProtocol.ErrorParameter => "invalid parameter",
                DotPadProtocol.ErrorTimeout => "read timed out",
                _ => $"code {code}",
            };
        }
    }
}
