using System.Runtime.InteropServices;
using NicheImageRipper.Sdk.Utility;

namespace NicheImageRipper.Sdk.Tests;

public sealed class FfmpegProviderTest : IDisposable
{
    private const string Exe = "ffmpeg-test.exe";
    private readonly string _directory = Path.Combine(Path.GetTempPath(), $"nir-ffmpeg-{Guid.NewGuid():N}");

    public FfmpegProviderTest()
    {
        Directory.CreateDirectory(_directory);
    }

    public void Dispose()
    {
        Directory.Delete(_directory, recursive: true);
    }

    private string CreateFile(params string[] parts)
    {
        var path = Path.Combine([_directory, ..parts]);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "");
        return path;
    }

    [Fact]
    public void FindOnPathReturnsTheFirstFolderThatHasIt()
    {
        var empty = Directory.CreateDirectory(Path.Combine(_directory, "empty")).FullName;
        var first = CreateFile("a", Exe);
        CreateFile("b", Exe);
        var pathVariable = string.Join(Path.PathSeparator,
            empty, $"\"{Path.GetDirectoryName(first)}\"", Path.Combine(_directory, "b"));

        Assert.Equal(first, FfmpegProvider.FindOnPath(pathVariable, Exe));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void FindOnPathWithNoPathFindsNothing(string? pathVariable)
    {
        Assert.Null(FfmpegProvider.FindOnPath(pathVariable, Exe));
    }

    [Fact]
    public void ConfiguredPathCanBeTheExecutable()
    {
        var exe = CreateFile("custom", Exe);
        Assert.Equal(exe, FfmpegProvider.ResolveConfiguredPath($"  \"{exe}\" ", Exe));
    }

    [Fact]
    public void ConfiguredPathCanBeItsFolderOrTheFolderAboveBin()
    {
        var exe = CreateFile("ffmpeg-build", "bin", Exe);
        Assert.Equal(exe, FfmpegProvider.ResolveConfiguredPath(Path.Combine(_directory, "ffmpeg-build", "bin"), Exe));
        Assert.Equal(exe, FfmpegProvider.ResolveConfiguredPath(Path.Combine(_directory, "ffmpeg-build"), Exe));
    }

    [Fact]
    public void MissingConfiguredPathResolvesToNothing()
    {
        Assert.Null(FfmpegProvider.ResolveConfiguredPath(Path.Combine(_directory, "nope", Exe), Exe));
        Assert.Null(FfmpegProvider.ResolveConfiguredPath(_directory, Exe));
        Assert.Null(FfmpegProvider.ResolveConfiguredPath("  ", Exe));
    }

    [Theory]
    [InlineData(true, false, Architecture.X64, "ffmpeg-master-latest-win64-gpl.zip")]
    [InlineData(true, false, Architecture.X86, "ffmpeg-master-latest-win32-gpl.zip")]
    [InlineData(true, false, Architecture.Arm64, "ffmpeg-master-latest-winarm64-gpl.zip")]
    [InlineData(false, true, Architecture.X64, "ffmpeg-master-latest-linux64-gpl.tar.xz")]
    [InlineData(false, true, Architecture.Arm64, "ffmpeg-master-latest-linuxarm64-gpl.tar.xz")]
    [InlineData(false, true, Architecture.X86, null)]
    [InlineData(false, false, Architecture.Arm64, null)] // macOS: no build published
    public void AssetNameMatchesThePublishedBuilds(bool windows, bool linux, Architecture arch, string? expected)
    {
        Assert.Equal(expected, FfmpegProvider.GetAssetName(windows, linux, arch));
    }

    [Fact]
    public void ParseChecksumFindsTheExactFile()
    {
        const string checksums = """
                                 AAAA  ffmpeg-master-latest-win64-gpl-shared.zip
                                 BBBB  ffmpeg-master-latest-win64-gpl.zip
                                 cccc *ffmpeg-master-latest-linux64-gpl.tar.xz

                                 """;

        Assert.Equal("bbbb", FfmpegProvider.ParseChecksum(checksums, "ffmpeg-master-latest-win64-gpl.zip"));
        Assert.Equal("cccc", FfmpegProvider.ParseChecksum(checksums, "ffmpeg-master-latest-linux64-gpl.tar.xz"));
        Assert.Null(FfmpegProvider.ParseChecksum(checksums, "ffmpeg-master-latest-winarm64-gpl.zip"));
    }
}
