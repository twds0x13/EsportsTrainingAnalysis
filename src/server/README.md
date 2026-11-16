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

当前基础仅使用 Npgsql 验证数据库连接，尚未引入 ORM、认证实现或迁移工具；这些组件待数据访问和身份方案确定后再选择。

当前基础设施仅使用 Npgsql 执行 PostgreSQL readiness 查询。`GET /health/live` 检查 API 进程，`GET /health/ready` 执行 `SELECT 1` 验证数据库连接。开发环境连接参数通过 `ConnectionStrings__PostgreSQL` 提供。
