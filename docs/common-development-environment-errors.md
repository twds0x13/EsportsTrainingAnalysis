# 常见开发环境错误与排查

本文记录项目开发与验证中容易混淆的环境问题。结论应以当前进程身份、完整标识和可复现检查为准，不应从名称或单一工具输出推断系统状态。

已排查的本机证书问题不作为当前开发阻塞，现有本地证书可继续使用。以下保留历史原因和再次出现类似现象时的诊断方法。

## Windows 证书存储与命令进程身份不一致

### 现象

用户在 `certmgr.msc` 的“当前用户 → 受信任的根证书颁发机构”中确认了证书，但 Codex PowerShell 通过 `Cert:\CurrentUser\Root` 或 .NET `X509Store(CurrentUser, Root)` 查不到；普通 `X509Chain.Build` 因此报告 `UntrustedRoot`。同名证书还可能同时存在于 `My`、`CA` 等不同存储中。

### 历史排查确认的原因

此前 GUI 截图显示证书位于交互式用户的 Root 存储。当时 Codex 命令进程的环境变量显示 `USERNAME=MECHREVO`、`USERPROFILE=C:\Users\MECHREVO`，而其实际 Windows 安全主体是 `DESKTOP-O4QTD11\CodexSandboxOffline`，使用不同 SID。环境变量是进程环境，不足以证明访问证书存储时的安全主体与桌面登录用户相同。Codex 沙箱检查到的 `CurrentUser` 状态不能直接代表用户会话。

### 排查原则

1. 查询执行进程的实际主体和 SID，例如：

   ```powershell
   [System.Security.Principal.WindowsIdentity]::GetCurrent().Name
   [System.Security.Principal.WindowsIdentity]::GetCurrent().User.Value
   whoami /all
   ```

   同时记录 `$env:USERNAME` 和 `$env:USERPROFILE`，但不要用它们替代实际身份检查。

2. 用证书完整 SHA-1 指纹关联证书；主题、显示名称和文件名可能重复或相同。
3. 区分 `Root`（受信任的根）、`CA`（中间证书颁发机构）、`My`（个人）等存储。证书存在于 `CA` 或 `My` 不等于它受到根信任。
4. 区分“自定义根信任链验证”与系统默认信任链验证。自定义链可验证签发关系，但不证明当前进程信任该 CA。
5. 将 GUI 用户状态与沙箱、服务、容器或提升权限后使用的进程状态分开报告。若提升时使用了其他账户，其 `CurrentUser` 也会不同。
6. 用户 GUI 与命令输出冲突时，先检查进程主体和存储上下文，不要要求用户重复导入或删除证书。

### 推荐验证方式

- 用户交互式 Windows 信任状态：以该用户会话下的 `certmgr.msc` 为准，核对完整指纹和目标存储。
- 命令执行主体：使用 `tools/check-local-https.ps1`。该脚本要求管理员权限，会输出实际主体/SID，并检查其可见的用户与计算机证书存储；输出只代表该脚本进程可见的上下文。
- 证书签发关系：检查根证书指纹、服务器证书签发者、SAN、有效期和链元素。
- 不要为绕过上下文差异而关闭 TLS 证书验证，也不要把私钥或服务器 PFX 导入根存储。

## 证书同名但不是同一张

Windows 证书管理器常以主题名称显示证书。旧证书和新证书可以有相同或相似的主题，但具有不同指纹、有效期和签发关系。诊断、导入确认和删除操作前，应先查看 SHA-1 指纹、颁发者、有效期及 SAN；不要仅按 `Esports Training ...` 或 `localhost` 之类名称判断。

## 本地证书脚本会替换输出文件

`tools/setup-local-https.ps1` 每次都会创建新的 CA 和服务器证书，并覆盖忽略跟踪的 `.local-certs` 输出文件。运行后需要重新核对 CA 指纹；旧 CA 证书仍可能保留在证书存储中。脚本会验证新链，但不会自动把根 CA 加入受信任根存储。
