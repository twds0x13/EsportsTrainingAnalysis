# 分支、检查与发布

## 分支职责

- `dev` 是日常集成分支，容纳小规模、可独立审查的功能性更新。
- `main` 是正式发布分支，只通过 Pull Request 接收 `dev` 的变更。
- 每个功能更新保持范围清晰，包含对应验证；跨多个目标的改动拆分为多个小批次。
- PR 合并前应解决冲突，并确保检查通过。GitHub 仓库启用分支保护后，将 Actions 检查设为合并必需条件。

## 提交约定

提交信息采用 Conventional Commits 格式：

```text
<type>(optional scope): <description>
```

- `feat:` 表示面向用户的新功能，触发次版本发布。
- `fix:` 表示缺陷修复，触发修订版本发布。
- `BREAKING CHANGE:` 表示不兼容变更，触发主版本发布。
- `docs:`、`test:`、`refactor:`、`chore:` 等默认不单独触发版本发布。

建议每个小规模功能批次至少有一条准确表达变更类型的 Conventional Commit。将 `dev` 合并到 `main` 时保留这些提交；如使用 Squash Merge，PR 标题应采用 Conventional Commit 格式，以便 semantic-release 分析最终进入 `main` 的提交。

## GitHub Actions

工作流位于 `.github/workflows/`，公共检查集中在 `validate.yml`：

- `branch-validation.yml` 对非 `main` 分支的 push 和目标分支不是 `main` 的 PR 自动运行，并提供 `workflow_dispatch` 手动触发。
- `main-release.yml` 对目标为 `main` 的 PR 和 `main` push 运行公共检查；只有通过检查且 semantic-release 识别出新版本的 `main` push 才会构建和发布产物。
- 手动运行分支验证只调用公共检查，不触发发布。GitHub 要求含 `workflow_dispatch` 的工作流位于默认分支，且操作者具有仓库写权限；将这些工作流文件合入 `main` 后，可从 Actions 页面选择已包含该工作流的分支手动运行。
- 公共检查包含发布配置检查、.NET 10 锁定还原与构建、Docker 服务端镜像构建，以及 Linux runner 上使用 PostgreSQL 18 和临时 TLS 证书执行 HTTPS liveness/readiness 检查。
- semantic-release 的 dry-run 负责提供下一版本号；客户端与服务端镜像都使用该版本号构建，避免独立版本算法与 Git tag 不一致。
- 发布构建使用 Unity 2022.3.62f3 生成 Windows x64 非 Development Player，并将完整输出目录压缩后附加到 GitHub Release。`BuildOptions.None` 会省略 `DEVELOPMENT_BUILD`，因此 `UNITY_EDITOR || DEVELOPMENT_BUILD` 条件编译的开发入口不会进入正式播放器。
- 服务端通过 `deploy/Dockerfile` 的多阶段构建发布为 `ghcr.io/twds0x13/esports-training-analysis-api:<version>`，并更新 `v<version>` 和 `latest` 标签。GHCR 新建包默认为私有；如需让匿名用户下载，需要在 GitHub Packages 设置中将该包设为公开。
- GitHub Release 使用 `v<版本号>` tag，并附带 Windows 客户端 ZIP 与 semantic-release 生成的发布说明。发布任务使用仓库锁定的 Node.js 依赖和 `GITHUB_TOKEN`，不发布 npm 包。
- 客户端 release build 和镜像发布仅在 main push 且识别到新版本时执行。PR 验证不访问发布凭据、不创建 tag，也不推送包。

公共验证工作流运行服务端领域单元测试、PostgreSQL 集成测试、Docker 镜像构建，以及 Unity 客户端 EditMode 和 PlayMode 测试。Linux 客户端产物构建与原生 Linux 运行验收目前不在 CI 中。

## 仓库设置

仓库默认分支应为 `main`，并配置 Pull Request 与必需状态检查保护；`dev` 通过 PR 向 `main` 集成更新。发布工作流需要创建版本 tag 和 GitHub Release 的写权限，以及向 GHCR 推送镜像的 `packages: write` 权限。GHCR 包应先保持私有，确认需要公开分发时再在 GitHub Packages 设置中调整可见性。实际分支保护和 Actions 设置以 GitHub 仓库配置为准。

## 官方参考

- [GitHub Actions 工作流触发事件](https://docs.github.com/actions/using-workflows/events-that-trigger-workflows)
- [GitHub Actions 的 `GITHUB_TOKEN` 权限](https://docs.github.com/actions/security-guides/automatic-token-authentication)
- [semantic-release 配置](https://semantic-release.gitbook.io/semantic-release/usage/configuration)
- [semantic-release CI 配置](https://semantic-release.gitbook.io/semantic-release/usage/ci-configuration)
