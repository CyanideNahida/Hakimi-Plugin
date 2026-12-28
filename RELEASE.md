# Hakimi Plugin v1.2.1

Windows x64 版（2026-12-28 20:51）。针对音频播放链路、任务完成语音漏播与 Windows 通知拦截场景的专项热修。

## 本版修复

- **修复任务完成语音漏播与并发/后台结算漏响**：
  - `DesktopAlert.PlayWavFile` / `PlayChime` 改用每次新建句柄的直连 WinMM `waveOutOpen(WAVE_MAPPER)` 播放（校验 `WHDR_DONE`、有限超时保护与延迟安全释放），彻底避免 `SoundPlayer` 吞掉短 WAV（如 400ms 语音）；失败才回退 `SoundPlayer` 并把异常写入 `error.log`。
  - 新增 `TurnUsage.LatestNoticeUtc` 与 `Widget.AlertForNotice`：单会话 `Stop` 结算后即便存在其他并发或残留 `.turn` 仍立即播报完成语音；后台结算通过 `balanceChanged` 立即唤醒播报并保留前台消耗气泡，同时严格去重绝不双响。
- **修复长跑／休眠唤醒／切设备后戳猫音效失灵**：
  - `GestureOutput` 写入失败自动关闭重建句柄并重试一次；`GestureAudio.InvalidateDevice()` 在系统休眠恢复（`PowerModes.Resume`）与锁屏解锁（`SessionUnlock`）时主动重建默认音频输出设备。
- **修复 `0x803E0111` 通知拦截延迟与周额重置双响**：
  - Windows 通知被系统设置拦截（`HRESULT 0x803E0111`）时立即短路二次 `FallbackAppId` 重试并第一时间触发音频回退；`WeeklyReset` 报喜改为静音 Toast + 单次和弦播放，彻底消除双响。
- **回归测试扩充**：
  - 在 `tests/CompanionAudit.cs` 与 `tests/SoundAudit.cs` 新增并发/后台结算语音、残留 peer 过期防复响、`WeeklyReset` 拦截单响、`0x803E0111` 快速回退、`GestureAudio` 设备失效重建与 PCM 格式边界测试。

## 安装方式

```powershell
agy plugin install https://github.com/CyanideNahida/Hakimi-Plugin.git
```

或下载 Release 附件中的 `hakimi-plugin-1.2.1-windows-x64.zip` 与 `.sha256` 校验后解压执行 `agy plugin install .\hakimi-plugin`。
