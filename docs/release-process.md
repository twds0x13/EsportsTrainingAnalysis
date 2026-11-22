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
- `main-release.yml` 对目标为 `main` 的 PR 和 `main` push 运行同一公共检查；只有检查成功后的 `main` push 才会运行 semantic-release。
- 手动运行分支验证只调用公共检查，不触发发布。GitHub 要求含 `workflow_dispatch` 的工作流位于默认分支，且操作者具有仓库写权限；将这些工作流文件合入 `main` 后，可从 Actions 页面选择已包含该工作流的分支手动运行。
- 公共检查包含发布配置检查、.NET 10 锁定还原与构建，以及 Linux runner 上使用 PostgreSQL 18 和临时 TLS 证书执行 HTTPS liveness/readiness 检查。
- semantic-release 仅监视 `main`，使用 `v<版本号>` 标签格式，根据提交信息生成版本并创建 GitHub Release。
- 发布任务使用仓库内锁定的 Node.js 依赖和 GitHub Actions 内置 `GITHUB_TOKEN`，不发布 npm 包。

当前项目尚未创建 Unity 客户端或服务端测试工程。工作流现阶段验证发布配置、构建服务端并执行启动冒烟检查；测试工程建立后，应将相应测试加入验证 job，并保持发布 job 依赖全部必需检查。

## 启用条件

仓库发布到 GitHub 后，确认默认分支为 `main`，并为 `main` 配置 Pull Request 与必需状态检查保护。确保 `dev` 分支存在，再通过 PR 合并第一批 Conventional Commits。在仓库 Actions 设置中允许工作流使用写权限；工作流通过最小化的 `GITHUB_TOKEN` 权限创建版本标签和 Release，无需个人访问令牌。

## 官方参考

- [GitHub Actions 工作流触发事件](https://docs.github.com/actions/using-workflows/events-that-trigger-workflows)
- [GitHub Actions 的 `GITHUB_TOKEN` 权限](https://docs.github.com/actions/security-guides/automatic-token-authentication)
- [semantic-release 配置](https://semantic-release.gitbook.io/semantic-release/usage/configuration)
- [semantic-release CI 配置](https://semantic-release.gitbook.io/semantic-release/usage/ci-configuration)
