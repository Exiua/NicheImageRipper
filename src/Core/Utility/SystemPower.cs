using System.Diagnostics;
using System.Runtime.InteropServices;
using NicheImageRipper.Sdk.Configuration;

namespace NicheImageRipper.Core.Utility;

/// <summary>Carries out the <see cref="QueueCompletionAction"/>s that act on the computer rather than the app.</summary>
public static class SystemPower
{
    /// <summary>How long front ends wait (and let the user cancel) before acting.</summary>
    public static readonly TimeSpan Countdown = TimeSpan.FromSeconds(30);

    // Long enough for the command to fail, short enough not to wait out a sleep it started
    private static readonly TimeSpan CommandTimeout = TimeSpan.FromSeconds(5);

    /// <summary>True for the actions <see cref="Perform"/> carries out.</summary>
    public static bool IsPowerAction(QueueCompletionAction action) =>
        action is QueueCompletionAction.Sleep or QueueCompletionAction.Hibernate or QueueCompletionAction.Shutdown;

    /// <summary>The action as a phrase, e.g. "shut down the computer".</summary>
    public static string Describe(QueueCompletionAction action) => action switch
    {
        QueueCompletionAction.Close => "close",
        QueueCompletionAction.Sleep => "put the computer to sleep",
        QueueCompletionAction.Hibernate => "hibernate the computer",
        QueueCompletionAction.Shutdown => "shut down the computer",
        _ => "do nothing",
    };

    /// <summary>Sleeps, hibernates or shuts down the computer. Save anything worth keeping first.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="action"/> isn't a power action.</exception>
    /// <exception cref="PlatformNotSupportedException">The OS has no way to do it.</exception>
    /// <exception cref="InvalidOperationException">The OS refused, e.g. hibernation is turned off.</exception>
    public static void Perform(QueueCompletionAction action)
    {
        if (!IsPowerAction(action))
        {
            throw new ArgumentOutOfRangeException(nameof(action), action, "Not a power action");
        }

        if (OperatingSystem.IsWindows())
        {
            switch (action)
            {
                case QueueCompletionAction.Sleep:
                    // Hibernates instead if hibernation is on and hybrid sleep is off: Windows has no "sleep only" call
                    if (!SetSuspendState(false, false, false))
                    {
                        throw new InvalidOperationException(
                            $"Windows refused to sleep (error {Marshal.GetLastPInvokeError()})");
                    }

                    return;
                case QueueCompletionAction.Hibernate:
                    Run("shutdown", "/h");
                    return;
                default:
                    Run("shutdown", "/s", "/t", "0");
                    return;
            }
        }

        if (OperatingSystem.IsLinux())
        {
            Run("systemctl", action switch
            {
                QueueCompletionAction.Sleep => "suspend",
                QueueCompletionAction.Hibernate => "hibernate",
                _ => "poweroff",
            });
            return;
        }

        if (OperatingSystem.IsMacOS())
        {
            switch (action)
            {
                case QueueCompletionAction.Sleep:
                    Run("pmset", "sleepnow");
                    return;
                case QueueCompletionAction.Shutdown:
                    Run("osascript", "-e", "tell application \"System Events\" to shut down");
                    return;
            }
        }

        throw new PlatformNotSupportedException($"Can't {Describe(action)} on this OS");
    }

    private static void Run(string fileName, params string[] arguments)
    {
        var startInfo = new ProcessStartInfo(fileName, arguments)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardError = true,
        };
        using var process = Process.Start(startInfo) ??
                            throw new InvalidOperationException($"Couldn't start {fileName}");
        // Some commands (e.g. systemctl suspend) only return after the computer wakes up again
        if (process.WaitForExit(CommandTimeout) && process.ExitCode != 0)
        {
            var error = process.StandardError.ReadToEnd().Trim();
            throw new InvalidOperationException(
                $"{fileName} failed with exit code {process.ExitCode}{(error.Length > 0 ? $": {error}" : "")}");
        }
    }

    // Win32 BOOLs, which is how DllImport marshals bool by default
    [DllImport("powrprof.dll", SetLastError = true)]
    private static extern bool SetSuspendState(bool hibernate, bool forceCritical, bool disableWakeEvent);
}
