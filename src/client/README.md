# 客户端

Unity + C# 桌面训练客户端，目标平台为 Windows 和 Linux。

**Unity 版本：** `2022.3.62f3`

**C# 语言特性上限：** `9.0`

Unity 工程已在该版本中初始化。`ProjectSettings/ProjectVersion.txt` 是版本记录的权威来源；提交 Unity 项目文件时保留该文件、`Packages/manifest.json`、`Packages/packages-lock.json`、`ProjectSettings/` 和 `Assets/` 中的资源及 `.meta` 文件。

客户端代码不得使用 C# 10 或更新版本的语言特性。Unity 2022.3 对 C# 9 的支持存在子集限制；每次使用语言特性或运行库 API 前，应核对 [Unity 2022.3 C# 编译器文档](https://docs.unity3d.com/2022.3/Documentation/Manual/CSharpCompiler.html) 与 API Compatibility Level 说明。

客户端的模块划分、已锁定插件、实施批次和接续事项见[客户端实现草稿](../../docs/client-implementation-draft.md)；当前包版本以 `Packages/manifest.json` 和 `Packages/packages-lock.json` 为准。

## 当前状态与目录

`Startup` 场景由 `StartupApplication` 提供可操作启动页：通过 HTTPS API 检查服务/数据库就绪状态，读取训练配置，提供配置空态、API 地址设置、页面切换和设置弹窗。页面规则由 `PageFlow` 管理，按钮与弹窗使用 LitMotion 缓动。客户端已提供浏览器登录/注册、九宫格固定靶、移动靶与反应靶试玩，包含暂停退出、结算、自动上传与重试、个人历史、分项全局/本地排行榜、昵称设置和全局退出键重绑。固定靶使用说明见[试玩与训练闭环](../../docs/fixed-target-trial.md)；移动靶与反应靶初版参数见[三种模式试玩参数](../../docs/training-mode-trial-parameters.md)，这些参数按试玩反馈可通过发布新配置版本调整。护眼休息按账号与 API 地址分区保存在本地，状态通过账号护眼 API 同步；达到休息条件后允许查看/确认本次结果，但休息完成前阻止开始新训练。规则见[护眼与训练时长管理](../../docs/eye-care.md)。客户端设置和 session 文件都保存在本地并支持备份恢复。


```text
Assets/
  Scenes/Startup.unity
  Editor/PrepareSmokeTestScene.cs
  Scripts/
    Core/ (StartupApplication, PageFlow, ClientTimeSource)
    Training/FixedTarget/
    Training/MovingTarget/
    Training/ReactionTarget/
    Session/
    Input/
    UI/
    Networking/
    Persistence/
    EyeCare/
  Prefabs/
  Materials/
  Tests/ (EditMode 与 PlayMode)
Packages/
ProjectSettings/
```

首次运行时，`Startup` 场景已包含启动入口。需要重新生成该场景时，在 Unity 菜单选择 `Tools > Esports Training > Rebuild Startup Scene`；此命令会重建 `Assets/Scenes/Startup.unity` 并确保其加入 Build Settings。

Play Mode 是 Unity 编辑器内运行当前场景的模式，不会生成独立游戏程序。点击编辑器顶部的 Play 按钮后，在 Game 视图使用启动页、设置弹窗和训练配置页。

默认 API 地址为 `https://localhost:5080`，可在设置弹窗修改并保存到 `Application.persistentDataPath/client-settings.json`。`/health/ready` 由当前 API 检查 PostgreSQL；客户端不直接连接数据库。训练配置端点要求有效 JWT，联调 token 可通过启动 Unity 进程前设置环境变量 `ESPORTS_TRAINING_ACCESS_TOKEN` 注入，不会写入设置或 session 文件。当前 API 不可用、证书错误、401 和空配置分别在界面显示。

本地身份认证联调使用 Keycloak。Keycloak 的安装、用户和 client 配置，以及当前阶段手工获取 token 的步骤见 [`docs/keycloak-local-development.md`](../../docs/keycloak-local-development.md)。训练配置卡片中的 `Create account` 按钮打开 Keycloak 自助注册页；注册完成后自动登录并刷新配置。`Sign in with Keycloak` 用于已有账号。两个入口共用系统浏览器、Authorization Code + PKCE 和回调处理；默认使用 `http://127.0.0.1:49152/callback/` 接收回调。`ESPORTS_TRAINING_ACCESS_TOKEN` 仍可作为开发备用入口，Unity 不直接收集用户密码。

首次运行按 [`deploy/README.md`](../../deploy/README.md) 初始化并信任开发证书；局域网设备需配置可匹配证书 SAN 的 URL，并信任开发证书。

训练规则和指标计算应保持可独立测试，避免与特定场景或 UI 紧密耦合。

## 桌面构建

Unity Editor 菜单可生成 Windows 和 Linux Development Build：

- `Tools > Esports Training > Build Windows Trial`：生成 Windows Development Build，不更新 Docker 服务端。
- `Tools > Esports Training > Build Windows Release`：生成不包含 `DEVELOPMENT_BUILD` 符号的 Windows 正式播放器，CI 会将完整目录打包并附加到 GitHub Release。
- `Tools > Esports Training > Build Linux Trial`：生成 Linux x86_64 Development Build，不更新 Docker 服务端；完整目录位于仓库根目录 `.artifacts/linux-trial/`。
- `Tools > Esports Training > Refresh Docker Server`：执行 `docker compose --env-file .env -f deploy/compose.yaml up --build --detach api`，并等待 `https://localhost:5080/health/ready` 成功。
- `Tools > Esports Training > Build Windows Trial (Refresh Server First)`：先刷新并严格验证 HTTPS API 就绪，再调用现有 Windows 构建脚本；刷新或健康检查失败时不会开始客户端构建。

开发者在仓库根目录 `.env` 显式设置 `EYECARE_TESTING_ENABLED=true` 并刷新本地 API 后，Editor/Development Build 的 Home 页会出现 1 秒护眼休息预览按钮。该按钮会重置当前开发账号的护眼累计状态；预览结束后应将开关恢复为 `false` 并刷新 API。细节与保护条件见[护眼与训练时长管理](../../docs/eye-care.md)。

刷新操作会重建/重新创建 API 容器，可能短暂中断 API 请求；PostgreSQL 数据卷不会删除。需要 Docker CLI/Engine、仓库根目录的 `.env` 和已按部署文档信任的本地 HTTPS 根证书。Windows 输出位于 `.artifacts/windows-trial/`，Linux 输出位于 `.artifacts/linux-trial/`。分发时分别保留完整输出目录，不要单独移动可执行文件。Linux 产物目前仅确认构建成功，尚未在 WSLg 或原生 Linux 环境运行验收。
