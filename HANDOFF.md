# Hakimi Plugin 维护交接报告

**Hakimi Plugin**（`hakimi-plugin`）面向 Windows x64 版 Antigravity 桌面应用。本报告对应 `v1.2.0`。仓库根目录即插件根目录，Git 中随源码提交预编译 `scripts/QuotaBuddy.exe`，支持直接通过仓库 HTTPS 地址安装。

## 版本与标识约定

| 项目 | 约定 |
| --- | --- |
| 对外标识 | `plugin.json` 的 `name`、MCP `serverInfo.name` 与 ZIP 前缀均为 `hakimi-plugin`，显示名称为 `Hakimi Plugin`。 |
| 版本同步 | `plugin.json`、`src/Program.cs`、`src/WidgetMenu.xaml`、`src/ErrorLog.cs` 与 `tests/Regression.cs` 需保持版本一致，`package.ps1` 会自动校验。 |
| 本地数据目录 | `%LOCALAPPDATA%\QuotaBuddy\` 存放全部用户数据（`appearance.txt`、`layout.txt`、`alerts.txt`、`refill-watch.txt`、`history.jsonl`、`quotes.v3.json`、`quotes.txt`、`sounds\`、`quote-images\`、`error.log` 与 `turns-<SessionId>\`）。 |
| 版权边界 | 根目录 `LICENSE`（MIT）仅覆盖源码、测试与脚本；第三方素材与爬行精灵表排除说明见 `THIRD_PARTY_NOTICES.md`。 |

## 模块索引

- `src/Widget.cs`：原生 `WS_CHILD` 透明子窗口、托盘菜单兼容（`IsTransientHostMenu`）、三段式戳猫／点气泡交互、活人感微动画与 `Zzz`、多窗口状态胶囊、区形态四壁贴墙巡逻（`SWP_NOSIZE` 快速滑行）与自愈逻辑。
- `src/MascotMedia.cs`：模型映射（支持中英文档位与 `Orchestrator`）、炫彩 `chroma:` 随机池、`.blink/.doze/.low/.pressed` 优先级切换与内置爬行精灵表切片。
- `src/QuoteBook.cs` & `src/QuoteEditor.cs`：加权避重语录引擎、动态变量替换、贴图管理与 `ModelTag` 模型专属语录过滤。
- `src/RefillMonitor.cs` & `src/BalanceCard.cs`：额度满血与提前周额重置探测（15 分钟低频巡检与同周期去重）、双色消耗环、金色报喜卡与可点击多窗口看板。
- `src/MultiSession.cs`：跨窗口限频枚举、审批状态探测与一键切窗。
- `src/TurnUsage.cs` & `src/UsageHistory.cs` & `src/UsageWindow.cs`：轮次钩子结算、子代理归并、幂等 `.ledger` 账本与趋势可视化。
- `src/SoulSync.cs`：与本机 `agy-soul` 角色卡联动同步（支持 `Hydrogen / Helium / Neon / Carbon`）。
- `src/DesktopAlert.cs` & `src/ErrorLog.cs`：WinRT 原生 Toast（含静音控制与异步失败回退提示音）、48 kHz 合成提示音与 128 KiB 脱敏轮转日志。

## 构建与验收命令

```powershell
.\build.ps1
.\tests\run.ps1
agy plugin validate --strict .
.\package.ps1
```
