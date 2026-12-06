# 护眼与训练时长管理

## 规则

- 默认累计 30 分钟有效训练后休息 5 分钟；可配置触发间隔 15–60 分钟，5 分钟休息时长固定。
- 训练累计使用 session 的 `activeDurationMs`，不把准备、暂停或结果页面时间算作训练时间。
- 每个完成结果只计入一次。结果完成与账号护眼累计/休息截止时间在 PostgreSQL 同一事务更新；重试结果不会重复累计。
- 休息截止时间由服务端时间建立。应用关闭期间继续经过休息时间；本地客户端同时保存状态，以便重启和服务暂时不可用时恢复界面。
- 应用关闭超过 5 分钟会重置训练累计；恰好 5 分钟或更短不会重置。若关闭期间正处于强制休息，休息截止时间继续有效，不会被关闭规则取消。
- 休息期间可留在结果页查看/确认结果，但客户端和服务端都阻止新训练；服务端还拒绝护眼间隔修改。

## API

受 OIDC Bearer 认证，状态按内部账号 ID 隔离：

- `GET /api/v1/account/eye-care`：读取间隔、累计训练毫秒、服务端时间和休息截止时间。
- `PUT /api/v1/account/eye-care/settings`：更新 `intervalMinutes`（15–60）。休息中返回 `409 Conflict`，错误码为 `EyeCareRestInProgress`。
- `POST /api/v1/account/eye-care/resume`：提交应用关闭时长，超过 300000 毫秒时按关闭规则重置累计；强制休息截止时间不受此操作影响。
- `POST /api/v1/sessions`：休息中创建训练返回 `409 Conflict`，错误码为 `EyeCareRestInProgress`。

会话完成与护眼贡献以事务和账号级 PostgreSQL advisory lock 串行化，避免并发训练创建或重复结果绕过休息门槛。数据库 migrations `005_add_eye_care_state.sql` 和 `006_add_eye_care_reset_boundary.sql` 创建账号状态、幂等 session 贡献表及训练重新起算时间边界。

## 本地状态

客户端使用 `Application.persistentDataPath/accounts/<account-key>/eye-care/<server-key>.json` 保存账号/API 分区状态，原子替换并保留备份。服务端状态是已同步结果的权威累计；存在本地待上传结果时，客户端先合并这些结果，上传后再从服务端对账。离线期间本地休息继续生效；重新联网后从服务端读取截止时间和设置状态。

客户端登录后同步护眼状态。手动客户端验收应覆盖：达阈值后结束 session、结果页仍可查看、尝试训练被拦截、休息到期放行；休息中尝试改间隔返回冲突；关掉应用后分别等待 5 分钟以内和超过 5 分钟再启动。

## 开发者护眼休息测试

为了检查完整护眼页面，Unity Editor 和 Development Build 的 Home 页提供开发者测试按钮，可将当前认证账号立即置于完整的 5 分钟护眼休息，并清零累计训练时间。护眼休息页面另有仅开发版本显示的“缩短计时至 0:01”按钮，用于在查看页面后快速结束休息。两个按钮分别调用仅开发环境可注册且要求认证的 `POST /api/v1/dev/eye-care/rest-preview` 与 `POST /api/v1/dev/eye-care/rest-preview/shorten`；缩短接口只缩短正在进行中的休息，不会新建休息。自动化测试继续覆盖完整五分钟时长、缩短行为、真实训练阈值、休息期间设置拒绝及 session 创建锁。

服务端路由默认关闭。仅本地 Compose 开发时，在仓库根目录 `.env` 明确设置 `EYECARE_TESTING_ENABLED=true`，并保持 `API_BIND_ADDRESS=127.0.0.1`，然后刷新 API。服务端同时要求 ASP.NET Development 环境和该 loopback bind 配置；生产环境不会注册该路由。两个开发按钮会改写当前账号的护眼状态，因此仅使用开发/测试账号；检查完毕后将开关设回 `false` 并刷新 API。


## 本地 HTTPS 探针说明

Windows 本地开发根 CA 没有 CRL/OCSP 发布地址，Schannel 的撤销状态探测可能等待远超普通 readiness 超时时间。Unity 刷新脚本使用系统 `curl` 的 `--ssl-no-revoke` 仅跳过本地开发证书撤销状态查询；仍验证受信任证书链、有效期和 `localhost` 名称，不安装忽略所有 TLS 错误的回调。Docker Compose 构建完成后，脚本最多等待 60 秒 API readiness，并在错误中报告最近一次探针结果。
