# 跨端契约

当前尚无共享 C# 契约实现；服务端 DTO 位于 `src/server/Api/Controllers/`，现行协议说明见 `docs/training-sessions-api.md` 与 `docs/training-metrics-and-leaderboards.md`。

`Contracts/` 预留用于保存客户端与服务端共同遵守的通信契约，例如请求/响应 DTO、枚举、错误码和协议版本。不得放入客户端场景实现或服务端业务逻辑。

客户端使用 Unity 2022.3.62f3，代码语言特性不得高于 C# 9.0。共享契约的实现应保持在该语言版本及 Unity 支持的 API 范围内；服务端工程不得将客户端程序集作为依赖。
