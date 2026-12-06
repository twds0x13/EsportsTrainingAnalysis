# 电竞训练分析系统

面向电竞选手与爱好者的桌面训练软件，提供固定靶、移动靶和反应靶训练，并记录可查询的原始训练数据。项目需求见 [`memory/需求文档.md`](memory/需求文档.md)，质量审查规则见 [`memory/项目质量管控.md`](memory/项目质量管控.md)。

## 技术方案

- 客户端：Unity 2022.3.62f3 + C#。
- 服务端 API：ASP.NET Core 10 / .NET 10 LTS，参阅 [Microsoft Learn 官方文档](https://learn.microsoft.com/aspnet/core/?view=aspnetcore-10.0)。
- 关系型数据存储：PostgreSQL 18，参阅[官方文档](https://www.postgresql.org/docs/18/)与[项目介绍](https://www.postgresql.org/about/)。
- 共享目录：仅保存跨端通信契约。

## 目录

```text
src/
  client/       Unity 客户端工程
  server/       ASP.NET Core 服务端
  shared/       跨端契约
tests/          客户端、服务端与集成测试
docs/           架构、接口和开发文档
deploy/         本地开发与部署配置
tools/          开发辅助工具
.github/        GitHub Actions 工作流
memory/         需求与项目质量规范
```

Unity 客户端限定使用不高于 C# 9.0 的语言特性。服务端目标框架为 `net10.0`，数据库主版本为 PostgreSQL 18。

## 当前实现与文档入口

服务端已实现账号映射与资料、session、连接日志、成绩保存、个人历史、独立 JSON 配置加载和全局排行榜。Unity 客户端现提供注册/登录、固定靶/移动靶/反应靶试玩、结算、本地保存与上传重试、个人历史和分项排行榜界面。固定靶操作见[试玩闭环](docs/fixed-target-trial.md)，其余模式的初版试调参数见[三种模式试玩参数](docs/training-mode-trial-parameters.md)。本地身份联调选择 Keycloak，服务端保持对标准 OIDC/OAuth2 提供方的可替换边界。

- [架构与依赖边界](docs/architecture.md)
- [客户端实现草稿](docs/client-implementation-draft.md)
- [账号接口与服务端运行](src/server/README.md)
- [训练 session 与个人历史 API](docs/training-sessions-api.md)
- [成绩汇总与全局排行榜](docs/training-metrics-and-leaderboards.md)
- [标准配置文件](docs/training-configuration-files.md)
- [Keycloak 本地身份认证](docs/keycloak-local-development.md)
- [本地 HTTPS 部署](deploy/README.md)
- [测试运行](tests/README.md)
- [分支、检查与发布](docs/release-process.md)

## 本地运行

首次运行先按[部署说明](deploy/README.md)初始化开发证书并信任根 CA；已有可用证书可直接复用。启动 PostgreSQL 与服务端 API：

```powershell
docker compose --env-file .env -f deploy/compose.yaml up --build --detach
```

API 地址为 `https://localhost:5080`，不提供 HTTP 路径。`/health/live` 检查 API，`/health/ready` 检查 PostgreSQL 连通性。首次打开 Unity 项目后，执行 `Tools > Esports Training > Prepare Smoke Test Scene`，再点击 Play 按钮查看连接面板。完整步骤与停止方式见 [`deploy/README.md`](deploy/README.md)。

## 许可

本仓库采用 [MIT License](LICENSE)。第三方组件及依赖仍受各自许可证约束。
