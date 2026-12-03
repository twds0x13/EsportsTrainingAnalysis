# 标准训练配置文件

标准配置保存在 API 的 `TrainingConfigurations/` 目录，与程序代码分开发布。服务启动时读取目录顶层的全部 `*.json` 文件并合并为一份只读目录。可以按项目、结束方式或版本拆分文件；同一项目和结束方式可以同时发布多个版本，由客户端通过版本号选择。

当前 `catalog.json` 发布两套九宫格固定靶试玩配置：`fixed-trial-countdown-v1`（60 秒）和 `fixed-trial-count-v1`（30 次命中）。距离 10 米、直径 1 米、区域 4×3 米，参数单位与操作见 [固定靶试玩与闭环](fixed-target-trial.md)。移动靶与反应靶配置尚未发布。JSON Schema 见 `docs/training-configuration-catalog.schema.json`，供编辑器校验文件形状；服务端另行校验跨文件版本唯一性和重复 JSON 字段。

## 文件格式

下面展示格式。`snapshot` 中的字段仅演示普通 JSON 对象的写法，需替换为客户端认可的完整参数后再发布。文档示例不自动加载。

```json
{
  "schemaVersion": 1,
  "configurations": [
    {
      "exerciseType": "FixedTarget",
      "version": "fixed-countdown-v1",
      "endConditionType": "Countdown",
      "value": 60,
      "snapshot": {
        "exampleParameter": 1
      }
    },
    {
      "exerciseType": "FixedTarget",
      "version": "fixed-target-count-v1",
      "endConditionType": "TargetCount",
      "value": 100,
      "snapshot": {
        "exampleParameter": 1
      }
    }
  ]
}
```

- `exerciseType`：`FixedTarget`、`MovingTarget` 或 `ReactionTarget`，区分大小写。
- `version`：非空且无首尾空白；同一训练项目内跨所有文件唯一。不同结束方式使用不同版本名，例如 `fixed-countdown-v1` 与 `fixed-target-count-v1`。
- `endConditionType`：`Countdown` 或 `TargetCount`。
- `value`：倒计时秒数为 30–300，目标数量为 20–1000。
- `snapshot`：普通 JSON 对象，无需把对象转成带转义符的字符串。当前校验对象类型，具体训练字段及其范围在参数契约确定后补充。
- `schemaVersion`：文件格式版本，当前为 `1`；与训练参数的 `version` 独立。

使用严格 JSON，不允许注释、尾逗号、重复属性或未定义的元数据字段。可以保存多份文件及多个历史版本；全部条目均为可查询、可选取的已发布配置，没有隐式“最新版本”或文件名优先级。相同项目的版本重复会导致启动失败，即使两个条目的内容相同。

## 修改与生效

1. 为调整后的配置创建新版本，保留需要继续提供的旧版本；已发布版本的参数和结束条件应保持不变。
2. 更新目标服务器上的 JSON 文件，完成编辑后再重启 API。复制多个文件时，先全部复制完成，再启动服务。
3. 服务启动时统一读取和校验。目录不存在、没有 JSON 文件、任一文件有误或版本重复时，启动直接失败，并报告问题文件；不会静默忽略坏配置。
4. 正常启动后，`GET /api/v1/training-configs` 返回所有已发布条目。客户端选定项目和版本创建 session，服务器保存生效参数快照。

修改文件后需要重启 API，不需要重新编译或构建 Docker 镜像。运行中不热更新；同一进程持续使用启动时的完整快照，避免客户端查询和创建 session 时读到编辑中间状态。已创建 session 自带数据库快照，配置文件更新或移除旧版本不会改变其历史数据和结果提交规则。移除旧版本后，不再接受使用该版本的新建请求；重试旧的创建请求也经过现有版本查询，应保留仍在使用的旧版本。

版本内容的跨次部署不可变性目前由发布流程保证；此加载器不建立数据库中的配置版本注册表。

## 运行路径

默认目录相对于应用的 Content Root：

- 本地开发：`src/server/Api/TrainingConfigurations/`。
- `dotnet build` / `dotnet publish`：JSON 自动复制到输出目录的 `TrainingConfigurations/`；从发布目录启动时可直接编辑这些文件。
- Docker Compose：源码目录只读挂载到容器 `/app/TrainingConfigurations`。修改宿主机目录后执行 `docker compose --env-file .env -f deploy/compose.yaml restart api`，无需 `--build`。
- 独立部署：可通过 `TrainingConfigurationDirectory` 环境变量或命令行配置指定其他目录。绝对路径直接使用，相对路径基于应用的 Content Root 解析。修改目录配置后重启服务。

目录中的 `.md`、`.json.example` 和子目录不参与加载。镜像发布时仍自带默认 JSON，因此不使用挂载也能启动。
