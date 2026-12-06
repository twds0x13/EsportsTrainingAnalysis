# 本地 HTTPS 运行

本地开发栈只开放 HTTPS API 和 PostgreSQL。API 默认绑定本机回环地址，数据库数据保存在 Docker 命名卷中。

## 初始化开发证书

首次运行或确需更换证书时，在仓库根目录的 PowerShell 中运行。已有可用证书直接复用，不必重新签发：

```powershell
.\tools\setup-local-https.ps1
```

脚本每次都会在当前用户个人证书存储创建新的本地开发根 CA，并签发包含 `localhost`、`*.dev.localhost`、`*.dev.internal` 等 SAN 的服务器证书。它会用刚生成的根 CA 执行自定义根信任链验证，但不会自动修改 Windows 受信任根存储。验证成功后，先按下方步骤手动导入 `.local-certs/local-root-ca.cer`，再启动 API。

`.local-certs/localhost.pfx` 供 API 容器使用；`.local-certs/localhost.cer` 是服务器公开证书；`.local-certs/local-root-ca.cer` 是需要手动信任的 CA 公钥。`.env` 保存随机 PFX 密码。私钥不提交到仓库，也不要将 PFX 发送给客户端。

训练 API 需要外部 OIDC/OAuth2 身份提供方签发的 JWT Bearer access token。部署时设置 Authentication__Authority 和 Authentication__Audience 指向实际提供方；appsettings 中的 identity.example.invalid 是无效占位值。服务器不提供注册、密码认证或 token 签发。

本机 Compose 的公开 OIDC Authority 为 `https://localhost:8443/realms/esports`。API 容器通过 `Authentication__MetadataAddress` 单独配置 discovery 回源地址，经 `host.docker.internal` 访问宿主机发布端口；Keycloak 的动态 backchannel 同步提供容器可达的 JWKS 地址。Unity 和浏览器使用 `localhost`。详细配置见下方 Keycloak 联调文档。

本地学生项目联调使用 Keycloak 作为身份提供方。Keycloak 的容器启动、realm、用户、OIDC client、API audience 和临时 token 获取步骤见 [`docs/keycloak-local-development.md`](../docs/keycloak-local-development.md)。当前阶段客户端可以通过 `ESPORTS_TRAINING_ACCESS_TOKEN` 注入手工取得的 access token；后续将改为 Authorization Code + PKCE。

### 手动信任根 CA（Windows）

1. 双击 `.local-certs/local-root-ca.cer`，在“详细信息”中核对指纹与脚本输出一致。
2. 选择“安装证书”，存储位置选“当前用户”。
3. 选择“将所有的证书都放入下列存储”，浏览并明确选择“受信任的根证书颁发机构”。
4. 核对向导摘要后完成导入；不要选择“本地计算机”，也不要导入 `localhost.pfx`。
5. 可运行 `certmgr.msc`，在“当前用户 → 受信任的根证书颁发机构 → 证书”确认根证书已出现。

## 启动与检查

```powershell
docker compose --env-file .env -f deploy/compose.yaml up --build --detach
docker compose --env-file .env -f deploy/compose.yaml ps
Invoke-RestMethod https://localhost:5080/health/live
Invoke-RestMethod https://localhost:5080/health/ready
```

`/health/live` 检查 API 进程，`/health/ready` 执行 PostgreSQL 查询。HTTP 不提供服务。需要快速手动检查护眼休息 UI 时，可按 [`docs/eye-care.md`](../docs/eye-care.md) 在本地开发环境临时启用 1 秒预览；API_BIND_ADDRESS 必须保持默认的 `127.0.0.1`，预览完关闭开关并刷新 API。Unity smoke-test 场景默认请求 `https://localhost:5080/health/ready`。Unity Editor 还可使用 `Tools > Esports Training > Refresh Docker Server` 单独重建/更新 API；`Build Windows Trial (Refresh Server First)` 会先执行同一更新并等待 HTTPS readiness 成功，再生成客户端。刷新会重新创建 API 容器，可能短暂中断 API 请求，但不删除 PostgreSQL 数据卷。证书验证不会被绕过。

网络较慢时，可先分步拉取和构建：

```powershell
docker pull postgres:18
docker pull mcr.microsoft.com/dotnet/sdk:10.0
docker pull mcr.microsoft.com/dotnet/aspnet:10.0
docker compose --env-file .env -f deploy/compose.yaml build api
docker compose --env-file .env -f deploy/compose.yaml up --detach
```

## 局域网设备

`localhost` 只指向运行 Unity 的设备自身。让其他设备访问开发机时，将 `API_BIND_ADDRESS=0.0.0.0` 加入本地 `.env`，配置局域网 DNS/hosts 名称（例如 `training.dev.internal`）指向开发机，并在 Unity 场景的 `ConnectionStatusPanel` Inspector 中把 readiness URL 改为 `https://training.dev.internal:5080/health/ready`。服务器证书 SAN 包含 `*.dev.internal`；将 `.local-certs/local-root-ca.cer` 通过可信渠道复制并手动导入每台客户端的受信任根证书存储，再按实际需要配置 Windows 防火墙入站规则。只复制根 CA 的 `.cer` 公开证书，私钥和服务器 PFX 只留在服务端主机。

## 停止

```powershell
docker compose --env-file .env -f deploy/compose.yaml down
```

该命令停止容器并保留数据库卷。默认数据库凭据只供本机开发，不用于公开部署或生产环境。

## 已有 session 的账号迁移

启动新版 API 前检查数据库是否已有 session。`003_add_accounts.sql` 会保留数据、连接日志及原有请求重试语义，并将 owner 迁移为内部账号 UUID。库中已有 session 时，在本地 `.env` 设置 `LEGACY_IDENTITY_ISSUER` 为旧 access token 的准确 `iss`；空库无需此设置。旧 schema 未保存 issuer，因此不能从 Authority 地址自动推断。缺少必要配置时，启动会报错并回滚 migration；确认 issuer 后重新启动即可。整个过程保留 PostgreSQL volume，不使用 `down -v`。

## 独立标准配置

Compose 将 `src/server/Api/TrainingConfigurations/` 只读挂载至 API 容器。可以在宿主机增改多份 JSON 文件，完成后执行 `docker compose --env-file .env -f deploy/compose.yaml restart api`；配置修改不需要重新编译或构建镜像。任一文件校验失败会阻止 API 启动。文件格式、版本保留与路径配置见 `docs/training-configuration-files.md`。首次接入这份 Compose 挂载时需重建 API 容器以应用挂载设置；后续内容更新只需重启。
