namespace Game.Content.Loading;

/// <summary>
/// 从文件系统目录装载内容包。内容清单与装载逻辑统一在
/// <see cref="ContentPackageLayout"/> / <see cref="ContentPackageReader"/>，
/// 本文件不再维护独立的内容文件清单（修复与 GodotContentPackageLoader 的双清单漂移）。
/// </summary>
public sealed partial class JsonContentLoader
{
    public ContentPackage LoadPackageFromDirectory(string directoryPath) =>
        ContentPackageReader.Read(new FileSystemContentSource(directoryPath));
}
