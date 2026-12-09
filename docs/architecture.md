# 项目架构

## 技术选型

| 区域 | 技术 | 版本 |
|---|---|---|
| 客户端 | Unity + C# | Unity 2022.3.62f3；C# 语言特性不高于 9.0 |
| 服务端 | [ASP.NET Core 10](https://learn.microsoft.com/aspnet/core/?view=aspnetcore-10.0) | .NET 10 LTS，目标框架 `net10.0` |
| 数据库 | [PostgreSQL 18](https://www.postgresql.org/docs/18/) | 18 |

## 目录职责

- `src/client/`：训练场景、鼠标输入、训练状态、指标采集、界面、网络通信和本地持久化。目录按 Unity 工程约定组织。
- `src/server/Api/`：HTTPS API、控制器和中间件。
- `src/server/Application/`：用户、训练 session、成绩、排行榜和标准配置用例。
- `src/server/Domain/`：核心领域实体、规则和值对象。
- `src/server/Infrastructure/`：数据库、认证、网络及配置适配。
- `src/shared/Contracts/`：预留给兼容 Unity 的跨端契约；目前尚无共享 C# 契约实现。现有服务端请求/响应 DTO 位于 API 工程。
- `tests/` 与 `src/client/Assets/Tests/`：包含服务端单元测试、PostgreSQL 集成测试，以及 Unity EditMode/PlayMode 测试。
- `deploy/`：本地开发与部署配置。
- `tools/`：项目开发辅助工具。

## 依赖边界

- 客户端通过服务端 API 访问云端数据，不直接连接 PostgreSQL。
- 服务端不依赖 Unity 类型、场景对象或客户端程序集。
- `shared/` 只承载跨端协议契约；训练和服务端业务规则分别归属各自模块。
- 服务端按模块化单体组织。新增服务或基础设施以明确需求和可验证收益为依据。
- 登录注册和 access token 签发由外部 OIDC/OAuth2 身份提供方承担；API 验证 JWT Bearer，将已验证 token 的 `(iss, sub)` 唯一映射为内部账号 UUID；session owner 使用内部账号 ID，公开昵称单独保存。
- 身份提供方采用标准 OIDC/OAuth2 边界。当前本地联调选择 Keycloak；实际业务部署可以继续使用 Keycloak，也可以替换为其他兼容 OIDC 的身份提供方。API 不依赖 Keycloak SDK，只依赖 issuer discovery、JWKS、audience、`iss` 和 `sub` 等标准协议内容。
- 更换身份提供方会改变 issuer，不能仅修改 URL 后假定用户身份自动相同。现有账号以 `(issuer, subject)` 保存外部身份映射；切换前必须设计身份关联或迁移方案，内部 `accountId`、session 归属和历史数据应继续保持稳定。
- API 与客户端连接统一使用 HTTPS；本地开发和 CI 使用受信任的临时开发证书，不提供 HTTP 降级路径。
- 服务端项目依赖方向为 `Api -> Application, Infrastructure`、`Application -> Domain`、`Infrastructure -> Application, Domain`。
- 客户端 C# 语言特性上限为 9.0；共享代码需使用 Unity 2022.3 支持的语言与 API 子集。

## 初始化与版本约束

- Unity 工程已使用 `2022.3.62f3` 初始化。后续打开和修改客户端时使用该版本；升级版本应同步更新 `ProjectSettings/ProjectVersion.txt` 并验证项目。
- 服务端以 .NET 10 LTS 为目标，数据库采用 PostgreSQL 18；部署和开发环境持续采用对应主版本的受支持补丁。
- 服务端使用 Npgsql 参数化 SQL 与版本化 SQL migrations，不引入 ORM；本地使用 Docker Compose，公共 CI 在 Linux 上执行 HTTPS/PostgreSQL 验证。
- 服务端领域单元测试、PostgreSQL 集成测试和 Unity 客户端 EditMode/PlayMode 测试均纳入公共验证工作流。

## 当前数据与接口

账号、session、连接事件和 migration 记录保存在 PostgreSQL；专属汇总指标使用 session 内的 JSONB 字段。标准配置从独立 JSON 目录加载，不使用数据库配置版本表。全局排行榜直接查询合格 session 并关联当前昵称。

- [训练 session 与个人历史](training-sessions-api.md)
- [成绩指标与全局排行榜](training-metrics-and-leaderboards.md)
- [标准配置文件](training-configuration-files.md)

## 技术参考

- Microsoft Learn：[ASP.NET Core 10 文档](https://learn.microsoft.com/aspnet/core/?view=aspnetcore-10.0)与[.NET 支持策略](https://dotnet.microsoft.com/en-us/platform/support/policy)，用于服务端 API 和生命周期参考。
- Keycloak：[生产配置](https://www.keycloak.org/server/configuration-production)与[支持配置](https://www.keycloak.org/server/supported-configurations)，用于身份服务的生产部署边界参考。
- PostgreSQL：[18 版官方文档](https://www.postgresql.org/docs/18/)、[版本支持策略](https://www.postgresql.org/support/versioning/)与[项目介绍](https://www.postgresql.org/about/)，用于数据库能力、配置和生命周期参考。
