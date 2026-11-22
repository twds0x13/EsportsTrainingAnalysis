# 测试

- `Client.Tests/`：训练规则、session 状态、计时与指标计算测试。
- Server.UnitTests：服务端领域规则和应用用例测试。
- Integration.Tests：PostgreSQL 持久化、幂等、用户隔离及跨模块测试。

在仓库根目录运行 dotnet test src/server/EsportsTraining.sln --configuration Release。集成测试读取 ConnectionStrings__PostgreSQL；未设置时使用本地 Compose 开发数据库默认连接。集成测试使用唯一测试用户并在结束时清理其 session 记录。
