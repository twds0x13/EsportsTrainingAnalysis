# 测试

- Unity 客户端测试位于 `src/client/Assets/Tests/`：EditMode 覆盖规则、持久化和设置；PlayMode 覆盖启动界面及本地 Docker 栈下的真实训练闭环。Live 测试需要通过进程环境注入隔离测试账号 token，否则明确跳过。
- `Server.UnitTests/`：服务端领域规则、账号昵称和汇总指标校验测试。
- `Integration.Tests/`：PostgreSQL 持久化、幂等、用户隔离及跨模块测试。

在仓库根目录运行 dotnet test src/server/EsportsTraining.sln --configuration Release。集成测试读取 ConnectionStrings__PostgreSQL；未设置时使用 `127.0.0.1:5432` 的本地 Compose 开发数据库默认连接，与 Compose 的 IPv4 绑定保持一致。账号与迁移测试使用独立临时 schema 并在结束时清理；训练仓储测试创建独立账号，结束时清理对应 session 和账号。

账号测试覆盖昵称 Unicode 长度、控制字符与反斜杠校验、30 秒冷却及并发更新、外部身份映射唯一性、跨 issuer 的 session 隔离、旧数据库 migration 回滚和幂等重试兼容。控制器测试使用认证主体与真实 PostgreSQL，外部 OIDC 供应商的发现及签名验证仍由部署环境验证。

成绩与排行榜测试覆盖专属字段校验、缺失指标、通用公式及大数/零分母、结果回滚与重试、资格和配置版本隔离、竞赛排名、同分时间/UUID 顺序、跨页名次、游标分组绑定、昵称关联和 SQL 参数化。
