# CineBalance 观影音量平衡

**对白听得清，大片不炸耳。** 一款开源的 Windows 实时电影音量平衡工具：自动抬高轻声对白、压住爆炸和枪声等大场面、限制突发峰值，同时尽量保留语音清晰度和临场感。

[![License: MIT](https://img.shields.io/badge/license-MIT-3da639.svg)](LICENSE)
[![.NET 9](https://img.shields.io/badge/.NET-9.0-512bd4.svg)](https://dotnet.microsoft.com/)
[![Platform](https://img.shields.io/badge/platform-Windows%2010%20%7C%2011%20x64-0078d4.svg)](#系统要求)

![CineBalance 主界面](Screenshots/01-main-idle.png)

## 下载与运行

在仓库的 **Releases** 页面下载最新版本：

- `CineBalance-v1.0.0-win-x64.zip`：解压后运行其中的 `CineBalance.exe`（内含使用说明与许可证）。
- `CineBalance.exe`：约 46.6 MB 的 Windows x64 **单文件自包含**程序，不需要另外安装 .NET、不需要安装声卡驱动、不写注册表、不联网。

> 如果你是从源码构建，运行 `dotnet publish` 生成的 `dist\CineBalance.exe` 即可。`bin/`、`obj/`、`dist/`、`release/` 属于本地构建产物，不纳入版本控制。

### 系统要求

- Windows 10 2004 及以上或 Windows 11，64 位。
- 系统里至少有 **两个正在启用的播放设备**：一个是你实际听声音的扬声器/耳机，另一个作为临时的“桥接端点”（例如数字输出、HDMI 显示器音频）。
- 本软件没有购买代码签名证书。如果 Windows SmartScreen 提示“已保护你的电脑”，请点“更多信息 → 仍要运行”，或者从源码自行构建。

首次运行会在 `%LOCALAPPDATA%\CineBalance\` 自动创建设置与日志目录。

## 它解决什么问题

看电影时常见的痛点是“对白太小、配乐和爆炸太响”。CineBalance 不修改影片文件，而是在系统声音播放链路中串联一条实时音频处理链：

1. **桥接**：记住你当前正在使用的默认播放设备（例如“扬声器”），临时把系统默认播放设备切换到一个辅助端点（例如“Realtek Digital Output”），并将该桥接端点设为 100% 音量、取消静音，保证采集到满幅度的原始系统混音。
2. **采集**：用 Windows WASAPI Loopback 对桥接端点做系统级录音。这里录的是本机正在播放的系统声音，**不是麦克风，不保存任何音频，不联网**。
3. **处理**：在 48 kHz 立体声浮点下实时完成：
   - **对白 EQ**：70 Hz 低切 + 3 kHz 左右临场感提升，减少低频轰鸣并让对白更清楚；
   - **快速压缩器**：阈值 −24 dBFS、8 dB 软拐点，快速压住爆炸、枪声等瞬态大音量；
   - **慢速响度平衡器**：以 −20 dBFS RMS 为目标，把轻声对白抬上来、把持续的大音量拉回去；带 −55 dBFS 静音门，避免在安静段把底噪抬高；
   - **5 ms 前视峰值限幅器**：带 5 ms 延迟线和滑动最大值检测，严格把输出峰值限制在你设置的上限以内，防止破音。
4. **输出**：处理后的声音从你原本的“实际播放设备”播放出来。
5. **恢复**：点击“停止影院模式”、关闭窗口或程序异常退出时，自动恢复默认播放设备，以及桥接端点的音量和静音状态。

界面上的“原声对比（临时旁路）”会临时输出未处理的声音，方便对比效果；停止后自动关闭旁路。

## 功能亮点

- 4 个场景预设（轻度 / 标准 / 强效 / 深夜），可一键切换或拖动滑块实时微调。
- 深色 WinForms 界面，实时显示设备链路、处理前/后电平、平衡增益、限幅量与缓冲延迟。
- 全本地处理：无账号、无遥测、不访问网络。
- 看门狗子进程 + 下次启动恢复，尽量保证异常退出后系统声音设置能还原。
- 单个可执行文件发布，绿色免安装。

## 使用步骤

1. 开始前，先在 Windows 里确认当前默认播放设备是你实际在用的扬声器或耳机，然后打开播放器放电影。
2. 双击 `CineBalance.exe`，在“高级设置”里确认“最终播放设备”和“桥接设备”。一般保持“自动”即可：
   - 最终播放设备＝启动影院模式时的系统默认设备；
   - 桥接设备＝自动挑选的另一个可用播放端点（优先数字输出、HDMI 等不会直接发声的端点）；
   - 如果自动选择不理想，可在“高级设置”中手动指定。**桥接端点应当是你不直接收听的端点**（例如数字输出、显示器 HDMI 音频），否则它自身可能发出原始声音，造成重声或回声。
3. 点击右上角“开始影院模式”。开始后若电影无声，按提示暂停再播放，或重开视频（部分播放器在默认设备切换后不会自动重建音频流）。
4. 选择场景预设或拖动滑块实时微调，“实时状态”显示当前设备链路、处理前/后电平、平衡增益、限幅量和缓冲。满意后继续观影即可。
5. 看完点击“停止影院模式”或关闭窗口。

### 场景预设

| 预设 | 平衡强度 | 对白清晰度 | 整体音量 | 峰值上限 | 说明 |
|---|---:|---:|---:|---:|---|
| 轻度 | 40% | 35% | 0.0 dB | −1.0 dBFS | 保留更多原动态 |
| 标准 | 68% | 55% | 0.0 dB | −1.0 dBFS | 日常观影推荐（默认） |
| 强效 | 88% | 75% | 0.0 dB | −1.0 dBFS | 对白更突出 |
| 深夜 | 100% | 65% | −5.0 dB | −2.0 dBFS | 小音量也清晰，整体更轻 |

“恢复推荐值”可回到标准预设。手动调节后若不匹配任何预设，会显示为自定义参数。设置会自动保存到 `%LOCALAPPDATA%\CineBalance\settings.json`。

## 安全、恢复与隐私

- **全本地处理**：不录音、不写音频文件、不访问网络；没有遥测和账号。源码里不包含任何网络请求代码（唯一的外部依赖是本地 NuGet 包 NAudio）。
- **异常退出保护**：开始影院模式时会启动一个隐藏的看门狗子进程（`CineBalance.exe --guard <父进程号> <状态文件>`）。即使主程序崩溃或被强制结束，看门狗也会在约 1.5 秒内把默认播放设备和桥接端点音量/静音恢复到开始前的状态。
- **上次残留恢复**：如果两个进程都被同时结束，下次启动 CineBalance 时会自动读取 `%LOCALAPPDATA%\CineBalance\bridge-state.json` 并恢复；若自动恢复未完全成功，会弹窗提示你到 Windows 声音设置里手动核对默认播放设备。
- **状态文件**：`bridge-state.json` 仅在影院模式运行期间存在，正常停止后删除。`settings.json` 保存用户设置；`cinebalance.log` 只在发生异常或视觉样式降级时写入诊断信息。
- **单实例**：同一时间只允许运行一个 CineBalance（`Local\CineBalance.SingleInstance` 互斥量）。

> CineBalance 会临时修改系统默认播放设备。首次使用建议先保存手头工作，确认停止/退出后默认设备能正常还原。

## 常见问题排查

| 现象 | 处理 |
|---|---|
| 开始后没声音 | 等 1–2 秒；暂停再播放或重开视频；确认“高级设置”中的桥接设备选择正确，并且开始前系统默认设备就是你想听的那个。 |
| 提示找不到两个播放设备 / 无法启动 | 系统需要第二个播放端点作为桥接。可启用显示器 HDMI 音频、数字输出，或在 Windows 中安装/启用一个虚拟音频端点后再试。只有单个播放设备时无法桥接。 |
| 仍有重声、回声 | 你选的桥接端点本身在发声。请在“高级设置”改选不会直接收听的端点（例如数字输出或显示器音频）。 |
| 大场面降得不够 / 对白还不够响 | 换“强效”或“深夜”预设，或提高“平衡强度”“对白清晰度”；也可适当降低整体音量配合“峰值上限”。 |
| 口型略滞后 | 处理延迟约 0.08–0.12 秒（采集 20 ms + 前视 5 ms + 播放缓冲 40 ms 及系统混音延迟），看电影通常可接受；不适合音游等对同步极敏感的场景。 |
| 某些播放器不生效 | 纯本地处理只作用于系统共享混音。使用 WASAPI 独占模式、或播放器内手动指定了旧设备的，会绕开桥接；请改回系统默认输出/共享模式。 |
| 退出后发现系统没声音 | 程序正常停止会恢复默认设备。恢复失败时先打开 Windows“声音设置”，把默认输出改回原扬声器；下次启动 CineBalance 会再尝试自动恢复。 |

## 已知限制

- 仅支持 Windows 10/11 64 位、共享模式的系统输出；内部固定 48 kHz 立体声浮点处理，不做多声道独立处理。
- 需要至少两个可用播放端点；没有辅助端点时无法工作。
- 延迟约 0.08–0.12 秒，优先服务于观影而不是实时监听或音乐制作。
- 不改变影片本身的动态范围，只做实时响度平衡与峰值限制；不可能把原本完全听不清的对白变成录音棚级清晰。
- 界面采用固定像素布局并声明 DPI 不感知，由 Windows 统一缩放，在 125%/150% 缩放下不会裁切，但可能略显柔和。

## 自动化测试与验证

DSP 回归测试已随源码提供，可在任何装有 .NET 9 SDK 的 Windows 机器上运行：

```powershell
dotnet run --project tests/CineBalance.DspTests/CineBalance.DspTests.csproj -c Release
```

- **DSP 合成信号测试**：6 秒轻声对白（RMS −46.7 dBFS）+ 3 秒大场面（峰值 −0.1 dBFS）+ 轻声/静音/对白，共 18.5 秒。标准预设下输入动态范围约 **37.5 dB**，输出约 **7.8 dB**；轻声对白被抬升约 14.7 dB，大场面被压低，所有预设输出峰值均低于设定上限；旁路逐样本一致；处理 18.5 秒音频约耗时 0.12 秒（约 **150× 实时**，随机器负载浮动）。
- **真实 WASAPI 回环端到端测试**（开发机实测）：桥接端点用 Realtek Digital Output，最终输出用 NVIDIA VX2719（HDMI，干净的测量端点），播放合成“对白—爆炸—对白”节目并用回环采集实际输出。输入动态范围 **38.1 dB → 实测输出 6.5 dB**；两段轻声对白分别被抬升 **15.8 dB / 15.2 dB**，大场面被压低 **16.4 dB**；输出峰值 **0.1677**，低于设定的 0.892 上限；停止后桥接音量、静音状态、三个角色的默认设备、测试输出音量以及状态文件全部恢复，退出码 0。
- **界面冒烟测试**（开发期，真实 WinForms 消息循环）：39 项检查全部通过，覆盖预设切换、滑块、旁路、开始/停止影院模式、设置/帮助对话框、停止后的按钮与状态恢复，并生成 `Screenshots/` 中的界面截图。
- **发布版检查**：压缩单文件自包含发布；看门狗模式、中文路径启动、主窗口控件、关闭退出码 0、首次设置文件写入、看门狗隐藏子进程启动均已验证；Windows 事件日志无相关错误。

> 说明：Realtek 模拟扬声器端点的回环测量存在驱动/其他活动会话带来的额外衰减（引擎处理前后电平正常），因此最终出声验收采用干净的 NVIDIA HDMI 端点完成；所有音频测量均为回环/合成信号，未使用麦克风。硬件回环测试依赖本机声卡端点，未纳入仓库内的自动测试。

## 项目结构

```text
CineBalance/
├─ CineBalance.csproj           # .NET 9 WinForms，依赖 NAudio 3.4.0
├─ Program.cs                   # 单实例、看门狗模式、全局异常处理
├─ MainForm.cs                  # 主界面与启停控制
├─ SettingsForm.cs / HelpForm.cs
├─ AppSettings.cs               # 预设、用户设置与 JSON 持久化
├─ AppPaths.cs                  # 数据路径、诊断日志
├─ app.manifest
├─ Assets/
│  ├─ app.ico                   # 多尺寸应用图标
│  └─ app-preview.png
├─ Audio/
│  ├─ AudioChain.cs             # EQ + 压缩 + 响度平衡 + 5 ms 前视限幅 DSP
│  ├─ Biquad.cs                 # 双二阶滤波器
│  ├─ AudioEngine.cs            # 桥接 → 采集 → DSP → 环形缓冲 → 输出
│  ├─ AudioRingBuffer.cs        # 线程安全环形缓冲（无数据时静音填充）
│  ├─ BridgeManager.cs          # 端点选择、设备切换、音量保存/恢复、看门狗
│  ├─ PolicyConfig.cs           # Windows 音频策略 COM 接口
│  └─ ProcessorSettings.cs      # 参数与遥测快照
├─ Controls/                    # 深色主题自绘控件
├─ Screenshots/                 # 界面截图
├─ tests/CineBalance.DspTests/  # DSP 回归测试（控制台工程，无测试框架依赖）
├─ .github/workflows/build.yml  # GitHub Actions：构建、测试、产出单文件
├─ CONTRIBUTING.md
├─ CHANGELOG.md
├─ LICENSE                      # MIT
└─ THIRD-PARTY-NOTICES.md
```

## 构建与测试

需要 Windows 10/11 x64 和 [.NET 9 SDK](https://dotnet.microsoft.com/download/dotnet/9.0)。

```powershell
# 还原并编译（Release）
dotnet build CineBalance.csproj -c Release

# 运行 DSP 回归测试
dotnet run --project tests/CineBalance.DspTests/CineBalance.DspTests.csproj -c Release

# 生成发布用压缩单文件（输出到 dist\）
dotnet publish CineBalance.csproj -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:EnableCompressionInSingleFile=true -p:DebugType=None -p:DebugSymbols=false -o dist
```

CI 在每次推送到 `main`、Pull Request 以及版本标签上执行构建、DSP 测试与单文件发布，并把可执行文件作为构建产物上传。

## 参与贡献

欢迎提交 Issue 和 Pull Request：报告问题时请写清 Windows 版本、音频设备链路、复现步骤和日志；改进代码前请先阅读 [CONTRIBUTING.md](CONTRIBUTING.md)。涉及音频设备切换、恢复逻辑与峰值限幅的改动必须附带测试或详细的手动验证记录。

## 许可证

本项目以 [MIT License](LICENSE) 开源。你可以自由使用、修改、分发和商用，但需保留版权声明与许可证文本。第三方组件声明见 [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md)。

---

版本 1.0.0 · 纯本地处理 · 不联网、不录音、不安装驱动

## 界面预览

| 强效预设 | 深夜预设 |
|---|---|
| ![强效预设](Screenshots/02-preset-strong.png) | ![深夜预设](Screenshots/03-preset-night.png) |

| 运行中（标准预设） | 运行中微调后 |
|---|---|
| ![运行中](Screenshots/06-running.png) | ![运行中微调后](Screenshots/07-running-adjusted.png) |

更多截图：[使用帮助](Screenshots/04-help.png)、[高级设置](Screenshots/05-settings.png)、[停止后](Screenshots/08-after-stop.png)。
