using System;
using System.IO;
using System.Runtime.InteropServices;

namespace DeskSnip.Core;

/// <summary>应用临时文件的统一入口：都放在系统临时目录下的专用子目录，不污染临时目录根。</summary>
public static class TemporaryFiles
{
    public const string FolderName = "DeskSnip";
    public static string Root => Path.Combine(Path.GetTempPath(), FolderName);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CreateHardLink(string lpFileName, string lpExistingFileName, IntPtr lpSecurityAttributes);

    /// <summary>在专用子目录中生成唯一临时文件路径；只创建目录，不创建文件。</summary>
    public static string NewPath(string prefix, string extension)
    {
        Directory.CreateDirectory(Root);
        return Path.Combine(Root, prefix + "-" + Guid.NewGuid().ToString("N") + extension);
    }

    /// <summary>同卷优先创建 NTFS 硬链接（零拷贝、毫秒级）；跨卷或失败时回退为普通复制。</summary>
    public static bool TryHardLink(string source, string destination)
    {
        if (string.IsNullOrEmpty(source) || string.IsNullOrEmpty(destination) || !File.Exists(source)) return false;
        try
        {
            var directory = Path.GetDirectoryName(destination);
            if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
            if (File.Exists(destination)) File.Delete(destination);
            return CreateHardLink(destination, source, IntPtr.Zero);
        }
        catch (Exception) { return false; }
    }

    /// <summary>清理专用临时目录中超过指定保留期的旧文件；占用中或删除失败静默跳过。</summary>
    public static int CleanupExpired(TimeSpan maxAge, string? directory = null)
    {
        var target = directory ?? Root;
        if (!Directory.Exists(target)) return 0;
        var cutoff = DateTime.UtcNow - maxAge;
        var removed = 0;
        try
        {
            foreach (var file in Directory.EnumerateFiles(target))
            {
                try
                {
                    if (File.GetLastWriteTimeUtc(file) > cutoff) continue;
                    File.Delete(file);
                    removed++;
                }
                catch (Exception) { }
            }
        }
        catch (Exception) { }
        return removed;
    }
}
