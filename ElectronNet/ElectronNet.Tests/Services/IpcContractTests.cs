using ElectronNet.Hosting;
using FluentAssertions;
using GenerateIpcContracts;
using SteamStat.Contracts.Ipc;

namespace ElectronNet.Tests.Services;

[TestFixture]
public sealed class IpcContractTests
{
    [Test]
    public void Catalog_ContainsEveryExistingEndpointWithUniqueNamesAndDirections()
    {
        IpcCatalog.All.Should().HaveCount(300);
        IpcCatalog.All.Count(endpoint => endpoint.Direction == IpcDirection.Invoke).Should().Be(259);
        IpcCatalog.All.Count(endpoint => endpoint.Direction == IpcDirection.Send).Should().Be(22);
        IpcCatalog.All.Count(endpoint => endpoint.Direction == IpcDirection.HostToRendererEvent).Should().Be(19);
        IpcCatalog.All.Select(endpoint => endpoint.ApiMethod).Should().OnlyHaveUniqueItems();
        IpcCatalog.All.Select(endpoint => (endpoint.Channel, endpoint.Direction)).Should().OnlyHaveUniqueItems();
        IpcCatalog.All.Where(endpoint => endpoint.Direction == IpcDirection.HostToRendererEvent)
            .Should().OnlyContain(endpoint => endpoint.RemoveApiMethod != null);
    }

    [Test]
    public void AchievementEndpoints_AreRegisteredAsTypedInvokesWithoutEvents()
    {
        IpcCatalog.All.Should().Contain(AchievementIpc.GetOverview)
            .And.Contain(AchievementIpc.GetGame)
            .And.Contain(AchievementIpc.RefreshGame);
        AchievementIpc.GetOverview.Channel.Should().Be("steamAchievements:overview:get");
        AchievementIpc.GetOverview.RequestType.Should().Be(typeof(SteamAchievementOverviewRequest));
        AchievementIpc.GetOverview.ResponseType.Should().Be(typeof(SteamAchievementOverviewResultDto));
        AchievementIpc.GetGame.RequestType.Should().Be(typeof(SteamAchievementGameRequest));
        AchievementIpc.GetGame.ResponseType.Should().Be(typeof(SteamAchievementGameResultDto));
        AchievementIpc.RefreshGame.ResponseType.Should().Be(typeof(SteamAchievementGameResultDto));
        IpcCatalog.All.Where(endpoint => endpoint.Channel.StartsWith("steamAchievements", StringComparison.Ordinal))
            .Should().HaveCount(3)
            .And.OnlyContain(endpoint => endpoint.Direction == IpcDirection.Invoke);

        // 前端目录可能不在本仓库（UI 已拆分至私有仓）；指定输出路径即可让生成内容始终包含 TypeScript 文件
        var generated = IpcContractGenerator.Generate(RepoRoot(),
            frontendTypesPath: Path.Combine(TestContext.CurrentContext.WorkDirectory, "generated", "ipc.d.ts"));
        var typescript = generated.Single(output => output.Key.EndsWith("ipc.d.ts", StringComparison.Ordinal)).Value;
        typescript.Should()
            .Contain("steamAchievementsOverviewGet: (param: SteamAchievementOverviewRequest) => Promise<SteamAchievementOverviewResult>")
            .And.Contain("steamAchievementsGameGet: (param: SteamAchievementGameRequest) => Promise<SteamAchievementGameResult>")
            .And.Contain("steamAchievementsGameRefresh: (param: SteamAchievementGameRequest) => Promise<SteamAchievementGameResult>")
            .And.NotContain(": any");
    }

    [Test]
    public void GeneratedFiles_MatchTheContractCatalogByteForByte()
    {
        foreach (var output in IpcContractGenerator.Generate(RepoRoot()))
        {
            File.Exists(output.Key).Should().BeTrue();
            File.ReadAllText(output.Key).Should().Be(output.Value, output.Key);
            output.Value.Should().NotContain("\r\n");
        }
    }

    [Test]
    public void ContractSnapshot_CapturesEveryApiNameDirectionAndWireShape()
    {
        var snapshot = File.ReadAllText(RepoFile(
            "ElectronNet", "ElectronNet.Tests", "Snapshots", "ipc-contracts.snapshot.json"));

        foreach (var endpoint in IpcCatalog.All)
        {
            snapshot.Should().Contain($"\"apiMethod\": \"{endpoint.ApiMethod}\"");
            snapshot.Should().Contain($"\"channel\": \"{endpoint.Channel}\"");
        }
        snapshot.Should().Contain("\"types\":");
        snapshot.Should().NotContain(": \"any\"");
    }

    [Test]
    public void HostRegistrars_UseDescriptorsInsteadOfChannelStringLiterals()
    {
        var registrar = File.ReadAllText(RepoFile("ElectronNet", "ElectronNet", "Services", "IpcMainService.cs"));
        var forwarder = File.ReadAllText(RepoFile("ElectronNet", "ElectronNet", "Hosting", "ElectronIpcEventForwarder.cs"));

        registrar.Should().NotContain("ipcMain.Handle(\"")
            .And.NotContain("ipcMain.On(\"")
            .And.NotContain("Program.ElectronMainWindow");
        forwarder.Should().NotContain("SendAsync(\"").And.NotContain("Electron.IpcMain.Send(snapshot.Window, \"");
        registrar.Should().Contain("endpoint.Channel");
        forwarder.Should().Contain("endpoint.Channel");
    }

    [Test]
    public void Preload_ExposesOnlyTheGeneratedContextBridgeApi()
    {
        var preload = File.ReadAllText(RepoFile("ElectronNet", "ElectronNet", "Resources", "preload.mjs"));

        preload.Should().Contain("contextBridge.exposeInMainWorld(\"electron\"");
        preload.Should().NotContain("ipcRenderer,");
        preload.Should().NotContain("exposeInMainWorld(\"ipcRenderer\"");
        preload.Should().NotContain("require(\"fs\")").And.NotContain("require(\"child_process\")");
    }

    [Test]
    public void MainWindow_EnforcesRendererIsolationAndSandbox()
    {
        var source = File.ReadAllText(RepoFile("ElectronNet", "ElectronNet", "Program.cs"));

        source.Should().Contain("NodeIntegration = false")
            .And.Contain("NodeIntegrationInWorker = false")
            .And.Contain("NodeIntegrationInSubFrames = false")
            .And.Contain("ContextIsolation = true")
            .And.Contain("WebSecurity = true")
            .And.Contain("AllowRunningInsecureContent = false")
            .And.Contain("Sandbox = true");
    }

    [Test]
    public void HostToRendererEvents_ArePublishedAsTypedEventsAndForwardedCentrally()
    {
        var userSource = File.ReadAllText(RepoFile("backend", "src", "SteamStat.Archive", "Services", "SteamUserService.cs"));
        var loginSource = File.ReadAllText(RepoFile("backend", "src", "SteamStat.Core", "Features", "Login", "SteamLoginService.cs"));
        var friendsSource = File.ReadAllText(RepoFile("backend", "src", "SteamStat.Core", "Features", "Friends", "SteamFriendsService.cs"));
        var updaterSource = File.ReadAllText(RepoFile("ElectronNet", "ElectronNet", "Services", "UpdateService.cs"));
        var forwarderSource = File.ReadAllText(RepoFile("ElectronNet", "ElectronNet", "Hosting", "ElectronIpcEventForwarder.cs"));

        userSource.Should().Contain("new LoginUsersChanged()");
        loginSource.Should().Contain("new SteamLoginProgressChanged(type, data)");
        friendsSource.Should().Contain("new FriendsChanged(accountName, snapshot)");
        updaterSource.Should().Contain("new UpdaterStateChanged(new UpdaterEventDto");
        forwarderSource.Should().Contain("SteamIpc.LoginUsersUpdated")
            .And.Contain("SteamLoginIpc.Event")
            .And.Contain("SteamFriendsIpc.Updated")
            .And.Contain("UpdaterIpc.Event");
    }

    [Test]
    public void ElectronIpcSend_ExistsOnlyInHostForwarder()
    {
        var productRoot = RepoFile("ElectronNet", "ElectronNet");
        var sendFiles = Directory.GetFiles(productRoot, "*.cs", SearchOption.AllDirectories)
            .Where(file => File.ReadAllText(file).Contains("Electron.IpcMain.Send"))
            .Select(Path.GetFullPath);

        sendFiles.Should().Equal(Path.GetFullPath(RepoFile(
            "ElectronNet", "ElectronNet", "Hosting", "ElectronIpcEventForwarder.cs")));
    }

    [Test]
    public void LoginLifecycle_DoesNotCallFriendsImplementationDirectly()
    {
        var loginSource = File.ReadAllText(RepoFile("backend", "src", "SteamStat.Core", "Features", "Login", "SteamLoginService.cs"));
        var managerSource = File.ReadAllText(RepoFile(
            "backend", "src", "SteamStat.Core", "Steam", "Session", "SteamSessionManager.cs"));

        loginSource.Should().NotContain("SteamFriendsService.")
            .And.NotContain("new SteamSessionEnded(")
            .And.NotContain("new SteamSessionReady(");
        managerSource.Should().Contain("new SteamSessionEnded(")
            .And.Contain("new SteamSessionReady(");
    }

    private static string RepoFile(params string[] segments) => Path.Combine([RepoRoot(), .. segments]);

    private static string RepoRoot()
    {
        var directory = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (directory != null
               && !File.Exists(Path.Combine(directory.FullName, "SteamStat.slnx"))
               && !File.Exists(Path.Combine(directory.FullName, "package.json")))
            directory = directory.Parent;
        return directory?.FullName ?? throw new DirectoryNotFoundException("Repository root not found.");
    }
}
