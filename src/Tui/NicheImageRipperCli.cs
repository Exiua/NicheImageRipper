using System.CommandLine;
using NicheImageRipper.Core.DataStructures;
using NicheImageRipper.Core.Enums;
using NicheImageRipper.Core.Utility;
using NicheImageRipper.Sdk.Common.ExtensionMethods;
using NicheImageRipper.Sdk.Configuration;
using NicheImageRipper.Sdk.Features;
using NicheImageRipper.Sdk.Utility;
using Serilog.Events;

namespace NicheImageRipper.Tui;

/// <summary>
/// TUI/CLI front end. With no args, runs as an interactive REPL. With args, parses and executes a
/// single command then exits — unless <c>--interactive</c>/<c>-i</c> is also given, in which case it
/// runs that command first and then drops into the REPL. Both modes share one System.CommandLine
/// command tree, defined once in <see cref="BuildRootCommand"/>.
/// </summary>
public class NicheImageRipperCli : NicheImageRipper.Core.NicheImageRipper
{
    private const string InteractiveFlagLong = "--interactive";
    private const string InteractiveFlagShort = "-i";

    /// <summary>How many history entries the history command prints (one page).</summary>
    private const int HistoryPageSize = 100;

    private CancellationToken _cancellationToken;
    /// <summary>Whether the REPL runs (now or after the command-line command), so the app doesn't exit on its own.</summary>
    private bool _interactive;
    /// <summary>Set by the Close queue completion action; the REPL exits after the current command.</summary>
    private bool _closeRequested;

    // Watches for the restart key while a failed rip's worker waits; null when not watching
    private readonly Lock _restartWatchLock = new();
    private CancellationTokenSource? _restartWatch;
    private Task _restartWatchTask = Task.CompletedTask;

    public async Task Run(string[] args, CancellationToken cancellationToken = default)
    {
        _cancellationToken = cancellationToken;
        WarnMissingFeatures();

        var root = BuildRootCommand();
        var knownCommands = root.Subcommands
            .SelectMany(c => new[] { c.Name }.Concat(c.Aliases))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        if (args.Length == 0)
        {
            await RunRepl(root, knownCommands);
            return;
        }

        var dropToRepl = args.Any(a => a is InteractiveFlagLong or InteractiveFlagShort);
        _interactive = dropToRepl;
        var commandArgs = args.Where(a => a is not (InteractiveFlagLong or InteractiveFlagShort)).ToArray();

        if (commandArgs.Length > 0)
        {
            await ExecuteLine(root, knownCommands, commandArgs);
        }

        if (dropToRepl && !_closeRequested)
        {
            await RunRepl(root, knownCommands);
        }
    }

    private void WarnMissingFeatures()
    {
        // ffmpeg isn't checked here: FfmpegProvider resolves it in the background at startup (downloading it on
        // first run) and logs whether it's available

        if (!AvailableFeatures.HasFeature(FeatureKeys.YtDlp))
        {
            Logger.Warning("yt-dlp not found. Some functionality may be limited.");
        }

        if (!AvailableFeatures.HasFeature(FeatureKeys.MegaSdk))
        {
            Logger.Warning("MEGA SDK native library (megasdk) not found. Mega links can't be downloaded.");
        }

        if (!AvailableFeatures.HasFeature(FeatureKeys.FlareSolverr))
        {
            Logger.Warning("FlareSolverr not found. Some functionality may be limited.");
        }
    }

    private async Task RunRepl(RootCommand root, IReadOnlySet<string> knownCommands)
    {
        _interactive = true;
        while (true)
        {
            try
            {
                if (_closeRequested)
                {
                    TuiOutput.Write("Exiting...");
                    await SaveData(_cancellationToken);
                    return;
                }

                TuiOutput.Write($"{Title}> ", newLine: false);
                var userInput = Console.ReadLine();
                if (string.IsNullOrEmpty(userInput))
                {
                    continue;
                }

                var tokens = userInput.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (tokens.Length == 0)
                {
                    continue;
                }

                if (tokens[0] is "q" or "quit")
                {
                    TuiOutput.Write("Exiting...");
                    await SaveData(_cancellationToken);
                    return;
                }

                await ExecuteLine(root, knownCommands, tokens);
            }
            catch (Exception e)
            {
                Logger.Error(e, "An unhanded exception occurred");
            }
        }
    }

    /// <summary>
    /// Runs one tokenized command line, whether it came from process args or a REPL line. If the
    /// first token isn't a recognized command, the whole line is treated as URL(s) to queue — same
    /// default behavior the original hand-rolled switch had.
    /// </summary>
    private async Task ExecuteLine(RootCommand root, IReadOnlySet<string> knownCommands, string[] tokens)
    {
        if (!knownCommands.Contains(tokens[0]))
        {
            var rejected = QueueUrls(string.Join(" ", tokens));
            HandleRejectedUrls(rejected);
            return;
        }

        await root.Parse(tokens).InvokeAsync(cancellationToken: _cancellationToken);
    }

    private RootCommand BuildRootCommand()
    {
        var root = new RootCommand("NicheImageRipper");

        root.Subcommands.Add(BuildBooruCommand());
        root.Subcommands.Add(BuildClearCommand());
        root.Subcommands.Add(BuildConfigCommand());
        root.Subcommands.Add(BuildDebugCommand());
        root.Subcommands.Add(BuildDelayCommand());
        root.Subcommands.Add(BuildHelpCommand());
        root.Subcommands.Add(BuildHistoryCommand());
        root.Subcommands.Add(BuildLoadCommand());
        root.Subcommands.Add(BuildListCommand());
        root.Subcommands.Add(BuildLookupCommand());
        root.Subcommands.Add(BuildMergeCommand());
        root.Subcommands.Add(BuildPeekCommand());
        root.Subcommands.Add(BuildQueueCommand());
        root.Subcommands.Add(BuildRipCommand());
        root.Subcommands.Add(BuildRegenCommand());
        root.Subcommands.Add(BuildRetriesCommand());
        root.Subcommands.Add(BuildConcurrentCommand());
        root.Subcommands.Add(BuildOnCompleteCommand());
        root.Subcommands.Add(BuildSaveCommand());
        root.Subcommands.Add(BuildSkipCommand());
        root.Subcommands.Add(BuildTailCommand());
        #if DEBUG
        root.Subcommands.Add(BuildTestCommand());
        #endif
        root.Subcommands.Add(BuildVersionCommand());

        return root;
    }

    // ---- Command definitions ----

    private Command BuildBooruCommand()
    {
        var tagsArg = new Argument<string[]>("tags")
        {
            Arity = ArgumentArity.OneOrMore,
            Description = "Tags for one search; a booru search URL starts another search",
        };
        var cmd = new Command("booru", "Queue searches across every supported booru") { tagsArg };
        cmd.SetAction(parseResult =>
        {
            var tags = parseResult.GetValue(tagsArg) ?? [];
            // Expanded into booru search URLs by Core, the same as typing it in the GUI
            var rejected = QueueUrls("booru " + string.Join(" ", tags));
            HandleRejectedUrls(rejected);
        });
        return cmd;
    }

    private Command BuildClearCommand()
    {
        var cmd = new Command("clear", "Clear the cache or the URL queue");
        cmd.Aliases.Add("c");

        var cacheCmd = new Command("cache", "Clear the partial-save cache");
        cacheCmd.SetAction(_ =>
        {
            ClearCache();
            TuiOutput.Write("Cache cleared");
        });

        var queueCmd = new Command("queue", "Clear the URL queue");
        queueCmd.SetAction(_ =>
        {
            UrlQueue.Clear();
            TuiOutput.Write("Queue cleared");
        });

        cmd.Subcommands.Add(cacheCmd);
        cmd.Subcommands.Add(queueCmd);
        return cmd;
    }

    private Command BuildConfigCommand()
    {
        var cmd = new Command("config", "Get or set a config value");

        var pathArg = new Argument<string?>("path") { Arity = ArgumentArity.ZeroOrOne };
        var savePathCmd = new Command("savepath", "Get or set the save path") { pathArg };
        savePathCmd.SetAction(parseResult =>
        {
            var path = parseResult.GetValue(pathArg);
            if (path is null)
            {
                TuiOutput.Write($"Save path: {SavePath}");
                return;
            }

            if (FileUtility.IsValidAndEnsureDirectory(path))
            {
                SavePath = path;
                TuiOutput.Write($"Save path set to {SavePath}");
            }
            else
            {
                TuiOutput.Write("Invalid path", LogEventLevel.Warning);
            }
        });

        var actionArg = new Argument<string?>("action") { Arity = ArgumentArity.ZeroOrOne };
        var postDownloadCmd = new Command("postdownloadaction", "Get or toggle a post-download action") { actionArg };
        postDownloadCmd.SetAction(parseResult =>
        {
            var actionName = parseResult.GetValue(actionArg);
            if (actionName is null)
            {
                TuiOutput.Write($"Post download actions: {DescribePostDownloadActions()}");
                return;
            }

            // Each action is its own on/off setting (file level or directory level); "none" turns them all off
            var fileLevel = PostDownloadAction.FileLevel;
            var directoryLevel = PostDownloadAction.DirectoryLevel;
            switch (actionName.ToLowerInvariant())
            {
                case "none":
                    fileLevel.RemoveDuplicates = false;
                    directoryLevel.RunPostProcessScript = false;
                    break;
                case "removeduplicates":
                    fileLevel.RemoveDuplicates = !fileLevel.RemoveDuplicates;
                    break;
                case "runpostprocessscript":
                    directoryLevel.RunPostProcessScript = !directoryLevel.RunPostProcessScript;
                    break;
                default:
                    TuiOutput.Write("Invalid action. Valid actions: {None, RemoveDuplicates, RunPostProcessScript}",
                        LogEventLevel.Warning);
                    return;
            }

            TuiOutput.Write($"Post download actions set to {DescribePostDownloadActions()}");
        });

        cmd.Subcommands.Add(savePathCmd);
        cmd.Subcommands.Add(postDownloadCmd);
        cmd.Subcommands.Add(BuildFfmpegConfigCommand());
        return cmd;
    }

    private static Command BuildFfmpegConfigCommand()
    {
        var sourceArg = new Argument<FfmpegSource?>("source") { Arity = ArgumentArity.ZeroOrOne };
        sourceArg.Description = string.Join(", ", Enum.GetNames<FfmpegSource>());
        var pathArg = new Argument<string?>("path") { Arity = ArgumentArity.ZeroOrOne };
        pathArg.Description = "With System: the ffmpeg executable or its folder; omit to use PATH";
        var cmd = new Command("ffmpeg",
            "Get or set where ffmpeg comes from: Auto (PATH, else download), System (PATH or a path), or Download")
        {
            sourceArg, pathArg,
        };
        cmd.SetAction(async (parseResult, cancellationToken) =>
        {
            var config = Config;
            var source = parseResult.GetValue(sourceArg);
            if (source is not null)
            {
                config.FfmpegSource = source.Value;
                config.FfmpegPath = parseResult.GetValue(pathArg) ?? "";
            }

            var path = await FfmpegProvider.GetPathAsync(cancellationToken);
            var pathSetting = config.FfmpegPath == "" ? "" : $" ({config.FfmpegPath})";
            TuiOutput.Write($"ffmpeg source: {config.FfmpegSource}{pathSetting}; using {path ?? "none (not available)"}",
                path is null ? LogEventLevel.Warning : LogEventLevel.Information);
        });
        return cmd;
    }

    private static string DescribePostDownloadActions()
    {
        return $"RemoveDuplicates={PostDownloadAction.FileLevel.RemoveDuplicates}, " +
               $"RunPostProcessScript={PostDownloadAction.DirectoryLevel.RunPostProcessScript}";
    }

    private Command BuildDebugCommand()
    {
        var cmd = new Command("debug", "Enable debug mode");
        cmd.SetAction(_ =>
        {
            Logger.Warning("Debug mode is not yet implemented.");
            Debugging = true;
        });
        return cmd;
    }

    private Command BuildDelayCommand()
    {
        var msArg = new Argument<int?>("milliseconds") { Arity = ArgumentArity.ZeroOrOne };
        var cmd = new Command("delay", "Get or set the retry delay in milliseconds") { msArg };
        cmd.SetAction(parseResult =>
        {
            var ms = parseResult.GetValue(msArg);
            if (ms is null)
            {
                TuiOutput.Write($"Retry delay: {RetryDelay} ms");
                return;
            }

            RetryDelay = ms.Value;
            TuiOutput.Write($"Retry delay set to {ms} ms");
        });
        return cmd;
    }

    private Command BuildHelpCommand()
    {
        var cmd = new Command("help", "Show available commands");
        cmd.SetAction(_ => TuiOutput.Write("""
            Commands:
            - q(uit): Exit the REPL, saving all data and disposing of resources.
            - r(ip) [urls...]: Queue URL(s) (if given) and start the ripping process.
            - queue: Display all URLs currently in the queue.
            - clear|c cache: Clear the cache.
            - clear|c queue: Clear the URL queue.
            - retries [n]: Get or set the maximum number of retries (default: current value).
            - delay [ms]: Get or set the delay between retries in milliseconds (default: current value).
            - concurrent [n]: Get or set how many URLs rip at once; URLs of the same site never do (default: current value).
            - skip [index]: Skip a URL at a specific index in the queue (default: first URL).
            - debug: Enable debug mode for the HTML parser.
            - save: Save the current state and data.
            - history: Display the history of processed URLs or actions.
            - load|l [filename]: Load URLs from a specified file (default: the most recent unfinished rip list).
            - peek|head: Display the first URL in the queue without removing it.
            - tail: Display the last URL in the queue without removing it.
            - regen: Regenerate the HTML parser driver.
            - [URL(s)]: Queue a URL or list of URLs for processing. Handles failures with options for re-queuing.

            CLI-only: --interactive / -i after any command drops into this REPL once it finishes.
            """));
        return cmd;
    }

    private Command BuildHistoryCommand()
    {
        var cmd = new Command("history", "Display recent history entries");
        cmd.SetAction(_ => PrintHistory());
        return cmd;
    }

    private Command BuildLoadCommand()
    {
        var fileArg = new Argument<string?>("filename") { Arity = ArgumentArity.ZeroOrOne };
        var cmd = new Command("load", "Load URLs from a file") { fileArg };
        cmd.Aliases.Add("l");
        cmd.SetAction(parseResult =>
        {
            var filename = parseResult.GetValue(fileArg) ?? GetLatestUnfinishedUrlsFile();
            if (filename is null)
            {
                TuiOutput.Write("No unfinished rips saved");
                return;
            }

            LoadUrlsFromFile(filename);
            TuiOutput.Write("URLs loaded");
        });
        return cmd;
    }

    /// <summary>The most recently written list in <see cref="Core.NicheImageRipper.UnfinishedUrlsDirectory"/>, if any.</summary>
    private static string? GetLatestUnfinishedUrlsFile()
    {
        var directory = new DirectoryInfo(UnfinishedUrlsDirectory);
        return directory.Exists
            ? directory.EnumerateFiles("*.json").MaxBy(file => file.LastWriteTimeUtc)?.FullName
            : null;
    }

    private Command BuildListCommand()
    {
        var cmd = new Command("list", "List all queued URLs with their index");
        cmd.SetAction(_ =>
        {
            var message = "";
            foreach (var (i, queuedUrl) in UrlQueue.Enumerate())
            {
                message += $"{i}: {queuedUrl}\n";
            }

            TuiOutput.Write(message);
        });
        return cmd;
    }

    private Command BuildLookupCommand()
    {
        var textArg = new Argument<string[]>("text") { Arity = ArgumentArity.OneOrMore };
        var cmd = new Command("lookup", "Look up a history entry by (partial) folder name") { textArg };
        cmd.SetAction(parseResult =>
        {
            var parts = parseResult.GetValue(textArg) ?? [];
            var remainder = parts.Join(" ");
            var folderName = ExtractionUtility.ExtractFolderNameFromString(remainder);
            if (folderName is null)
            {
                TuiOutput.Write("Invalid folder name", LogEventLevel.Warning);
                return;
            }

            var historyEntry = HistoryDb.GetHistoryEntryByDirectoryName(folderName);
            if (historyEntry is null)
            {
                TuiOutput.Write("No history entry found", LogEventLevel.Warning);
                return;
            }

            TuiOutput.Write($"[{historyEntry.Date:s}] Url: {historyEntry.Url}");
        });
        return cmd;
    }

    private Command BuildMergeCommand()
    {
        var fileArg = new Argument<string>("filename");
        var cmd = new Command("merge", "Merge another history database into this one") { fileArg };
        cmd.SetAction(parseResult =>
        {
            var filename = parseResult.GetValue(fileArg)!;
            HistoryDb.MergeHistory(filename);
            TuiOutput.Write("History merged");
        });
        return cmd;
    }

    private Command BuildPeekCommand()
    {
        var cmd = new Command("peek", "Show the first queued URL without removing it");
        cmd.Aliases.Add("head");
        cmd.SetAction(_ => TuiOutput.Write(UrlQueue.Count == 0 ? "Queue is empty" : UrlQueue[0]));
        return cmd;
    }

    private Command BuildQueueCommand()
    {
        var cmd = new Command("queue", "Display all queued URLs");
        cmd.SetAction(_ => TuiOutput.Write(string.Join("\n", UrlQueue)));
        return cmd;
    }

    private Command BuildRipCommand()
    {
        var urlsArg = new Argument<string[]>("urls") { Arity = ArgumentArity.ZeroOrMore };
        var cmd = new Command("rip", "Queue URL(s) if given, then start ripping") { urlsArg };
        cmd.Aliases.Add("r");
        cmd.SetAction(async (parseResult, ct) =>
        {
            var urls = parseResult.GetValue(urlsArg) ?? [];
            if (urls.Length > 0)
            {
                var rejected = QueueUrls(string.Join(" ", urls));
                HandleRejectedUrls(rejected);
            }

            RipStopReason stopReason;
            try
            {
                stopReason = await Rip(ct);
            }
            finally
            {
                await StopWatchingForRestarts();
            }

            switch (stopReason)
            {
                case RipStopReason.OutOfDiskSpace:
                    TuiOutput.Write("Ripping stopped: not enough disk space. The queue was kept; free up space and " +
                                    "run rip again.", LogEventLevel.Error);
                    break;
                case RipStopReason.QueueFinished:
                    await OnQueueCompleted(ct);
                    break;
            }
        });
        return cmd;
    }

    /// <summary>Carries out <see cref="QueueCompletionAction"/> after a countdown Ctrl+C cancels.</summary>
    private async Task OnQueueCompleted(CancellationToken cancellationToken)
    {
        var action = QueueCompletionAction;
        // Run without the REPL, the app exits once the command is done anyway
        if (action == QueueCompletionAction.Nothing || (action == QueueCompletionAction.Close && !_interactive))
        {
            return;
        }

        var description = SystemPower.Describe(action);
        TuiOutput.Write($"Queue finished. NicheImageRipper will {description} in " +
                        $"{SystemPower.Countdown.TotalSeconds} s; press Ctrl+C to cancel.");
        using var countdown = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        ConsoleCancelEventHandler cancel = (_, e) =>
        {
            e.Cancel = true;
            countdown.Cancel();
        };
        Console.CancelKeyPress += cancel;
        try
        {
            await Task.Delay(SystemPower.Countdown, countdown.Token);
        }
        catch (OperationCanceledException)
        {
            TuiOutput.Write($"Cancelled: didn't {description}");
            return;
        }
        finally
        {
            Console.CancelKeyPress -= cancel;
        }

        if (action == QueueCompletionAction.Close)
        {
            _closeRequested = true;
            return;
        }

        try
        {
            await SaveData(cancellationToken);
            SystemPower.Perform(action);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            Logger.Error(e, "Couldn't {Action}", description);
        }
    }

    private Command BuildRegenCommand()
    {
        var cmd = new Command("regen", "Regenerate the HTML parser driver");
        cmd.SetAction(_ => Logger.Warning("Regenerating the HTML parser driver is not yet implemented."));
        return cmd;
    }

    private Command BuildRetriesCommand()
    {
        var countArg = new Argument<int?>("count") { Arity = ArgumentArity.ZeroOrOne };
        var cmd = new Command("retries", "Get or set the maximum number of retries") { countArg };
        cmd.SetAction(parseResult =>
        {
            var count = parseResult.GetValue(countArg);
            if (count is null)
            {
                TuiOutput.Write($"Max retries: {MaxRetries - 1}");
                return;
            }

            MaxRetries = count.Value + 1;
            TuiOutput.Write($"Max retries set to {MaxRetries}");
        });
        return cmd;
    }

    private static Command BuildConcurrentCommand()
    {
        var countArg = new Argument<int?>("count") { Arity = ArgumentArity.ZeroOrOne };
        var cmd = new Command("concurrent", "Get or set how many URLs rip at once (never two of the same site)")
        {
            countArg,
        };
        cmd.SetAction(parseResult =>
        {
            var count = parseResult.GetValue(countArg);
            if (count is null)
            {
                TuiOutput.Write($"Concurrent rips: {MaxConcurrentRips}");
                return;
            }

            if (count < 1)
            {
                TuiOutput.Write("Concurrent rips must be at least 1");
                return;
            }

            MaxConcurrentRips = count.Value;
            TuiOutput.Write($"Concurrent rips set to {count} (takes effect the next time ripping starts)");
        });
        return cmd;
    }

    private static Command BuildOnCompleteCommand()
    {
        var actionArg = new Argument<QueueCompletionAction?>("action") { Arity = ArgumentArity.ZeroOrOne };
        actionArg.Description = string.Join(", ", Enum.GetNames<QueueCompletionAction>());
        var cmd = new Command("oncomplete", "Get or set what to do once ripping empties the queue") { actionArg };
        cmd.SetAction(parseResult =>
        {
            var action = parseResult.GetValue(actionArg);
            if (action is null)
            {
                TuiOutput.Write($"When the queue finishes: {QueueCompletionAction}");
                return;
            }

            QueueCompletionAction = action.Value;
            TuiOutput.Write($"When the queue finishes: {action}");
        });
        return cmd;
    }

    private Command BuildSaveCommand()
    {
        var cmd = new Command("save", "Save the current state and data");
        cmd.SetAction(async (_, ct) =>
        {
            await SaveData(ct);
            TuiOutput.Write("Data saved");
        });
        return cmd;
    }

    private Command BuildSkipCommand()
    {
        var indexArg = new Argument<int?>("index") { Arity = ArgumentArity.ZeroOrOne };
        var cmd = new Command("skip", "Skip (remove) a URL at a given index in the queue") { indexArg };
        cmd.SetAction(parseResult =>
        {
            if (UrlQueue.Count == 0)
            {
                TuiOutput.Write("Queue is empty");
                return;
            }

            var i = parseResult.GetValue(indexArg) ?? 0;
            var normalizedIndex = Math.Abs(i);
            if (normalizedIndex >= UrlQueue.Count)
            {
                TuiOutput.Write("Index out of range");
                return;
            }

            string url;
            if (i < 0)
            {
                url = UrlQueue[^normalizedIndex];
                UrlQueue.RemoveAt(UrlQueue.Count - normalizedIndex);
            }
            else
            {
                url = UrlQueue[normalizedIndex];
                UrlQueue.RemoveAt(i);
            }

            TuiOutput.Write($"Skipping {url}");
        });
        return cmd;
    }

    private Command BuildTailCommand()
    {
        var cmd = new Command("tail", "Show the last queued URL without removing it");
        cmd.SetAction(_ => TuiOutput.Write(UrlQueue.Count == 0 ? "Queue is empty" : UrlQueue[^1]));
        return cmd;
    }

    #if DEBUG
    private Command BuildTestCommand()
    {
        var cmd = new Command("test", "Normalize all URLs currently stored in the history DB");
        cmd.SetAction(_ => NormalizeUrlsInDb());
        return cmd;
    }
    #endif

    private Command BuildVersionCommand()
    {
        var cmd = new Command("version", "Show the application version");
        cmd.Aliases.Add("v");
        cmd.SetAction(_ => TuiOutput.Write($"{Title} v{Version}"));
        return cmd;
    }

    // ---- Shared helpers (unchanged from original) ----

    private void PrintHistory()
    {
        Console.WriteLine("+----------------------------------------+");
        Console.WriteLine("| Directory Name | URL | Date | Num URLs |");
        Console.WriteLine("+----------------------------------------+");
        var history = HistoryDb.GetHistory(1, HistoryPageSize);
        foreach (var entry in history)
        {
            Console.WriteLine($"| {entry.DirectoryName} | {entry.Url} | {entry.Date} | {entry.NumUrls} |");
            Console.WriteLine("+----------------------------------------+");
        }
    }

    protected override void PauseForDebugging()
    {
        using var prompt = TuiInput.Prompt();
        TuiOutput.Write("Press any key to continue...");
        Console.ReadKey();
    }

    private static bool AskToReRipUrl(string url)
    {
        using var prompt = TuiInput.Prompt();
        TuiOutput.Write($"Re-rip url (y/n)? {url}", newLine: false);
        return Console.ReadLine() == "y";
    }

    /// <summary>Tells the user how to restart the failed rip, and starts listening for it.</summary>
    protected override void OnRipFailed(string url, int worker)
    {
        if (Console.IsInputRedirected)
        {
            return;
        }

        TuiOutput.Write($"Worker {worker} failed to rip {url}. Press R to restart failed rips while the others " +
                        "carry on, or C to clean start them (rip them from scratch).", LogEventLevel.Warning);
        lock (_restartWatchLock)
        {
            if (_restartWatch is not null)
            {
                return;
            }

            _restartWatch = new CancellationTokenSource();
            _restartWatchTask = WatchForRestarts(_restartWatch.Token);
        }
    }

    private async Task WatchForRestarts(CancellationToken cancellationToken)
    {
        try
        {
            // A clean start deletes download folders, so it waits for a Y first
            var confirmingCleanStart = false;
            while (!cancellationToken.IsCancellationRequested)
            {
                if (TuiInput.TryReadKey(out var key))
                {
                    if (confirmingCleanStart)
                    {
                        confirmingCleanStart = false;
                        if (key.Key == ConsoleKey.Y)
                        {
                            var cleaned = RestartFailedRips(cleanStart: true);
                            TuiOutput.Write(cleaned == 0
                                ? "No failed rips to clean start"
                                : $"Clean starting {cleaned} failed rip(s)");
                        }
                        else
                        {
                            TuiOutput.Write("Clean start canceled");
                        }
                    }
                    else if (key.Key == ConsoleKey.R)
                    {
                        var restarted = RestartFailedRips();
                        TuiOutput.Write(restarted == 0
                            ? "No failed rips to restart"
                            : $"Restarting {restarted} failed rip(s)");
                    }
                    else if (key.Key == ConsoleKey.C)
                    {
                        confirmingCleanStart = true;
                        TuiOutput.Write("Clean start every failed rip? Their download folders and saved progress " +
                                        "are deleted first. Press Y to confirm, any other key to cancel.",
                            LogEventLevel.Warning);
                    }
                }

                await Task.Delay(100, cancellationToken);
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    private async Task StopWatchingForRestarts()
    {
        CancellationTokenSource? watch;
        Task watchTask;
        lock (_restartWatchLock)
        {
            watch = _restartWatch;
            watchTask = _restartWatchTask;
            _restartWatch = null;
        }

        if (watch is null)
        {
            return;
        }

        await watch.CancelAsync();
        await watchTask;
        watch.Dispose();
    }

    private void HandleRejectedUrls(RejectedUrlsInfo failedUrls)
    {
        var urlsToRequeue = new List<RejectedUrlInfo>(failedUrls.Count);
        foreach (var failedUrl in failedUrls.Urls)
        {
            switch (failedUrl.Reason)
            {
                case QueueFailureReason.None:
                    break;
                case QueueFailureReason.AlreadyQueued:
                    TuiOutput.Write($"URL already queued: {failedUrl.Url}");
                    break;
                case QueueFailureReason.NotSupported:
                    TuiOutput.Write($"URL not supported: {failedUrl.Url}");
                    break;
                case QueueFailureReason.PreviouslyProcessed:
                    var reRip = ReRipBehavior switch
                    {
                        ReRipBehavior.Always => true,
                        ReRipBehavior.Never => false,
                        _ => AskToReRipUrl(failedUrl.Url),
                    };
                    if (reRip)
                    {
                        urlsToRequeue.Add(failedUrl);
                    }
                    else if (ReRipBehavior == ReRipBehavior.Never)
                    {
                        TuiOutput.Write($"Already ripped, skipping: {failedUrl.Url}");
                    }

                    break;
                default:
                    throw new InvalidOperationException("Invalid QueueFailureReason: " + failedUrl.Reason);
            }
        }

        RequeueUrls(failedUrls.WithRejectedUrls(urlsToRequeue));
    }
}