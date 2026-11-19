using NicheImageRipper.Sdk.DataStructures;
using NicheImageRipper.Sdk.Enums;
using NicheImageRipper.Sdk.Utility;

namespace NicheImageRipper.Sdk.Tests;

public class FilesystemUtilityTest
{
    [Theory]
    [InlineData("file.jpg", "file.jpg")]
    [InlineData("sub/dir/file.jpg", "subdirfile.jpg")]
    [InlineData("  fi?le:name*.jpg  ", "filename.jpg")]
    [InlineData("...", "")]
    public void CleanPathStemRemovesSeparators(string input, string expected)
    {
        Assert.Equal(expected, FilesystemUtility.CleanPathStem(input));
    }

    [Theory]
    [InlineData("file.jpg", "file.jpg")]
    [InlineData("sub/dir/file.jpg", "sub/dir/file.jpg")]
    [InlineData(@"sub\dir\file.jpg", "sub/dir/file.jpg")]
    [InlineData("sub:dir/fi?le.jpg", "subdir/file.jpg")]
    [InlineData("sub//dir/", "sub/dir")]
    [InlineData("/absolute/file.jpg", "absolute/file.jpg")]
    [InlineData("./file.jpg", "file.jpg")]
    [InlineData("../../evil.jpg", "evil.jpg")]
    [InlineData(@"sub\..\..\evil.jpg", "sub/evil.jpg")]
    [InlineData("C:/Windows/evil.jpg", "C/Windows/evil.jpg")]
    [InlineData("../..", "")]
    public void CleanPathStemPreservingSeparatorsStaysRelative(string input, string expected)
    {
        Assert.Equal(expected, FilesystemUtility.CleanPathStem(input, preserveSeparators: true));
    }

    [Theory]
    [InlineData(FilenameCleaning.None, "sub/fi?le.jpg")]
    [InlineData(FilenameCleaning.PreserveSubdirectories, "sub/file.jpg")]
    [InlineData(FilenameCleaning.Full, "subfile.jpg")]
    public void FileLinkAppliesFilenameCleaning(FilenameCleaning cleaning, string expected)
    {
        var link = FileLink.WithFilename("https://example.com/x", "../sub/fi?le.jpg", FilenameScheme.Original,
            filenameCleaning: cleaning);

        Assert.Equal(expected, link.Filename);
    }

    [Theory]
    [InlineData("file.jpg", "file.jpg")]
    [InlineData("sub/fi?le.jpg", "sub/fi?le.jpg")]
    [InlineData(@"sub\file.jpg", "sub/file.jpg")]
    [InlineData("../../evil.jpg", "evil.jpg")]
    [InlineData(@"..\..\evil.jpg", "evil.jpg")]
    [InlineData("/etc/evil", "etc/evil")]
    [InlineData(@"C:\Windows\evil.jpg", "C/Windows/evil.jpg")]
    [InlineData("C:evil.jpg", "Cevil.jpg")]
    [InlineData("./a/./b.jpg", "a/b.jpg")]
    [InlineData("..", "")]
    public void SanitizeRelativePathStaysRelative(string input, string expected)
    {
        Assert.Equal(expected, FilesystemUtility.SanitizeRelativePath(input));
    }

    [Theory]
    [InlineData("%2E%2E%2F%2E%2E%2Fevil.jpg")]
    [InlineData("..%2F..%2Fevil.jpg")]
    [InlineData("%2Fetc%2Fevil.jpg")]
    public void FileLinkUnescapedFilenameCannotEscape(string filename)
    {
        var link = FileLink.WithFilename("https://example.com/x", filename, FilenameScheme.Original);

        Assert.True(FilesystemUtility.IsWithinDirectory(Path.GetTempPath(), link.Filename), link.Filename);
    }

    [Fact]
    public void FileLinkUrlDerivedFilenameCannotEscape()
    {
        var link = FileLink.Create("https://example.com/..%2F..%2Fevil.jpg", FilenameScheme.Original);

        Assert.True(FilesystemUtility.IsWithinDirectory(Path.GetTempPath(), link.Filename), link.Filename);
    }

    [Theory]
    [InlineData("file.jpg", true)]
    [InlineData("sub/file.jpg", true)]
    [InlineData("", true)]
    [InlineData("a/../file.jpg", true)]
    [InlineData("../file.jpg", false)]
    [InlineData("sub/../../file.jpg", false)]
    [InlineData("..", false)]
    public void IsWithinDirectoryDetectsEscapes(string relativePath, bool expected)
    {
        var root = Path.Combine(Path.GetTempPath(), "rip");

        Assert.Equal(expected, FilesystemUtility.IsWithinDirectory(root, relativePath));
    }

    [Fact]
    public void IsWithinDirectoryRejectsAbsolutePaths()
    {
        var root = Path.Combine(Path.GetTempPath(), "rip");
        var outside = Path.Combine(Path.GetTempPath(), "elsewhere", "file.jpg");

        Assert.False(FilesystemUtility.IsWithinDirectory(root, outside));
    }

    [Fact]
    public void IsWithinDirectoryRejectsSiblingWithSharedPrefix()
    {
        var root = Path.Combine(Path.GetTempPath(), "rip");

        Assert.False(FilesystemUtility.IsWithinDirectory(root, "../rip2/file.jpg"));
    }
}
