# 服务端

采用 ASP.NET Core 10 / .NET 10 LTS 与 PostgreSQL 18 的模块化单体方案。API 和服务端类库目标框架为 `net10.0`。

```text
Api/             EsportsTraining.Api，HTTP 控制器和启动入口
Application/     EsportsTraining.Application，应用用例
Domain/          EsportsTraining.Domain，领域模型与规则
Infrastructure/  EsportsTraining.Infrastructure，外部适配
EsportsTraining.sln
```

项目引用方向：API 引用 Application 与 Infrastructure；Application 引用 Domain；Infrastructure 引用 Application 与 Domain。

当前使用 Npgsql 原生参数化 SQL 与版本化 SQL migration，不引入 ORM。Migration 文件位于 Infrastructure/Database/Migrations，按顺序增加新版本。

Npgsql 用于 PostgreSQL readiness、账号与 session 持久化和排行榜查询。GET /health/live 检查 API 进程，GET /health/ready 执行 SELECT 1 验证数据库连接。开发环境连接参数通过 ConnectionStrings__PostgreSQL 提供。

## 账号资料 API

- `GET /api/v1/account`：返回当前账号的 `nickname` 和 `nicknameUpdatedAtUtc`；首次通过认证时创建内部账号及外部身份映射，默认昵称为“玩家”。
- `PUT /api/v1/account/nickname`：请求 `{ "nickname": "新昵称" }`；昵称允许重复，去除首尾空白后长度为 1–32 个 Unicode 标量值，禁止控制字符、反斜杠和无效 Unicode。
- 首次修改可立即进行；之后每 30 秒最多成功修改一次（包括写入相同昵称），通过数据库原子更新控制并发。输入不合法返回 `400`；冷却期内返回 `429` 和 `Retry-After` 秒数，失败不重置冷却时间。
- 资料响应不包含内部账号 ID、issuer 或 subject。session 的认证归属始终取自服务器解析的账号。

## 护眼与训练时长 API

`GET /api/v1/account/eye-care` 读取账号间隔、累计有效训练毫秒与休息截止时间；`PUT /api/v1/account/eye-care/settings` 更新 15–60 分钟触发间隔，强制休息中返回 `409 EyeCareRestInProgress`；`POST /api/v1/account/eye-care/resume` 记录客户端观察到的应用关闭时长。训练创建也会在强制休息期间返回 409。成功结果与幂等护眼累计在同一 PostgreSQL 事务更新，账号级 advisory lock 串行化间隔更新、结果完成与新 session 创建。实现说明见 [`docs/eye-care.md`](../../docs/eye-care.md)。

## 训练 API

- GET /api/v1/training-configs：读取服务器配置中发布的不可变训练配置版本。
- POST /api/v1/sessions：在线创建 session；客户端生成 UUID，服务端将已验证 token 的 `(iss, sub)` 映射为内部账号 UUID，作为 session owner。
- POST /api/v1/sessions/{id}/connectivity-log：幂等追加客户端观测的连接状态事件。
- POST /api/v1/sessions/{id}/result：提交完成结果和未确认的连接事件；重复请求幂等，不同内容冲突。
- GET /api/v1/sessions：分页返回当前认证用户的已完成个人历史。
- GET /api/v1/sessions/{id}：返回当前认证用户拥有的进行中或已完成 session；不返回过期或他人 session。
- GET /api/v1/leaderboards：按训练项目、结束方式、配置版本和指标查询全局榜；只包含合格标准成绩，采用竞赛排名和游标分页。

受保护端点验证外部 OIDC/OAuth2 提供方签发的 JWT Bearer access token。本项目不实现用户注册、密码存储或 token 签发。通过 Authentication__Authority 和 Authentication__Audience 指向实际身份提供方；appsettings.json 中的 identity.example.invalid 仅为不可用占位值，部署前必须替换。Token 必须包含有效的 `iss` 和 `sub` claim。 若容器内 metadata 获取地址与公开 issuer 不同，可单独设置 `Authentication__MetadataAddress`，并确保 discovery 中的 JWKS 地址从 API 可达；本地 Compose 的地址分工见 `docs/keycloak-local-development.md`。

标准配置从独立的 `TrainingConfigurations/*.json` 文件发布；启动时读取所有文件，支持同一项目多个版本，快照直接写为 JSON 对象。修改文件后重启 API 即可，无需编译。`TrainingConfigurationDirectory` 可覆盖目录路径；文件格式、校验和部署步骤见仓库 `docs/training-configuration-files.md`。当前目录为三种训练项目各发布了倒计时与目标数量试玩配置；版本名、首版参数与迭代约定见 `docs/training-mode-trial-parameters.md`，固定靶操作见 `docs/fixed-target-trial.md`。引用未发布版本仍返回 404。

启动时通过 schema_migrations 表应用嵌入的 SQL migration。测试命令与 PostgreSQL 集成测试连接要求见仓库 tests/README.md。

## 账号迁移

`003_add_accounts.sql` 将 session owner 从外部 subject 迁移为内部账号 UUID。数据库已有 session 时必须设置 `Authentication__LegacyIssuer` 为旧 token 的准确 `iss`；未设置会回滚整个 migration，保留原数据。空数据库无需该配置。Authority 是元数据发现地址，不自动作为旧 issuer 使用。迁移保留旧请求的指纹输入，使相同创建请求和结果提交仍能幂等重试。

## 成绩汇总与排行榜

三种训练的基础汇总字段、单位、可选指标规则，以及排行榜的指标白名单、分组和分页约定，见 `docs/training-metrics-and-leaderboards.md`。结果请求的 `protocolVersion` 当前为字符串 `"1"`；响应额外返回服务器计算的全部点击数、两种点击频率及有效点击率。专属指标缺失时不补 0，不进入对应指标榜。

Session 生命周期、请求字段、幂等、连接日志与历史分页规则见[训练 session 与个人历史 API](../../docs/training-sessions-api.md)。
