using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using NicheImageRipper.Service.Controllers;

namespace NicheImageRipper.Service.Tests;

public class StateControllerTest
{
    private readonly SavingRipper _ripper = new();
    private StateController Controller => new(NullLogger<StateController>.Instance, _ripper);

    [Fact]
    public async Task SaveRespondsOnlyAfterTheSaveFinishes()
    {
        var response = Controller.Save();
        Assert.False(response.IsCompleted);

        _ripper.FinishSave();

        Assert.IsType<OkResult>(await response);
    }

    [Fact]
    public async Task SaveCannotBeCancelledByTheRequest()
    {
        var response = Controller.Save();
        _ripper.FinishSave();
        await response;

        Assert.False(_ripper.SaveToken.CanBeCanceled);
    }

    [Fact]
    public async Task SaveErrorsReachTheCaller()
    {
        var response = Controller.Save();
        _ripper.FailSave(new IOException("disk gone"));

        await Assert.ThrowsAsync<IOException>(() => response);
    }

    [Theory]
    [InlineData("https://b.test/1")]
    [InlineData(null)]
    public async Task SkipFileGoesToTheRequestedRip(string? url)
    {
        var response = await Controller.SkipCurrentFile(url);

        Assert.IsType<OkObjectResult>(response.Result);
        Assert.Equal(url, _ripper.SkippedIn);
    }

    private sealed class SavingRipper : NotImplementedRipperSingleton
    {
        public string? SkippedIn { get; private set; } = "not skipped";

        public override Task<bool> SkipCurrentFile(string? url = null, CancellationToken cancellationToken = default)
        {
            SkippedIn = url;
            return Task.FromResult(true);
        }

        private readonly TaskCompletionSource _save = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public CancellationToken SaveToken { get; private set; }

        public void FinishSave() => _save.SetResult();
        public void FailSave(Exception exception) => _save.SetException(exception);

        public override Task Save(CancellationToken cancellationToken = default)
        {
            SaveToken = cancellationToken;
            return _save.Task;
        }
    }
}
