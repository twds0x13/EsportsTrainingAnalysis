# UI 重构会话交接

- 日期：2026-12-07
- 项目：Esports Training Analysis
- 分支：`dev`
- 工作区：存在大量本轮及此前未提交修改；不要重置或覆盖现有改动。
- Git：本轮没有 commit，也没有 push。

## 当前目标

继续把 Unity 客户端 UI 向已确认的“靶场入口”例图靠拢，优先改善视觉完成度和一致性。当前功能逻辑基本可用，后续修改应尽量保持训练规则、session 状态、成绩资格、上传、护眼约束和账号分区不变。

用户当前明确偏好：

- 采用“靶场入口”布局：顶部导航、训练入口作为主页核心内容。
- dev-only 操作不占据核心页面空间，放在页面右边缘悬浮按钮位置；主页显示发起护眼，护眼页显示缩短计时。
- Keycloak 自动生成的登录页保持原模板。
- 本地 OIDC 浏览器回调页可以统一项目风格。
- 训练画面要和其他页面统一风格，但必须保持专注和低干扰。
- 自定义参数页使用层级结构：常用配置始终显示；点击“查看全部参数”后显示配置版本和独立纵向滚动区；其他参数在滚动区内编辑。
- 如果图标难以实现，优先做好圆角矩形、间距、颜色、文字层级和控件状态。

## 已完成的 UI 改动

主要新增或修改：

- `src/client/Assets/Scripts/Core/TrainingUiViews.cs`
  - 登录、主页、配置、训练 HUD、结果、记录、排行榜、账号、护眼页面的新布局。
  - 主页三种训练模式选择和训练场景预览。
  - 主页和护眼页右侧边缘开发按钮。
  - 结果页拆分成绩有效性、排名范围、同步状态和主要指标。
  - 配置页常用参数与高级参数滚动区。
- `src/client/Assets/Scripts/Core/TrainingWorkflowUi.cs`
  - 配置滚动区、列表滚动区和控件配色调整。
  - 训练流程页面初始化及模式切换保持原规则。
- `src/client/Assets/Scripts/Core/SettingsUi.cs`
  - 设置页圆角行布局。
  - 鼠标灵敏度滑条显示当前数值，并显示“低 / 高”刻度。
- `src/client/Assets/Scripts/Core/StartupApplication.cs`
  - 公共颜色、按钮、输入框、导航和页面过渡相关调整。
- `src/client/Assets/Scripts/Core/RoundedImage.cs`
  - 兼容 uGUI `Image` 用法的圆角图形组件，当前用于按钮、输入框、设置行、下拉框、面板和列表行。
- `src/client/Assets/Scripts/Core/TargetPreviewGraphic.cs`
  - 主页和登录页的训练靶位预览图形。
  - 当前基于 `Image` 绘制，避免之前 `MaskableGraphic` 不显示的问题。
- `src/client/Assets/Scripts/Networking/OidcPkceLogin.cs`
  - 本地浏览器回调页不再在认证验证前显示成功。
- `src/client/Assets/Scripts/Networking/OidcBrowserPage.cs`
  - 新的项目风格本地回调页，包含中文提示、深色背景、产品标识和 HTML 转义。
- `src/client/Assets/Tests/PlayMode/UiLayoutRegressionTests.cs`
  - 验证高级参数独立滚动、配置版本位于滚动区外、折叠后输入值保留、训练模式参数切换和开发按钮位置。
- `src/client/Assets/Tests/EditMode/OidcBrowserPageTests.cs`
  - 验证回调页样式和文本转义。
- `docs/ui-refactor-plan.md`
  - 记录本轮设计决策、实施分段和验证结果。

## 当前验证结果

- Unity EditMode：37 / 37 通过。
- Unity PlayMode：3 项通过，1 项按设计跳过。
  - 跳过的是需要注入隔离服务端账号 token 的真实训练闭环测试。
- 服务端测试：142 / 142 通过。
- 服务端 Release 构建：0 警告、0 错误。
- `git diff --check` 通过。
- Unity 页面截图已生成到：`.artifacts/ui-final/`
  - `ui-loginGroup.png`
  - `ui-homeGroup.png`
  - `ui-configGroup.png`
  - `ui-trainingGroup.png`
  - `ui-resultGroup.png`
  - `ui-historyGroup.png`
  - `ui-boardGroup.png`
  - `ui-settingsGroup.png`
  - `ui-profileGroup.png`
  - `ui-eyeCareGroup.png`
  - `ui-pauseGroup.png`

## 下一会话优先检查

1. **先打开 `.artifacts/ui-final/` 截图进行视觉检查。**
   - 重点看主页、配置、设置、结果、护眼和训练 HUD。
   - 当前结构已经稳定，下一步应优先做细节校准，不要大幅改页面信息架构。

2. **继续提高圆角控件的视觉一致性。**
   - `RoundedImage` 当前已经修复了顶点顺序导致的交叉变形。
   - 检查按钮、下拉框、输入框、列表行、设置行和滚动条是否使用合适的圆角半径。
   - 特殊背景、分割线、滑条填充和滚动条轨道可以继续使用较小半径或直线。

3. **继续校准主页与例图的比例。**
   - 当前主页已经有九宫格靶位预览，但顶部截图中 Unity Game 视图会出现黑色 letterbox 区域；需要判断这是截图工具的显示区域还是客户端实际 UI 的布局问题。
   - 比较主页标题、预览区域、训练模式按钮和右侧信息列的横向比例。
   - 例图中训练场景示意是主视觉，应该保持足够面积和明确层级。

4. **继续校准配置页。**
   - 确认常用配置、查看全部参数、配置版本和滚动区的垂直间距。
   - 检查滚动区在固定靶、移动靶和反应靶之间切换时是否出现空白过多或滚动条高度异常。
   - 保持配置版本在滚动区外。

5. **继续校准设置页。**
   - 当前鼠标灵敏度已经有数值和刻度，但要确认滑块长度、数值位置和标签对齐是否与其他设置行协调。
   - 当前设置页使用更宽的圆角行，检查底部保存 / 返回按钮是否被截图裁切。

6. **训练 HUD 需要单独确认。**
   - 当前 HUD 已把进度、命中统计、暂停提示拆开。
   - 必须保持训练区域干净，不能加入主页导航、开发按钮或过度装饰。
   - 训练场景本身的靶子颜色和 UI 主色应保持一致但有足够对比。

7. **确认浏览器回调页。**
   - OIDC 回调页代码位于 `src/client/Assets/Scripts/Networking/OidcBrowserPage.cs`。
   - 之后可以用真实 Keycloak 登录流程截图检查浏览器显示效果。
   - Keycloak 页面本身不在本轮改造范围内。

## 注意事项

- 当前工作区已有此前的中文化、字体、认证、训练和文档改动，不能用旧版本文件覆盖。
- 不要运行会删除 PostgreSQL 数据卷的命令；开发栈数据需要保留。
- 不要为了验证 HTTPS 绕过证书检查。
- 不要删除 Unity 的 `.meta` 文件。
- Unity 项目版本为 2022.3.62f3，客户端 C# 语言上限为 C# 9。
- 改动后先运行相关 Unity 测试，再运行完整 EditMode / PlayMode 和服务端测试。
- 继续遵守“commit 和 push 是两个动作”；除非用户明确要求，不执行 commit 或 push。

## 推荐接续命令

```powershell
cd D:\User\Git\Esports_Training_Analysis
Get-ChildItem .artifacts\ui-final
unity test src/client --mode EditMode --output .artifacts\ui-editmode-next.xml --timeout 240 --quiet
unity test src/client --mode PlayMode --output .artifacts\ui-playmode-next.xml --timeout 300 --quiet
 dotnet test src/server/EsportsTraining.sln --configuration Release
```
