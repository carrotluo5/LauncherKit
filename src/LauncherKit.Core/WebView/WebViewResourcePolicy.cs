using System;
using System.Threading.Tasks;

namespace LauncherKit.Core.WebView
{
    public sealed class WebViewResourcePolicy : IDisposable
    {
        private bool _pending;
        private bool _disposed;

        public bool ShouldSuspend { get; private set; }

        public async Task ApplyAsync(
            bool hiddenToTray,
            bool minimized,
            bool enabled,
            bool gameRunning,
            Func<Task<bool>> trySuspend,
            Action resume)
        {
            if (_disposed) return;
            var previous = ShouldSuspend;
            ShouldSuspend = hiddenToTray || (minimized && enabled && gameRunning);
            if (!ShouldSuspend)
            {
                if (previous) resume();
                return;
            }

            if (_pending) return;
            _pending = true;
            try
            {
                if (await trySuspend() && !_disposed && !ShouldSuspend)
                    resume();
            }
            finally
            {
                _pending = false;
            }
        }

        public void Dispose()
        {
            _disposed = true;
            ShouldSuspend = false;
        }
    }
}
