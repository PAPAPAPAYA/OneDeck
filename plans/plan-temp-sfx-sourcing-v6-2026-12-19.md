# 临时音效 v6 · GDC 2026 素材库逐条候选清单

> Status: proposed
> Evidence: Candidate sourcing table from SONNISS GDC 2026 bundle prepared (347-file official index unpacked)
> Note: Not executed: header states clips were never auditioned by ear, and temporary cues shipped on 2026-12-26 as 46 procedurally generated WAVs instead of GDC cuts. GDC listening, segment selection and cutting remain open if real recordings are wanted.

筛选日期：2026-12-19　｜　输入：[临时音效最终制作与接入清单 v6](plan-temp-sfx-final-manifest-v6-2026-12-19.md)　｜　配套数据：[同条目 CSV](plan-temp-sfx-sourcing-v6-2026-12-19.csv)

> **证据边界。** 这份表是“找素材 + 选段建议”，不是已完成混音或听感验收。筛选依据是官方文件名/库名、PCM 时长、10 ms RMS 包络、峰值、频谱质心及少量频率走势；**尚未逐条人耳试听**。下文的“干净、软、正向、卡通味”等判断多数来自命名和数值线索，需试听后才能定稿。

## 0. 先看结论

- **整体界面与纸卡：优先用 B/C 组真实干净原料。** 确认可用 `Interface Accept Glassy Snap`，拒绝用 `Deny Muted`；纸卡核心建议 `PAPRHndl_Game Play Cards Dry Show Flip Toss Disgard Near 12_ESM_BG`（翻/悬停原料）与 `GAMEMisc_Source Card Tarot Deck Generic Neutral Dry Heavy Shuffle 01_ESM_FG2`（移动原料）。它们多数是真实按钮/纸布/盒扣，整体不会把 UI 推成魔法或管弦乐。
- **卡片攻击是另一条声轨：已找到的明确 gore 素材只有两条。** 夸张主攻用 `GORESplt_Gore Designed Transient Heavy Impact Smash 01_ESM_HALG`（湿、厚、重，普通命中收前约 0.35–0.40 s，致死保留长约 0.6–0.9 s+厚尾）；`WOODImpt_Hit Blood Spill Splat Wood Impact Light Hit Squelch Small Thump 03_ESM_TDG` 可做同起音的低增益湿溅层。完全盾吸收没有现成闷金属盾，`METLImpt…Metallic Body…01_DDUMAIS_MWP2` 只能裁短降调低通派生。
- **主缺口（不要当现成成品验收）：** `MS-01` XP 持续填底最缺；`TR-01` 离店上抬总成没有中性现成片，只能反向低扫/截 riser 试验；`NT-02` 无专属失败音，需从 ping 家族派生；`CA-17` 回流、`M-Close`、`CA-19+CA-20` 等依赖明确的反向/变调工艺；`SH-23`、`MS-04` 等多处 pop 群是组合设计。表中 `C` 不是“坏素材”，而是“离成品还远，必须加工或定制”。
- **同源不是偷懒，而是 v6 的设计规则。** 本清单故意让升级/次数上升、确认/拒绝、普通命中/致死、翻面/悬停、步进/纸滑共享少量材质；同拍只留一个主语义（按钮确认 v6 例外），不要把所有“备选/叠层”同时满音量播放。

**推荐度口径：** `A` 强匹配（名称/波形直接支持用途，多为裁切/响度整理）；`B` 可用（音色或形态接近，需裁切/变调/低通/叠层等一轮处理）；`C` 仅原料或明显派生，或属缺口；`+/-` 为该档内相对强弱。评级是“素材到用途”的匹配度，不是音质评分。`建议主选=可选` 只用于 v6 自己标可省的 `C-Shake`、`CA-25`。

**素材范围与合规。** 使用 [SONNISS GDC 2026 Game Audio Bundle](https://gdc.sonniss.com/) 官方免费包（官方索引 347 个文件、122 个库），读取其官方清单，五卷官方包均已取得、解包并核验（347 个唯一 WAV），对入库候选逐条读取 PCM 测时长、峰值、RMS、频谱质心与包络。下表每个文件都核验过实际存在、时长/格式和来源库；主候选都在前三个分卷。补扫第 4–5 卷新出现的音乐盒、收音机旋钮等读音效后，未发现足以取代主选的现成中性素材。官方 [GDC Bundle License v2.0](https://sonniss.com/gdc-bundle-license/)（2026-08-27 生效）写明可用于个人及商用项目、可修改、无署名要求；发布前仍建议由负责人留档复核许可页。本表不构成法律保证，也不能用数值保证听感一定干净。

**怎么读加工建议：** 时间为从音频起点的近似秒数；裁切点允许按听感在 ±20–50 ms 内移动，以保留自然起音/尾巴为准。“低通/高通”只表示方向，不给滤波器阶数或截止频率当定值；“减 X dB”是初始混音建议，不是标准化 LUFS。所有原文件以实测为准，持续电平列是同文件整体值，不代表裁后片段响度。

## 通用交互材质（15 条）

### B-Hover · 按钮悬停 · 极短软 tick

- **主选（派生） · C+** — `MECHClik_USALightSwitch_On05_InMotionAudio_USAHotel.wav`（part3；0.257 s · 96 kHz/2ch · 峰 -5.1、RMS -31.5 dBFS · 质心 5.0 kHz）。取段：只取最前约 40–60 ms（含 0.02 s 峰值）。加工/组合：短淡入淡出、低通、压低约 10–12 dB；悬停需限频。判断：原名是轻开关“On”，只能作极短软 tick 的原料；不是现成的悬停音，清洁度需试听。
- **备选（更软抓触） · C** — `MUSCInst_Grabandrelease30_InMotionAudio_Saxophone.wav`（part3；1.418 s · 96 kHz/2ch · 峰 -0.3、RMS -32.1 dBFS · 质心 4.7 kHz）。取段：只取起音最短有能量的一小段，硬切后短 fade。加工/组合：低增益、低通，作为更软的控制面触碰声。判断：抓取/释放原料，乐器语境未试听确认；不优先。

### B-Press · 按钮按下 · 闷短按压嗒

- **主选 · B-** — `MECHClik_USALightSwitch_On05_InMotionAudio_USAHotel.wav`（part3；0.257 s · 96 kHz/2ch · 峰 -5.1、RMS -31.5 dBFS · 质心 5.0 kHz）。取段：取活动主段约 0.02–0.11 s（约 90 ms，峰值在 0.02 s）。加工/组合：保留按压脉冲，尾短 fade；轻低通、适当减增益。判断：真实机械按键短而清楚，但比软按钮更硬、更像开关；是实用 B 级，不是完美软按钮。
- **备选（更实体/更闷） · B** — `OBJLug_Case_Closed06_InMotionAudio_InstrumentCase.wav`（part3；0.984 s · 96 kHz/2ch · 峰 -3.3、RMS -30.2 dBFS · 质心 4.2 kHz）。取段：取约 0.00–0.08 s 的首个闭合脉冲（活动约 0.06 s，峰在 0.02 s）。加工/组合：短 fade，轻减增益；无需重处理。判断：仪器盒扣合声，触感更壳体、更闷；可能比开关更像实体按压。

### B-Confirm · 确认主音 · 清晰但很短

- **主选 · A-** — `Interface Accept Glassy Snap.wav`（part2；0.438 s · 96 kHz/2ch · 峰 -9.1、RMS -26.3 dBFS · 质心 8.1 kHz）。取段：取约 0.0–0.25 s：主脉冲 + 很短的自然尾（原 0.438 s，活动约 0.21 s）。加工/组合：尾短 fade，可略减增益；所有按钮共用并保持同源。判断：清楚、干净的玻璃感轻敲，比长上扬乐句更克制、中性；同拍有成交/转场仍保留。
- **备选（更 percussion、更保守） · B+** — `Interface Percussion Snap.wav`（part2；0.656 s · 96 kHz/2ch · 峰 -5.1、RMS -30.7 dBFS · 质心 2.7 kHz）。取段：裁至约 0.20–0.25 s 以内。加工/组合：短 fade、轻低通，压低敲击感。判断：仍是短清点击，但更木质/打击；若 A 选听感太“玻璃”，此条更中性。

### B-Deny · 拒绝反馈 · 低闷短 deny

- **主选 · A-** — `Deny Muted.wav`（part2；0.799 s · 96 kHz/2ch · 峰 -5.5、RMS -14.9 dBFS · 质心 0.7 kHz）。取段：取约 0.02–0.40 s 主段（原 0.799 s，活动约 0.38 s，峰约 0.22 s）。加工/组合：减约 8 dB，尾部短 fade；保留低闷、干、克制的芯。判断：名称、低质心和包络都直接支持“低闷短拒绝”；不要整段长播。
- **备选（更亮/更胖） · B** — `Interface Deny Low Fat Dark.wav`（part2；0.743 s · 96 kHz/2ch · 峰 -2.8、RMS -20.4 dBFS · 质心 6.1 kHz）。取段：裁短主脉冲，短 fade。加工/组合：低通收敛亮度并减小体积；低增益。判断：现成 deny 但更亮更肥，与中性低闷目标较远，只作对照。

### M-Open · 模态层出现 · 轻软弹层/纸页

- **主选 · B** — `CLOTHFlp_Action Inventory Open Flip Cloth Canvas Bag Slide Light 02_ESM_FG2.wav`（part2；0.688 s · 96 kHz/2ch · 峰 -1.0、RMS -23.9 dBFS · 质心 3.8 kHz）。取段：取约 0.06–0.32 s 的翻起主段（原 0.688 s，活动约 0.06–0.48 s，峰约 0.16 s）。加工/组合：短淡入淡出；更深层用同素材 −1/−2 st 且缩短。判断：布料翻起的软垫比硬 click 更像“弹层上来”，偏布包而非魔法弹窗；基础形/深沉形要同源。
- **备选（轻纸页） · B-** — `A4 Printing Paper Rattle Page Turn Tail.wav`（part2；1.280 s · 96 kHz/2ch · 峰 -10.5、RMS -41.6 dBFS · 质心 2.7 kHz）。取段：取约 0.04–0.25 s 的轻起音段。加工/组合：轻增益、短淡入淡出；控制纸噪声。判断：更中性的现代纸声，但更像翻纸而非弹层；需收敛摩擦。

### M-Close · 模态层撤走 · 同源短反向/轻回弹

- **主选（强制同源派生） · C+** — `CLOTHFlp_Action Inventory Open Flip Cloth Canvas Bag Slide Light 02_ESM_FG2.wav`（part2；0.688 s · 96 kHz/2ch · 峰 -1.0、RMS -23.9 dBFS · 质心 3.8 kHz）。取段：反向 M-Open 的 0.06–0.32 s 同段并裁到约 0.20–0.28 s；或只取原尾的短回弹。加工/组合：反转、短 fade；层级只改音高/长度，不另换声源。判断：没有现成“关闭”素材，必须由 M-Open 反向/尾段派生；要试听避免反向尾怪异。
- **备选（同源轻纸尾） · C+** — `A4 Printing Paper Rattle Page Turn Tail.wav`（part2；1.280 s · 96 kHz/2ch · 峰 -10.5、RMS -41.6 dBFS · 质心 2.7 kHz）。取段：取约 0.04–0.24 s 轻尾并反向裁短。加工/组合：反转、短 fade、低增益。判断：若布料反向不自然，用纸声做同一角色的轻回弹；同样必须与 M-Open 的材质统一。

### C-Hover · 实体卡悬停 · 很短的纸卡轻抬 tick

- **主选（摘取首 tick） · C+** — `PAPRHndl_Game Play Cards Dry Show Flip Toss Disgard Near 12_ESM_BG.wav`（part2；0.167 s · 96 kHz/2ch · 峰 -1.0、RMS -17.1 dBFS · 质心 8.3 kHz）。取段：只取开头约 0.00–0.05 s 的小 tick（原 0.167 s，整段是短翻卡）。加工/组合：微淡入淡出、低通、小音量；设置悬停限频。判断：原素材是干脆翻卡，必须只摘第一枚软 tick，不能整条当悬停；是否足够“软”需试听。
- **备选（更轻擦感） · C** — `OBJMisc_ScratchCard_CardMovement_09_InMotionAudio_ScratchCard.wav`（part3；2.590 s · 96 kHz/2ch · 峰 -1.2、RMS -41.0 dBFS · 质心 7.7 kHz）。取段：取开头最弱的单个小擦动或极小簇。加工/组合：低通、极低增益、短 fade。判断：更纸面、更杂；不如精修的单 tick 可控。

### C-Tap · 实体卡点按 · 轻而实的压印

- **主选 · B** — `MUSCInst_KeyPress64_InMotionAudio_Saxophone.wav`（part3；0.459 s · 96 kHz/2ch · 峰 -0.3、RMS -28.0 dBFS · 质心 4.0 kHz）。取段：仅取首击约 0.03–0.08 s（约 50 ms，峰在约 0.03 s）。加工/组合：首击短 fade；可轻微低通使其更像纸面/压印，不用后续连击。判断：萨克斯键的真实机械击键，轻轻实、与软按钮有别；乐器语境未听验。
- **备选（更干短） · B-** — `Interface Percussion Snap.wav`（part2；0.656 s · 96 kHz/2ch · 峰 -5.1、RMS -30.7 dBFS · 质心 2.7 kHz）。取段：取最前短促打击并压到约 0.08–0.12 s。加工/组合：短 fade、低通、减增益。判断：干净打击可作压印，但可能更像通用 UI 敲击，与 C 组实体纸卡区分变弱。

### C-Focus · 卡牌聚焦 · 短纸片抬起声

- **主选 · B-** — `A4 Printing Paper Rattle Page Turn Tail.wav`（part2；1.280 s · 96 kHz/2ch · 峰 -10.5、RMS -41.6 dBFS · 质心 2.7 kHz）。取段：取约 0.04–0.33 s 的轻纸抬气起音（原 1.28 s，活动约 0.04–0.63 s）。加工/组合：提升约 3–4 dB、短 fade；保留轻而不刺的纸感。判断：原素材很轻，适合同一次“抬气”，但主要是纸摩擦而非拟音抬升；需确认没有噪声尾。
- **备选（更刮擦/更亮） · B-** — `OBJMisc_ScratchCard_CardMovement_09_InMotionAudio_ScratchCard.wav`（part3；2.590 s · 96 kHz/2ch · 峰 -1.2、RMS -41.0 dBFS · 质心 7.7 kHz）。取段：取主段约 0.11–0.36 s（约 0.25 s，峰约 0.12 s）。加工/组合：适度增约 4–6 dB、短 fade，可略低通。判断：比 A4 更有动作、更刮，质心偏高、不够中性；作为次选。

### C-Flip · 翻面 · 干脆短翻卡

- **主选 · A-** — `PAPRHndl_Game Play Cards Dry Show Flip Toss Disgard Near 12_ESM_BG.wav`（part2；0.167 s · 96 kHz/2ch · 峰 -1.0、RMS -17.1 dBFS · 质心 8.3 kHz）。取段：整条约 0.167 s，保留主脉冲，尾部极短 fade。加工/组合：序列逐张约 +2 st/递增亮度；同拍只读被点的一张，不另补 ready 铃。判断：实测全段即一次短而干的翻卡脉冲，质心高、不拖尾，最直接对应；C 系列核心材质。
- **备选（更复古纸页） · B** — `PAPRMisc_Antique Books Flicking Through Pages 11_344 Audio_Antiques - Books.wav`（part1；1.878 s · 96 kHz/2ch · 峰 -17.4、RMS -43.8 dBFS · 质心 4.6 kHz）。取段：最前两枚翻页约 0.24–0.44 s / 0.54–0.81 s 任选一枚。加工/组合：原音极轻，需显著加增益；单枚 fade。判断：更像书页而不是实卡；作为较柔和的翻面质感对照。

### C-Move · 卡牌移动 · 纸片滑动/飞行/成组洗牌

- **主选 · A-** — `GAMEMisc_Source Card Tarot Deck Generic Neutral Dry Heavy Shuffle 01_ESM_FG2.wav`（part2；4.908 s · 96 kHz/2ch · 峰 -1.0、RMS -40.1 dBFS · 质心 5.6 kHz）。取段：单张滑取约 2.79–3.19 s；轻滑取约 4.29–4.49 s；成组取约 1.28–4.68 s 后整理包络。加工/组合：裁切并做短 fade/增益；成组只做少量错峰或一包络，不逐张满音量。判断：实测源非常轻（整体 RMS 约 −40 dBFS），但为干净、干、通用的纸卡滑动原料；单张/成组同一套材质。
- **备选（大批量洗牌） · B+** — `GAMECas_Automatic Shuffler, Shuffling 1_344 Audio_Casino Cards Vol 1.wav`（part1；5.172 s · 192 kHz/2ch · 峰 -2.8、RMS -29.8 dBFS · 质心 7.2 kHz）。取段：自然洗牌主段约 0.10–4.99 s 可选长段，或截取其中 0.8–1.5 s。加工/组合：高通/轻增益收敛密度；批量一包络。判断：真实赌场洗牌、更密更碎，适合大洗牌总成；不是单张滑，也不适合每张都放。

### C-Place · 落位 · 很软的 tap/合上纸声

- **主选 · B** — `FOLYClth_SinglePats04_InMotionAudio_FoleyT-Shirt.wav`（part3；0.572 s · 96 kHz/2ch · 峰 -3.3、RMS -25.6 dBFS · 质心 2.4 kHz）。取段：围绕约 0.12 s 峰值的软拍主段（原 0.572 s，活动约 0.20 s）。加工/组合：低通、轻增益、软 fade；同次 C-Move 的尾合并为一包络。判断：布料轻 pat，柔软、低频体积够；但不是纸落，若要纸感需另配或调亮。
- **备选（更硬实体落位） · B** — `MUSCInst_Case_SaxPlace09_InMotionAudio_Saxophone.wav`（part3；0.500 s · 96 kHz/2ch · 峰 -7.6、RMS -31.3 dBFS · 质心 6.1 kHz）。取段：取约 0.28 s 主落位（峰约 0.12 s），短 fade。加工/组合：裁掉余振，轻低通、减增益。判断：盒盖/乐器落位的实体感，偏硬偏亮；若落位需要“放稳、嵌合”，可替代软布 pat。

### C-Remove · 收走/消散 · 很短 puff 或负向小尾

- **主选 · B-** — `Woosh Sweep Slide Infographics Basic.wav`（part2；0.500 s · 96 kHz/2ch · 峰 -0.1、RMS -19.6 dBFS · 质心 3.7 kHz）。取段：取约 0.03–0.18 s 短 puff（原 0.5 s，强段约 0.03–0.15 s，峰约 0.08 s）。加工/组合：减约 6–9 dB、低通，可降约 2 st；短 fade，并入成交/前进总成。判断：原是很响的 UI 滑动，质心/主频后段下行，有收走方向；必须裁短压低，不能当销毁爆点。
- **备选（实际擦除感） · B-** — `OBJMisc_ScratchCard_SurfaceWipe_04_InMotionAudio_ScratchCard.wav`（part3；1.076 s · 96 kHz/2ch · 峰 0.0、RMS -38.9 dBFS · 质心 10.4 kHz）。取段：取约 0.38–0.45 s 短擦（约 0.07 s）。加工/组合：轻增益、短 fade；可作负向小尾。判断：像擦去/刮走，比纯 UI puff 更有纸面语义，但更杂；适合做短收束。

### UI-11 · 动画速度档位 · 每档一枚短 detent tick

- **主选 · B** — `OBJLug_Case_Closed06_InMotionAudio_InstrumentCase.wav`（part3；0.984 s · 96 kHz/2ch · 峰 -3.3、RMS -30.2 dBFS · 质心 4.2 kHz）。取段：仅取约 0.00–0.08 s 内约 0.06 s 的首个扣合 click（峰约 0.02 s）。加工/组合：减增益、可少量高通；四档同源，只按 0.5×/1×/1.5×/2× 改音高，仅档变时响。判断：机械扣合的一枚短 tick，非现成滑条刻度；需验证在低音量下档位差异可辨。
- **备选（机械轻开关） · B-** — `MECHClik_USALightSwitch_On05_InMotionAudio_USAHotel.wav`（part3；0.257 s · 96 kHz/2ch · 峰 -5.1、RMS -31.5 dBFS · 质心 5.0 kHz）。取段：只取约 0.00–0.08 s 的起音短窗。加工/组合：低增益、收短；与 B-Press 用不同截取/音高，避免完全同样听感。判断：同源机械声更轻亮；若两个角色同时存在容易听成一类，需混音区分。
- **备选（真实档位旋钮，后两卷补扫） · B-** — `SBvr_Mode Select Wheel 006.wav`（part4；1.246 s · 192 kHz/1ch · 峰 -2.3、RMS -35.8 dBFS · 质心 8.7 kHz）。取段：只取三枚转动 click 中一枚，如约 0.02–0.08 s（60 ms，峰约 0.03 s）或较低的一枚 0.55–0.62 s。加工/组合：单枚减增益；每档同源升降音高，不用整段连续三下；注意原文件很轻且高频偏高。判断：名字与分档语义直接对应；是复古收音机档位轮的机械 click，可能有塑料/老器材音色，未听验前不取代 A 档候选。

### C-Shake · 卡片左右轻抖（可选工艺）

- **可选占位（从摩擦摘 tick 簇） · C+** — `OBJMisc_ScratchCard_CardMovement_09_InMotionAudio_ScratchCard.wav`（part3；2.590 s · 96 kHz/2ch · 峰 -1.2、RMS -41.0 dBFS · 质心 7.7 kHz）。取段：取约 0.60–0.62 s、0.80–0.81 s、1.03–1.04 s 附近 2–3 个小 tick 成一组。加工/组合：极低增益、每枚短 fade、成簇播放；只动一次只读一次；不做也可。判断：非真正连续摇晃，只是轻 rattles 原料；是可选工艺，首轮可先静默，不建议为它堆复杂度。

## 战斗语义（14 条）

### CA-01 + CA-02 · 攻击起势 · 短起音/抬手感

- **主选 · A-** — `METLFric_SWING SCRAPE Swift Melee Weapon Swing With A Long Blade 14_DDUMAIS_MWP2.wav`（part2；2.353 s · 96 kHz/2ch · 峰 -3.7、RMS -24.1 dBFS · 质心 8.7 kHz）。取段：取约 0.01–0.67 s 挥刀起势段（原 2.353 s），命中前淡出。加工/组合：保留刮风起势，尾部短 fade、可略减增益；与命中留 anticipation，不延长到第二击。判断：快而短的长刃挥刮，名字与波形都直接支持攻击前摇；偏冷兵器写实，不承担血腥工作。
- **备选（挥+击一体的原料） · B+** — `SWSH_SWING IMPACTS Quick Heavy Weapon Swing To Thud Impact Var 01_DDUMAIS_MWP2.wav`（part2；61.818 s · 96 kHz/2ch · 峰 -1.0、RMS -24.6 dBFS · 质心 10.8 kHz）。取段：只取单次挥风前段，切掉随后 thud；不整条拿去当起势。加工/组合：裁切、短 fade；若与 CA-04 同拍可仅取挥前段并降低音量。判断：现成挥击总成，但包含撞击，必须切开才能当纯起势；适合直接连贯动作参考。

### CA-04 · 攻击命中 · 普通/盾吸收/致死三态

- **主选（普通命中） · A-** — `GORESplt_Gore Designed Transient Heavy Impact Smash 01_ESM_HALG.wav`（part2；1.801 s · 96 kHz/2ch · 峰 -1.0、RMS -22.4 dBFS · 质心 5.7 kHz）。取段：原 1.801 s、活动约 0–1.05 s；普通命中只取前约 0.00–0.35/0.40 s，保留 0.02 s 初击峰。加工/组合：短 fade 收回尾巴，初击不削峰；按音量与节奏控制湿尾长度。判断：全包唯一明确以 Gore/Heavy Impact 命名的现成主选，夸张、湿、厚、暴力；需收短普通命中，不要每次都全程 1.8 s。
- **湿溅备选/叠层 · B+** — `WOODImpt_Hit Blood Spill Splat Wood Impact Light Hit Squelch Small Thump 03_ESM_TDG.wav`（part2；0.332 s · 96 kHz/2ch · 峰 -1.0、RMS -17.6 dBFS · 质心 5.9 kHz）。取段：整条约 0.332 s（活动约 0.28 s，峰值在 0.01 s）。加工/组合：可极低增益叠在 GORESplt 同起音作额外湿层；或合成普通短版，只保留一个包络。判断：名字含 Blood Spill/Splat/Squelch，是真实 gore 原料，但官方归为“Light Hit”，单用不够重，适合做湿层或轻击变体。
- **备选（血肉厚度层，不含 gore） · B+** — `FGHTImpt_4 x Punch, Body 02_344 Audio_Cinematic Fight Vol 1.wav`（part1；3.913 s · 192 kHz/2ch · 峰 -1.0、RMS -18.7 dBFS · 质心 3.6 kHz）。取段：四拳中取单拳，如约 1.15–1.52 s（峰约 −4.9 dBFS）或 0.19–0.44 s。加工/组合：低增益叠入主命中的低频/肉厚；不当第二枚主音，不每拳都放。判断：真实拳肉厚击但不血腥，可补充重量；若叠后浑浊就只留 GORESplt。
- **替代变体（完全盾吸收） · C+** — `METLImpt_METAL SWING HIT Weapon Swing To Metallic Body Impact And Resonant Tail 01_DDUMAIS_MWP2.wav`（part2；2.933 s · 96 kHz/2ch · 峰 -1.2、RMS -23.8 dBFS · 质心 7.5 kHz）。取段：原 2.933 s、活动约 0.05–1.91 s、峰约 0.42 s；取金属初击附近短窗，如约 0.30–0.75 s。加工/组合：降约 2–3 st、低通、尾部快衰成闷金属格挡；替代普通 gore，不同时叠。判断：有真实金属撞击+共振，但长尾很响需压；是没有专门盾声时的派生，不是天然闷盾，要试听。
- **替代变体（致死，更重更长） · B+** — `GORESplt_Gore Designed Transient Heavy Impact Smash 01_ESM_HALG.wav`（part2；1.801 s · 96 kHz/2ch · 峰 -1.0、RMS -22.4 dBFS · 质心 5.7 kHz）。取段：取主脉冲并保留更长的约 0.6–0.9 s 厚湿尾；在同一起音叠 WOODImpt…03。加工/组合：降约 2–3 st/略放慢，湿层低增益；只做一个更厚包络，随后让位结果音。判断：比普通命中更夸张、更湿更沉；同一主素材的明确变体，不另找第三条 gore。

### CA-08 · 攻击回程 · 很轻的回气/纸片收束

- **主选 · B** — `WINDDsgn_Wind, Rush, Whoosh, Long x5 01_344 Audio_Elemental Palette Designed Vol 1.wav`（part1；1.049 s · 96 kHz/2ch · 峰 -15.1、RMS -32.3 dBFS · 质心 5.9 kHz）。取段：取约 0.05–0.45 s 轻回气段（原 1.049 s，活动约 0.05–1.00 s）。加工/组合：高通、轻增约数 dB，前后短 fade；整次回程只一声。判断：真实轻风/回气，非现成短 whoosh，原 RMS 约 −32 dBFS；若回程本来就是 C-Move 纸滑，则只留 C-Move。
- **备选（纸片回程） · B-** — `OBJMisc_ScratchCard_CardMovement_09_InMotionAudio_ScratchCard.wav`（part3；2.590 s · 96 kHz/2ch · 峰 -1.2、RMS -41.0 dBFS · 质心 7.7 kHz）。取段：取约 0.11–0.36 s 的轻滑段。加工/组合：减增益、短 fade；只作很轻的纸片收束。判断：更贴 C 组纸卡，但与原 C-Focus/C-Move 原料相同，需防止同一动作听成多声。

### CA-09 · 攻击值上升 · 短上扬强化 tick

- **主选（取单音变调） · B-** — `UIMisc_Kalimba 3 Up_CB Sounddesign_APPlicable Sounds.wav`（part2；0.553 s · 48 kHz/2ch · 峰 -3.0、RMS -25.0 dBFS · 质心 10.4 kHz）。取段：只取首音约 0.00–0.12 s；完整素材约 0.553 s，活动含两音至 0.32 s。加工/组合：裁单音、升约 +2 st 或做轻微上扬，短 fade；递升只改音高，不叠整段。判断：卡林巴亮拨音干净，但原素材是两音组；取单音变调是派生，需听验没有下行误读。
- **备选（明亮上升前缀） · B-** — `DSGNStngr_Power Up Bright Positive Successful Light Saturation Crash Shimmer 05_ESM_AG.wav`（part2；1.525 s · 96 kHz/2ch · 峰 -1.0、RMS -23.0 dBFS · 质心 8.4 kHz）。取段：只取开头约 0.03–0.30 s 的渐亮上升（原活动 0.05–1.09 s，峰约 0.27 s）。加工/组合：低增益、短 fade，不要带入完整爆发尾。判断：更电子、更史诗的上升；可作粒子强化亮层，但容易抢戏、偏夸张。

### CA-10 · 攻击值下降 · 短下行 ping

- **主选 · A-** — `Interface Sci-Fi Ping Down.wav`（part2；0.750 s · 96 kHz/2ch · 峰 -3.4、RMS -15.9 dBFS · 质心 1.4 kHz）。取段：取约 0.00–0.42 s 含峰/衰减 + 短尾 fade（原 0.75 s，活动约 0.52 s，峰约 0.12 s）。加工/组合：适当减增益，保留自然下行走向；停时用 fade 收住。判断：现成下降 UI ping，干净好认；带科幻电子色，不是自然材质，需确保不刺耳。
- **备选（更亮更长的下行琶音尾） · B-** — `Interface Arp Reveal Down Long.wav`（part2；1.167 s · 96 kHz/2ch · 峰 -5.7、RMS -21.2 dBFS · 质心 11.0 kHz）。取段：取约 0.40–0.75 s 的下降后段或末段约 0.25–0.35 s。加工/组合：低通、减增益、短 fade。判断：有明确下行但更亮、更主动；作为音乐性更强的备选，不宜盖过主事件。

### CA-11 · 攻击次数上升 · 2–3 音上行 chime

- **主选 · A-** — `UIMisc_Kalimba 3 Up_CB Sounddesign_APPlicable Sounds.wav`（part2；0.553 s · 48 kHz/2ch · 峰 -3.0、RMS -25.0 dBFS · 质心 10.4 kHz）。取段：取约 0.00–0.32–0.35 s 的两枚上行拨音；0.32 s 后只是衰减，可短 fade。加工/组合：保留完整上行短句，裁后短 fade、轻增益；不按每个刷新叠整句。判断：实测是 A#5/F5 → C6/F6 的更高二连，名/形都贴次数上升；较亮但干净，是 A− 强候选。
- **备选（更长更亮的上行铃） · B** — `Button Arp Twinkle.wav`（part2；1.812 s · 96 kHz/2ch · 峰 -2.4、RMS -24.1 dBFS · 质心 6.3 kHz）。取段：只取最前的 2 个上行小音（约 0.05–0.28 s），不必整段 1.812 s。加工/组合：裁前两音、短 fade；完整上行短语优先留给 MS-02 升级，避免两个大音抢位。判断：D7→F7→A#7→C8 的上行音梯，但更闪更长；适合作为华丽的次数上升，非中性首选。

### CA-12 · 攻击次数下降（轻版）· 同源下行 tick

- **主选（同源派生，无新增素材） · B+** — `Interface Sci-Fi Ping Down.wav`（part2；0.750 s · 96 kHz/2ch · 峰 -3.4、RMS -15.9 dBFS · 质心 1.4 kHz）。取段：取约 0.00–0.20–0.25 s；比 CA-10 更短、更轻。加工/组合：较 CA-10 升约 +3/+4 st、减约 2–3 dB、尾更短并轻高通；只改音高/长度/响度。判断：与 CA-10 共用同源是优点：听得出相关但更轻。若听感差异不足，优先加短促轻 tick 起音或改用轻拨音尾（需另试）。
- **备选（更柔的拨音下行） · C+** — `UIMisc_Kalimba 3 Up_CB Sounddesign_APPlicable Sounds.wav`（part2；0.553 s · 48 kHz/2ch · 峰 -3.0、RMS -25.0 dBFS · 质心 10.4 kHz）。取段：取单枚高拨音并降约 2–3 st，或取第二音尾约 0.16–0.30 s。加工/组合：短 fade、低增益，做成下行的单枚柔拨。判断：比电子 ping 更暖，但需要更明显的变调派生；可能像次数回升，不如同源 ping 清楚。

### CA-14 · 状态正向投射 · 轻快正向嗖/叮咛

- **主选 · B-** — `DSGNStngr_Power Up Bright Positive Successful Light Saturation Crash Shimmer 05_ESM_AG.wav`（part2；1.525 s · 96 kHz/2ch · 峰 -1.0、RMS -23.0 dBFS · 质心 8.4 kHz）。取段：只取开头约 0.03–0.38 s 的上升段（活动 0.05–1.09 s，峰约 0.27 s；总 1.525 s）。加工/组合：裁短后 fade、压低增益、可轻高通去多余低频；做成轻快正向起亮，不带完整大爆发。判断：名字和包络都是正向能量，但完整素材更闪更史诗，不是天然中性；若听感过满，改更克制的魔法/组合层。
- **备选（更魔药/更亮的着色） · B-** — `MAGAngl_Magic Light Spell Enchantment Potion Effect Tonal Bright 03_ESM_FG2.wav`（part2；5.200 s · 96 kHz/2ch · 峰 -1.0、RMS -20.2 dBFS · 质心 7.6 kHz）。取段：只取开头约 0.05–0.35 s 至多 0.45 s 的起亮段（原 5.2 s，渐亮峰在第一秒）。加工/组合：低通或降 1–2 st、减增益、短 fade。判断：真实魔法亮色，但语境偏魔药/奇幻，比 Power Up 更不中性；只取很短前缀作正向小上色。
- **备选（最克制的组合） · C+** — `Woosh Sweep Slide Infographics Basic.wav`（part2；0.500 s · 96 kHz/2ch · 峰 -0.1、RMS -19.6 dBFS · 质心 3.7 kHz）。取段：短滑取约 0.03–0.15 s 轻 puff；极轻叠 Kalimba 3 Up 首音约 0–0.10 s。加工/组合：puff 减增益/高通，拨音压到背景，同一包络；正向感靠亮拨音不靠大 rise。判断：更中性的自制短嗖+轻叮；但语义依赖组合、工作量比现成魔法高，是 C 级备选。

### CA-17 · 状态回流吸收 · 短渐强吸入/反向

- **主选（反向同源派生） · C+** — `DSGNStngr_Power Up Bright Positive Successful Light Saturation Crash Shimmer 05_ESM_AG.wav`（part2；1.525 s · 96 kHz/2ch · 峰 -1.0、RMS -23.0 dBFS · 质心 8.4 kHz）。取段：取 CA-14 的衰减尾约 0.38–1.05 s，反向成渐强上行的吸入；或整条反向后裁约 0.25–0.40 s。加工/组合：反向 + 头尾 fade，末尾短收；低增益，不让反向尾变成第二次爆发。判断：没有现成吸收/回流声，这是明显工艺派生；反向可能带来奇怪的时间反转质感，必须听验。
- **备选（反向魔药尾） · C+** — `MAGAngl_Magic Light Spell Enchantment Potion Effect Tonal Bright 03_ESM_FG2.wav`（part2；5.200 s · 96 kHz/2ch · 峰 -1.0、RMS -20.2 dBFS · 质心 7.6 kHz）。取段：取约 0.55–1.10 s 的上升尾/余辉，反向并裁到约 0.25–0.40 s。加工/组合：反向成吸溜渐强、头尾 fade，低通/低增益。判断：更奇幻但回吸感可能更明显；同样非现成，需试听确认不拖尾。

### CA-18 · 状态施加 / 层数增加 · 很短的施加 pop

- **主选 · B+** — `Interface Pop High Short.wav`（part2；0.646 s · 96 kHz/2ch · 峰 -0.7、RMS -22.4 dBFS · 质心 2.5 kHz）。取段：取约 0.01–0.11 s 主脉冲（原 0.646 s，活动约 0.10 s，峰约 0.01 s）。加工/组合：减约 8–10 dB，短 fade；正面轻亮，负面低通/降约 1–2 st；同拍每层只一枚。判断：干净高短 pop，非常短、不拖；是通用 UI 原料，需要靠音高/亮度区分正负，不是现成状态专属。
- **备选（更干、更实体） · B-** — `MUSCInst_KeyPress64_InMotionAudio_Saxophone.wav`（part3；0.459 s · 96 kHz/2ch · 峰 -0.3、RMS -28.0 dBFS · 质心 4.0 kHz）。取段：只取首击约 0.03–0.08 s。加工/组合：短 fade、低增益；可与主 pop 跨类型但不叠成双主音。判断：机械压印感更实体、更暗，可能适合偏物理的施加；比 pop 少正向亮色。

### CA-19 + CA-20 · 状态减少 / 归零 · 同源由轻到明显的短收束

- **主选（同源派生） · C+** — `Interface Pop High Short.wav`（part2；0.646 s · 96 kHz/2ch · 峰 -0.7、RMS -22.4 dBFS · 质心 2.5 kHz）。取段：从 CA-18 原料只取极短主段：CA-19 约 0.08 s，CA-20 约 0.12–0.15 s。加工/组合：CA-19 降约 4–5 st、轻低通；CA-20 降约 7–8 st、略长并更明显收束；都短 fade、低增益，仍各一枚。判断：没有现成的减少/归零系列，全靠与施加 pop 同源变调；优点是系列一致，缺点是仍像 pop，需要试听辨轻退→归零。
- **备选（轻消退 tick） · C+** — `Interface Sci-Fi Ping Down.wav`（part2；0.750 s · 96 kHz/2ch · 峰 -3.4、RMS -15.9 dBFS · 质心 1.4 kHz）。取段：只取约 0.00–0.20 s 单枚下行，必要时比 CA-10 高约 +3 st。加工/组合：低通/低增益、短 fade，做成很轻的消退。判断：比同源 pop 更像“掉了”，但会和攻击值下降接近，只能作为备选且避免与 CA 事件同拍叠。

### CA-23 · 回血 · 暖亮但收敛的上行治愈

- **主选 · B-** — `MAGAngl_Magic Light Spell Enchantment Potion Effect Tonal Bright 03_ESM_FG2.wav`（part2；5.200 s · 96 kHz/2ch · 峰 -1.0、RMS -20.2 dBFS · 质心 7.6 kHz）。取段：取暖亮上行至峰约 0.25–1.15 s（原 5.2 s，活动约 0–2.14 s，峰在第一秒附近）。加工/组合：裁段并 fade 自然尾；降约 1–2 st、适度低通、低增益，让魔法亮色变暖变中性且不抢戏。判断：能量渐亮上行+魔法名，有治愈/药水语义；但原始高质心、极亮、夸张魔法，必须收敛。连续回血请合成一条包络，不逐次满音量。
- **备选（更短更暖的拨音） · B** — `UIMisc_Kalimba 3 Up_CB Sounddesign_APPlicable Sounds.wav`（part2；0.553 s · 48 kHz/2ch · 峰 -3.0、RMS -25.0 dBFS · 质心 10.4 kHz）。取段：取完整两枚上行拨音约 0.00–0.35 s，或裁掉过多亮尾。加工/组合：降约 1 st、低增益，可叠极短柔和空气/短混响使更暖。判断：更干净更克制，但只是上行拨音、治愈语义靠语境；且与 CA-11 同源，同拍不能同时满音量。
- **备选（轻快乐句原料） · B-** — `Interface Plucks Happy.wav`（part2；0.853 s · 96 kHz/2ch · 峰 -3.3、RMS -21.4 dBFS · 质心 5.3 kHz）。取段：取前约 0.05–0.32 s 的柔和上行拨音群（原 0.853 s，活动约 0.51 s）。加工/组合：裁短、降增益、轻 fade。判断：名称正向、音色轻巧，可能比魔法更中性；需试听确认是否过于跳脱/像奖励而非回血。

### CA-24 · HP 归零 · 条件尾巴，不强制独立音

- **主选（CA-06 致死变体尾段） · C+** — `GORESplt_Gore Designed Transient Heavy Impact Smash 01_ESM_HALG.wav`（part2；1.801 s · 96 kHz/2ch · 峰 -1.0、RMS -22.4 dBFS · 质心 5.7 kHz）。取段：沿用 CA-06 较长的厚湿尾约 0.40 s 之后，延展至约 0.7–0.9 s 再短 fade。加工/组合：不另起新音；仅保留/延长致死命中的残余低频与湿尾并软收。RS-01 同拍接管则取消本条。判断：HP 归零是战斗后果的尾，不是新资源；用致死尾最连贯且避免多一枚主音。条件派生，不保证独立可辨。
- **备选（轻下坠提示层） · C** — `Interface Sci-Fi Ping Down.wav`（part2；0.750 s · 96 kHz/2ch · 峰 -3.4、RMS -15.9 dBFS · 质心 1.4 kHz）。取段：取约 0.12–0.30 s 下降尾；可降约 2 st 并压到极轻。加工/组合：极轻叠在致死尾下作下坠提示；或 DSGNBass…Fast16 末约 0.2 s 低频层；RS-01 接管则均取消。判断：在无 RS-01 接管的场景给方向，但容易变多余/电子；不是必需，也不应与 RS-01 同播。

### CA-25 · 首次低血提示 · 可选，建议省

- **建议省略；若必须占位 · C-** — `Deny Muted.wav`（part2；0.799 s · 96 kHz/2ch · 峰 -5.5、RMS -14.9 dBFS · 质心 0.7 kHz）。取段：取最开头约 0.00–0.12 s 低闷脉冲并重裁短。加工/组合：极短低通 soft thump、低增益，只一拍；不循环、不做真实心跳，不新增独立资源。判断：没有找到专门心跳/低血提示；Deny 原料易与拒绝声混淆，因此首选是不做。若要更独立，只能另找或专门设计。

## 商店成交与扩容（3 条）

### SH-06 · 买入成交 · 轻快硬币主音

- **主选 · B+** — `Ting Coins.wav`（part2；1.104 s · 96 kHz/2ch · 峰 -6.8、RMS -29.2 dBFS · 质心 10.6 kHz）。取段：取约 0.07–0.55 s 清亮硬币衰减段（原 1.104 s，活动约 0.07–0.59 s，峰约 0.11 s）。加工/组合：保留自然短尾并 fade，可减约 1–2 dB；一单一次，不随金额重复。判断：干净硬币 ting，上行亮色明快；缺收银机/筹码质感，是 B+ 而非完美成交声。同拍 B-Confirm 仍保留。
- **备选（更轻快硬币翻动） · B-** — `Foley Coin Flip Single Fast.wav`（part2；0.938 s · 96 kHz/2ch · 峰 -3.1、RMS -32.4 dBFS · 质心 6.9 kHz）。取段：取首个翻动约 0.00–0.30 s。加工/组合：短 fade、轻低增益，必要时降约 1 st。判断：更像单枚硬币翻动而非成交奖励，力度/timbral 都较轻；可给低金额/更克制感。

### SH-12 · 卖出成交 · 较小、较闷的回款动响

- **主选 · B-** — `Foley Coin Flip Single Fast.wav`（part2；0.938 s · 96 kHz/2ch · 峰 -3.1、RMS -32.4 dBFS · 质心 6.9 kHz）。取段：只取首个动作约 0.00–0.25/0.30 s；切掉约 0.61–0.73 s 的后续微尾。加工/组合：短 fade、减约 2–3 dB，降约 2–3 st；做得比 SH-06 更短更低更轻，像回款而非另一枚亮币。判断：真实硬币翻动，有回收入感但需明显整形；原声有多个事件，切不干净会像又买了一单。
- **备选（同源低回落） · C+** — `Ting Coins.wav`（part2；1.104 s · 96 kHz/2ch · 峰 -6.8、RMS -29.2 dBFS · 质心 10.6 kHz）。取段：取清亮上行的尾段或弱衰减段，裁到约 0.20 s。加工/组合：降约 3–4 st、低增益、尾更快，呈弱回落而非上扬。判断：若 SH-06 已用同币声，容易听成同一个动作；仅作不增加素材时的备选。

### SH-23 · 扩容空槽出现 · 轻快纸包 pop 群

- **主选（组合派生） · C+** — `Interface Pop High Short.wav`（part2；0.646 s · 96 kHz/2ch · 峰 -0.7、RMS -22.4 dBFS · 质心 2.5 kHz）。取段：主 pop 取 0.01–0.11 s；每枚新槽错峰约 60–90 ms，逐枚升约 +2/+4 st。加工/组合：减约 10 dB，整组一包络；极轻叠 PAPRHndl…12 的软纸尾或 Kalimba 3 Up 高拨音约 0.14–0.30 s 作肯定。判断：没有现成群出的纸包/空槽声，必须同步错峰合成；用最干净的 pop 组合最中性，工作量与混音需练。
- **备选（魔法生成原料） · C+** — `GAMEMisc_Magic Creation 23_CB Sounddesign_APPlicable Sounds.wav`（part2；3.186 s · 48 kHz/2ch · 峰 -3.0、RMS -26.8 dBFS · 质心 5.8 kHz）。取段：取约 0.22–1.05 s 的起音→渐增→峰→收尾（原 3.186 s，主能量约 0.38–1.05 s 峰约 0.64 s）。加工/组合：裁自然尾、降增益，视需要降调/低通收敛魔法味。判断：有生成/出现感且包络完整，但魔法音色不中性、偏奇幻；若只出现一次可作备选，不如组合精准。

## 结算与奖励（5 条）

### MS-01 · XP 进度填充 · 柔和成长底噪/丝滑上行刻度

- **唯一接近的原料（缺口，需重加工） · C** — `Readout Thin Long.wav`（part2；4.375 s · 96 kHz/2ch · 峰 -3.3、RMS -24.3 dBFS · 质心 11.1 kHz）。取段：不要整条 4.375 s 直接播；试取约 0.1–3.0 s 一段，或交叉淡化小块做分段上行底。加工/组合：强低通去掉极亮电子边缘、可降调、增益大幅压低，并按填充时长做 fade；严格限频，给升级让位。判断：最明显的缺口：实测几乎全程持续、质心约 11 kHz、偏薄偏电子，不是柔和成长底。仅作为可加工的候选原料；若听感不成立，应定向制作或另找，不要硬当成品。
- **备选（仅极轻闪亮层） · C-** — `MAGShim_Shimmer Loop Small Bell Metal Taps_ESM_SGA3.wav`（part2；44.498 s · 96 kHz/2ch · 峰 -1.0、RMS -21.3 dBFS · 质心 25.7 kHz）。取段：从 44.5 s loop 中挑一小段持续金属细闪。加工/组合：强低通、极低增益，只做极轻 shimmery 纹理；不当 XP 主底。判断：高亮金属闪烁太长且偏亮，不能单独完成柔和 XP；是纹理原料，不解决主缺口。

### MS-02 · 升级 · 2–3 音上行明亮 chime

- **主选 · A-** — `Button Arp Twinkle.wav`（part2；1.812 s · 96 kHz/2ch · 峰 -2.4、RMS -24.1 dBFS · 质心 6.3 kHz）。取段：取约 0.00–0.80/0.85 s 的上行小音组 + 自然余音（原 1.812 s，活动约 1.05 s）。加工/组合：裁后短 fade、略减增益；一次只给最高级版，多级可短促递升，不叠完整和弦。判断：实测有 D7→F7→A#7→C8 的逐级上行亮铃和余音，是升级的强候选；较闪，但语义清晰、干净。
- **备选（更暖更短/更克制） · B+** — `UIMisc_Kalimba 3 Up_CB Sounddesign_APPlicable Sounds.wav`（part2；0.553 s · 48 kHz/2ch · 峰 -3.0、RMS -25.0 dBFS · 质心 10.4 kHz）。取段：取约 0.00–0.35–0.45 s 的完整两音上行，不必等完整混响尾。加工/组合：保留双拨音、尾短 fade，适度减增益；多级可递升 1–2 次。判断：比重合成更柔和、更中性，但只有两枚拨音、亮度/层级感不如 Button Arp；同拍不与 CA-11 同素材叠。

### MS-03 · 进度填满收束 · 很轻的“满了”尾

- **主选（升级素材尾段派生） · C+** — `Button Arp Twinkle.wav`（part2；1.812 s · 96 kHz/2ch · 峰 -2.4、RMS -24.1 dBFS · 质心 6.3 kHz）。取段：只取最高音余韵的短尾约 0.42–0.70 s，或从 0.40 s 附近短收。加工/组合：低音量、短 fade；与 MS-01 的尾部衔接，不重新起完整上行旋律。判断：和 MS-02 同源让奖励语言统一；需听验不会像第二遍升级。阈值拍不另起两枚完整音。
- **备选（单枚柔拨收束） · C+** — `UIMisc_Kalimba 3 Up_CB Sounddesign_APPlicable Sounds.wav`（part2；0.553 s · 48 kHz/2ch · 峰 -3.0、RMS -25.0 dBFS · 质心 10.4 kHz）。取段：取最后最高拨音衰减约 0.20–0.35 s，或取完整组极低音量尾。加工/组合：低通/减增益、短 fade。判断：更柔更暖，但可能只像普通拨音；作为不喜亮铃时的备选。

### MS-04 · 卡包选项出现 · 轻快纸包 pop 群

- **主选（组合派生） · C+** — `Interface Pop High Short.wav`（part2；0.646 s · 96 kHz/2ch · 峰 -0.7、RMS -22.4 dBFS · 质心 2.5 kHz）。取段：每枚取 0.01–0.11 s；按包/选项数少错峰约 60–90 ms，逐枚 +2/+4 st。加工/组合：减约 10–12 dB，整组一包络；可极轻叠 PAPRHndl…12 软纸尾或 A4 轻纸提亮“纸包”感。判断：没有现成群弹出，用干净 pop 群可做出不幼稚的中性出现声；必须控量避免像气泡/通知轰炸。
- **备选（更轻巧的拨音群） · B-** — `Interface Plucks Happy.wav`（part2；0.853 s · 96 kHz/2ch · 峰 -3.3、RMS -21.4 dBFS · 质心 5.3 kHz）。取段：取前约 0.05–0.32 s 的几枚轻拨音，可逐步升调。加工/组合：裁短、减增益、短 fade；如作为选项出现，只给一小簇不是整首。判断：更活泼、更有机，但偏奖励/游戏化，可能不够中性；也容易与 MS-02 混。
- **备选（魔法小生成） · C+** — `GAMEMisc_Magic Creation 23_CB Sounddesign_APPlicable Sounds.wav`（part2；3.186 s · 48 kHz/2ch · 峰 -3.0、RMS -26.8 dBFS · 质心 5.8 kHz）。取段：取约 0.38–1.05 s 主能量，尾自然收或短 fade。加工/组合：减增益、可低通/降调，使生成感收敛为轻 pop-growth。判断：有出现感但太魔法/奇幻，团队若接受“卡包=魔法生成”可作角色色，否则不要。

### MS-06 · 选包 / 开封揭晓起音 · 短促拆包/撕纸

- **主选 · A-** — `OBJTape_VelcroRip29_InMotionAudio_Velcro.wav`（part3；0.406 s · 96 kHz/2ch · 峰 -0.3、RMS -21.6 dBFS · 质心 9.2 kHz）。取段：取约 0.12–0.30 s 含主撕拉（活动约 0.15–0.26 s，峰约 0.22 s；原 0.406 s）。加工/组合：减约 6–9 dB，短 fade 成快拆封口；本身够响，不需要加增益。判断：极短清晰的 Velcro 撕拉，像快拆封，干净利落，和 SH-06 成交货币音明显区分；需听验是否更像布带而非纸包。
- **备选（真实纸包） · B** — `MAGMisc_Wrapping Paper, Opening Present 1_344 Audio_Christmas.wav`（part1；5.618 s · 96 kHz/1ch · 峰 -18.2、RMS -47.8 dBFS · 质心 8.0 kHz）。取段：从 5.62 s 里选撕纸簇：约 0.98–1.44 s（0.46 s）或更短 0.38–0.48 s；别整段用。加工/组合：原音很轻（peak 约 −18 dBFS）需加增益/压缩并 fade，选一簇作一次起音。判断：真正拆包装纸，语义更贴；但很轻、偏节日、要挑干净段，中性感可能比 Velcro 更像纸包。

## 战斗结果（1 条）

### RS-01 · 结果结局总成 · 按胜负二选一短乐句

- **胜利分支 · 主选 · A-** — `Game Entry Happy Short.wav`（part2；0.875 s · 96 kHz/2ch · 峰 -4.2、RMS -24.0 dBFS · 质心 2.7 kHz）。取段：取约 0.00–0.30 s 乐句 + 自然余尾到约 0.45–0.50 s（原 0.875 s，活动约 0.30 s，峰约 0.01 s）。加工/组合：保留自然余音短 fade、适度增益；一次战斗只播一次，不与失败分支同播。判断：明亮上扬的短乐句，干净直接对应胜者；比大 fanfare 克制，适合临时结果总成。
- **胜利分支 · 备选（更铃音/更短） · B+** — `Button Arp Twinkle.wav`（part2；1.812 s · 96 kHz/2ch · 峰 -2.4、RMS -24.1 dBFS · 质心 6.3 kHz）。取段：取 0–0.80 s 上行铃音组。加工/组合：减增益、裁尾 fade；如 MS-02 同拍/紧邻升级也响，二者只保留一个主导。判断：清楚上扬“赢了”的听感，但和升级共用同一素材，结果角色独立性较弱，是备选。
- **失败分支 · 主选 · A-** — `Interface Arp Reveal Down Long.wav`（part2；1.167 s · 96 kHz/2ch · 峰 -5.7、RMS -21.2 dBFS · 质心 11.0 kHz）。取段：取约 0.00–0.70 s 活动部 + 短尾 fade（原 1.167 s，活动约 0.69 s，峰约 0.47 s）。加工/组合：如偏亮可低通约 10 kHz 或降约 1 st；适度增益，短 fade，避免刺耳与拖沓。判断：实测质心随能量大幅下降，是高到低的短下行琶音，形状直接对应失败且不噪；作为“输”音是 A− 候选。
- **失败分支 · 备选（更自制更柔） · C+** — `UIMisc_Kalimba 3 Up_CB Sounddesign_APPlicable Sounds.wav`（part2；0.553 s · 48 kHz/2ch · 峰 -3.0、RMS -25.0 dBFS · 质心 10.4 kHz）。取段：将上行组反向或改下行音高，裁到约 0.30–0.45 s。加工/组合：反向/降调 + 短 fade、低增益，做成短而柔的下降拨音。判断：更暖不电子，但反向/降调是工艺派生且可能只像“次回上升失败”；不优先。

## 暂停菜单（2 条）

### PA-06 · 确认退出应用 · 下坠终结但可听完

- **主选 · B+** — `DSGNBass_Bass Drop & Downer Fast 12_344 Audio_Bass Drops & Downers Vol 2.wav`（part1；2.637 s · 192 kHz/2ch · 峰 -1.1、RMS -20.9 dBFS · 质心 0.6 kHz）。取段：只取约 0.00–0.60 s（原 2.637 s，活动约 0–2.09 s，峰在 0.01 s 附近）。加工/组合：做成指数 fade 约 0.25→0.60 s、减约 6–10 dB，可高通切过深 sub；在退出前听完，不长播。判断：开头即强低频下坠，有明确终结/落地；重低音易轰头，必须配平试听，原素材 RMS 不低且峰值近 0 dBFS。
- **备选（更轻更电子） · B** — `Interface Sci-Fi Ping Down.wav`（part2；0.750 s · 96 kHz/2ch · 峰 -3.4、RMS -15.9 dBFS · 质心 1.4 kHz）。取段：取主段约 0.00–0.45–0.50 s，可降到 −4/−5 st。加工/组合：降调、低通、减增益、短 fade，做更轻的电子下行确认。判断：更克制不轰，但电子且与 CA-10 同源；必须改到明显更低更厚，否则像数值下降而非退出。

### PA-09 · 确认放弃本局 · 破坏性下坠/落底

- **主选 · A-** — `DSGNBass_Bass Drop & Downer Fast 16_344 Audio_Bass Drops & Downers.wav`（part1；2.125 s · 192 kHz/2ch · 峰 -4.9、RMS -11.7 dBFS · 质心 0.7 kHz）。取段：取约 0.25–1.55 s 的渐强下坠 + 1.34 s 附近峰后收束（原 2.125 s，活动约 0.11–1.80 s）。加工/组合：起音前约 30–50 ms 预淡入，约 1.45–1.60 s fade，减约 6–8 dB；保留主频一路下潜到落底的能量。判断：渐强低频下潜、峰后衰，很有“放弃本局、往下沉”的破坏性；但重 BASS 体积大，快确认按钮要控制不要轰。
- **备选（更长、更暗） · B** — `DSGNBass_Tone Downer (Reverb)_344 Audio_Bass Drops and Downers Vol 3.wav`（part1；5.845 s · 192 kHz/2ch · 峰 -2.0、RMS -14.9 dBFS · 质心 0.9 kHz）。取段：从约 0.15–0.90 s 选一段低音下坠，裁短并 fade（原 5.845 s，活动约 0.1–4.42 s，峰约 1.3 s）。加工/组合：低通、减增益、前后淡入淡出；混响尾切短避免拖到下一屏。判断：更长更低沉、带混响，破坏感够但易拖沓；作为没有 Fast16 合适变体时的备选。

## 图鉴（2 条）

### CP-01 · 打开图鉴 · 打开书/翻起页簇

- **主选 · B-** — `PAPRMisc_Antique Books Flicking Through Pages 11_344 Audio_Antiques - Books.wav`（part1；1.878 s · 96 kHz/2ch · 峰 -17.4、RMS -43.8 dBFS · 质心 4.6 kHz）。取段：取最前两枚轻翻页约 0.24–0.44 s、0.54–0.81 s，选一枚干净翻起簇（原 1.88 s）。加工/组合：原音很轻（峰约 −17.4、RMS 约 −43.8 dBFS），需加增益/轻度压缩并 fade；先听是否有老纸噪声。判断：直接的书页翻动原料、开头就有两枚短翻，适合打开图鉴；但很轻且偏古董书，清洁现代感需验证。
- **备选（更长、更像整段翻书） · B-** — `PAPRMisc_Antique Books Slow Page Turns 6_344 Audio_Antiques - Books.wav`（part1；13.750 s · 96 kHz/2ch · 峰 -21.9、RMS -50.3 dBFS · 质心 11.5 kHz）。取段：原 13.75 s 很多轻事件；先试开头约 0.32–1.06 s 的翻起簇，再挑一次干净翻页。加工/组合：大幅增益、可能轻压缩限幅并 fade；检查底噪。判断：更长、更多轻翻页，名字贴慢翻书；但极轻且事件碎，工艺比 Flicking 11 重，先试听确认可用。
- **备选（无关书名的中性纸页） · B-** — `A4 Printing Paper Rattle Page Turn Tail.wav`（part2；1.280 s · 96 kHz/2ch · 峰 -10.5、RMS -41.6 dBFS · 质心 2.7 kHz）。取段：取约 0.04–0.45 s 的翻起/轻尾。加工/组合：加增益、短 fade；必要时降调一点使不尖。判断：现代干净复印纸感，可能比古董书更中性，但少了“打开一本旧图鉴”的实体档案气质。

### CP-02 · 关闭图鉴 · 单次柔和合页

- **主选 · B-** — `Encyclopedia Glossy Page Turn Muted.wav`（part2；0.549 s · 96 kHz/2ch · 峰 -19.4、RMS -42.6 dBFS · 质心 3.5 kHz）。取段：取约 0.00–0.35 s 的单次合页/翻页（原 0.549 s，活动约 0.31 s，峰约 0.19 s）。加工/组合：原峰约 −21.3 dBFS，需提增益至约 −8 dBFS 左右、尾短 fade；可降约 1 st/轻低通更闭合，避免破音。判断：明亮度中等且标为 Muted 的厚书页合上，适合作为关闭收束；原素材很轻，增益后可能底噪/摩擦变明显，要检。
- **备选（反向轻纸尾） · C+** — `A4 Printing Paper Rattle Page Turn Tail.wav`（part2；1.280 s · 96 kHz/2ch · 峰 -10.5、RMS -41.6 dBFS · 质心 2.7 kHz）。取段：取约 0.04–0.24 s 轻尾并反向，裁至约 0.18–0.25 s。加工/组合：反向 + 短 fade、低增益；作为更中性的“合上”符号。判断：不是真正厚书合页，只是反向纸声；若 Encyclopedia 的旧书味或噪声不合适，可用此更干净备选。

## 世界转场（3 条）

### TR-01 · 离店上抬总成 · 需明显加工，无直接现成片

- **主选（反向低扫原料，明显派生） · C+** — `Cartoon Transition Bass Down.wav`（part2；3.500 s · 96 kHz/2ch · 峰 -3.0、RMS -20.0 dBFS · 质心 2.4 kHz）。取段：取原向约 0.25–1.65 s 的持续下扫段，反成约 1.4 s 上抬；可再裁短到约 0.8–1.2 s。加工/组合：反向 + 头尾 fade、低通柔化、减增益去卡通味；末尾可轻叠 A4 纸尾作上抬到位的接力。判断：唯一较接近的上升素材是下行 bass 反向，卡通/电子风险最大；作为 C+ 原料，必须人耳试听，若不够中性宁可定制。
- **备选（仅取 riser，不要冲击） · C+** — `Impact Cut Sweep.wav`（part2；2.792 s · 96 kHz/2ch · 峰 -1.2、RMS -19.2 dBFS · 质心 2.7 kHz）。取段：只取约 0.43–1.02 s 的渐强 riser，在 1.07 s 大冲击前截断 fade。加工/组合：裁掉 impact 及重尾，增加益/高通? 低增益；只能做上抬渐强层，不完整总成。判断：现成渐强扫频更“大片”，但能量形状直接上扬；要严格切掉 hit 才能做上升，气质偏戏剧不中性。
- **备选（更亮的起势 + 纸尾） · B-** — `DSGNStngr_Power Up Bright Positive Successful Light Saturation Crash Shimmer 05_ESM_AG.wav`（part2；1.525 s · 96 kHz/2ch · 峰 -1.0、RMS -23.0 dBFS · 质心 8.4 kHz）。取段：取约 0.03–0.32 s 上升前缀，末尾接 A4 Printing Paper Rattle Page Turn Tail 的轻纸尾。加工/组合：低通/降增益使不刺，裁前缀 fade，纸尾很轻作到达；组合成一个总成。判断：原素材是能量上升而非位置移动，语义部分靠纸尾补；可能偏闪亮，是可用但不够像空间上抬的备选。

### TR-04 · 开战入场总成 · riser→impact/大落位

- **主选 · B+** — `Impact Cut Sweep.wav`（part2；2.792 s · 96 kHz/2ch · 峰 -1.2、RMS -19.2 dBFS · 质心 2.7 kHz）。取段：取约 0.40–1.46 s 的整个 riser→1.07 s 峰→衰减尾（原 2.792 s，活动约 0.43–1.46 s）。加工/组合：保留形态，整体/前段适当降增益、尾短 fade；可极轻叠 Tarot deck 约 4.29–4.68 s 或自动洗牌的衰减段作纸群合拢层，整组一包络。判断：现成的强渐强到重击完整总成，形状极贴开战入场；但原本像大片/史诗风，不够干净中性，需听验并压低前段。按钮 B-Confirm 仍按 v6 保留、用混音分层。
- **备选（拆开做更克制的开战） · C+** — `Cartoon Transition Bass Down.wav`（part2；3.500 s · 96 kHz/2ch · 峰 -3.0、RMS -20.0 dBFS · 质心 2.4 kHz）。取段：反向段取约 0.25–1.55 s 成上抬，叠 Tarot deck 单张/短洗牌 paper flourish 和一次软 impact 尾。加工/组合：反向 + 纸层 + 轻落，整组一包络；需多个源合成，不如 Impact Cut Sweep 直接。判断：更去史诗但非常依赖工艺，主音色仍偏卡通电子；仅是替代设计方向。

### TR-07 · 返店下降总成 · 下行带落稳

- **主选 · B-** — `Cartoon Transition Bass Down.wav`（part2；3.500 s · 96 kHz/2ch · 峰 -3.0、RMS -20.0 dBFS · 质心 2.4 kHz）。取段：取原向约 0.27–1.35 s（原 3.5 s，活动约 0.27–3.11 s；主频约 0.54 s 的 529 Hz 降到 1.6 s 的 238 Hz）。加工/组合：裁短、尾自然/短 fade、低通柔化、减约 2–3 dB；尾可极轻叠 FOLYClth SinglePats04 或 A4 纸尾作落稳。判断：名字和包络都是下行，落稳方向可用；但偏卡通电子，不保证中性，必须听验。整体比 TR-01 少一步反向。
- **备选（更低沉但可能拖沓） · B-** — `DSGNBass_Tone Downer (Reverb)_344 Audio_Bass Drops and Downers Vol 3.wav`（part1；5.845 s · 192 kHz/2ch · 峰 -2.0、RMS -14.9 dBFS · 质心 0.9 kHz）。取段：从约 0.15–1.10 s 选前段下行低音，尾切短到约 0.8–1.0 s（原 5.845 s）。加工/组合：低通、减增益、头尾 fade；保留下降主频，尾可叠纸落。判断：更重更低、更长，用作空间下降可能忽然变暗变沉，不一定适合返店；作为调性更暗的备选。

## 账号（1 条）

### NT-02 · 注册失败 · 短柔和下行否定 tick

- **主选（同族下行 ping 派生） · C+** — `Interface Sci-Fi Ping Down.wav`（part2；0.750 s · 96 kHz/2ch · 峰 -3.4、RMS -15.9 dBFS · 质心 1.4 kHz）。取段：取约 0.00–0.22–0.28 s，较 CA-10 更短；原型只作原料。加工/组合：比 CA-10 升约 +2 st、减约 3 dB、低通更软更轻；或取 Arp Reveal Down 的柔尾约 0.25 s；必须与 CA-10 音色区分。判断：没有现成注册失败专用音；最接近是 UI ping 家族。要像“不行，再试一次”而不是攻击值下降：更高更轻更短更软，靠试听确认。
- **备选（短电子 beep 原料） · C+** — `BEEPMed_Thermometer_Beep11_InMotionAudio_MedicalThermometer.wav`（part3；0.239 s · 96 kHz/2ch · 峰 -16.6、RMS -28.8 dBFS · 质心 4.5 kHz）。取段：取单次约 0.0–0.18 s beep（原 0.239 s，活动约 0.18 s，峰约 −16.6 dBFS）。加工/组合：降调/低通、减增益、短 fade；可做成两声很轻的下行否则会像医疗仪器报警。判断：原声是体温计 beep，偏电子医疗且很轻；要加工成柔和否定，不是天然贴合，只作备选原料。

## 附：建议的第一轮试听顺序

1. **先验证血腥主攻与反差**：`GORESplt…01`（普攻短版/致死长版）→ `WOODImpt…03`（湿层）→ `METLImpt…01`（盾派生）；同时听 `METLFric…14` 起势和 `WINDDsgn…01` 回气，确认整套攻击有暴力核心但不拖。
2. **再验证干净中性的核心 UI/纸卡**：B-Confirm、B-Deny、C-Flip、C-Tap、C-Move、M-Open；特别听 `Foley Coin Flip Single Fast` 与 `Ting Coins` 能否区分买卖、`Interface Pop High Short` 是否过亮、`A4…Tail` 是否像纸噪声。
3. **最后攻缺口/工艺项**：MS-01 `Readout Thin Long` 强加工是否成立；TR-01 反向 `Cartoon Transition Bass Down`、TR-07 原向是否偏卡通；`DSGNBass…Fast12/Fast16` 是否过轰；CA-17 反向尾是否自然。若这些听感不成立，建议直接列入“需定制/另找”，而不是硬用 A 级标签掩盖。

> 下一步由人耳定夺后，再把通过项落到具体音效资源/路由与混音；本清单不修改代码、不接入 SfxCatalog、不创建或重写原始 v6 清单。
