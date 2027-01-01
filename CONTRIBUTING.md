# 参与贡献

感谢你愿意改进 CineBalance。这是一个面向 Windows 桌面观影与 FPS 听声增强的小型开源项目，欢迎 Issue、文档修正、测试补充和代码 PR。

## 报告问题

在 Issue 中请尽量提供：

- Windows 版本与位数（例如 Windows 11 23H2 x64）。
- CineBalance 版本与获取方式（Release 压缩包 / 源码构建）。
- 音频设备情况：最终播放设备、桥接设备、是否为默认设备、播放器名称与输出模式（共享 / 独占）。
- 复现步骤、期望结果与实际结果；如果涉及异常退出，请附上 `%LOCALAPPDATA%\CineBalance\cinebalance.log`（如有）并先删除其中可能包含的个人路径。
- 不要上传电影文件、录音或任何私人音频。

## 开发环境

- Windows 10 2004+ / Windows 11 x64
- [.NET 9 SDK](https://dotnet.microsoft.com/download/dotnet/9.0)
- 依赖仅通过 NuGet 获取（NAudio 3.4.0 及其传递包），无需额外安装驱动或 SDK。

```powershell
dotnet build CineBalance.csproj -c Release
dotnet run --project tests/CineBalance.DspTests/CineBalance.DspTests.csproj -c Release
```

## 代码约定

- 界面文案与现有文档以简体中文为主；代码标识符使用英文。
- 保持零网络访问、零麦克风访问、零音频落盘；不要引入遥测或自动更新。
- 音频处理在采集回调线程上同步执行，`IAudioProcessor.Process` 的热路径（`AudioChain` 与 `FpsAudioChain`）必须避免新增托管堆分配。
- 修改观影处理链的压缩、响度平衡或限幅参数，或修改 FPS 处理链的脚步/枪声检测、包络、增益与限幅时，请在 PR 中说明听感/测量变化，并确保 `tests/CineBalance.DspTests` 全部通过。
- FPS 模式不得引入左右声道独立增益、声像移动、交叉馈送、混响或声道间缓冲错位；涉及时间常数或滤波器的改动必须同时验证 `FpsTests.cs` 中的双耳强度差（ILD）与到达时间差（ITD）用例。
- 模式之间共享的只有音频设备与引擎；新增可调参数时请同时检查 `AppSettings.cs` 中的观影/FPS 独立存储、预设匹配与旧版 `settings.json` 兼容性。
- 修改 `BridgeManager` / `AudioEngine` 时，必须保留故障、强制结束、正常停止下的默认设备与音量恢复路径，并说明你如何验证恢复成功。
- 不提交 `bin/`、`obj/`、`dist/`、`release/` 等构建产物；发布包由维护者在版本标签上手动构建并上传到 Releases。
- 尽量保持改动聚焦；UI 改动请附上 100% 缩放的截图。

## 提交 PR

1. Fork 仓库并从 `main` 创建分支。
2. 完成修改并本地运行构建与 DSP 测试（若修改界面，请同时完成手动冒烟测试）。
3. 在 PR 描述中写明改动目的、验证步骤、已知风险。
4. 提交即表示你同意将贡献以 [MIT License](LICENSE) 授权给本项目。

## 安全与隐私问题

如果发现可能导致系统音频设置无法恢复、任意文件写入、提权或隐私泄露的问题，请不要在公开 Issue 中直接贴出利用代码；请先通过仓库主页或 Issue 中公布的维护者联系方式联系维护者。普通功能缺陷可直接提交 Issue。
