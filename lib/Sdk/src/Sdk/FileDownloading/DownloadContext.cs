using NicheImageRipper.Sdk.Driver;
using Serilog;

namespace NicheImageRipper.Sdk.FileDownloading;

public sealed class DownloadContext
{
    public required Dictionary<string, string> RequestHeaders { get; init; }
    public required WebDriver WebDriver { get; init; }
    public required HttpClient Session { get; init; }
    public required string SiteName { get; init; }
    public required float SleepTime { get; init; }
    public required ILogger Logger { get; init; }
    public required IReadOnlyList<IRequestHeaderModifier> HeaderModifiers { get; init; }
    public required IReadOnlyList<IDownloadErrorHandler> ErrorHandlers { get; init; }

    /// <summary>Site-specific handling for exceptions that never produce an HTTP response to inspect.</summary>
    public IReadOnlyList<IDownloadExceptionHandler> ExceptionHandlers { get; init; } = [];
    public required IReadOnlyList<IPostDownloadValidator> PostDownloadValidators { get; init; }

    /// <summary>Site-specific overrides of the minimum downloaded file size.</summary>
    public IReadOnlyList<IMinimumFileSizeRule> MinimumFileSizeRules { get; init; } = [];
}