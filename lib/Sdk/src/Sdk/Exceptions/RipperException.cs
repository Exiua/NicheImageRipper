namespace NicheImageRipper.Sdk.Exceptions;

public class RipperException : Exception
{
    public RipperException()
    {
    }

    public RipperException(string message) : base(message)
    {
    }

    public RipperException(string message, Exception inner) : base(message, inner)
    {
    }

    /// <summary>
    ///     False when trying the rip again can't help and may make things worse (e.g. the site is rate-limiting logins),
    ///     so the ripper gives up on the URL at once instead of using up its remaining attempts.
    /// </summary>
    public bool Retryable { get; init; } = true;
}