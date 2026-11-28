# WWAudio — 独立通用的数据驱动音频与分轨播放插件

WWAudio 是零业务耦合的 Unity 轻量音频插件，沿用 WW 系列“单文件 `Database` 资产 + 纯配置注入 + 编辑器试听与校验”架构：

- **`AudioDatabase`** (`ScriptableObject`)：单文件收纳全部分轨 `AudioCue` 与可选 `AudioMixer` 轨道分组。
- **`AudioCue`**：支持多变体 `AudioClip[]` 随机与防连续重复、音量/音高随机抖动、最小冷却间隔（Cooldown）、最大并发上限、BGM 默认淡入时长。
- **`IAudioService` / `AudioService`**：纯 C# 服务，通过任意 DI（如 VContainer）注入，内置对象池语音、BGM 双轨平滑交叉淡入淡出（不受 `timeScale` 影响）、独立 `Voice` 互斥打断通道、以及分轨音量/静音与 `CaptureSettings()` / `RestoreSettings()` 存档状态导出。
- **`WWAudio Studio`**（`Tools → WWAudio → 音频编辑器` 或双击 `AudioDatabase`）：免 Play Mode 一键试听与静态校验。
