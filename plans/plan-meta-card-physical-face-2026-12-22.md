# Meta 卡片：改用真实实体卡变体（2026-12-22）

> Status: implemented
> Evidence: 3c7c84b7 (physical meta card face via MetaCardFaceView and PhysicalCardParent slots)
> Note: Play Mode not run for that slice.

- 原状态：已实施；EditMode 验证 2026-12-22；未跑 Play Mode。
- 来源：用户 2026-12-22 指出「meta卡片样式和真正物理卡片还是有差别，有办法更靠近吗」，随后授权「修改代码」。
- 目标：结算里 6 张升级卡 + 13 张固定解锁（8 套图标）的翻面，视觉上应像真正的实体卡，而不是另画的一套平面面板。

## 决定

不再维护 `MetaCardFace` 的 Runtime 拼装布局：直接把 `Assets/Prefabs/UXPrototype/PhysicalCardParent.prefab` 做成 Prefab Variant，复用真实卡面的 9-slice 米色纸面、圆角遮罩、投影、TMP 层级与排版；meta 只负责替换文案与方形卡图。

- 旧 `Assets/Scripts/UXPrototype/MetaCardFace.cs` 已删除。
- 新 `Assets/Prefabs/UXPrototype/MetaCardParent.prefab`（Variant，源 = `PhysicalCardParent`）：移除根 `CardPhysObjScript` / `BoxCollider2D`，移除子件 `PhysicalCard` 上的 `Shaker`；保留实体卡视觉层级。
- Face/Text 颜色用 owner 调色板（`PaletteTint` 的 OwnerCard/OwnerText + 序列化颜色），分隔线 alpha 0.65；`AttackPrint` 关闭；`CardRarity` 复用为右上小字 Caption；`CardDesc` 为 `> ...` 斜体效果文案；`CardName` 为粗体名称。
- 新 `Assets/Scripts/UXPrototype/MetaCardFaceView.cs`：`LoadArt(key)` 从 `Resources/Sprites/MetaCardArt/` 读取；`Apply(displayName, caption, effectText, artSprite)` 只替换文本/卡图；`MeasureFaceWorldSize()` 仍由 `faceRenderer.bounds` 报告碰撞尺寸。prefab 原生作者尺寸 2.56×3.68，settle `restScale = 1.5/0.8 = 1.875` 后实际 4.80×6.90，与普通放大到 1.5 的实体卡一致。
- `ShopSettleMode.SpawnTile` / `SpawnMetaTile` / `ShopSettleMode.UnlockReveal.SpawnFixedUnlockTile` 改为实例化 `ux.metaCardPrefab` + 调 `MetaCardFaceView.Apply`；保留 tile wrapper/collider/back/翻转缩放契约。`ShopUXManager.metaCardPrefab` 已在 GameScene 接线。
- 移除不再使用的 `MetaFixedUnlockCatalog.IconResourceRoot`（旧 `FixedUnlockIcons` 运行时路径）；旧图标 PNG 留作来源素材，不参与运行时加载。

## 卡图

- `Assets/Resources/Sprites/MetaCardArt/` 14 张 480×480、PPU 100、Single/FullRect、alphaIsTransparency、Clamp/Bilinear：6 升级 + 8 唯一固定解锁图标（13 张固定解锁卡复用 8 套）。
- `MetaCardArt/xp_gain.png` 与 `xp.png` 字节相同。每张是在 `Midnight` #121824 画布上排版好的白色图标，直接贴到实体卡方形 art 区；旧的透明 `MetaIcons/`、`FixedUnlockIcons/` 和 `MetaCardArtWindow.png` 作为源素材保留。
- 导入器关键点：PNG 默认导入成 Default/Texture2D 会导致 `Resources.Load<Sprite>` 返回 null；必须显式设置 `TextureImporter` 为 Sprite/Single 且 PPU 100（同一轮已重导并测试）。

## 验证

- `MetaCardFaceTests` 8/8：Prefab 是 PhysicalCardParent Variant、无 CardPhysObjScript/BoxCollider2D/Shaker；owner 配色、TMP 字体/对齐/换行、Apply 文案绑定与失败不污染、尺寸/图标在 face 内、14 张资源导入。
- 11 个相关 EditMode 测试类 136/136 通过：ShopSettleModeTests、MetaFixedUnlockCatalogTests、MetaSettleSessionTests、MetaSettleServiceTests、MetaRollServiceTests、ShopBenchToolTests、ShopSettleAutoTests、SettleExitShopRefreshTests、GameColorPaletteWiringTests、MetaStateClientTests、MetaCardFaceTests。
- Unity 真实渲染 proof：`docs/demo/MetaCardFaceVariantUnityRender.png`（2600×1000）— 上排 6 张升级（真实 config 文案），下排 8 张固定解锁代表（13 张的 8 个唯一图标）；每张按 settle 实际世界尺寸 4.80×6.90 渲染。用临时 additive 场景 + `Camera.Render` 到 RenderTexture，读回后关闭场景（PreviewScene 在当前 URP 下输出空白，不复用）。未跑 Play Mode。
- 未提交、未推送。
