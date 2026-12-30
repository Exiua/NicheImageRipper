using NicheImageRipper.Core.FileDownloading;

namespace NicheImageRipper.Core.Tests;

public sealed class PostProcessCommandTest : IDisposable
{
    private const string Folder = @"D:\Rips\Some Gallery";

    private readonly string _directory = Path.Combine(Path.GetTempPath(), $"nir post process tests {Guid.NewGuid():N}");

    public PostProcessCommandTest()
    {
        Directory.CreateDirectory(_directory);
    }

    public void Dispose()
    {
        Directory.Delete(_directory, recursive: true);
    }

    [Fact]
    public void AppendsFolderWhenTokenIsMissing()
    {
        var (program, arguments) = PostProcessCommand.Build("post.bat --verbose", Folder)!.Value;

        Assert.Equal("post.bat", program);
        Assert.Equal(["--verbose", Folder], arguments);
    }

    [Fact]
    public void AppendsFolderToBareProgram()
    {
        var (program, arguments) = PostProcessCommand.Build("post.bat", Folder)!.Value;

        Assert.Equal("post.bat", program);
        Assert.Equal([Folder], arguments);
    }

    [Fact]
    public void ReplacesTokenWhereItIs()
    {
        var (program, arguments) = PostProcessCommand.Build("python post.py $1 --verbose", Folder)!.Value;

        Assert.Equal("python", program);
        Assert.Equal(["post.py", Folder, "--verbose"], arguments);
    }

    [Fact]
    public void ReplacesTokenInsideAnArgumentAndEveryTime()
    {
        var (_, arguments) = PostProcessCommand.Build("tool --in=$1 --out=$1", Folder)!.Value;

        Assert.Equal([$"--in={Folder}", $"--out={Folder}"], arguments);
    }

    [Fact]
    public void QuotesKeepSpacesAndAreRemoved()
    {
        var (program, arguments) =
            PostProcessCommand.Build(@"""C:\Program Files\Python\python.exe"" ""D:\My Scripts\post.py"" ""$1""", Folder)!.Value;

        Assert.Equal(@"C:\Program Files\Python\python.exe", program);
        Assert.Equal([@"D:\My Scripts\post.py", Folder], arguments);
    }

    [Fact]
    public void KeepsBackslashesBeforeQuotes()
    {
        var (_, arguments) = PostProcessCommand.Build(@"tool ""D:\out dir\"" $1", Folder)!.Value;

        Assert.Equal([@"D:\out dir\", Folder], arguments);
    }

    [Fact]
    public void KeepsEmptyQuotedArgument()
    {
        var (_, arguments) = PostProcessCommand.Build(@"tool """" $1", Folder)!.Value;

        Assert.Equal(["", Folder], arguments);
    }

    [Fact]
    public void RunsAnExistingFileWithUnquotedSpacesAsItIs()
    {
        var script = Path.Combine(_directory, "my post.bat");
        File.WriteAllText(script, "");

        var (program, arguments) = PostProcessCommand.Build($"  {script} ", Folder)!.Value;

        Assert.Equal(script, program);
        Assert.Equal([Folder], arguments);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void ReturnsNullWithoutAProgram(string? setting)
    {
        Assert.Null(PostProcessCommand.Build(setting, Folder));
    }

    [Fact]
    public void JoinQuotesOnlyWhatNeedsIt()
    {
        var setting = PostProcessCommand.Join([@"D:\My Scripts\post.bat", "--in=$1", ""]);

        Assert.Equal(@"""D:\My Scripts\post.bat"" --in=$1 """"", setting);
        Assert.Equal([@"D:\My Scripts\post.bat", "--in=$1", ""], PostProcessCommand.Parse(setting));
    }
}
