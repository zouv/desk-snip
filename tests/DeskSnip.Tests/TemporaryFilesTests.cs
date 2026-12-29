using System;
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

    [Fact]
    public void HardLinkAndCleanupExpiredWorkSafely()
    {
        var dir = Path.Combine(Path.GetTempPath(), "DeskSnip-temp-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var source = Path.Combine(dir, "source.bin");
            var link = Path.Combine(dir, "linked.bin");
            File.WriteAllText(source, "payload-123");
            Assert.True(TemporaryFiles.TryHardLink(source, link));
            Assert.Equal("payload-123", File.ReadAllText(link));
            File.Delete(source);
            Assert.Equal("payload-123", File.ReadAllText(link));

            var expired = Path.Combine(dir, "old.tmp");
            File.WriteAllText(expired, "old");
            File.SetLastWriteTimeUtc(expired, DateTime.UtcNow.AddHours(-30));
            var removed = TemporaryFiles.CleanupExpired(TimeSpan.FromHours(24), dir);
            Assert.Equal(1, removed);
            Assert.False(File.Exists(expired));
            Assert.True(File.Exists(link));
        }
        finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
    }
}
