using System.IO;
using DeskSnip.Core;
using Xunit;

namespace DeskSnip.Tests;

public sealed class TemporaryFilesTests
{
    [Fact]
    public void NewPathStaysInDedicatedSubdirectory()
    {
        var first = TemporaryFiles.NewPath("unit", ".mp4");
        var second = TemporaryFiles.NewPath("unit", ".mp4");
        Assert.Equal(TemporaryFiles.Root, Path.GetDirectoryName(first));
        Assert.Equal(TemporaryFiles.Root, Path.GetDirectoryName(second));
        Assert.NotEqual(first, second);
        Assert.True(Directory.Exists(TemporaryFiles.Root));
        Assert.StartsWith("unit-", Path.GetFileName(first));
        Assert.EndsWith(".mp4", first);
    }
}
