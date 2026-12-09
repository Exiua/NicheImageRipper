using System.Net.Sockets;
using NicheImageRipper.Sdk.FileDownloading;

namespace NicheImageRipper.Sdk.Tests;

public class ForcedDisconnectTest
{
    private const string TransportReadFailed =
        "Unable to read data from the transport connection: An existing connection was forcibly closed by the remote host.";

    [Fact]
    public void ResetWhileReadingBodyIsDetected()
    {
        var e = new IOException(TransportReadFailed, new SocketException((int)SocketError.ConnectionReset));

        Assert.True(GenericHttpDownloadStrategy.IsForcedDisconnect(e));
    }

    [Fact]
    public void ResetWhileSendingIsDetected()
    {
        var e = new HttpRequestException("An error occurred while sending the request.",
            new IOException(TransportReadFailed, new SocketException((int)SocketError.ConnectionAborted)));

        Assert.True(GenericHttpDownloadStrategy.IsForcedDisconnect(e));
    }

    [Fact]
    public void OtherSocketErrorsAreNotForcedDisconnects()
    {
        Assert.False(GenericHttpDownloadStrategy.IsForcedDisconnect(
            new HttpRequestException("refused", new SocketException((int)SocketError.ConnectionRefused))));
        Assert.False(GenericHttpDownloadStrategy.IsForcedDisconnect(new IOException("The response ended prematurely.")));
    }
}
