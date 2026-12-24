using SteamKit2;

namespace SteamApiClient;

public sealed class SteamApiException : Exception
{
    public SteamApiException(string message, EResult? result = null) : base(message)
    {
        Result = result;
    }

    public SteamApiException(string message, Exception innerException) : base(message, innerException)
    {
    }

    public SteamApiException(string message, EResult result, Exception innerException) : base(message, innerException)
    {
        Result = result;
    }

    /// <summary>
    ///     True when retrying won't help and may make things worse: Steam is throttling logons, the password is wrong,
    ///     or nobody entered the Steam Guard code.
    /// </summary>
    public bool IsPermanentLogonFailure => Result is EResult.RateLimitExceeded or EResult.AccountLoginDeniedThrottle
        or EResult.InvalidPassword or EResult.Cancelled;

    /// <summary>The Steam result code that caused the failure, if there was one.</summary>
    public EResult? Result { get; }
}
