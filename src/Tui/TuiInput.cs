namespace NicheImageRipper.Tui;

/// <summary>
///     Shares console input between prompts and the key watcher that runs during a rip, so the watcher never takes
///     keys meant for a prompt.
/// </summary>
internal static class TuiInput
{
    private static readonly Lock Gate = new();
    private static int _prompts;

    /// <summary>Marks a prompt reading the console until disposed; the key watcher leaves input alone meanwhile.</summary>
    public static IDisposable Prompt()
    {
        lock (Gate)
        {
            _prompts++;
        }

        return new PromptScope();
    }

    /// <summary>Reads a key without waiting, unless there's none or a prompt is reading the console.</summary>
    public static bool TryReadKey(out ConsoleKeyInfo key)
    {
        key = default;
        if (Console.IsInputRedirected)
        {
            return false;
        }

        // Held across the check and the read, so a prompt starting meanwhile waits rather than losing a key
        lock (Gate)
        {
            if (_prompts > 0 || !Console.KeyAvailable)
            {
                return false;
            }

            key = Console.ReadKey(intercept: true);
            return true;
        }
    }

    private sealed class PromptScope : IDisposable
    {
        private int _disposed;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
            {
                return;
            }

            lock (Gate)
            {
                _prompts--;
            }
        }
    }
}
