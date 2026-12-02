# WWAudio — 独立通用的数据驱动音频与分轨播放插件

## 职责边界

- **只负责**：统一管理全局音频播放（`AudioDatabase` / `AudioCue` 配置查询、BGM 双轨交叉淡入淡出、SFX/UI/Ambient 对象池、Voice 互斥打断通道、按 `AudioTrack` 分轨音量/静音/Mixer 路由、以及音频设置快照导出/恢复）。
- **不负责**：业务触发时机、游戏存档读写本身（仅提供 `CaptureSettings()` / `RestoreSettings()` 纯数据 DTO），也不直接依赖任何其他 `WW*` 插件。

## 核心能力

- **`AudioDatabase`** (`ScriptableObject`)：单文件收纳全部 `AudioCue`、可选 `AudioMixer` 轨道分组、O(1) 缓存查询（`TryGetCue` / `HasCue` / `GetAllCueIds`）与静态校验（`Validate()`）。
- **`AudioCue`**：支持多变体 `AudioClip[]` 防连续重复随机、音量/音高随机抖动、冷却间隔（Cooldown）、最大并发上限、BGM 默认淡入时长。
- **`IAudioService` / `AudioService`**：
  - 按 `cueId` 播放：`Play`、`PlayAtPoint`、`PlayVoice`、`PlayBgm`、`StopBgm`、`StopVoice`、`HasCue`。
  - 直接接管 `AudioClip` 进轨道：`PlayClip(clip, track, ...)`、`PlayVoiceClip(clip, ...)`——供 `WWDialogue`、`WWChat` 等独立插件的宿主桥接层将外部 `AudioClip` 统一纳入全局音量/静音与 Mixer 分组，避免业务层自建野生 `AudioSource`。
  - 轨道控制：`GetTrackVolume` / `SetTrackVolume`、`IsTrackMuted` / `SetTrackMuted`、`CaptureSettings` / `RestoreSettings`。

## 编辑器与测试

- **编辑器入口**：`WW/Audio/音频编辑器 (WWAudio Studio)`，或双击任意 `AudioDatabase` 资产。
- **单元测试**：`Assets/Plugins/WWAudio/Tests/Editor`（`WWAudio.Tests.Editor`）。
