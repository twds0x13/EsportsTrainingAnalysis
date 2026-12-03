# 客户端默认实现决策

整理日期：2026-11-30。

客户端按常规桌面训练应用方案推进，未明确的实现细节采用以下默认值。当前直接依赖版本以 `src/client/Packages/manifest.json` 为准，实际解析版本以 `packages-lock.json` 为准：

- HTTP 使用 Unity 内置 `UnityWebRequest`；当前启动层用受 MonoBehaviour 生命周期管理的协程执行请求，训练业务的可取消异步流程再使用已锁定的 UniTask `2.5.11`。
- JSON 使用 Unity 官方 `com.unity.nuget.newtonsoft-json` `3.2.2`，同时用于 API DTO 和本地文件。
- 训练规则保持普通 C#，MonoBehaviour 只负责场景表现和输入转发。
- 页面路由表和弹窗栈由手写 `PageFlow` 管理；uGUI 负责显示和输入转发，页面控件与弹窗使用 LitMotion `2.0.2` 的可取消缓动。输入使用 Input System `1.14.2`；界面依赖 uGUI `1.0.0` 与 TextMeshPro `3.0.9`；测试使用 Unity Test Framework `1.1.33`。
- 时间源区分 Stopwatch 单调时间戳与 `DateTimeOffset.UtcNow`：经过时间不依赖系统时钟调整，绝对时间用于 API 观测字段；时间显示精度/刷新层级在训练 HUD 实施时再确定。
- 外部登录保留 `IAccessTokenProvider` 抽象。本地身份提供方为 Keycloak，浏览器 PKCE 用于登录/注册；进程环境变量 `ESPORTS_TRAINING_ACCESS_TOKEN` 仅作开发备用入口；不添加认证绕过端点，不把 token 写入设置或成绩文件。
- 本地客户端设置保存 API Base URL、全局退出键与鼠标灵敏度，使用 JSON 写入 `Application.persistentDataPath` 下的设置文件，以 `.tmp` 原子替换并保留 `.bak`。
- 本地账号分区键为 `SHA-256(issuer + "\n" + subject)` 的小写十六进制值。客户端不向界面展示该键。
- 每个 session 保存独立 JSON 文件，目录按账号键分隔；写入使用临时文件和替换，保留 `.bak`，主文件损坏时从备份恢复。
- 首个固定靶标准配置采用 `Countdown`、60 秒；正式参数快照发布前不把示例配置当成产品配置。
- 连接日志从首个 `Connected` 事件开始，只在状态变化时追加事件，事件 ID 和序号在重试时保持不变。
- 暂停允许用户继续训练，但该 session 的成绩提交为 `Invalid`，原因包含 `Paused`。

当前锁文件中的传递依赖包括 Burst `1.8.21`、Collections `1.5.1`、Mathematics `1.2.6`、Mono Cecil `1.11.4` 和 NUnit 扩展 `1.0.6`，由 LitMotion、Unity Test Framework 或其他包引入。`ProjectSettings/ProjectSettings.asset` 已将活动输入处理器切换为新 Input System。

这些默认值可以在实现中根据实际编译、服务端联调或明确的新需求调整；调整时同步修改本文件和相关契约文档。
