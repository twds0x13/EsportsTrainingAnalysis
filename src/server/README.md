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

Npgsql 用于 PostgreSQL readiness 查询和初版 session 持久化。GET /health/live 检查 API 进程，GET /health/ready 执行 SELECT 1 验证数据库连接。开发环境连接参数通过 ConnectionStrings__PostgreSQL 提供。

## 初版训练 API

- GET /api/v1/training-configs：读取服务器配置中发布的不可变训练配置版本。
- POST /api/v1/sessions：在线创建 session；客户端生成 UUID，服务端以认证 token 的 sub 作为用户 ID。
- POST /api/v1/sessions/{id}/connectivity-log：幂等追加客户端观测的连接状态事件。
- POST /api/v1/sessions/{id}/result：提交完成结果和未确认的连接事件；重复请求幂等，不同内容冲突。
- GET /api/v1/sessions：分页返回当前认证用户的已完成个人历史。
- GET /api/v1/sessions/{id}：返回当前认证用户拥有的进行中或已完成 session；不返回过期或他人 session。

受保护端点验证外部 OIDC/OAuth2 提供方签发的 JWT Bearer access token。本项目不实现用户注册、密码存储或 token 签发。通过 Authentication__Authority 和 Authentication__Audience 指向实际身份提供方；appsettings.json 中的 identity.example.invalid 仅为不可用占位值，部署前必须替换。Token 必须包含 sub claim。

标准配置由 TrainingConfigurations 配置节发布，至少提供配置版本、结束条件值和 JSON 配置快照。尚未确认的参数范围及点击间隔口径不在服务器中预设。未发布标准配置时，配置查询返回空列表，标准 session 创建返回 404。

启动时通过 schema_migrations 表应用嵌入的 SQL migration。测试命令与 PostgreSQL 集成测试连接要求见仓库 tests/README.md。
