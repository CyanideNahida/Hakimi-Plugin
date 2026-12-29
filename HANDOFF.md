# Hakimi Plugin 维护交接报告

**Hakimi Plugin**（`hakimi-plugin`）面向 Windows x64 版 Antigravity 桌面应用。本报告对应 `v1.3.0`。仓库根目录即插件根目录，Git 中随源码提交预编译 `scripts/QuotaBuddy.exe`，支持直接通过仓库 HTTPS 地址安装。

## 版本与标识约定

| 项目 | 约定 |
| --- | --- |
| 对外标识 | `plugin.json` 的 `name`、MCP `serverInfo.name` 与 ZIP 前缀均为 `hakimi-plugin`，显示名称为 `Hakimi Plugin`。 |
| 版本同步 | `plugin.json`、`src/Program.cs`、`src/WidgetMenu.xaml`、`src/ErrorLog.cs` 与 `tests/Regression.cs` 需保持版本一致，`tests/ReleaseAudit.cs` 与 `package.ps1` 会自动强校验。 |
| 本地数据目录 | `%LOCALAPPDATA%\QuotaBuddy\` 存放全部用户数据（`appearance.txt`、`skins\`、`account-quotas.json`、`layout.txt`、`alerts.txt`、`refill-watch.txt`、`history.jsonl`、`quotes.v3.json`、`quotes.txt`、`sounds\`、`quote-images\`、`error.log` 与 `turns-<SessionId>\`）。 |
| 版权边界 | 根目录 `LICENSE`（MIT）仅覆盖源码、测试与脚本；第三方素材与爬行精灵表排除说明见 `THIRD_PARTY_NOTICES.md`。 |

## 模块索引

- `src/Widget.cs`：原生 `WS_CHILD` 透明子窗口、`WM_NCHITTEST` 像素级透明穿透、侧栏避让与边缘半身探头、托盘菜单兼容（`IsTransientHostMenu`）、自定义皮肤热加载菜单、三段式戳猫／点气泡交互、活人感微动画与 `Zzz`、多窗口状态胶囊、区形态四壁贴墙巡逻（退出自动还原原停靠锚点）与自愈逻辑。
- `src/EdgeDock.cs` & `src/SidePaneDetector.cs`：安全有效视口停靠几何（`UsableClient`）、Win32 + 浅层 UIA 右侧侧栏探测与 Mini Peek 状态机。
- `src/AlphaHitMask.cs` & `src/CustomSkins.cs` & `src/MascotMedia.cs`：像素级 Alpha 命中遮罩、本地双帧静态 PNG 安全热加载（防重解析点/保留名与联合 Alpha 零漂移裁剪）、模型映射（支持中英文档位与 `Orchestrator`）、炫彩 `chroma:` 随机池、`.blink/.doze/.low/.pressed` 优先级切换与内置爬行精灵表切片。
- `src/AccountSnapshots.cs` & `src/Quota.cs`：本地 `GetUserStatus` 账号元数据探测（30s 缓存）与纯本地脱敏多账号配额快照存储（SHA-256 哈希 + 脱敏邮箱，最多 4 号本地回满推算）。
- `src/QuoteBook.cs` & `src/QuoteEditor.cs`：加权避重语录引擎、动态变量替换、贴图管理与 `ModelTag` 模型专属语录过滤。
- `src/RefillMonitor.cs` & `src/BalanceCard.cs`：额度满血与提前周额重置探测、多模型水平胶囊页签余额卡、中文标点禁则断行（CJK Kinsoku）与椭圆弦宽字号拟合、双色消耗环、金色报喜卡与可点击多窗口看板。
- `src/MultiSession.cs`：跨窗口限频枚举、审批状态探测与一键切窗。
- `src/TurnUsage.cs` & `src/UsageHistory.cs` & `src/UsageWindow.cs`：轮次钩子结算、子代理归并、幂等 `.ledger` 账本、顶部多账号快照看板与趋势可视化。
- `src/SoulSync.cs`：与本机 `agy-soul` 角色卡联动同步（支持 `Hydrogen / Helium / Neon / Carbon`）。
- `src/DesktopAlert.cs` & `src/ErrorLog.cs`：直连 WinMM `waveOut` 音频播放、WinRT 原生 Toast（含静音控制与 `0x803E0111` 快速回退）、48 kHz 合成提示音与 128 KiB 脱敏轮转日志。
- `tests/ReleaseAudit.cs` & `package.ps1`：五端版本锁、Git 追踪校验、ZIP 二次开包二进制魔数与个人路径泄露审计闸门。

## 构建与验收命令

```powershell
.\build.ps1
.\tests\run.ps1
agy plugin validate --strict .
.\package.ps1
```
