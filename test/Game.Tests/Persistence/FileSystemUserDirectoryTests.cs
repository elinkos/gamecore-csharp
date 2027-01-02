using Game.Foundation.Hosting.Persistence;

namespace Game.Tests.Persistence;

/// <summary>
/// A 组：<see cref="FileSystemUserDirectory"/> 路径解析器（P0）。
/// 每个用例独立临时根目录；机器绝对路径一律在运行时由 Path API 构造（守卫 C1 禁止硬编码盘符）。
/// </summary>
public sealed class FileSystemUserDirectoryTests : IDisposable
{
    private readonly string _root = CreateTempRoot();

    [Fact]
    public void A1_NestedLogicalPath_ResolvesUnderRoot()
    {
        var directory = new FileSystemUserDirectory(_root);

        var resolved = directory.ResolveAbsolutePath("saves/save-slot-1.json");

        Assert.Equal(Path.GetFullPath(Path.Combine(_root, "saves", "save-slot-1.json")), resolved);
        Assert.StartsWith(Path.GetFullPath(_root), resolved, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("saves/save-slot-1.json")]
    [InlineData("saves\\save-slot-1.json")]
    [InlineData(".\\saves/save-slot-1.json")]
    public void A2_ForwardAndBackslashSeparators_AreEquivalent(string logicalPath)
    {
        var directory = new FileSystemUserDirectory(_root);

        var resolved = directory.ResolveAbsolutePath(logicalPath);

        Assert.Equal(
            Path.GetFullPath(Path.Combine(_root, "saves", "save-slot-1.json")),
            resolved,
            StringComparer.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("../escape.json")]
    [InlineData("saves/../escape.json")]
    [InlineData("saves/../../escape.json")]
    [InlineData("saves\\..\\escape.json")]
    [InlineData("..")]
    [InlineData("../")]
    [InlineData("saves/sub/../../x.json")]
    public void A3_DotDotSegment_IsRejected(string logicalPath)
    {
        var directory = new FileSystemUserDirectory(_root);

        Assert.Throws<ArgumentException>(() => directory.ResolveAbsolutePath(logicalPath));
    }

    [Theory]
    [InlineData("drive")]
    [InlineData("unc")]
    [InlineData("leading-slash")]
    [InlineData("leading-backslash")]
    [InlineData("drive-relative")]
    public void A4_RootedPath_IsRejected(string kind)
    {
        var directory = new FileSystemUserDirectory(_root);
        var rooted = kind switch
        {
            "drive" => Path.GetPathRoot(_root) + "x",                                      // C:\x
            "unc" => new string(Path.DirectorySeparatorChar, 2) + "server/share/x",        // \\server\share\x
            "leading-slash" => "/x",
            "leading-backslash" => "\\x",
            "drive-relative" => Path.GetPathRoot(_root)!.TrimEnd(Path.DirectorySeparatorChar) + ":x", // C:x
            _ => throw new InvalidOperationException("Unknown kind."),
        };

        Assert.Throws<ArgumentException>(() => directory.ResolveAbsolutePath(rooted));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\t")]
    public void A5_EmptyOrWhitespaceLogicalPath_IsRejected(string logicalPath)
    {
        var directory = new FileSystemUserDirectory(_root);

        Assert.Throws<ArgumentException>(() => directory.ResolveAbsolutePath(logicalPath));
    }

    [Fact]
    public void A5_NullLogicalPath_IsRejectedWithArgumentNullException()
    {
        var directory = new FileSystemUserDirectory(_root);

        Assert.Throws<ArgumentNullException>(() => directory.ResolveAbsolutePath(null!));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void A6_EmptyOrWhitespaceRootDirectory_IsRejected(string rootDirectory)
    {
        Assert.Throws<ArgumentException>(() => new FileSystemUserDirectory(rootDirectory));
    }

    [Fact]
    public void A6_NullRootDirectory_IsRejectedWithArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => new FileSystemUserDirectory(null!));
    }

    [Fact]
    public void A7_RootWithTrailingSeparator_IsAcceptedAndEquivalent()
    {
        var withTrailing = new FileSystemUserDirectory(_root + Path.DirectorySeparatorChar);
        var withoutTrailing = new FileSystemUserDirectory(_root);

        Assert.Equal(
            withoutTrailing.ResolveAbsolutePath("saves/save-slot-2.json"),
            withTrailing.ResolveAbsolutePath("saves/save-slot-2.json"),
            StringComparer.OrdinalIgnoreCase);
    }

    [Fact]
    public void A8_DotSegment_IsAllowedAndResolvesToRoot()
    {
        var directory = new FileSystemUserDirectory(_root);

        var resolved = directory.ResolveAbsolutePath("./saves/./save-slot-3.json");

        Assert.Equal(
            Path.GetFullPath(Path.Combine(_root, "saves", "save-slot-3.json")),
            resolved,
            StringComparer.OrdinalIgnoreCase);
    }

    [Fact]
    public void A9_UnicodeRootAndLogicalPath_ResolveCorrectly()
    {
        var unicodeRoot = Path.Combine(_root, "照夜天涯 用户目录");
        var directory = new FileSystemUserDirectory(unicodeRoot);

        var resolved = directory.ResolveAbsolutePath("存档/槽位 一.json");

        Assert.Equal(Path.GetFullPath(Path.Combine(unicodeRoot, "存档", "槽位 一.json")), resolved);
    }

    [Fact]
    public void A10_RandomLegalPaths_NeverEscapeRoot()
    {
        // 性质测试：固定种子生成 20 个合法随机逻辑路径（含 '.' 段、多级嵌套、Unicode 段），
        // 解析结果相对根目录的相对路径不得以 ".." 开头，且必须是根下的绝对路径。
        var directory = new FileSystemUserDirectory(_root);
        var segments = new[]
        {
            "saves", "存档", "profile data", "a.b.c", "#hash", "x&y", "nested", "深/层",
        };
        var random = new Random(20261201);
        var fullRoot = Path.GetFullPath(_root);

        for (var i = 0; i < 20; i++)
        {
            var depth = random.Next(1, 5);
            var parts = new List<string>();
            for (var depthIndex = 0; depthIndex < depth; depthIndex++)
            {
                parts.Add(segments[random.Next(segments.Length)]);
            }

            var logicalPath = string.Join('/', parts) + $"/file-{i}.json";
            var resolved = directory.ResolveAbsolutePath(logicalPath);
            var relative = Path.GetRelativePath(fullRoot, resolved);

            Assert.False(relative.StartsWith("..", StringComparison.Ordinal), $"{logicalPath} escaped root: {relative}");
            Assert.StartsWith(fullRoot, resolved, StringComparison.OrdinalIgnoreCase);
            Assert.False(Path.IsPathRooted(relative), $"{logicalPath} relative part must stay relative: {relative}");
        }
    }

    [Fact]
    public void A11_Constructor_HasNoDirectorySideEffects()
    {
        var notYetCreated = Path.Combine(_root, "not-created-yet");

        var directory = new FileSystemUserDirectory(notYetCreated);
        var resolved = directory.ResolveAbsolutePath("saves/save-slot-1.json");

        Assert.False(Directory.Exists(notYetCreated));
        Assert.False(Directory.Exists(Path.Combine(notYetCreated, "saves")));
        Assert.False(File.Exists(resolved));
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_root))
            {
                Directory.Delete(_root, recursive: true);
            }
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    private static string CreateTempRoot()
    {
        var root = Path.Combine(Path.GetTempPath(), "iml-user-dir-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        return root;
    }
}
