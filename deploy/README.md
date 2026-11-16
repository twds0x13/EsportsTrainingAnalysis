# 本地 HTTPS 运行

本地开发栈只开放 HTTPS API 和 PostgreSQL。API 默认绑定本机回环地址，数据库数据保存在 Docker 命名卷中。

## 初始化开发证书

在仓库根目录的 PowerShell 中运行一次：

```powershell
.\tools\setup-local-https.ps1
```

脚本在当前用户证书库创建本地开发根 CA，并签发包含 `localhost`、`*.dev.localhost`、`*.dev.internal` 等 SAN 的服务器证书。`.local-certs/localhost.pfx` 供 API 容器使用；`.local-certs/local-root-ca.cer` 是局域网客户端需要信任的根 CA 公钥。`.env` 保存随机 PFX 密码。私钥不提交到仓库。

## 启动与检查

```powershell
docker compose --env-file .env -f deploy/compose.yaml up --build --detach
docker compose --env-file .env -f deploy/compose.yaml ps
Invoke-RestMethod https://localhost:5080/health/live
Invoke-RestMethod https://localhost:5080/health/ready
```

`/health/live` 检查 API 进程，`/health/ready` 执行 PostgreSQL 查询。HTTP 不提供服务。Unity smoke-test 场景默认请求 `https://localhost:5080/health/ready`。

网络较慢时，可先分步拉取和构建：

```powershell
docker pull postgres:18
docker pull mcr.microsoft.com/dotnet/sdk:10.0
docker pull mcr.microsoft.com/dotnet/aspnet:10.0
docker compose --env-file .env -f deploy/compose.yaml build api
docker compose --env-file .env -f deploy/compose.yaml up --detach
```

## 局域网设备

`localhost` 只指向运行 Unity 的设备自身。让其他设备访问开发机时，将 `API_BIND_ADDRESS=0.0.0.0` 加入本地 `.env`，配置局域网 DNS/hosts 名称（例如 `training.dev.internal`）指向开发机，并在 Unity 场景的 `ConnectionStatusPanel` Inspector 中把 readiness URL 改为 `https://training.dev.internal:5080/health/ready`。`.NET 10` 开发证书包含 `*.dev.internal` SAN；将 `.local-certs/localhost.cer` 导入每台客户端的受信任根证书存储，并按实际需要配置 Windows 防火墙入站规则。只复制 `.cer` 公开证书，私钥 PFX 只留在服务端主机。

## 停止

```powershell
docker compose --env-file .env -f deploy/compose.yaml down
```

该命令停止容器并保留数据库卷。默认数据库凭据只供本机开发，不用于公开部署或生产环境。
