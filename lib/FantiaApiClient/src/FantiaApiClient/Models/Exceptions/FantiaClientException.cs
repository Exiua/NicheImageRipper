using System.Net;

namespace FantiaApiClient.Models.Exceptions;

public class FantiaClientException : Exception
{
    public HttpStatusCode? StatusCode { get; }

    public FantiaClientException(string message, HttpStatusCode? statusCode = null) : base(message)
    {
        StatusCode = statusCode;
    }
}
