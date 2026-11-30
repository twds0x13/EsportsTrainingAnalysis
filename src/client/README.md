# 客户端

Unity + C# 桌面训练客户端，目标平台为 Windows 和 Linux。

**Unity 版本：** `2022.3.62f3`

**C# 语言特性上限：** `9.0`

Unity 工程已在该版本中初始化。`ProjectSettings/ProjectVersion.txt` 是版本记录的权威来源；提交 Unity 项目文件时保留该文件、`Packages/manifest.json`、`Packages/packages-lock.json`、`ProjectSettings/` 和 `Assets/` 中的资源及 `.meta` 文件。

客户端代码不得使用 C# 10 或更新版本的语言特性。Unity 2022.3 对 C# 9 的支持存在子集限制；每次使用语言特性或运行库 API 前，应核对 [Unity 2022.3 C# 编译器文档](https://docs.unity3d.com/2022.3/Documentation/Manual/CSharpCompiler.html) 与 API Compatibility Level 说明。

客户端的模块划分、已锁定插件、实施批次和接续事项见[客户端实现草稿](../../docs/client-implementation-draft.md)；当前包版本以 `Packages/manifest.json` 和 `Packages/packages-lock.json` 为准。

## 当前状态与目录

已实现 `Startup` 场景、场景准备工具和 HTTPS 连接状态面板。训练项目、登录、成绩展示和护眼功能尚未实现；已开始实现 API DTO、HTTP/token 抽象、按账号隔离的本地 session 存储和连接日志模型，以下业务目录仍按职责组织。


```text
Assets/
  Scenes/Startup.unity
  Editor/PrepareSmokeTestScene.cs
  Scripts/
    Core/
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
  Tests/
Packages/
ProjectSettings/
```

首次打开项目后，等待 Unity 编译完成，从菜单选择 `Tools > Esports Training > Prepare Smoke Test Scene`。该命令创建或打开 `Assets/Scenes/Startup.unity`，将主摄像机和连接状态面板放入场景，并将场景加入 Build Settings。

Play Mode 是 Unity 编辑器内运行当前场景的模式，不会生成独立游戏程序。点击编辑器顶部的 Play 按钮后，在 Game 视图检查连接面板。

首次运行按 [`deploy/README.md`](../../deploy/README.md) 初始化并信任开发证书；已有可用证书可复用。启动 HTTPS 服务栈后，连接面板才会显示 API 与 PostgreSQL 已就绪。未启动服务时会显示连接失败并提供重试按钮。局域网设备需配置可匹配证书 SAN 的 URL，并信任开发证书。

训练规则和指标计算应保持可独立测试，避免与特定场景或 UI 紧密耦合。
