# 更新日志（Changelog）

本文件记录 **Hakimi Plugin**（`hakimi-plugin`）在 GitHub 公开后的版本变更，时间均采用 24 小时制（UTC+8）。

## [v1.3.1] - 2027-01-02 22:18

### 修复与加固（全仓红队审计）
- **Toast 通知免打扰静默降级（`src/DesktopAlert.cs`、`src/ErrorLog.cs`）**：
  - 新增 `ToastErrorKind` 与 `ClassifyToastError` 识别 `0x803E0111`（通知已禁用/专注助手）与 `0x803E0105`（通知平台不可用）；发通知前预检 `notifier.Setting != NotificationSetting.Enabled`，跳过无效 `FallbackAppId` 重试并停止 `ToastFailed` 刷屏，改为单次 `ToastSuppressed`（30 分钟冷却且恢复正常后自动复位），并用 `Interlocked.Exchange` 守卫并发失败回调。
- **跨屏混合 DPI 与高分弹窗适配（`src/Widget.cs`、`src/EditorWindow.cs`、`src/SettingsWindow.cs`、`src/SoundEditor.cs`、`src/UsageWindow.cs`、`src/QuoteEditor.cs`）**：
  - `WndProcHook` 拦截 `WM_DPICHANGED (0x02E0)` 与 `WM_DPICHANGED_AFTERPARENT (0x02E3)`，配合 `GetDpiForWindow` 漂移检测自动重挂 `WS_CHILD` 子窗，`WM_NCHITTEST` 优先使用实时 `TransformToDevice`；
  - 弹窗统一改用宿主所在显示器 `rcWork` 钳位与手动居中（兼容负坐标副屏与 150%/175% DPI），`SoundEditor` 音频槽位包入可滚动 `ScrollViewer` 避免小屏裁切底部保存按钮。
- **性能、单调时钟、锁屏唤醒与多窗口稳健性**：
  - `Widget.UpdateBadgeContent` 改用静态冻结画刷与状态记忆消除 220ms 高频分配，并修复区形态工作中角标被立即隐藏的逻辑缺陷；
  - `Widget` 8 路轮询、`Quota` 与 `TurnUsage` 缓存 TTL 切换为单调 `Stopwatch`，`ErrorLog`、`RefillMonitor` 与 `BalanceCard` 补齐系统时钟回拨保护；
  - 监听 `PowerModes.Suspend` / `SessionLock` 挂起 60FPS 巡逻与 UIA 扫描，唤醒时自动失效旧缓存并由 `RefillMonitor.OnSystemResume` 续探已过期耗尽额度池；
  - `ModelSelectorEvents.Watch` 将 `root`/`handler` 清理移入 `finally` 防解绑异常永久卡死；`Program.Main` 补全 `DispatcherUnhandledException` 与 `AppDomain.UnhandledException` 兜底；`Widget.ReadBalance` 增加空值保护；多窗口切焦点不再误关已打开的设置/统计/音效窗口，并补齐 `CheckRefillProbe` 与 MCP `get_quota_summary` 的 `ShowAllModels` 竞态校验；
  - 清理 `peekRetractTimer`、实现幂等 `Dispose()`、`Place()` 按侧栏避让后有效宽度限缩缩放并为独立迷你胶囊预留净空、自定义皮肤目录指纹去重。

### 测试
- 新增 `tests/HardeningAudit.cs` 覆盖上述全部 P0/P1/P2 修复并接入 `tests/Regression.cs`，全套 16 项审计与核心回归零警告通过。

---

## [v1.3.0] - 2026-12-29 18:52

### 新增
- **右侧面板自动避让 + 边缘半身探头（Mini Peek）**：
  - 新增 `src/SidePaneDetector.cs`（`SidePaneDetector`、`HostSidePaneTracker`、`MiniPeekHelper`）与 `EdgeDock.UsableClient` 重载：后台限频检测右侧停靠的侧边栏（Win32 子窗 + 浅层 UIA `Pane`/`Document`），动态收缩有效停靠与气泡区域，**绝不覆盖或污染 `layout.txt` 中的原记忆停靠锚点**；关闭侧栏立即精准回位。
  - 新增两项独立可选开关 **边缘半身探头模式**（`miniPeek`）与 **常驻迷你额度胶囊**（`miniQuotaPill`），右键菜单与「挂件设置」均可单独控制：探头模式在贴底待机时平滑下移隐藏 58% 身躯仅露猫耳（悬停或交互平滑滑出，并发角标与 `z Z Z` 自动跟随居中贴合）；常驻迷你额度胶囊可在全身或探头形态下独立常驻显示五小时／每周余量（展开气泡自动让位隐藏）。
- **像素级 Alpha 透明边缘点击穿透 + 本地双帧静态 PNG 皮肤免编译热加载**：
  - 新增 `src/AlphaHitMask.cs`：将当前立绘（含 `.clip` 裁剪表与默认/按压联合帧）栅格化为精确像素遮罩（保留小精灵原生边界防插值糊洞），逆变换左右镜像与四壁巡逻旋转；`Widget.WndProcHook` 拦截 `WM_NCHITTEST` 对透明边缘返回 `HTTRANSPARENT`，确保不遮挡底层界面点击。
  - 新增 `src/CustomSkins.cs`：从 `%LOCALAPPDATA%\QuotaBuddy\skins\` 免编译热加载 `<名称>.png`（+ 可选 `<名称>.pressed.png`）与子目录皮肤；严格校验非法名、Windows 保留设备名、重解析点/目录联接与体积/像素上限（`<=20 MiB`、`<=16384px`、`<=64 MP`，超 `1024px` 高质量等比缩放），按双帧联合 Alpha 包围盒裁切实现按压 0px 零漂移，并在右键「角色形象」子菜单自动生成 36×36 高清圆形头像与「自定义皮肤目录…」快捷入口。
- **多账号纯本地脱敏配额快照看板（最多 4 号）**：
  - 新增 `Quota.ParseAccountInfo` / `ReadAccountInfoForWindow`（按 `serverPid` 缓存 30 秒）与 `src/AccountSnapshots.cs`（`AccountSnapshotStore`）：仅落盘 16 位 SHA-256 账号哈希 ID 与脱敏邮箱（如 `cy***a@gmail.com`），绝不持久化明文邮箱；最多保留最近 4 个账号，提供本地实时倒计时与到点推算回满状态。
  - 升级 `src/UsageWindow.cs`：顶部新增「多账号额度快照」卡片（0 条记录自动折叠、深浅主题自适应、30 秒自动刷新、支持一键 `×` 遗忘）。
- **多模型胶囊页签气泡 + 中文标点禁则断行（CJK Kinsoku）**：
  - 升级 `src/BalanceCard.cs`：多模型分组（`>=2`）时顶部渲染水平胶囊页签（低额 `<15%` 珊瑚红圆点、点击与滚轮切换、根据当前模型与记忆偏好选定初始页签），点击页签拦截冒泡不误翻语录；单分组严格保持原有两节点布局不变。
  - 新增 `BalanceCard.SplitQuoteLines` 与 `FitQuoteFontSize`：支持行首/行尾中文标点禁则、UTF-16 代理对保护与椭圆气泡弦宽自适应字号拟合；短语录原样保留预设字号，长语录自动禁则换行并平滑缩放。
- **打包与资源完整性审计闸门（ReleaseAudit）**：
  - 新增 `tests/ReleaseAudit.cs` 并升级 `build.ps1`（路径括号安全）与 `package.ps1`：自动执行五端版本锁定校验、Git 追踪白名单校验、ZIP 二次开包全量校验（PNG/WAV 魔数头、`.clip` 几何解析、角色/差分/炫彩/爬行资产矩阵、个人用户目录路径零泄露扫描）。

### 修复与优化
- **区形态退出恢复原停靠锚点**：`Widget.cs` 独立记忆 `goodGirlEdge` / `goodGirlFraction`，区形态巡逻不再覆写 `layout.txt`，切回 `好女孩` 自动精准还原启用前的停靠边缘与比例。
- **设置窗口可滚动适配**：`SettingsWindow.cs` 新增 3 项 `v1.3.0` 功能开关与「恢复默认」同步，并将设置卡片包入自适应 `ScrollViewer`，避免高 DPI 小屏裁剪底部按钮。
- **测试修复**：`tests/Regression.cs` 的 `TestMcp` 显式指定 `StandardOutputEncoding = UTF8`，彻底消除中文 locale 环境下 MCP 工具清单解码乱码问题。

### 测试
- 新增 `tests/SidePaneAudit.cs`、`tests/AlphaSkinAudit.cs`、`tests/AccountSnapshotAudit.cs`、`tests/BalanceCardAudit.cs`、`tests/ReleaseAudit.cs` 与 `tests/CompanionAudit.cs` 中的 `TestV130Integration()`，全部挂入 `tests/run.ps1` 回归套件并通过 `/warn:4 /warnaserror+` 零警告编译校验。

---

## [v1.2.1] - 2026-12-28 20:51

### 修复
- **任务完成语音漏播与并发／后台结算修复**：
  - `DesktopAlert.PlayWavFile` / `PlayChime` 改为直连 WinMM `waveOutOpen(WAVE_MAPPER)` 每次新建句柄播放（校验 `WHDR_DONE`、有限超时保护与 `PendingCloses` 延迟安全释放），彻底避免 `System.Media.SoundPlayer` 吞掉短 WAV（如 400ms 自定义完成语音）；失败时回退 `SoundPlayer` 并将异常写入 `error.log`。
  - 新增 `TurnUsage.LatestNoticeUtc` 与 `Widget.AlertForNotice`：单会话 `Stop` 结算后，即使存在并发对话或残留未关闭 `.turn` 也会立即播报完成语音；后台结算通过 `balanceChanged` 立即唤醒播报并保留前台消耗气泡，同时严格去重不双响。
- **长跑／休眠唤醒／切设备后戳猫音效自愈**：
  - `GestureOutput` 在缓存句柄写入失败时自动关闭重建并重试一次；`GestureAudio.InvalidateDevice()` 在系统休眠恢复（`PowerModes.Resume`）与锁屏解锁（`SessionUnlock`）时主动重建默认音频输出设备。
- **Windows 通知拦截（`0x803E0111`）快速回退与周额重置单响**：
  - 当系统设置拦截通知（`HRESULT 0x803E0111`）时直接短路第二次 `FallbackAppId` 重试并第一时间触发音频回退；`WeeklyReset` 报喜改为静音 Toast + 单次和弦播放，消除双响。

### 测试
- 在 `tests/CompanionAudit.cs` 与 `tests/SoundAudit.cs` 新增并发／后台结算语音、残留 peer 过期防复响、`WeeklyReset` 拦截单响、`0x803E0111` 快速回退、`GestureAudio` 设备失效重建与 PCM 格式边界测试。

---

## [v1.2.0] - 2026-12-27 14:48

### 新增
- **官方提前重置每周额度 · 金色报喜卡**：新增 15 分钟低频巡检与提前／部分周额重置检测（含同周期二次跳升去重）、4 音欢快和弦（`ChimeKind.WeeklyReset`）与金色渐变报喜卡，后台触发回前台自动补播。
- **多窗口并行任务角标 + 待批一键切窗**：新增 `MultiSession.cs` 限频多窗巡检与可点击状态胶囊（`N 任务` / 琥珀色 `待批 N`），点击弹出多窗口状态看板并支持一键切窗；单窗口零额外扫描开销。
- **活人感微动画 + 低周额（`<15%`）表情**：新增待机轻眨眼／轻抖耳、干活轻抖耳、空闲 5 分钟打瞌睡飘浮 `z Z Z`、周额度 `<15%` 表情及设置开关（无独立差分图的自制立绘自动平滑降级）。
- **「！？区区？！」区形态 + 四壁贴墙爬行巡逻（Beta）**：基于原生 `WS_CHILD` 架构实现零缩放重排滑行、四壁旋转贴合、四档速度（暂停／慢／中／快）、整圈巡逻与 24 FPS 干活动画；切回 `好女孩` 立即卸载渲染钩子并原样恢复当前角色。
- **三段式气泡点击 + 模型专属猫味语录**：对齐三段式互动（第 1 下余额 → 第 2 下戳猫或点余额气泡切语录 → 第 3 下收起）；36 条带猫味语录库新增 `Neon / Helium / Carbon / Hydrogen / Orchestrator` 专属标签与编辑器分段选择器。

### 加固与兼容
- 保留右键系统托盘菜单不消失修复（`IsTransientHostMenu`）、子代理归并与幂等 `.ledger` 账本、128 KiB 脱敏轮转日志（`error.log`）、音量 0% 静音 Toast、`agy-soul` 四元素人格联动与 5 套炫彩 `Roll` 盲盒切猫。
- 补齐 `LICENSE`（MIT）与 `THIRD_PARTY_NOTICES.md`（第三方参考立绘与爬行精灵表 MIT 排除声明与致谢）。
