using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Security.Principal;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;

namespace LauncherKit.Host.Wpf
{
    public sealed class HostStartupOptions
    {
        public string AppName { get; init; } = "";
        public string SingleInstanceMutexName { get; init; } = "";
        public string NoElevateEnvVar { get; init; } = "";
        public Func<bool> ShouldRequireAdmin { get; init; } = () => false;
        public Action<Exception, string> LogError { get; init; }
        public Func<string> LogFilePathProvider { get; init; }
        public int MinimumWindowsBuild { get; init; } = 19045;
    }

    public static class HostStartupGuard
    {
        public static void AttachGlobalExceptionHandlers(Action<Exception, string> logError)
        {
            AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            {
                if (e.ExceptionObject is Exception ex)
                    logError?.Invoke(ex, "UnhandledException");
            };

            TaskScheduler.UnobservedTaskException += (_, e) =>
            {
                logError?.Invoke(e.Exception, "UnobservedTaskException");
                e.SetObserved();
            };
        }

        public static bool EnsureSupportedWindowsOrNotify(HostStartupOptions options)
        {
            if (options == null) throw new ArgumentNullException(nameof(options));
            if (OperatingSystem.IsWindowsVersionAtLeast(10, 0, options.MinimumWindowsBuild))
                return true;

            MessageBox.Show(
                $"{options.AppName} 需要 Windows 10 22H2（内部版本 {options.MinimumWindowsBuild}）或更高版本。",
                "系统版本不受支持",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            return false;
        }

        public static bool IsRunningAsAdministrator()
        {
            using var identity = WindowsIdentity.GetCurrent();
            return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
        }

        public static string QuoteArgument(string argument) =>
            string.IsNullOrEmpty(argument) || argument.Any(char.IsWhiteSpace) || argument.Contains('"')
                ? '"' + argument.Replace("\\", "\\\\").Replace("\"", "\\\"") + '"'
                : argument;

        public static bool TryElevateIfNeeded(string[] args, HostStartupOptions options)
        {
            if (options == null) throw new ArgumentNullException(nameof(options));
            var safeArgs = args ?? Array.Empty<string>();
            var forceElevate = safeArgs.Any(a => string.Equals(a, "--elevate", StringComparison.OrdinalIgnoreCase));
            var noElevate = !string.IsNullOrWhiteSpace(options.NoElevateEnvVar) &&
                            Environment.GetEnvironmentVariable(options.NoElevateEnvVar) == "1";
            var wantElevate = forceElevate ||
                              (!Debugger.IsAttached && !noElevate && (options.ShouldRequireAdmin?.Invoke() ?? false));

            if (!wantElevate || IsRunningAsAdministrator())
                return false;

            try
            {
                var passthroughArgs = safeArgs
                    .Where(a => !string.Equals(a, "--elevate", StringComparison.OrdinalIgnoreCase))
                    .Select(QuoteArgument);
                Process.Start(new ProcessStartInfo
                {
                    FileName = Environment.ProcessPath!,
                    Arguments = string.Join(" ", passthroughArgs),
                    UseShellExecute = true,
                    Verb = "runas"
                });
                return true;
            }
            catch (Win32Exception)
            {
                // Continue non-elevated if the user cancels UAC.
                return false;
            }
        }

        public static Mutex AcquireSingleInstance(string mutexName, bool waitForPrevious)
        {
            var attempts = waitForPrevious ? 20 : 1;
            for (var i = 0; i < attempts; i++)
            {
                try
                {
                    var mutex = new Mutex(false, mutexName, out var createdNew);
                    if (createdNew) return mutex;
                    mutex.Dispose();
                }
                catch (UnauthorizedAccessException)
                {
                    // An elevated instance can temporarily hold the mutex while handing off.
                }

                if (i + 1 < attempts)
                    Thread.Sleep(150);
            }

            return null;
        }

        public static void ReleaseMutex(ref Mutex mutex)
        {
            var current = Interlocked.Exchange(ref mutex, null);
            if (current == null) return;
            try
            {
                current.Dispose();
            }
            catch
            {
            }
        }

        public static void RelaunchAsAdministrator(ref Mutex mutex)
        {
            if (IsRunningAsAdministrator()) return;
            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = Environment.ProcessPath!,
                    Arguments = "--elevate",
                    UseShellExecute = true,
                    Verb = "runas"
                });
            }
            catch (Win32Exception)
            {
                return;
            }

            ReleaseMutex(ref mutex);
            Application.Current?.Shutdown();
        }

        public static void NotifyAlreadyRunning(string appName)
        {
            MessageBox.Show(
                $"{appName} 已在运行，请勿重复打开。",
                appName,
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }

        public static void NotifyFatalStartup(string appName, Exception ex, string logFilePath)
        {
            MessageBox.Show(
                $"{appName} 启动失败：{ex.Message}\n\n详细信息已写入日志：{logFilePath}",
                $"{appName} 启动失败",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }
}
