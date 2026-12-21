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

    [Theory]
    [InlineData("https://a.test/1", false, true)]
    [InlineData("https://a.test/1", true, true)]
    [InlineData("https://b.test/1", false, false)]
    public void RestartGoesToTheRequestedRip(string url, bool cleanStart, bool restarted)
    {
        var response = Controller.RestartRip(url, cleanStart);

        Assert.Equal(restarted, Assert.IsType<OkObjectResult>(response.Result).Value);
        Assert.Equal(url, _ripper.RestartedIn);
        Assert.Equal(cleanStart, _ripper.CleanStartRequested);
    }

    private sealed class SavingRipper : NotImplementedRipperSingleton
    {
        public string? SkippedIn { get; private set; } = "not skipped";
        public string? RestartedIn { get; private set; }
        public bool CleanStartRequested { get; private set; }

        // Only a.test/1 has a failed rip waiting
        public override bool RestartRip(string url, bool cleanStart = false)
        {
            RestartedIn = url;
            CleanStartRequested = cleanStart;
            return url == "https://a.test/1";
        }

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
