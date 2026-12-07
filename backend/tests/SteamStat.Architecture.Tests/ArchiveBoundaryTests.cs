using FluentAssertions;

namespace SteamStat.Architecture.Tests;

/// <summary>
/// 共用数据层 SteamStat.Archive 同时被桌面 Host 和自建服务端引用：不能依赖 Electron，也不能反向引用任一宿主。
/// </summary>
[TestFixture]
public sealed class ArchiveBoundaryTests
{
    [Test]
    public void Archive_DoesNotReferenceElectronOrAnyHost()
    {
        var project = File.ReadAllText(RepoFile("backend", "src", "SteamStat.Archive", "SteamStat.Archive.csproj"));
        project.Should().NotContain("ElectronNET")
            .And.NotContain("ElectronNet.csproj")
            .And.NotContain("SteamStat.Server.csproj")
            .And.NotContain("SteamStat.Platform.");

        foreach (var file in SourceFiles(RepoFile("backend", "src", "SteamStat.Archive")))
        {
            var source = File.ReadAllText(file);
            source.Should().NotContain("using ElectronNET", $"{file} belongs to the shared data layer");
            System.Text.RegularExpressions.Regex.IsMatch(source, @"\bElectron\.(?!NET\b)[A-Z]").Should().BeFalse($"{file} must not call Electron APIs");
        }
    }

    private static IEnumerable<string> SourceFiles(string root)
        => Directory.GetFiles(root, "*.cs", SearchOption.AllDirectories)
            .Where(file => !file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                           && !file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal));

    private static string RepoFile(params string[] segments) => Path.Combine([RepoRoot(), .. segments]);

    private static string RepoRoot()
    {
        var directory = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "SteamStat.slnx")))
            directory = directory.Parent;
        return directory?.FullName ?? throw new DirectoryNotFoundException("Repository root not found.");
    }
}
