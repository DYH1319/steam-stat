# 自建服务端（SteamStat.Server）

可选组件。不部署它，Steam Stat 照旧「仅本机」记录，什么都不用改。

部署到一台一直开着的机器（云服务器、NAS、家里的小主机）以后：

- 服务端 7×24 小时登录 Steam CM，电脑关着也照样记录好友动态、游戏内状态、大厅、在线时段；
- 在没装 Steam Stat 的设备上玩（Steam Deck 游戏模式、别人的电脑），服务端会从在线状态推算出这一局（来源 `presence`），和本机记录的会话重叠时以本机为准；
- 它作为同步存储，同时也是保险库里的一台设备：变更几秒内推送到其他设备，不再等定时同步；
- 桌面端没登录某个账号时，好友页的实时状态来自服务端。

一个服务端只服务一个人（可以有多个 Steam 账号），没有用户体系。

## 信任模型

**服务端是受信任的设备。** 它保存你的 Steam 登录凭证（用数据目录里的 `secret.key` 加密），加入同步后持有保险库密钥，能看到明文档案。
所以只部署在你自己控制的机器上，并且只用 HTTPS 访问。数据不经过任何第三方，作者也不提供托管服务。

同步存储里的对象仍是端到端加密的：服务端加入同步之前，它只能转存看不懂的密文。

风险提示：无头登录 Steam 的客户端（和 ASF 类似）不在 Steam 官方支持范围内；从数据中心 IP 首次登录可能触发 Steam 的新位置提醒或额外验证。服务端默认以隐身状态登录，好友不会看到你一直在线。

## 用 Docker 部署（推荐）

需要一个指向这台机器的域名，80 / 443 端口可访问（Caddy 自动申请证书）。

```bash
git clone https://github.com/DYH1319/steam-stat.git
cd steam-stat/packaging/server
STEAM_STAT_DOMAIN=steam-stat.example.com docker compose up -d --build
# 首次启动生成的管理令牌
docker compose exec steam-stat-server cat /data/admin-token
```

只在局域网里用（NAS）时可以不要 Caddy：`docker build -f packaging/server/Dockerfile -t steam-stat-server .`（在仓库根目录），
然后 `docker run -d -p 8787:8787 -v steam-stat-data:/data steam-stat-server`。桌面端只接受局域网 / 本机地址上的 `http://`，公网地址必须是 `https://`。

## 不用 Docker

```bash
dotnet publish backend/src/SteamStat.Server -c Release -r linux-x64 --self-contained -o /opt/steam-stat-server
```

再按 `steam-stat-server.service` 里的说明装 systemd 单元。默认只听 `127.0.0.1:8787`，前面放一个 HTTPS 反向代理（Caddy / Nginx，记得转发 WebSocket）。

## 连接桌面端

1. 浏览器打开服务端地址，粘贴管理令牌进入管理页（令牌只保存在当前标签页）。
2. 「登录 Steam」：扫码或账号密码，在服务端上登录。也可以在桌面端「设置 → 自建服务端 → 在服务端登录」里做。
3. 桌面端「设置 → 自建服务端」：填地址和配对码（管理页「生成配对码」，10 分钟有效、只能用一次）或者直接用管理令牌配对。
4. 桌面端「同步」页把存储改成「自建服务端」，输入同步口令。服务端会用同一个口令加入同步；也可以之后在设置页或管理页里让它加入。

之后同一保险库里的每台设备都要配对这个服务端，并把同步存储设为「自建服务端」。

服务端为它登录着的账号续一个三分钟的采集租约。只要服务端在线、已加入你的同步，这些账号的好友动态就由服务端记录，桌面端只看不记；
服务端断线约三分钟后，桌面端自动接手，交接时两边各记的一条会在同步时合并。

## 配置（环境变量）

| 变量 | 默认值 | 说明 |
| --- | --- | --- |
| `STEAM_STAT_SERVER_DATA` | 容器里 `/data`，否则程序目录下的 `data/` | 数据目录：数据库、同步存储、配对记录、密钥文件 |
| `STEAM_STAT_SERVER_URLS` | 容器里 `http://0.0.0.0:8787`，否则 `http://127.0.0.1:8787` | 监听地址 |
| `STEAM_STAT_SERVER_TRUST_PROXY` | 关 | 在反向代理后面时打开，限流按 `X-Forwarded-For` 的真实地址算 |
| `STEAM_STAT_SERVER_ADMIN_TOKEN` | 自动生成 | 指定管理令牌（至少 24 个字符；不设时首次启动生成并写到 `admin-token` 文件） |
| `STEAM_STAT_SERVER_SECRET_KEY` | 自动生成 | 凭证加密密钥（Base64 的 32 字节；否则读取或生成 `secret.key`） |
| `STEAM_STAT_SERVER_LOCALE` | `en-US` | 服务端从 Steam 读取名称（游戏名等）时用的语言 |

## 备份与迁移

整个数据目录一起备份（`secret.key` 丢了，保存的 Steam 登录就解不开了，需要重新登录）。目录里的文件只有服务端进程的用户能读。
服务端的数据库会自动做快照（`Database/backups`）。换机器时把数据目录原样搬过去即可，已配对的设备不用重新配对。

## 安全

- 每台设备一个令牌，服务端只存 SHA-256；在设置页或管理页移除设备后令牌立即失效。
- 配对接口按来源地址限流（每分钟 10 次），配对码 10 分钟过期、只能用一次；同一地址一分钟内认证失败 20 次后暂时拒绝。
- 设备只能写同步存储里自己的目录（和保险库文件），不能删保险库，也不能冒用服务端自己的设备 ID。
- 错误响应只有错误码，不带异常文本；令牌不出现在日志和查询串里。
- 管理页是原生 HTML，带严格的 CSP（只允许同源脚本和 Steam 头像图片）。
