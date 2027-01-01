# 数据集、训练与评测说明

v2 及更早版本的公开识别模型只使用**许可清晰的公开音频素材**训练与评测。仓库不附带原始素材或裁剪后的 WAV 文件；`Assets/model.json` 只包含训练得到的轻量 MLP 权重与标准化参数。完整逐文件清单（含来源 URL、作者、变换方式、哈希）保存在开发用 `manifest_v2.json` 中，不随发布包分发。v1.2.1 的模型 v3 在 CC0 数据之外使用了本机离线采集的《三角洲行动》回放片段，详见第 6 节。

## 1. 训练与内部留出集 v2

共 **461** 个 48 kHz / 16-bit 单声道裁剪片段：

| 来源 | 来源仓库 / 提交 | 许可 | 脚步 | 枪声 | 其他（硬负样本） |
| --- | --- | --- | ---: | ---: | ---: |
| FPS Asset Kit（Fantozzi's Footsteps + Free Firearm Sound Library） | [petroulacl/fps-asset-kit](https://github.com/petroulacl/fps-asset-kit) `a19b7458a593598211c95ec46ef4eb4b6d1f94d7` | CC0-1.0 | 12 | 23 | 0 |
| Kenney 音效（经 game-sounds 整理） | [tuff-stuff/game-sounds](https://github.com/tuff-stuff/game-sounds) `main`（素材版权归 Kenney） | CC0-1.0（音频） | 35 | 0 | 246 |
| Papyszoo CC0 Public Domain Sounds：misc | [Papyszoo/CC0-Public-Domain-Sounds](https://github.com/Papyszoo/CC0-Public-Domain-Sounds) `aa2f331651cc78ef4f9cd60c3c6c82df6d0be7c0` | CC0-1.0 | 9 | 5 | 8 |
| Papyszoo CC0 Public Domain Sounds：Warfork | 同上（Warfork，Team Forbidden LLC） | CC0-1.0 | 6 | 11 | 75 |
| Warfork 角色语音（男性） | 同上 | CC0-1.0 | 0 | 0 | 17 |
| 二战步枪录音（Tabasco，game-sounds） | [OpenGameArt gunshot-sounds](https://opengameart.org/content/gunshot-sounds) | CC0-1.0 | 0 | 4 | 0 |
| 榴弹炮 / 火炮（qubodup，game-sounds） | [freesound.org/people/qubodup](https://freesound.org/people/qubodup/) | CC0-1.0 | 0 | 0 | 8 |
| Zuujis OpenGameArt 枪声（hingydunyas） | [zuujis-cc0/opengameart-sound-effect-3](https://github.com/zuujis-cc0/opengameart-sound-effect-3) / [OpenGameArt](https://opengameart.org/content/gunshot-sound-effect) | CC0-1.0 | 0 | 1 | 0 |
| 随机连发枪声（iamoneabe） | [OpenGameArt random-gunfire-sfx](https://opengameart.org/content/random-gunfire-sfx) | CC0-1.0 | 0 | 1 | 0 |
| **合计** | | | **62** | **45** | **354** |

### 清洗与裁剪规则

- 所有片段统一解码并重采样为 48 kHz、16-bit、单声道；去除首尾静音、按峰值归一化，单段上限 0.36–0.58 秒（脚步 ≤ 0.42 秒）。
- 枪声素材优先自动切分单发/连发瞬态，取起始瞬态片段；同一长文件最多产出若干个干净瞬态。
- 游戏内真实音效（Warfork 武器、脚步、物品、语音）保留为硬负样本：未选作枪声正样本的武器开火声、爆炸、物品拾取、角色语音等用于降低“非目标但能量高”的误报。
- 明确排除许可非 CC0 的素材：Kenney WWII 中部分 CC-BY 素材与音乐；损坏无法解码的 `click_04.mp3` 已跳过。
- 对全部片段做静音/时长/电平检查，剔除空片段。

### 划分

按来源分层随机划分，固定随机种子：

| 子集 | 脚步 | 枪声 | 其他 | 合计 |
| --- | ---: | ---: | ---: | ---: |
| 训练 train | 42 | 31 | 242 | 315 |
| 验证 val | 10 | 7 | 56 | 73 |
| 测试 test | 10 | 7 | 56 | 73 |

同一来源的不同片段被分到不同集合，但同一真实录音文件切出的多个子片段可能跨集合，因此内部指标属于“同分布合成场景”指标，不等价于未见游戏准确率。

## 2. 训练方法（`tools/train_model_v2.py`）

- 合成约 10 秒立体声场景：随机铺底噪（−60…−44 dBFS）、随机声像与响度（脚步 −42…−20 dBFS、枪声 −42…−8 dBFS）、随机低通/高通、混响、左右扩展、随机时间重叠、语音/音乐/UI/冲击/科幻等硬负样本；包含 **42% 概率的 2–4 步连续脚步**与 **28% 概率的 2–4 连发枪声**。
- 每帧提取 11 维 mid 特征并做上下文 3 帧拼接（33 维）；标准化参数由训练集计算；特征提取在 C# 与 Python 参考实现中逐元素对齐。
- 网络：`33 → 40 (tanh) → 3 (softmax)`，类别 `other / footstep / gunshot`；类别加权交叉熵、Adam、验证集选最优轮次。
- 从零训练，不使用任何预训练权重；推理权重与标准化参数以 JSON 内嵌在单文件 exe 中。

## 3. 事件级评测结果（模型 v2）

使用与程序相同的流式管线（1024 帧窗口 / 512 帧 hop、EMA 平滑、三帧上下文与状态机），在灵敏度 `alpha=0.55 / footstep=0.62 / gunshot=0.68` 下的内部留出场景与外部 Xonotic 未见域场景：

| 评测集 | 类别 | TP | FP | FN | Precision | Recall | F1 |
| --- | --- | ---: | ---: | ---: | ---: | ---: | ---: |
| 内部留出 | 脚步 | 149 | 6 | 19 | 0.961 | 0.887 | 0.923 |
| 内部留出 | 枪声 | 101 | 26 | 30 | 0.795 | 0.771 | 0.783 |
| 外部 Xonotic | 脚步 | 59 | 4 | 108 | 0.937 | 0.353 | 0.513 |
| 外部 Xonotic | 枪声 | 84 | 141 | 40 | 0.373 | 0.677 | 0.481 |

方位 pan 的 MAE / P90：内部 0.058 / 0.068，外部 0.073 / 0.158（pan 取值 −1…+1，仅表示左右）。

### 与 v1 的对比（同一外部 Xonotic 集，事件级）

- v1 在外部集的优势：枪声 F1 0.654、脚步 recall 仅 0.081、脚步 F1 0.145；对“其他”音效产生 122 次脚步误报与 102 次枪声误报。
- v2 将外部脚步 recall 提到 0.353、Precision 0.937；但外部枪声 Precision 降到 0.373（141 个误报），说明更多真实枪声/爆炸/爆发类硬负样本被当作枪声。v2 并非在每个指标上单调更好，而且新旧模型的内部留出集划分不同、内部数字不可直接横比；后续版本会继续针对未见游戏做校准与阈值优化。

## 4. 外部未见域集说明

- 外部集来自 Xonotic 项目的音效（枪声、脚步、受伤、物品、跳跃、载具等），仅作为开发机离线评估使用，**不随仓库、发布包或训练数据分发**。
- 该集合只有十余个短片段、场景合成方式有限，数字波动较大，不能外推到所有商业 FPS 游戏。

## 5. 公开数据许可与联系

- 第 1–4 节所列公开训练/内部测试数据均为 **CC0-1.0**（公有领域贡献），不要求署名；这里仍保留来源以便追溯。CC0 全文：<https://creativecommons.org/publicdomain/zero/1.0/>。
- 模型权重由本项目从零训练，随软件以 MIT 许可发布。
- 如你是素材作者并希望更正来源信息，请通过仓库 Issue 联系。

## 6. v1.2.1 模型 v3 的本机游戏回放数据

- v3 在 v2 的 461 段 CC0 素材之外，加入了项目维护者在本机离线采集/整理的《三角洲行动》回放片段，用于脚步声、不同武器枪声与短行走/跑动等真实游戏音效的训练和评估。
- 原始视频/音频、裁剪 WAV、逐片段标签与本地分析路径均**不包含**在仓库、发布包或安装包中；发布包仅内嵌训练后的数值模型权重 `Assets/model.json`。
- 评估使用 261 段本机真实片段；M4A1、AWM、短剑枪声与短行走录音对 v3 留出模型不可见，以检验对未见武器与短录音的泛化。指标和误报取舍见 [README](../README.md) 与 [CHANGELOG](../CHANGELOG.md)。
- 该部分游戏回放不属于 CC0，也不适用本项目的 MIT 代码许可证；游戏内容、名称与商标的权利归各自权利人。仓库维护者不授予再分发原始游戏录音的许可。若你是权利人并希望移除相关内容，请通过仓库 Issue 联系。
