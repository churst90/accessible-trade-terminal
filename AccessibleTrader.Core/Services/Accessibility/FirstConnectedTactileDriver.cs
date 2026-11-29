namespace AccessibleTrader.Core.Services.Accessibility
{
    /// <summary>
    /// One ITactileDriver over several: connecting tries each driver in turn and
    /// keeps the first whose display answers, so the chart goes to whichever
    /// display is plugged in (on Linux, a Dot Pad or a Canute 360). Everything
    /// else (size, keys, connection events, drawing) is that driver's. When it
    /// disconnects, the next connect tries them all again.
    /// </summary>
    public sealed class FirstConnectedTactileDriver : ITactileDriver, IDisposable
    {
        private readonly IReadOnlyList<ITactileDriver> _drivers;
        private readonly object _gate = new();
        private ITactileDriver? _active;

        public event EventHandler<TactileKeyEvent>? KeyPressed;
        public event EventHandler<TactileConnectionEvent>? ConnectionChanged;

        public FirstConnectedTactileDriver(IEnumerable<ITactileDriver> drivers)
        {
            _drivers = drivers.ToList();
            foreach (var driver in _drivers)
            {
                driver.KeyPressed += OnKeyPressed;
                driver.ConnectionChanged += OnConnectionChanged;
            }
        }

        /// <summary>The drivers tried, in the order they are tried.</summary>
        public IReadOnlyList<ITactileDriver> Drivers => _drivers;

        /// <summary>The driver in use, or null while none is connected.</summary>
        public ITactileDriver? Active { get { lock (_gate) return _active; } }

        private ITactileDriver? Connected
        {
            get
            {
                lock (_gate) return _active is { IsConnected: true } active ? active : null;
            }
        }

        public bool IsAvailable => _drivers.Any(d => d.IsAvailable);
        public bool IsConnected => Connected != null;
        public string DeviceName => Active?.DeviceName ?? "Braille display";
        public int DisplayWidth => Connected?.DisplayWidth ?? 0;
        public int DisplayHeight => Connected?.DisplayHeight ?? 0;
        public int BrailleCellCount => Connected?.BrailleCellCount ?? 0;

        public async Task ConnectAsync()
        {
            if (Connected != null) return;
            foreach (var driver in _drivers)
            {
                if (!driver.IsAvailable) continue;
                // Claim the driver first, so the connection event it raises while
                // connecting is forwarded.
                lock (_gate) _active = driver;
                await driver.ConnectAsync().ConfigureAwait(false);
                if (driver.IsConnected) return;
            }
            lock (_gate) _active = null;
        }

        public async Task DisconnectAsync()
        {
            ITactileDriver? active;
            lock (_gate) { active = _active; _active = null; }
            if (active != null) await active.DisconnectAsync().ConfigureAwait(false);
        }

        public Task RenderViewportAsync(bool[,] virtualCanvas, int startX, int startY) =>
            Connected?.RenderViewportAsync(virtualCanvas, startX, startY) ?? Task.CompletedTask;

        public Task RenderBrailleTextAsync(string text) =>
            Connected?.RenderBrailleTextAsync(text) ?? Task.CompletedTask;

        private void OnKeyPressed(object? sender, TactileKeyEvent e)
        {
            if (ReferenceEquals(sender, Active)) KeyPressed?.Invoke(this, e);
        }

        private void OnConnectionChanged(object? sender, TactileConnectionEvent e)
        {
            lock (_gate)
            {
                if (!ReferenceEquals(sender, _active))
                {
                    // A driver that is not in use connected on its own (none of ours
                    // do today); take it if nothing else is connected.
                    if (!e.Connected || _active is { IsConnected: true }) return;
                    _active = (ITactileDriver)sender!;
                }
                else if (!e.Connected)
                {
                    _active = null;
                }
            }
            ConnectionChanged?.Invoke(this, e);
        }

        public void Dispose()
        {
            foreach (var driver in _drivers)
            {
                driver.KeyPressed -= OnKeyPressed;
                driver.ConnectionChanged -= OnConnectionChanged;
                (driver as IDisposable)?.Dispose();
            }
        }
    }
}
