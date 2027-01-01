# 第三方组件声明 / Third-Party Notices

CineBalance 本体以 MIT 许可证发布（见 [LICENSE](LICENSE)）。发布版可执行文件还包含或依赖以下第三方组件，它们同样采用 MIT 许可证。

## 运行时与发布包

| 组件 | 版本 | 许可证 | 版权 / 来源 |
|---|---|---|---|
| .NET 运行时与 Windows Desktop Runtime | 9.0 | MIT | Copyright (c) .NET Foundation and Contributors — <https://github.com/dotnet/runtime> |
| NAudio（聚合包） | 3.4.0 | MIT | © Mark Heath 2026；Mark Heath & Contributors — <https://github.com/naudio/NAudio> |
| NAudio.Core | 3.4.0 | MIT | 同上，通过 NAudio 3.4.0 传递引入 |
| NAudio.Wasapi | 3.4.0 | MIT | 同上，通过 NAudio 3.4.0 传递引入 |
| NAudio.WinMM | 3.4.0 | MIT | 同上，通过 NAudio 3.4.0 传递引入 |
| NAudio.Midi | 3.4.0 | MIT | 同上，通过 NAudio 3.4.0 传递引入 |
| System.Numerics.Tensors | 9.0.0 | MIT | Copyright (c) .NET Foundation and Contributors — <https://github.com/dotnet/runtime> |

NuGet 上的许可证信息：<https://www.nuget.org/packages/NAudio/3.4.0/license>、<https://licenses.nuget.org/MIT>。

## 训练数据与评测素材（不随软件二进制再分发）

识别模型权重 `Assets/model.json` 由本项目从零训练，以 MIT 许可证发布。v2 模型及以下版本的训练与内部留出数据由以下 **CC0-1.0** 公开素材裁剪/清洗而来（完整清单与许可见 [docs/DATASETS.md](docs/DATASETS.md)）：

| 素材来源 | 作者 / 项目 | 许可证 | 用途 |
| --- | --- | --- | --- |
| [petroulacl/fps-asset-kit](https://github.com/petroulacl/fps-asset-kit)（提交 a19b7458…） | Fantozzi's Footsteps；Free Firearm Sound Library | CC0-1.0 | 12 段脚步、23 段枪声 |
| [tuff-stuff/game-sounds](https://github.com/tuff-stuff/game-sounds) | Kenney（kenney.nl）；Tabasco；qubodup | CC0-1.0（仅选用 CC0 音频） | 35 段 Kenney 脚步、246 段 Kenney 干扰/硬负样本、4 段 Tabasco 步枪、8 段 qubodup 火炮硬负样本 |
| [Papyszoo/CC0-Public-Domain-Sounds](https://github.com/Papyszoo/CC0-Public-Domain-Sounds)（提交 aa2f3316…） | Warfork / Team Forbidden LLC、CC0 Public Domain Sounds 贡献者 | CC0-1.0 | 15 段脚步、16 段枪声、83 段硬负样本与 17 段角色语音硬负样本 |
| [zuujis-cc0/opengameart-sound-effect-3](https://github.com/zuujis-cc0/opengameart-sound-effect-3) / OpenGameArt | hingydunyas；iamoneabe | CC0-1.0 | 2 段枪声 |

CC0-1.0 全文：<https://creativecommons.org/publicdomain/zero/1.0/>。上游素材为公有领域贡献、不要求署名，这里保留来源以便追溯。

外部未见域评测集使用 Xonotic 项目的音效（自由/开源游戏素材，按其项目许可仅用于本机离线评测），**不参与训练、不随仓库或发布包分发**。Kenney WWII 中许可为 CC-BY 的素材与音乐、来源不明或损坏的文件均已被排除。

### v1.2.1 模型 v3 的补充训练数据

v1.2.1 的 `Assets/model.json`（模型 v3）在上述 CC0 数据之外，还使用了项目维护者在本机离线采集/裁剪的《三角洲行动》游戏回放片段（枪声、脚步声与短行走录音）。这些录音**不属于 CC0，也未包含在仓库、发布包或安装包中**；发布包只包含训练得到的数值权重。游戏音频、画面、名称与商标的权利归各自权利人所有，本项目与游戏厂商无关联。若你是权利人并希望移除相关内容，请通过仓库 Issue 联系。

## MIT 许可证全文（适用于上述第三方组件）

Copyright (c) the respective copyright holders listed above.

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
