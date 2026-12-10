# Unity 客户端实现草稿

- 整理日期：2026-12-06。
- 状态：客户端基础设施、登录注册及三种训练模式的首版完整闭环已实现；固定靶已有在线试玩验证。移动靶和反应靶使用版本化试调参数，可由共用 Customize 面板创建本地资格成绩。
- 当前阶段：已锁定直接依赖；完成 API DTO/HTTP、页面流和弹窗管理、启动 UI、配置查询与空态、本地设置/session 文件恢复、单调与 UTC 时间源；本地 Keycloak OIDC Authorization Code + PKCE 登录、注册与受保护 API 联调已通过。
- 目标：在复用固定靶 session 链路的基础上完成移动靶和反应靶试玩，验证规则、指标和成绩同步，再按实际试玩反馈调整版本化参数。

## 1. 接续入口与当前基线

默认实现取值记录在[客户端默认实现决策](client-default-decisions.md)。

开始工作前阅读项目 [需求文档](../memory/需求文档.md)、[质量规范](../memory/项目质量管控.md)和[架构](architecture.md)。API 以当前代码及下列现行文档为准，发现历史需求措辞冲突时优先保留已经确认的实现：

- [客户端工程与运行](../src/client/README.md)
- [账号与服务端说明](../src/server/README.md)
- [session、连接日志与个人历史 API](training-sessions-api.md)
- [汇总指标与全局排行榜](training-metrics-and-leaderboards.md)
- [独立标准配置文件](training-configuration-files.md)
- [本地 HTTPS 部署](../deploy/README.md)

客户端使用 Unity 2022.3.62f3，C# 不高于 9.0，目标平台 Windows 和 Linux。`Startup` 场景已重建为相机与 `StartupApplication` 入口；运行时创建 uGUI 页面、Input System 事件系统、设置弹窗和缓动动画。页面路由由 `PageFlow` 校验，配置页通过当前 API 查询并按训练项目筛选标准配置。固定靶、移动靶和反应靶共用在线 session、准备/暂停/结束、落盘上传、历史与排行榜流程；训练配置提供通用 Customize 项及模式专属参数。

服务端已实现账号、session、配置目录、历史与排行榜 API。配置查询端点受 JWT 保护；客户端采用浏览器 OIDC + PKCE，并保留环境变量 `ESPORTS_TRAINING_ACCESS_TOKEN` 作为开发备用入口，token 只存于内存。标准配置目录已发布固定靶、移动靶与反应靶试玩配置。本地 OIDC 联调使用 Keycloak，外部 issuer、JWKS、audience、PKCE 注册/登录和受保护 API 已完成验证。

客户端设置保存在 `Application.persistentDataPath/client-settings.json`，只含 API Base URL；session 文件按账号哈希分区，主文件损坏时恢复 `.bak`。时间基础设施使用单调时钟测量经过时间、UTC 时钟记录绝对观测时刻；显示精度分层和训练计时规则留到对应业务批次落实。

## 2. 工作原则

1. 通用能力优先采用适合 Unity 和本项目分发方式的开源插件；安装前核对版本兼容性、许可证及依赖并锁定版本。
2. session 状态、训练计时、命中规则、汇总指标和护眼规则由项目维护，保持普通 C# 逻辑可独立验证。
3. 先完成一个完整工作批次，再统一添加对应测试。测试出现问题时先及时反馈现象和影响，再分析根因及最小修复或小范围重构方案。
4. 跨文件实现前先形成计划。有多个影响产品行为的合理设计选项时向用户确认；普通实现细节在已授权方向内推进。
5. 本地验证通过后再推送；commit 和 push 分开，未明确要求推送时只做本地提交。本文本身不授权自动提交。

## 3. 建议依赖

| 能力 | 建议 | 用途与选型状态 |
|---|---|---|
| 异步流程 | UniTask | 登录、HTTP、准备倒计时、切换流程与取消；当前锁定 `2.5.11`。 |
| 动画 | LitMotion | 页面过渡、按钮、目标出现和命中反馈；已锁定 LitMotion `2.0.2`。 |
| JSON | Unity Newtonsoft.Json 包 | API DTO、配置对象、本地结果及数值字典；当前锁定 `3.2.2`。 |
| 输入 | Unity Input System | 鼠标视角、点击、暂停和 UI 操作；分别管理训练与菜单输入。工程已更新到 Input System `1.14.2`，具体输入动作仍待客户端输入层接入。 |
| UI | uGUI 与 TextMeshPro | 使用 Prefab 组织页面，先采用简单页面控制与 Presenter；当前分别为 `1.0.0` 与 `3.0.9`。 |
| 自动测试 | Unity Test Framework | 后续建立适合普通规则与场景验证的测试程序集；当前锁定 `1.1.33`。 |

动画统一使用 LitMotion，不再保留 DOTween 作为并行方案。登录库等待实际身份提供方确定后再选，核对维护状态和许可证，不自行实现 OAuth 协议。

本地存储第一版使用 JSON 文件和文件系统 API。等历史查询规模确实需要数据库时再考虑 SQLite 插件。当前不预设大型 UI 框架、DI 容器、全局事件总线或响应式框架。

依赖来源与版本核对入口：UniTask 作者仓库 `Cysharp/UniTask`、LitMotion 作者仓库 `annulusgames/LitMotion`，以及 Unity Package Manager 中的 Input System、uGUI、TextMeshPro 和 Test Framework。当前已接入 `com.unity.nuget.newtonsoft-json` `3.2.2`、Input System `1.14.2`、UniTask `2.5.11`、LitMotion `2.0.2`、uGUI `1.0.0`、TextMeshPro `3.0.9` 和 Unity Test Framework `1.1.33`。锁文件当前解析出 Burst `1.8.21`、Collections `1.5.1`、Mathematics `1.2.6`、Mono Cecil `1.11.4` 和 NUnit 扩展 `1.0.6` 等传递依赖。

## 4. 模块划分

### 普通 C# 训练逻辑

负责 session 状态、有效计时、点击计数、项目汇总指标和护眼累计。通过显式方法和小接口连接外部服务，不直接调用场景对象、HTTP 或按钮。

### Unity 表现

负责相机、目标、准心、输入、音效和页面，将玩家操作传给训练逻辑，再显示状态和结果。场景组件负责表现与生命周期，避免把上传、存储与全部规则集中在 MonoBehaviour 中。

### 外部服务

负责 API、登录、本地 session 文件、配置缓存和待上传队列。网络工作与训练执行解耦，训练中不等待服务器响应。

启动入口负责创建及连接对象。沿用现有 `Core`、`Training`、`Session`、`Input`、`UI`、`Networking`、`Persistence`、`EyeCare` 目录，按实际依赖建立程序集边界。兼容 Unity 的跨端 DTO 放入 `src/shared/Contracts/`；当前 DTO 仍位于服务端，客户端接入时梳理共享方式，避免引用 ASP.NET 类型或复制服务端业务逻辑。

## 5. 共用 session 流程

选择项目与配置 → 在线创建服务端 session → 准备倒计时 → 训练 → 完整结果本地落盘 → 展示结果并尝试上传。

- 创建请求前保存客户端生成的 session UUID；网络重试保持 UUID 和创建正文一致。
- 开始训练必须联网并成功创建 session；不提供离线新建训练。
- 暂停停止有效计时与采样，并永久记录本次暂停事实。恢复后可继续完成，成绩仍为无效。
- 训练中断网不停止训练；记录连接状态事件，结果作为本地成绩上传个人历史后也不变成全局成绩。
- 训练结束后先可靠落盘，再尝试 API；失败可在恢复连接后重试，不能丢成绩。
- 护眼规则独立于 session 结果确认：可以确认结果，休息完成前阻止下一次训练。
- 过期、账号不匹配、登录失效、服务器失败及实际断网分别处理，避免所有请求错误都记为断网。

## 6. 训练时钟、输入与采样

同一训练时钟控制有效计时、目标行为、命中时刻和统计。采用单调时间来源，排除准备、倒计时、暂停及结果页面时间。

动画插件用于视觉反馈，成绩计时直接读取训练时钟。目标的判定位置和视觉反馈分开，确保出现或命中动画不会隐式改变成绩规则。

移动靶按规定时间间隔采样，按准心与圆形目标关系计算覆盖；不按每帧一次统计，也不使用当前画面重复补算过去多个采样点。低帧率下轨迹求值及采样推进方式在移动靶批次落实并验证。

## 7. 三种训练

| 项目 | 训练行为 | 汇总输出 |
|---|---|---|
| 固定靶 | 预设九个位置，命中后排除上一位置和当前占用位置，再刷新目标 | 通用点击指标；至少两次有效命中时提供平均有效点击间隔 |
| 移动靶 | 轨迹组件推进随机折线、固定折线或随机贝塞尔路径；点击不销毁移动目标 | 通用指标、准心覆盖率 |
| 反应靶 | 隐藏等待、显示目标、有效命中后进入下一轮；以训练时钟记录出现和命中时刻 | 通用指标、平均和最快反应耗时 |

倒计时与目标数量结束逻辑共用。首次实现固定靶时明确空间坐标、尺寸和时间单位，再据此发布可运行的标准配置，不将文档格式示例当作正式训练参数。

## 8. 本地持久化与同步

- 每个 session 保存独立的版本化 JSON，包含账号归属、配置快照、结果、连接事件和同步信息。设置与护眼状态独立保存。
- 使用临时文件、替换和可恢复副本；在 Windows/Linux 上验证写入失败和应用重启后的恢复流程。
- 完成结果上传正文一旦确定，重试时保持稳定；同步状态与日志确认进度独立更新，不能改变成绩指标。
- 按账号隔离文件与上传队列，切换账号后不替其他账号提交结果。
- 已确认的连接事件从待传队列移除；事件 ID、序号与正文在重试时保持不变，遵守批量上限及服务端过期规则。
- 本地榜仅查询本设备对应账号的数据；服务器个人历史与本地榜分开，避免云端回填改变单设备榜含义。
- 访问令牌和刷新令牌不混入普通成绩文件；安全存储方案在登录接入批次确定。

## 9. 登录、页面与业务接入

登录方向为外部浏览器认证；确认身份提供方后选择支持目标桌面平台的 OIDC 客户端方案，并验证回调、刷新、退出及账号切换。

页面按业务推进：启动与服务状态、登录、训练选择与参数、训练 HUD、暂停、结果、个人历史、全局榜、本地榜、账号设置和护眼休息。uGUI Prefab 负责布局，页面控制与 Presenter 负责交互，不先建设通用 UI 框架。

正式身份提供方未确定前，可以推进规则、页面和本地存储。真实认证训练及上传链路依赖有效 access token，不提供绕过服务端认证的方案，也不把开发联调账号当作正式登录交付。

## 10. 实施批次与验收

### 第一批：基础设施与可操作界面

接入确认后的依赖、启动入口、输入、页面切换、API DTO、配置读取和本地存储。统一取消、错误展示和对象销毁时的异步生命周期。

验收状态：启动页/设置弹窗/配置页具备可操作 UI；已覆盖设置保存恢复、非法路由、弹窗栈、本地 session 主文件损坏恢复和时钟换算。客户端配置读取及空数组/401 状态分支已实现；实时服务响应待 API 容器与有效 token 可用后验证。

### 第二批：固定靶完整链路

实现九宫格目标、视角与点击、训练时钟、暂停、结束、指标、结果页、落盘和上传。确定第一套参数单位与默认值，发布对应标准配置；具备身份提供方或有效联调 token 后验证真实服务链路。

验收：完成一次训练；上传失败后关闭再打开仍能找回成绩并重试；相同结果重试不产生重复历史；暂停成绩无效。

### 第三批：移动靶与反应靶

复用 session 流程，增加轨迹、覆盖率、隐藏等待与反应统计，补齐三种项目的标准配置及参数校验。

验收：暂停与有效计时一致，低帧率采样行为明确；项目汇总值及服务端资格与预期一致。

### 第四批：完整产品流程

完成账号设置、个人历史、全局榜、本地榜、护眼持续状态及 Windows/Linux 构建验证；Keycloak 登录和注册联调已提前完成。

验收：账号切换隔离、护眼跨重启恢复、分页查询和榜单显示可用；关键交互在目标平台实际运行。

每批先完成实现，再统一补足普通规则测试、必要的 Unity 场景验证和对应服务联调。测试失败先反馈，再诊断与最小修复；不将本草稿中的验收条件写成已经通过的结果。

## 11. 尚待落实的选择

- 记录直接依赖的许可证与分发要求。
- 正式身份提供方选择及发行配置、正式令牌安全存储；当前 Keycloak 本地认证采用 loopback PKCE，开发环境环境变量 token 入口仍保留。
- 试玩初版训练参数可根据反馈微调；通过发布新配置版本保留历史成绩的参数含义。
- 文件 schema 升级及应用异常退出后的恢复策略。
- Linux 客户端原生运行验收：输入、浏览器回调、HTTPS 证书和本地持久化（Linux x86_64 Development Build 已生成；WSL2/原生 Linux 运行尚未验证）。

客户端第一批代码级验收已完成。Unity 2022.3.62f3 完成导入/编译；EditMode 7 项与 PlayMode 启动交互冒烟 1 项均通过。接下来进入固定靶纵向链路；其正式配置和真实上传联调依赖训练参数与身份提供方决定。

## 12. 接续记录（2026-11-30）

### 本轮完成

- 重建 `Startup` 场景：场景保留主相机和 `StartupApplication` 入口；运行时创建可操作的 uGUI 启动页、设置弹窗、配置页和 Input System 事件系统。Unity 菜单 `Tools > Esports Training > Rebuild Startup Scene` 可重新生成场景。
- 添加 `PageFlow` 页面跳转规则与弹窗栈；页面和控件使用 LitMotion 进退场动画，并在组件销毁或转场时取消动画。
- 启动页经当前服务端 HTTPS API 请求 `/health/ready` 和 `/api/v1/training-configs`，显示服务错误、401、空配置或配置列表。客户端不直连 PostgreSQL。
- API Base URL 保存到 `Application.persistentDataPath/client-settings.json`；设置与 session 文件都保留 `.bak` 并支持损坏恢复。联调 token 只通过 `ESPORTS_TRAINING_ACCESS_TOKEN` 环境变量注入，不写入本地数据。
- 添加 `IClientTimeSource`：Stopwatch 单调时间戳用于经过时间，UTC 时间用于绝对观测时刻；连接日志可通过该时钟记录两类时间。

### 验证

- Unity `2022.3.62f3` 导入和脚本编译通过。
- `unity test . --mode EditMode`：7 项通过；覆盖页面路由/弹窗、设置保存和备份恢复、session 文件损坏恢复、账号路径隔离及时间换算/连接日志。
- `unity test . --mode PlayMode`：1 项通过；加载 `Startup` 场景，检查 UI 与 Input System 事件系统，并触发设置弹窗开关和配置页导航。
- `dotnet test src/server/EsportsTraining.sln --configuration Release --no-restore`：123 项通过。
- `git diff --check` 通过。

### Git 与本地服务状态

- 分支为 `dev`，相对 `origin/dev` 超前 7 个提交。当前 HEAD 为 `f8becfe feat(client): add networking and local session foundations`；本轮场景、代码和文档改动尚未暂存或提交。
- 本轮改动涉及本文件、`client-default-decisions.md`、客户端 README、Startup 场景/重建工具、API 客户端、本地 session 存储、连接日志、启动/页面/时间/设置模块及 EditMode/PlayMode 测试；旧 `ConnectionStatusPanel` 已删除。下一个会话应保留这些工作区改动，不要重置或覆盖。
- 最近检查时 PostgreSQL 18 容器健康，API 容器未运行，`localhost:5080` 无监听。标准训练配置目录现在包含六套试玩初版配置；该条记录属于 2026-11-30 的历史状态，当前 API 的真实 HTTP、TLS、401 和配置响应联调已完成。
- 启动新版 API 会应用数据库 migration。若已有 session，启动前按 `deploy/README.md` 核对 `LEGACY_IDENTITY_ISSUER`；保留 PostgreSQL volume，不使用 `down -v`。

### 后续入口

先检查当前 Git 状态并保留本轮未提交改动。API 和有效联调 token 可用后，验证启动页健康检查与配置读取；正式标准配置仍需训练参数确定。随后进入固定靶训练纵向链路，包括训练时钟、暂停与有效时长、指标、session 本地落盘及上传恢复。

## 13. OIDC 注册与登录（2026-12-01）

- 在训练配置卡片增加 `Create account` 按钮；Keycloak 使用 `prompt=create` 打开自助注册页面。注册成功后沿现有 loopback callback 与 Authorization Code + PKCE 流程换取 access token，并刷新训练配置。
- `Sign in with Keycloak` 保持供已有账号使用；认证中禁用两个按钮。即使进程通过 `ESPORTS_TRAINING_ACCESS_TOKEN` 注入开发 token，也可主动注册/登录；成功后会以新的 OIDC token 替换当前 API token provider。
- Keycloak 初始化脚本为新建和已存在的本地 realm 开启 `registrationAllowed`。
- Unity EditMode 7/7、PlayMode 1/1；Keycloak 新用户注册、loopback state 校验、PKCE token 交换、受保护 API 请求和新用户再次登录均通过。测试用户已清理。


## 14. 固定靶完整闭环（2026-12-03）

本轮覆盖首套试玩配置、在线创建 session、九宫格静止单靶、自由视角/禁止位移、倒计时与目标数模式、暂停与提前结束、原始指标结算、账号分区本地文件、上传与幂等重试、历史详情/日期分页、全局与本地分项榜、昵称设置和退出键重绑。参数与操作以 [固定靶试玩与闭环](fixed-target-trial.md) 为准。后续重点是根据试玩反馈调整新配置版本与界面，以及移动靶、反应靶和护眼功能。
