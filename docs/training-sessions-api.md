# 训练 session 与个人历史 API

本文描述当前服务端行为。产品规则见[需求文档](../memory/需求文档.md)，账号接口见[服务端说明](../src/server/README.md)，训练参数文件见[标准配置说明](training-configuration-files.md)，结果指标与榜单见[成绩汇总与排行榜](training-metrics-and-leaderboards.md)。

所有 `/api/v1` 端点使用 HTTPS 并要求 JWT Bearer 认证。服务器将验证后的 `(iss, sub)` 映射为内部账号，客户端不能指定 session owner。健康检查 `/health/live` 和 `/health/ready` 不要求登录。

## 生命周期与成绩资格

session 创建后处于 `InProgress`，提交结果后成为 `Completed`。未完成 session 在创建 30 天后过期为 `Expired`；过期在访问时判定，不依赖独立定时清理服务。个人历史只返回已完成记录，包含有效和无效成绩。

下列维度分别记录：

| 字段 | 含义 |
|---|---|
| `lifecycle` | `InProgress`、`Completed`、`Expired` |
| `resultValidity` | 完成后的 `Valid` 或 `Invalid` |
| `invalidReasonCodes` | `Paused`、`ConnectivityLogIncomplete`，可同时出现 |
| `rankingScope` | 有效结果为 `GlobalEligible` 或 `LocalOnly`，无效结果为 `null` |
| `syncStatus` | `NotQueued`、`Pending`、`Uploaded`、`Failed`；服务器成功保存结果后为 `Uploaded` |

修改标准参数或训练中断网会使有效成绩成为 `LocalOnly`，同步成功后仍保持该范围。暂停或日志不完整会使成绩无效，不进入任何排行榜。客户端本地落盘和上传重试状态由客户端维护。

## 创建与查询

### `GET /api/v1/training-configs`

返回全部已发布标准配置；可用 `exerciseType` 筛选。每项包含 `exerciseType`、`version`、`endConditionType`、`endConditionValue` 和 `snapshot`。当前已发布六套试玩初版配置；若部署时配置目录为空，端点返回空数组。

### `POST /api/v1/sessions`

创建请求字段：

| 字段 | 说明 |
|---|---|
| `sessionId` | 客户端生成的非空 UUID，创建请求重试时保持不变 |
| `exerciseType` | `FixedTarget`、`MovingTarget`、`ReactionTarget` |
| `endConditionType` | `Countdown` 或 `TargetCount` |
| `endConditionValue` | 倒计时 30–300 秒，目标数量 20–1000 |
| `standardConfigurationVersion` | 可选，引用已发布配置；未知或已移除的版本返回 `404` |
| `customConfigurationSnapshot` | 可选，JSON 对象，保存本次实际参数 |

引用已发布版本时，结束条件和参数快照均匹配才视为标准配置；JSON 对象的属性顺序不影响匹配。参数不同仍可创建 session，但成绩只能成为本地成绩。不引用标准版本时，配置版本为 `custom`，缺省快照为 `{}`。

首次成功返回 `201`；同一账号使用相同 UUID 和相同创建内容重试返回 `200`，不重置过期时间。ID 已被其他账号占用或创建内容不同返回 `409`；已过期的相同创建请求返回 `410`。响应包含 session ID、配置快照、创建时间和过期时间。

创建重试仍需经过标准配置查询，因此应保留客户端仍可能使用的旧版本。服务器不会把客户端指定的版本自动替换为另一个版本。

### `GET /api/v1/sessions/{sessionId}`

返回当前账号拥有的进行中或已完成 session。不存在、属于其他账号或已过期时返回 `404`。进行中记录的结果和汇总指标为 `null`。

## 连接日志

### `POST /api/v1/sessions/{sessionId}/connectivity-log`

请求为 `{ "events": [...] }`，每批 1–500 条；事件字段为：

- `eventId`：非空 UUID，重试时保持不变。
- `sequence`：从 0 开始的非负事件序号。
- `state`：JSON 数值枚举，`1` 表示 `Connected`，`2` 表示 `Disconnected`。
- `elapsedSinceSessionStartMs`：相对于训练开始的非负毫秒数。
- `observedAtUtc`：客户端观测时间，转换为 UTC 并按数据库微秒精度保存。

日志只追加，不能改写已接收事件；相同事件重传会去重，同 ID 或序号但内容冲突返回 `409`。成功返回 `200` 和 `acceptedEventCount`，纯重传为 0；不存在或他人 session 返回 `404`，过期返回 `410`。已完成 session 只接受已有事件的相同重传，不能补写新事件；过期检查同样适用于日志端点。

结果提交时，完整日志须满足：客户端报告完整、至少有一条事件、首个序号为 0、首条为连接状态（结束时可以仍处于断网状态，成绩保留为有效本地成绩）、后续序号连续、状态交替、相对时间不递减且不超过训练起止时间差。不满足时成绩记为 `Invalid`，原因包含 `ConnectivityLogIncomplete`。服务器使用客户端观测事件判定，不使用上传到达时间推断断网时刻。

## 完成与重试

### `POST /api/v1/sessions/{sessionId}/result`

请求字段包括 `protocolVersion`（字符串 `"1"`）、`startedAtUtc`、`endedAtUtc`、`activeDurationMs`、`validClickCount`、`invalidClickCount`、`pauseOccurred`、`connectivityLogComplete`、`exerciseMetrics` 和 `connectivityEvents`。没有待传事件时使用空数组，没有专属指标时使用空对象。

起止时间使用 UTC，有效训练时间使用毫秒。结束时间不能早于开始时间；有效训练时间不能超过起止时间差。首次完成时，起止时间必须位于 session 创建、提交和过期边界内；未暂停的目标数量训练须达到有效点击目标。

请求携带的待传连接事件先按日志接口规则保存，再提交结果。日志保存和完成结果是两个事务；结果校验失败后，已接受的连接事件可以保留，重试时继续使用相同事件 ID。

- 首次完成或相同结果重试返回 `200` 和已保存结果。
- 相同 session 的不同完成正文返回 `409`。
- session 不存在或属于其他账号返回 `404`。
- 未完成 session 已过期时返回 `410`，客户端继续保留本地结果。
- 不合法时间、计数、项目指标或协议版本返回 `400`。

结果、资格判定和完成状态在同一数据库事务中保存。已完成结果的相同重试可在过期时间之后返回既有结果；若请求仍携带连接事件，则先受日志端点的过期检查约束。客户端收到日志确认后应从待传队列移除相应事件。

## 个人历史

### `GET /api/v1/sessions`

可选参数为 `from`、`to`、`cursor`、`pageSize`。日期按 session 的 `endedAtUtc` 筛选：`from` 包含边界，`to` 不包含边界；同时提供时必须 `from < to`。`pageSize` 为 1–100，默认 50。

记录按服务器接收结果时间倒序，同一时间按 session UUID 倒序；下一页使用响应的 `nextCursor`。响应包含 `items` 和 `nextCursor`。一页刚好达到页大小时可能仍返回游标，后续请求可能为空页。

每项包含配置快照、结束条件、起止时间、接收时间、有效训练时长、结果有效性、失效原因、排行榜范围、同步状态、点击计数、专属指标及服务器计算的通用汇总指标。未完成和过期记录不进入个人历史；有效本地成绩和无效成绩可以正常保存、查询。

## 存储职责

- `accounts`、`external_identities`：账号资料和外部身份映射。
- `training_sessions`：session、参数快照、通用计数、专属指标 JSONB、资格状态和请求指纹。
- `session_connectivity_events`：连接事件，以 session 和事件 ID 唯一去重。
- `schema_migrations`：已执行的版本化 SQL migration。

标准配置从 JSON 文件读取，不使用配置版本数据库表。排行榜直接查询合格 session 并关联昵称，不维护独立成绩投影表。旧 subject 迁移及请求指纹兼容规则见[部署说明](../deploy/README.md)。
