using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using NicheImageRipper.Core.DataStructures;
using NicheImageRipper.Service.Controllers;
using NicheImageRipper.Service.Models.Responses;

namespace NicheImageRipper.Service.Tests;

public class QueueControllerTest
{
    private readonly ConcurrentRipper _ripper = new();
    private QueueController Controller => new(NullLogger<QueueController>.Instance, _ripper);

    [Fact]
    public void ActiveRipsListsEveryRip()
    {
        var response = Controller.GetActiveRips();

        var ok = Assert.IsType<OkObjectResult>(response.Result);
        Assert.Equal(_ripper.Active, ok.Value);
    }

    [Theory]
    [InlineData("https://b.test/1")]
    [InlineData(null)]
    public void FilesComeFromTheRequestedRip(string? url)
    {
        var response = Controller.GetCurrentRipFiles(url);

        var ok = Assert.IsType<OkObjectResult>(response.Result);
        Assert.Equal(url, ((CurrentRipFiles)ok.Value!).Url);
    }

    private sealed class ConcurrentRipper : NotImplementedRipperSingleton
    {
        public ActiveRipsResponse Active { get; } =
            new([new ActiveRip("https://a.test/1", 2, 10, 1), new ActiveRip("https://b.test/1", 0, 0, 2)], Paused: false);

        public override ActiveRipsResponse GetActiveRips() => Active;

        // Echoes the URL asked for, so the test can tell it was passed through
        public override CurrentRipFiles GetCurrentRipFiles(string? url = null) => new(url, null, false, []);
    }
}
