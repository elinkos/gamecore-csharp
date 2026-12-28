namespace Game.Foundation.Hosting.Persistence;

/// <summary>
/// 用户目录端口：把相对于"用户数据目录"的逻辑路径（'/' 分隔，如 "saves/save-slot-1.json"）
/// 解析为宿主平台的绝对路径。本地存储（Local*Store）只依赖本端口与逻辑路径，
/// 不再绑定任何具体引擎的路径协议；换宿主只需提供一个适配器实现。
/// </summary>
public interface IUserDirectory
{
    string ResolveAbsolutePath(string logicalPath);
}
