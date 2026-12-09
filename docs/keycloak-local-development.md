# Keycloak 本地身份认证

本项目的服务端不保存用户密码，也不自行签发 access token。开发环境使用 Keycloak 作为本地 OIDC 身份提供方；Keycloak 负责用户、密码、登录页面和 token 签发，ASP.NET Core API 只验证 JWT Bearer token。

这一套配置只用于本机开发和联调，不作为公开部署或生产环境配置。

## 技术栈定位与生产边界

Keycloak + ASP.NET Core/.NET 10 是可以用于实际业务系统的技术栈组合：Keycloak 负责标准 OIDC/OAuth2 身份认证，ASP.NET Core API 负责资源访问控制和业务逻辑，PostgreSQL 负责业务数据持久化。Keycloak 官方生产配置文档覆盖 TLS、hostname、反向代理、生产数据库、健康检查和集群等部署问题；.NET 10 当前属于 Microsoft 的 LTS 支持版本。参考：[Keycloak 生产配置](https://www.keycloak.org/server/configuration-production)、[Keycloak 支持配置](https://www.keycloak.org/server/supported-configurations)、[.NET 支持策略](https://dotnet.microsoft.com/en-us/platform/support/policy)。当前项目选择 Keycloak 作为本地身份提供方，不代表服务端与 Keycloak 的实现细节耦合。API 只依赖 OIDC discovery、JWKS、audience、`iss` 和 `sub` 等标准协议内容，因此理论上可以替换为其他兼容 OIDC 的认证服务器。

替换身份提供方时仍需处理账号迁移。当前服务端使用 `(issuer, subject)` 识别外部身份，并将其映射到内部不可变的 `accountId`。新的身份提供方通常会产生不同的 issuer 或 subject；切换时应先完成账号关联、迁移或重新绑定，不能只修改 `AUTHORITY` 后直接把新 token 当作原账号。已有 session 和历史成绩应继续归属于内部 `accountId`。

本地开发配置和生产配置的边界如下：

- 当前 `start-dev`、HTTP 地址、`admin/admin`、本机端口和单容器运行方式只用于开发。
- 实际业务部署需要使用固定正式域名、HTTPS、强随机管理员凭据和 secret 管理。
- Keycloak 需要使用受支持的外部数据库、备份与恢复策略、日志和监控；有高可用要求时还需要多实例、负载均衡和会话/缓存方案。
- API 需要使用正式 OIDC issuer 和 audience，并在部署环境中验证 discovery、JWKS、token 过期、密钥轮换、撤销/禁用账号和权限模型。
- 当前项目的本地证书、开发 token 注入和手工 password grant 不能作为生产认证方案。

因此，文档中的准确表述是“本项目采用具备生产应用能力的标准化技术栈，并使用简化的本地开发配置”，而不是“当前 Docker 配置可以直接上线”。

## 组件关系

```text
Unity 客户端 ── HTTPS ──> API: https://localhost:5080
      │                     │
      │                     └── PostgreSQL: postgres:5432
      │
      └── OIDC 登录/取 token ──> Keycloak: https://localhost:8443
```

客户端现在支持两种联调入口：优先使用系统浏览器执行 Authorization Code + PKCE；也可以在启动 Unity 前通过 `ESPORTS_TRAINING_ACCESS_TOKEN` 注入静态开发 token。两种方式都不会在 Unity 中收集或保存用户密码。

训练配置卡片提供“创建账号”和“使用 Keycloak 登录”两个入口。没有账号时先点击 `Create account`，客户端在授权请求中携带 `prompt=create`，由系统浏览器打开 Keycloak 注册页。注册完成后通过同一 loopback 回调与 PKCE token 交换自动登录，客户端随后刷新训练配置。用户名、邮箱和密码由 Keycloak 页面收集；客户端只在内存保存 access token。

登录或注册正在进行时，两个认证按钮暂时禁用；成功或失败后恢复。若关闭浏览器而未完成流程，当前仍需重新进入 Play Mode 或重启客户端后重试。

PKCE 登录默认使用以下环境变量，也可以在启动 Unity 前覆盖：

```powershell
$env:ESPORTS_TRAINING_OIDC_AUTHORITY = 'https://localhost:8443/realms/esports'
$env:ESPORTS_TRAINING_OIDC_CLIENT_ID = 'esports-training-client'
$env:ESPORTS_TRAINING_OIDC_REDIRECT_PORT = '49152'
```

## 拉取和启动 Keycloak

Keycloak 已加入 `deploy/compose.yaml`，并复用 `.local-certs/localhost.pfx` 和本地根 CA。API 容器也会安装同一根 CA，以便验证 Keycloak 的 discovery 和 JWKS。Docker Desktop 启动后，先拉取固定版本镜像：

```powershell
docker pull quay.io/keycloak/keycloak:26.8.2
```

启动本地开发栈：

```powershell
docker compose --env-file .env -f deploy/compose.yaml up --detach
```

Keycloak 管理界面地址为 `https://127.0.0.1:8443`。默认开发管理员账号由 `.env` 中的 `KEYCLOAK_ADMIN_USERNAME` 和 `KEYCLOAK_ADMIN_PASSWORD` 控制；未配置时仅使用本机开发默认值 `admin/admin`。

自动创建本地 realm、public client、开发用户和 API audience：

```powershell
.\tools\setup-keycloak.ps1
```

脚本默认使用 `deploy-keycloak-1` 容器名、`esports` realm、`esports-training-client` client 和 `student` 开发用户，并为新建及已存在的 realm 开启自助注册、启用简体中文（`zh-CN`）并将其设为默认语言。已存在的 realm 可运行 `.\tools\setup-keycloak.ps1 -LocaleOnly` 仅更新登录语言，不重设开发用户密码或修改 client。完整初始化仍可通过脚本参数覆盖开发用户和密码。

查看容器状态和日志：

```powershell
docker compose --env-file .env -f deploy/compose.yaml ps
docker compose --env-file .env -f deploy/compose.yaml logs --tail=80 keycloak
```

停止本地身份服务：

```powershell
docker compose --env-file .env -f deploy/compose.yaml stop keycloak
```

`docker compose down` 会停止并删除容器，但默认保留 `keycloak-data` 和 `postgres-data` 两个命名卷。

## Keycloak 初始配置

在管理控制台中完成以下配置。

### 创建 realm

创建 realm：

```text
Name: esports
```

在 realm 的 `Realm settings > Login` 中开启 `User registration`。这控制浏览器自助注册，与客户端的 public client 设置分别配置。后续 OIDC issuer 采用：

```text
https://localhost:8443/realms/esports
```

### 创建开发用户

在 `Users` 中创建一个开发用户，例如：

```text
Username: student
Email: student@example.invalid
Email verified: On
```

在 `Credentials` 中设置开发密码，并关闭临时密码选项。这个用户只用于本地联调。

### 创建 Unity 客户端

创建 OpenID Connect client：

```text
Client ID: esports-training-client
Client authentication: Off
Standard flow: On
Direct access grants: 仅在需要手工获取 token 的临时联调阶段开启
```

Unity 桌面客户端属于 public client，不能保存 client secret。客户端使用 Authorization Code + PKCE，默认 loopback 回调为 `http://127.0.0.1:49152/callback/`。Keycloak client 需要允许该回调地址。

### 配置 API audience

API 当前默认要求 audience 为：

```text
esports-training-api
```

需要在 Keycloak 中为 access token 添加该 audience。可以创建 client scope `esports-training-api`，添加 Audience mapper，将 `esports-training-api` 加入 access token 的 `aud` claim，然后把该 client scope 作为 `esports-training-client` 的默认 scope。

获取 token 后，可以先检查 payload 中是否包含：

```json
{
  "iss": "https://localhost:8443/realms/esports",
  "sub": "...",
  "aud": ["esports-training-api"]
}
```

不要把密码、client secret 或完整 token 提交到 Git 仓库、项目文档或截图中。

## API 配置

API 容器需要使用与 Keycloak 一致的 authority 和 audience。在仓库根目录 `.env` 中加入或修改：

```env
AUTHORITY=https://localhost:8443/realms/esports
OIDC_METADATA_ADDRESS=https://host.docker.internal:8443/realms/esports/.well-known/openid-configuration
AUTH_AUDIENCE=esports-training-api
```

Unity 和浏览器通过宿主机发布端口访问 `localhost`。API 容器内的 `localhost` 指向 API 自身，因此使用 `OIDC_METADATA_ADDRESS` 经 `host.docker.internal` 访问宿主机发布的 Keycloak 端口。`host.docker.internal` 仅用于容器访问宿主机。

Compose 开启 Keycloak 的 `hostname-backchannel-dynamic`，让 API 获取的 JWKS 地址使用容器可达的回源地址。公开 issuer 和浏览器授权端点固定为 `localhost`，API 保持 issuer、签名和 audience 校验。单独更改 metadata 地址不足以完成容器回源，因为 discovery 中的 `jwks_uri` 也必须从 API 容器可达。

当前本地 Compose 使用现有开发证书为 Keycloak 提供 HTTPS；API、Keycloak 和 Unity 使用同一套本地 CA。

切换 issuer 后，旧 token 需要重新登录获取。已有账号按 (issuer, subject) 映射；localhost issuer 会形成新的外部身份映射，旧账号与历史不会自动合并。已有历史数据需要继续使用时，应先制定账号关联迁移方案。

然后重建 API 容器：

```powershell
docker compose --env-file .env -f deploy/compose.yaml up --build --detach
```

检查 API：

```powershell
curl.exe --ssl-no-revoke https://localhost:5080/health/live
curl.exe --ssl-no-revoke https://localhost:5080/health/ready
```

健康检查不需要 token。训练配置和账号接口需要有效 access token。

## 当前阶段手工注入 token

如果暂时开启了 Keycloak 的 Direct Access Grants，可以在本机开发环境通过 token endpoint 获取测试 token。这个方式只用于当前手工联调，后续应替换为 Authorization Code + PKCE：

```powershell
$response = Invoke-RestMethod `
  -Method Post `
  -Uri 'https://localhost:8443/realms/esports/protocol/openid-connect/token' `
  -ContentType 'application/x-www-form-urlencoded' `
  -Body @{
    client_id = 'esports-training-client'
    grant_type = 'password'
    username = 'student'
    password = '这里填写开发用户密码'
    scope = 'openid profile email'
  }

$response.access_token
```

Authorization Code + PKCE 是 Unity 客户端的登录与注册流程。上面的 password grant 只用于手工取得 `ESPORTS_TRAINING_ACCESS_TOKEN` 开发备用 token，不作为桌面客户端认证流程。

在启动 Unity 之前设置环境变量：

```powershell
$env:ESPORTS_TRAINING_ACCESS_TOKEN = $response.access_token
```

然后从同一个 PowerShell 窗口启动 Unity，或重启已经打开的 Unity Editor。客户端在启动时读取该环境变量，不会在运行过程中自动重新读取。

## 后续客户端改造

Keycloak discovery、issuer、JWKS、audience 和受保护 API 已完成本地验证。后续客户端改进项是 refresh token 的内存续期和退出登录；当前 access token 过期后重新执行浏览器登录。

`ESPORTS_TRAINING_ACCESS_TOKEN` 作为开发联调备用入口保留。客户端不保存密码，也不把 token 写入 `client-settings.json` 或 session 文件。

## 参考

- [Keycloak Docker 入门](https://www.keycloak.org/getting-started/getting-started-docker)
- [Keycloak OpenID Connect](https://www.keycloak.org/securing-apps/oidc-layers)
- [项目服务端说明](../src/server/README.md)
- [项目客户端说明](../src/client/README.md)
