# 架构说明

本文描述 Steam Stat 在 Phase 3 完成后的实际架构、边界与工程约束。代码与本文不一致时，应在同一个实现 PR 中修正代码、架构测试和本文。

---

## 1. 运行时进程

Steam Stat 是 DotNet-First 的 Electron.NET 桌面应用：

```text
.NET Host（ElectronNet/ElectronNet）
  ├─ 启动 Electron runtime
  ├─ Electron ready 后取得 userData / locale
  ├─ 构建 Generic Host 与最终 Serilog logger
  ├─ 执行数据库迁移、数据初始化、设置加载
  ├─ 创建 BrowserWindow、托盘并注册 IPC
  └─ 停止时取消并等待 hosted services，再执行一次 cleanup
             │
             │ generated preload + typed IPC
             ▼
Electron renderer（Vue 3 + Vite，apps/steam-stat/src/）
```

开发模式由 .NET 进程自动启动 Vite；生产模式加载打包后的 `dist/index.html`。`ApplicationStartupCoordinator` 固定迁移、初始化、窗口和 IPC 的顺序，`ApplicationCleanupService` 用幂等门保证 cleanup 只执行一次。

---

## 2. 项目与依赖方向

根目录 `SteamStat.slnx` 是唯一主 solution，包含全部一方 .NET 产品、测试和工具项目。

```text
ElectronNet/ElectronNet (Host)
  ├─ SteamStat.Core
  ├─ SteamStat.Platform.Windows ──> SteamStat.Core
  ├─ SteamStat.Contracts
  └─ ElectronNET.API

SteamStat.Core                 不引用 Host、Electron 或 Windows 实现
SteamStat.Contracts            不引用 Core、EF Core、SteamKit2 或 Electron
tools/GenerateIpcContracts     只引用 SteamStat.Contracts
```

物理目录：

```text
SteamStat.slnx
backend/
  src/
    SteamStat.Contracts/       IPC descriptor、request/response/event DTO
    SteamStat.Core/            业务用例、Steam session、事件和平台抽象
    SteamStat.Platform.Windows/注册表、进程控制、DPAPI
  tests/
    SteamStat.Core.Tests/      纯单元测试，不启动 Electron
    SteamStat.Architecture.Tests/依赖与安全边界门禁
ElectronNet/
  ElectronNet/                 Electron Host、EF adapter、IPC、后台任务
  ElectronNet.Tests/           Host adapter 与兼容性测试
tools/GenerateIpcContracts/    preload、TypeScript 声明和 snapshot 生成器
apps/steam-stat/src/            Vue renderer
third_party/Electron.NET/      固定版本 submodule
```

依赖规则由 `SteamStat.Architecture.Tests` 强制执行：Core 不可引用 Electron/Host/Windows 实现，不可使用 Console 或 Serilog static logger；Contracts 必须保持独立；Electron API 只允许 Host 使用；Feature 不可依赖其他 Feature 的 Internal/Persistence 实现；业务 UI 推送只能经过统一 forwarder。

---

## 3. Composition Root 与依赖注入

唯一 composition root 位于 `Program.Main` 和 `AddSteamStatCore`、`AddSteamStatWindows`、`AddSteamStatElectron` 三个注册入口。

- `AddSteamStatCore`：注册 `TimeProvider`、设置服务、SessionManager、能力 Gateway、持久快照服务、connectivity monitor、调度/合并组件和隔离的 `IHttpClientFactory` named clients。
- `AddSteamStatWindows`：注册 `ISecretStore`、`ISteamInstallLocator`、`IProcessController` 的 Windows 实现。
- `AddSteamStatElectron`：注册 EF factory、Host adapter、事件转发、IPC registrar、后台任务和 Electron 服务。
- Service provider 始终启用 `ValidateOnBuild` 与 `ValidateScopes`。
- 不允许 service locator、业务全局 `IServiceProvider` 或用 static facade 转发到 DI。
- 持有 session、cache、subscription、timer 或并发状态的服务必须是 DI 管理的实例并有释放路径。

`AppEnvironment` 与 `IAppPaths` 在 Electron ready 后创建，随后保持不可变。数据库、设置、日志和临时目录均从 Electron `userData` 派生，不从安装目录派生。

---

## 4. Core、平台与 Steam 会话

`SteamStat.Core` 包含：

- `Steam/Session`：每账号状态机、generation、异步 callback pump、有界重连和 session 生命周期；只有内部 connection/factory 可创建或持有 `SteamClient`。
- `Steam/Gateway`：按 Apps/Library/Profile/Presence/Wishlist 窄能力拆分的数据面，统一 typed result、错误分类、CM 调度、HTTP resilience、quota、coalescing 和来源回退。
- `Features/Login`：credentials/QR/saved-token 的薄用例编排和登录进度事件。
- `Features/Friends`：好友快照、callback 订阅、富文本状态解析、持久快照和事件发布。
- `Features/Library`：owned/family/wishlist 合并、持久快照和 metadata 业务投影。
- `Features/Achievements`：成就 schema 与 progress 拆分的数据模型、按账号概览查询、游戏详情合并和共享 progress source。
- `Settings`：默认值、合并、原子 JSON 写入和副作用协调。
- `Events`：`IEventBus` / `IEventHandler<T>` 及 Core 事件。
- `PlatformAbstractions`：秘密存储、Steam 安装发现和进程控制的窄接口。

Login 不直接调用 Friends；`SteamSessionReady` / `SteamSessionEnded` 负责生命周期通知。Feature 不得引用 raw session accessor、`SteamClient`、`CallbackManager`、generated protobuf 或 `IHttpClientFactory`，只能注入所需的窄 Gateway/feed/status port。Core service 使用实例状态、`TimeProvider`、可取消任务和显式 `Dispose`/`DisposeAsync`，不暴露 `CancellationTokenSource`。

平台实现只实现 Core 平台抽象（`ISecretStore`、`ISteamInstallLocator`、`IProcessController`、`IDesktopActivityProbe`），Host 在 `Program.AddPlatformServices` 按运行平台注册其一。

`SteamStat.Platform.Windows`：

- `DpapiSecretStore`：DPAPI 凭据保护。
- `SteamInstallLocator`：Steam 注册表与本地安装信息。
- `WindowsProcessController`：进程和 Windows service 控制。
- `WindowsDesktopActivityProbe`：GetLastInputInfo / XInput 空闲时间与前台进程。

`SteamStat.Platform.Linux`（含 Steam Deck 桌面模式）：

- `LinuxSteamInstallLocator`：解析 `~/.steam/registry.vdf`（原生 / Flatpak / Snap 版 Steam，取 registry.vdf 最近修改的一处）。运行中的游戏以 `/proc` 中 `reaper SteamLaunch AppId=` 进程为准；Steam pid 不存在（崩溃残留或容器内 pid）时按安装目录查找客户端进程；当前账号缺失时取 `steamwebhelper -steamid=`。本应用运行在 Flatpak 沙箱内时看不到宿主进程，退回 registry.vdf 标记，启动 Steam 经 `flatpak-spawn --host`。
- `LibSecretSecretStore`：随机 256 位主密钥存于 Secret Service（libsecret P/Invoke），凭证以 AES-256-GCM 加密（前缀 `libsecret:v1:`）。密钥环不可用时用进程内密钥（`session:v1:`），`IsProtected` 为 false，因此不会落盘。
- `LinuxProcessController`：按 `/proc/<pid>/comm` 匹配进程，先 SIGTERM 再强制结束；没有 Windows service。
- `LinuxDesktopActivityProbe`：X11 / XWayland 的 MIT-SCREEN-SAVER 空闲时间与 `_NET_ACTIVE_WINDOW` → `_NET_WM_PID` 前台进程（同时给出工作目录，用于匹配 Proton 游戏）。Wayland 下前台不是 X 窗口时两者均为未知。

---

## 5. 数据库与持久化

Host 使用 `IDbContextFactory<AppDbContext>`；每个工作单元创建并释放短生命周期 Context，不存在 `AppDbContext.Instance/Create`。

七个实体配置位于 `Features/*/Persistence`，由 `ApplyConfigurationsFromAssembly` 自动扫描。`DatabaseMigrator` 在启动 worker 前：

1. 查询 pending migrations；
2. 在数据库同目录创建 SQLite 临时备份；
3. 原子替换 `steam-stat.bak`；
4. 执行 migration；
5. 失败时不继续启动写数据的任务。

`steam_resource_cache` 是外部资源快照的 SQLite 权威缓存，key 包含 resource kind、稳定 scope ID、resource ID、language、variant 和 schema version；payload 只接受白名单 `json-v1` codec，并限制为 1 MiB。Library 使用 15 分钟 refresh/30 天 retain，Friends 使用 30 秒 refresh/7 天 retain；读取通过有界 resource-kind 查询，失败写入不会删除上一份成功值。个人快照以 SteamID 而非账号名作为 scope，payload 不允许凭据。

成就数据拆分为 schema 与 progress 两类快照存入同一缓存：公共 schema 以 public scope + appId + language 为键，在 retain 期内先发起轻量 hash 查询并与 SQLite 中的 `schemaHash` 比对，未变化时直接复用缓存 payload，变化后才拉取全量 schema；个人 progress 以稳定 SteamID + appId 为键（汇总可合并为按 SteamID 的 coverage blob），记录百分比和解锁情况，是所有页面唯一的共享 progress 来源。

`AppDbContextDesignTimeFactory` 支持独立 EF CLI 操作，不连接真实用户数据库。既有 migration history、schema 和 UserData 下数据库路径保持兼容。

---

语义视图层（`Features/Semantic`）是数据库对外的公开契约：SQL 控制台、MCP、命令行、封存包只读 `v_*` 视图，内部表可以继续调整。视图和配置表在运行时幂等安装，不进 EF 迁移，迁移前由 `DatabaseMigrator` 删除。外部查询经 `SemanticQueryGateway`，在只读连接上用词法扫描和 SQLite authorizer 两层隔离，并按隐私分级限制可用的视图。

## 6. IPC 与 renderer 安全边界

`SteamStat.Contracts.Ipc.IpcCatalog` 是 channel、JS API method、方向和 wire DTO 的唯一来源，当前共 57 个 descriptor（41 个 invoke、12 个 send、4 个 event）。生成器以稳定顺序生成：

- `ElectronNet/ElectronNet/Resources/preload.mjs`
- `apps/steam-stat/src/types/ipc.d.ts`
- `ipc-contracts.snapshot.json`

`IpcMainService` 只引用 descriptor，不手写 channel。`IpcRequestBinder` 在 Host 边界执行 camelCase binding、未知字段拒绝、必填/长度/范围/string union/集合上限校验；Core 不接收 IPC `object`、`dynamic` 或 `Dictionary<string, object>`。

Host-to-renderer 通知先发布 Core/Host typed event，再由 `ElectronIpcEventForwarder` 唯一调用 `Electron.IpcMain.Send`。Core event 与 IPC DTO 分离，事件和日志禁止携带凭据。`steam:operationalStatus:get` 独立返回依赖健康向量派生的全局 Online/Degraded/Offline 摘要、每账号 session/重新认证状态，以及 Library/Friends 的 source、freshness 和最后成功时间；既有数据 channel 和主要 wire shape 保持兼容。

Library/Friends 集合数据只暴露 typed snapshot/refresh endpoint：`steamLibrary:snapshot:get`、`steamLibrary:refresh`、`steamFriends:snapshot:get` 与 `steamFriends:refresh` 返回带 `success`/`partial`/`failure` 分类、每账号 resource status 和 diagnostic code 的结果。snapshot 只读持久/内存快照，不接触 Steam、CM 或 presence feed；refresh 对全部已登录账号执行单次刷新 pass，失败时保留上一份成功值。旧的 collection transport API（getAll/getForUser/getCached/sync/requestFriendInfo/track:getAll）已移除，只剩 `steamFriends:update` 事件和当前账号 tracking/records endpoint。

Renderer 的 Login/Library/Friends 页面统一通过 `useIpc()` 注入 typed API、`useAsyncResource` 区分初始加载与刷新并在传输失败时保留旧数据、`useSteamStore` 共享一次性的账号 bootstrap 与选中账号。这些页面不得直接访问 `window.electron`、`ipcRenderer`、`steamLoginLoggedInUsersGet` 或 `steamOperationalStatusGet`。Library 手动刷新只调用一次 `steamLibrary:refresh`，不级联额外 snapshot 请求；Friends 用 `useIpcListener` 管理更新事件的注册与卸载，按 `accountName` 与 `lastUpdateTime` 合并快照和事件，较旧或同时间戳的数据不会覆盖更新值，晚到的初始快照也不能覆盖更新的事件。

Renderer 配置固定为：

- `NodeIntegration`、worker/subframe Node integration 关闭；
- `ContextIsolation`、`WebSecurity`、sandbox 开启；
- insecure content 关闭；
- preload 只暴露生成的最小 API；
- `shell:openExternal` 仅接受无 user-info 的 HTTP(S) URL；
- `shell:openPath` 在 Host 重新规范化，并限制为已知 Steam 目录。

---

## 7. 日志

产品代码只通过 `Microsoft.Extensions.Logging.ILogger<T>` 记录日志。Serilog 只在 Electron Host composition root 配置：

- bootstrap logger 在 Electron ready 和 UserData 可用前输出启动故障；
- final logger 写入 `<UserData>/Logs/steam-stat-.log`；
- 按天及 10 MiB 大小 rolling，最多保留 14 个文件；
- Debug 开发模式同时输出 console；
- scope 和 message-template properties 保留结构化字段，异常保留 stack trace；
- Host 释放 logger 时完成 flush。

禁止 `Console.WriteLine`、Serilog static `Log.*`，也禁止记录 password、access/refresh token、guard data、Authorization header 或 QR secret。日志模板应使用稳定字段，如 `SourceContext`、`Feature`、`Operation`、`CorrelationId`、`AppId` 和必要时经过处理的账号标识。

---

## 8. 后台任务与关闭

`UpdateService` 与 `UpdateAppRunningStatusJob` 都是 DI singleton，并以同一实例注册为 `IHostedService`：

- 继承 `BackgroundService`；
- 使用 `PeriodicTimer` 和注入的 `TimeProvider`；
- 设置变化会取消当前 schedule 并按新状态/间隔重建；
- Electron updater callback 在停止时解除注册；
- 手动检查、下载和事件发布任务被显式跟踪；
- `StopAsync` 取消循环并等待已跟踪工作。

Login/Friends 的 callback/session/cache 也各自由对应实例管理。Host 停止后台服务后再执行应用 cleanup；窗口关闭、托盘退出和 Electron 主进程退出均走同一关闭路径。

---

## 9. 数据来源与 HTTP

| 来源 | 用途 | 边界 |
| --- | --- | --- |
| VDF / ACF | 登录用户、库目录、已安装应用 | Host `LocalFileService` |
| Windows 注册表 | Steam 路径、当前用户、运行状态 | `ISteamInstallLocator` |
| 进程 / service | Steam 启停与切换用户 | `IProcessController` |
| SteamKit2 CM | 登录、好友、库、成就 schema/progress、富文本状态 | Core Steam session/features |
| SQLite resource cache | Library/Friends/Wishlist/成就 schema/progress/metadata/Rich Presence localization 离线快照 | Core typed codec + Host EF adapter |
| Steam Web / Store HTTP | Wishlist、应用 metadata 兜底、头像/文件 | 隔离的 named `IHttpClientFactory` clients |
| Public Data 公共源 | 暂缓（manifest/trust/allowed-host/artifact hash pipeline 尚不存在，且本地 SQLite→CM 链路已完整） | 待后续独立 PR |

App metadata 为 SQLite → PICS/CM → Store fallback；Library CM source、Friends presence feed、profile CM source 和 Rich Presence localization source 位于 `Steam/Gateway/Internal`，Feature 不接触 transport。Wishlist 保留受治理的 Web API source，失败只降级子资源而不清空 Library。

`SteamStore`、`SteamWebApi`、`SteamCdn` 与 `Download` 各有独立的 total/attempt timeout、retry/circuit/concurrency pipeline 和分区 quota；`HttpClient.Timeout` 为 infinite，避免双重 timeout。真实 operation 被动更新依赖健康，不使用主动 Steam ping 或把网卡状态当成功判据。

---

## 10. 测试、CI 与交付

- `SteamStat.Core.Tests`：不联网、不要求 Steam、不初始化 submodule/Electron runtime。
- `ElectronNet.Tests`：数据库、Host adapter、IPC compatibility、后台服务、安全策略、发行形态与更新通道、崩溃报告。
- `SteamStat.Platform.Linux.Tests`：用夹具目录模拟 home、registry.vdf 与 /proc；`RealSystemSmokeTests` 为 `[Explicit]`，只在开发机手动运行。
- 后端测试同时在 Windows 与 Ubuntu 上运行（CI `backend` / `backend-linux`）。
- `SteamStat.Architecture.Tests`：每个 PR 强制执行依赖、日志、静态状态、IPC、生成边界，并阻止 raw SteamKit/HTTP/session accessor、旧 100ms callback polling 和 Feature 局部 task cache 回流。
- `GenerateIpcContracts --check`：Windows 与 Ubuntu 使用同一无写入检查。
- 根构建启用 NuGet audit，`NU1903`/`NU1904` 作为 error，禁止用 `NoWarn` 绕过。
- 前端 CI 依次执行 `pnpm --filter @fantastic-admin/steam-stat test:unit`、`pnpm --filter @fantastic-admin/steam-stat lint`、`pnpm exec eslint .`、`pnpm exec stylelint "{apps,packages}/**/*.{css,scss,vue}"` 与 `pnpm --filter @fantastic-admin/steam-stat build`。

本地与 CI 命令见根 `CONTRIBUTING.md`；桌面验证步骤见 `docs/dev/smoke-checklist.md`。

---

## 11. 发行形态、更新与诊断

`Hosting/AppDistribution` 在 Electron ready 后、数据目录确定前判断发行形态：程序目录的 `distribution.json` 优先，其次 `FLATPAK_ID` / `APPIMAGE` 环境变量，Windows 程序目录有卸载程序即安装版，其余 Linux 为 tar.gz。便携版（含 Scoop）的数据目录是程序目录下的 `data/`；只有显式声明才会进入便携模式。

`UpdateService` 按发行形态选择更新路径：安装版与 AppImage 走 electron-updater（GitHub provider，stable / beta 通道，切回 stable 不降级）；便携版、tar.gz 与包管理器安装读取公开仓 `releases.atom`，按通道比较版本（Core `ReleaseFeed` / `SemanticVersion`），「下载」打开发布页或提示包管理器命令。

`Features/Diagnostics`：

- `DiagnosticsService`：运行环境概要（`app:info:get`）、诊断包（`{UserData}/Diagnostics`，保留 5 个）、预填 GitHub Issue（`feedback:issue:open`，URL 由 Host 用固定仓库地址拼接）。
- `CrashReportService`：崩溃报告默认关闭；开启后记录 .NET 未处理 / 未观察异常与渲染层未捕获错误（`crashReport:record`），按指纹合并、每进程最多 30 条、最多保留 50 条。上报有两条并存的路径：手动提交经 `ICrashReportSink`（`GitHubIssueCrashReportSink`，需用户确认）；自动上报经 `ICrashReportUploader`（`SentryCrashReportUploader`，直接发 Sentry envelope、不用 SDK，只含脱敏后的报告字段，`infer_ip=never`），每个指纹只发首次出现，失败的在下次开启（含启动时设置初始化）后 30 秒补发（14 天内）。DSN 由发行构建 `-p:SentryDsn=...` 写入程序集元数据（CI secret `SENTRY_DSN`），本地构建没有 DSN 即不上报；调试时可用环境变量 `STEAM_STAT_SENTRY_DSN` 覆盖。
- 所有输出（诊断包、Issue 正文、崩溃报告）先经 Core `DiagnosticsRedactor` 脱敏：家目录 / 用户名、账号名与昵称、SteamID64、userdata 账号 ID、邮箱、令牌、代理凭据。

## 12. 实验性功能

Steam 登录、好友和游戏库等尚未稳定的页面由 `meta.experimental` 控制。`apps/steam-stat/src/main.ts` 必须在安装 router 前加载设置并写入实验性开关，路由守卫随后过滤动态路由。新增实验性页面需同步更新路由、两种语言文案、typed IPC 契约与测试。

## 13. 自建服务端（可选）

```text
SteamStat.Server（ASP.NET Core，无头）            桌面 Host（ElectronNet）
  ├─ SteamStat.Archive（与 Host 共用的数据层）       ├─ SteamStat.Archive
  ├─ SteamStat.Core（CM 会话、登录、好友）           └─ Features/Server/ServerLinkService
  ├─ 同步存储 + 作为一台设备加入保险库                    ├─ 实时通道（WebSocket，断线指数退避重连）
  ├─ 实时通道（hello / status / segment / login / friends）├─ 采集归属（ICollectionOwnership）
  └─ 原生 HTML 管理页                                   └─ 同步后端 server（ServerSyncStorage）
```

- `SteamStat.Archive` 不依赖 Electron；只属于桌面的端口（外壳、文件夹选择、Nintendo 登录窗口）是接口，由宿主注册。服务端注册 `HeadlessPlatform`（无本机 Steam）和自己的密钥存储（数据目录里的 `secret.key`）。
- 线路格式在 Core `Server/ServerProtocol.cs`，两端共用；协议版本只在不兼容时加一，版本不符时桌面端显示「不兼容」而不是静默失败。
- 采集归属：服务端为登录着的账号续三分钟租约。服务端在线、已加入本机所在的保险库、租约没到期时，这个账号的 CM 档案由服务端记，桌面端只看；租约按「收到状态时的本机时间 + 剩余时长」换算，不依赖两边时钟一致。交接时两边可能各记一条，同步合并时 ±2 分钟内的相同变化算同一条。
- 推算会话：服务端从本人的在线状态写 `source = presence` 的会话；每台设备都运行 `PresenceSessionReconciler`，与本机会话重叠时删掉推算的那条，删除经同步传播。
- 信任：服务端持有 Steam 凭证和保险库密钥，是受信任的设备，只应部署在用户自己的机器上。部署与安全说明见 `packaging/server/README.md`。
