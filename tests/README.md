# 测试

- `Client.Tests/`：训练规则、session 状态、计时与指标计算测试。
- Server.UnitTests：服务端领域规则和应用用例测试。
- Integration.Tests：PostgreSQL 持久化、幂等、用户隔离及跨模块测试。

在仓库根目录运行 dotnet test src/server/EsportsTraining.sln --configuration Release。集成测试读取 ConnectionStrings__PostgreSQL；未设置时使用 `127.0.0.1:5432` 的本地 Compose 开发数据库默认连接，与 Compose 的 IPv4 绑定保持一致。账号与迁移测试使用独立临时 schema 并在结束时清理；训练仓储测试创建独立账号，结束时清理对应 session 和账号。

账号测试覆盖昵称 Unicode 长度、控制字符与反斜杠校验、30 秒冷却及并发更新、外部身份映射唯一性、跨 issuer 的 session 隔离、旧数据库 migration 回滚和幂等重试兼容。控制器测试使用认证主体与真实 PostgreSQL，外部 OIDC 供应商的发现及签名验证仍由部署环境验证。
