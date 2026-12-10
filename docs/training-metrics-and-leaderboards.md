# 成绩汇总指标与全局排行榜

服务端基础版沿用结果请求中的 `exerciseMetrics` 数值字典和 PostgreSQL JSONB 存储。先支持整次训练的汇总数据；逐目标位置、时间序列等结构化数据在客户端需要时扩展。

## 结果提交

端点为 `POST /api/v1/sessions/{sessionId}/result`，需要认证并属于当前账号。`protocolVersion` 当前接受字符串 `"1"`；不支持的版本返回 `400`。已有创建、连接日志、结果重试及个人历史行为保持一致。

通用输入为 `validClickCount`、`invalidClickCount`、`activeDurationMs`，分别表示有效点击次数、无效点击次数及有效训练毫秒数。计数和时长必须非负，全部点击次数不能超过 `Int64` 上限。客户端不提交命中率或通用点击频率作为权威值。

历史和结果响应新增以下由服务器计算的字段：

| 字段 | 计算方式 | 单位 |
|---|---|---|
| `totalClickCount` | 有效点击次数＋无效点击次数 | 次 |
| `allClicksPerMinute` | 全部点击次数 × 60000 / 有效训练毫秒数 | 次/分钟 |
| `validClicksPerMinute` | 有效点击次数 × 60000 / 有效训练毫秒数 | 次/分钟 |
| `validClickRate` | 有效点击次数 / 全部点击次数 | 0–1 比例 |

有效训练时间为 0 时，两种频率为 0；无点击时命中率为 0。未完成 session 的这些汇总字段为 `null`。

## 项目专属字段

| 项目 | `exerciseMetrics` 字段 | 含义和校验 |
|---|---|---|
| 固定靶 | `averageClickIntervalMs` | 同一 session 相邻有效命中之间的平均间隔，单位毫秒，非负。至少两次有效点击时才可提供；不统计无效点击之间的间隔。 |
| 移动靶 | `crosshairCoverageRate` | 目标覆盖范围内的采样点数 / 总采样点数，0–1 比例。无采样数据时省略。 |
| 反应靶 | `averageReactionTimeMs` | 所有有效命中目标的平均反应耗时，单位毫秒，非负。 |
| 反应靶 | `fastestReactionTimeMs` | 上述有效命中的最短反应耗时，单位毫秒，非负且不大于平均值。 |

耗时字段上限为 `Int64.MaxValue` 毫秒，作为有限存储边界。两项反应指标须同时提供或同时省略；无有效命中时须省略。已知字段出现在错误项目、数值越界、样本数不足或反应指标不一致时，提交返回 `400`，不保存完成结果。

基础版允许省略专属指标，以兼容现有结果和逐步接入的客户端；缺失表示未采集，不视为 0。缺失指标的成绩仍可进入适用的通用指标榜，但不会进入缺失的专属指标榜。额外的数值字段可继续存入字典，服务器暂不解释，也不允许客户端通过额外字段选择排行榜排序。

示例为一次反应靶结果中的指标部分：

```json
{
  "protocolVersion": "1",
  "validClickCount": 20,
  "invalidClickCount": 5,
  "activeDurationMs": 60000,
  "exerciseMetrics": {
    "averageReactionTimeMs": 240,
    "fastestReactionTimeMs": 150
  }
}
```

该片段省略了现有请求必需的起止时间、日志完整性和连接事件等字段。专属指标由客户端采集，服务器检查格式和基本一致性；客户端报告不构成防作弊证明。

## 排行榜查询

`GET /api/v1/leaderboards` 需要认证，参数如下：

| 参数 | 说明 |
|---|---|
| `exerciseType` | 必填，`FixedTarget`、`MovingTarget` 或 `ReactionTarget` |
| `endConditionType` | 必填，`Countdown` 或 `TargetCount` |
| `configurationVersion` | 必填，具体标准配置版本，区分大小写，最多 256 字符 |
| `metric` | 必填，下表列出的指标名，区分大小写 |
| `pageSize` | 1–100，默认 50 |
| `cursor` | 使用上页返回的游标继续查询；其他分组条件保持一致 |

训练项目、结束方式、配置版本和指标共同确定一张榜，避免不同参数混排。即使旧配置从配置目录移除，也能查询该版本的既有成绩。配置内容的版本不可变性继续由发布流程保证。

| `metric` | 适用范围 | 排序方向 |
|---|---|---|
| `TargetCount` | 三种项目的倒计时模式，使用有效点击次数 | 越高越好 |
| `ActiveDurationMs` | 三种项目的目标数量模式 | 越低越好 |
| `AllClicksPerMinute` | 全部项目与结束方式 | 越高越好 |
| `ValidClicksPerMinute` | 全部项目与结束方式 | 越高越好 |
| `ValidClickRate` | 全部项目与结束方式 | 越高越好 |
| `AverageClickIntervalMs` | 固定靶，两种结束方式 | 越低越好 |
| `CrosshairCoverageRate` | 移动靶，两种结束方式 | 越高越好 |
| `AverageReactionTimeMs` | 反应靶，两种结束方式 | 越低越好 |
| `FastestReactionTimeMs` | 反应靶，两种结束方式 | 越低越好 |

不适用的项目/模式组合、未知指标、不合法分页参数或错误游标返回 `400`。合法但没有成绩的分组返回空数组。

示例请求参数：

```text
/api/v1/leaderboards?exerciseType=ReactionTarget&endConditionType=Countdown&configurationVersion=reaction-countdown-v1&metric=AverageReactionTimeMs&pageSize=50
```

响应包含 `exerciseType`、`endConditionType`、`configurationVersion`、`metric`、`sortDirection`、`items` 和 `nextCursor`。每项成绩包含 `rank`、`nickname`、`score`、`sessionId`、`endConditionValue`、`resultSubmittedAtUtc`；不暴露内部账号 ID、issuer 或 subject。

## 资格、并列与分页

- 仅查询已完成、有效、`GlobalEligible` 且标记为标准配置的 session。自定义、断网、暂停或日志不完整的成绩不进入全局榜。
- 每个合格 session 是一条成绩，同一账号可出现多次；基础版不进行“每人只取最好一次”的去重。
- 单指标决定名次，采用竞赛排名，例如 `1, 1, 3`。服务器接收时间仅决定同分条目的展示先后，不参与破同分。
- 同分且接收时间相同的条目以 session UUID 保持稳定顺序。
- PostgreSQL 在完整分组中计算名次，再使用成绩、接收时间和 session UUID 做游标分页；分页不会把后续页面的排名从 1 重新开始。游标保留数据库成绩文本，避免经过响应显示精度转换后影响分页。
- 分页查询实时数据，不承诺跨请求的数据库快照。新成绩可能改变下一页所见的名次，已显示的页面需刷新后更新；昵称也按查询时的当前资料显示。
- 指标与排序方向使用服务器白名单；配置版本等用户输入均使用 SQL 参数。

初版直接查询 session 数据，并添加按配置分组的部分索引；暂不增加缓存、物化成绩表或额外服务。排名计算仍需扫描相应分组的合格成绩，后续根据实际数据量优化。
