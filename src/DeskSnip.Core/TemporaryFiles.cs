using System;
using System.IO;

namespace DeskSnip.Core;

/// <summary>应用临时文件的统一入口：都放在系统临时目录下的专用子目录，不污染临时目录根。</summary>
public static class TemporaryFiles
{
    public const string FolderName = "DeskSnip";
    public static string Root => Path.Combine(Path.GetTempPath(), FolderName);

    /// <summary>在专用子目录中生成唯一临时文件路径；只创建目录，不创建文件。</summary>
    public static string NewPath(string prefix, string extension)
    {
        Directory.CreateDirectory(Root);
        return Path.Combine(Root, prefix + "-" + Guid.NewGuid().ToString("N") + extension);
    }
}
