# 更新日志（Changelog）

本文件记录 **Hakimi Plugin**（`hakimi-plugin`）在 GitHub 公开后的版本变更，时间均采用 24 小时制（UTC+8）。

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
