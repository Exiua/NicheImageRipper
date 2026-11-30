using System.Net;

namespace NHentaiApi.Models.Responses;

public class GetResponse<T>
{
    public GetResult Result { get; init; }

    public T? Data { get; init; }

    public string? Message { get; init; }

    public Exception? Exception { get; init; }

    /// <summary>
    /// The HTTP status code, when the request got a response.
    /// </summary>
    public HttpStatusCode? StatusCode { get; init; }

    /// <summary>
    /// How long the API asked to wait before retrying, when rate limited.
    /// </summary>
    public TimeSpan? RetryAfter { get; init; }

    public bool IsSuccess => Result == GetResult.Success;
    public bool IsRateLimited => Result == GetResult.RateLimited;
    public bool IsError => Result == GetResult.Error;

    public static GetResponse<T> Success(T data) =>
        new()
        {
            Result = GetResult.Success,
            Data = data,
            StatusCode = HttpStatusCode.OK
        };

    public static GetResponse<T> RateLimited(string message, TimeSpan? retryAfter = null) =>
        new()
        {
            Result = GetResult.RateLimited,
            Message = message,
            StatusCode = HttpStatusCode.TooManyRequests,
            RetryAfter = retryAfter
        };

    public static GetResponse<T> Error(
        string message,
        Exception? exception = null,
        HttpStatusCode? statusCode = null) =>
        new()
        {
            Result = GetResult.Error,
            Message = message,
            Exception = exception,
            StatusCode = statusCode
        };
}
