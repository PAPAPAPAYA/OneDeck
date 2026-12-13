using System;
using System.Collections.Generic;
using DefaultNamespace.Managers;
using DG.Tweening;
using TMPro;
using UnityEngine;

/// <summary>
/// S1 (plan E2): the shop's SETTLE MODE. A run-end landing suppresses the shelf and walks the stored
/// MetaSettleSession: one row of face-down packs per pick -> 选择 -> the claimed cards fly out into a
/// spread -> flip each card -> [确认] -> next pick -> ResetRunForNewRun() -> the shelf regenerates for
/// the new run in the SAME visit.
///
/// World-space only (the 2026-09-18 shop hard rule): packs are PhysButtons over sliced card backs,
/// spread cards are physical cards using the shared CardPhysObjScript flip, the bar is world TMP.
/// The seams (TryActivate / Active / ShouldActivate / ShouldDeferReset / Exit) are E2a's, unchanged:
/// the visual layer lives behind them, so a later restyle never touches the settlement logic.
/// </summary>
public class ShopSettleMode : MonoBehaviour
{
	public static ShopSettleMode Me { get; private set; }

	/// <summary>Shelf generation is suppressed while this is true (ShopManager checks it).</summary>
	public static bool Active { get; private set; }

	/// <summary>
	/// World layout of the stage, relative to the stage root (stageY). Play-tunable: the values are
	/// read on every build, so an Inspector edit applies on the next settle visit.
	/// </summary>
	[Serializable]
	public class Layout
	{
		public float stageY = -0.7f;
		public float panelTopRel = 2.95f;
		public float panelBottomRel = -3.05f;
		public float panelSidePad = 0.6f;
		public float headerRel = 2.55f;
		public float barRel = 1.75f;
		public float packRel = -0.6f;
		public float labelRel = -2.6f;
		public float packScaleFactor = 0.85f;
		public float packPitch = 2.9f;
		public float spreadScaleFactor = 1.05f;
		public float spreadPitch = 3.2f;
		public float spreadRel = -0.6f;
		public float confirmRel = -3.3f;
		public float confirmWidth = 2.6f;
		public float confirmHeight = 0.72f;
		public float lvChipWidth = 1.5f;
		public float lvChipHeight = 0.62f;
		[Range(0f, 1f)] public float dimAlpha = 0.45f;
	}

	public Layout layout = new Layout();

	// Stage z ladder (camera looks +z: smaller z = nearer): dim < panel < packs < spread < confirm.
	private const float DimZ = -0.15f;
	private const float PanelZ = -0.22f;
	private const float PackZ = -0.3f;
	private const float SpreadZ = -0.4f;
	private const float ConfirmZ = -0.45f;

	private MetaSettleSession _session;
	private ShopManager _shop;
	private MetaConfigSO _cfg;
	private DeckSO _pool;
	private Vector3 _sz = Vector3.one * 0.8f;

	private Transform _stage;
	private TextMeshPro _counterUsed;
	private TextMeshPro _counterTotal;
	private HudChip _lvChip;
	private SpriteRenderer _xpFill;
	private float _xpBarWidth;
	private PhysButton _confirm;
	private TextMeshPro _body;
	private PhysButton _leaveButton;
	private bool _leaveWasDisabled;
	private bool _endState;
	private bool _gateHeld;
	private bool _stageOk;

	private readonly List<PhysButton> _packButtons = new List<PhysButton>();
	private readonly List<TextMeshPro> _packLabels = new List<TextMeshPro>();
	private readonly List<string> _packNames = new List<string>();
	private readonly List<GameObject> _cards = new List<GameObject>();
	private readonly List<GameObject> _tiles = new List<GameObject>();
	private int _flipped;
	private int _spreadTotal;

	public static bool ShouldActivate(bool settleModeEnabled, bool driverAvailable, bool hasPendingSession)
	{
		return settleModeEnabled && driverAvailable && hasPendingSession;
	}

	/// <summary>
	/// The reset deferral predicate. It MUST stay identical to ShouldActivate's inputs (12-09 review
	/// P1): a flagged-but-bypassed run-end keeps the inline reset.
	/// </summary>
	public static bool ShouldDeferReset(bool isRunEnded, bool settleModeEnabled, bool driverAvailable)
	{
		return isRunEnded && settleModeEnabled && driverAvailable;
	}

	private static ShopSettleMode Ensure(ShopManager shop)
	{
		if (Me != null) { Me._shop = shop; return Me; }
		var go = new GameObject("ShopSettleMode");
		Me = go.AddComponent<ShopSettleMode>();
		Me._shop = shop;
		return Me;
	}

	/// <summary>ShopManager.EnterShop calls this before generating the shelf. True = shelf suppressed.</summary>
	public static bool TryActivate(ShopManager shop)
	{
		var cfg = PhaseTransitionConfigSO.Me;
		if (!ShouldActivate(cfg != null && cfg.settleModeEnabled, PhaseTransitionDriver.Available,
			MetaProgressStore.PendingSettlement != null))
			return false;
		Ensure(shop).Activate(MetaProgressStore.PendingSettlement);
		return true;
	}

	private void Activate(MetaSettleSession session)
	{
		_session = session;
		var phase = UnityEngine.Object.FindFirstObjectByType<PhaseManager>(FindObjectsInactive.Include);
		_cfg = phase != null ? phase.metaConfig : null;
		_pool = _shop != null ? _shop.shopPoolRef : null;
		var ux = ShopUXManager.Instance;
		if (ux != null && ux.physCardSize.sqrMagnitude > 0f) _sz = ux.physCardSize;
		Active = true;
		DisableLeaveShop(true);
		BuildStage();
		// A stage that could not build (missing chrome sprite/font) must not strand the reset:
		// Exit still runs ResetRunForNewRun and rebuilds the shelf.
		if (!_stageOk) { Exit(); return; }
		RenderPick();
	}

	// ------------------------------------------------------------------ static helpers (tested)

	/// <summary>Chinese kind names for the pack face (the enum names are English).</summary>
	public static string KindName(int kind)
	{
		switch (kind)
		{
			case MetaRollService.KindReviveAwaken: return "复活苏醒";
			case MetaRollService.KindBelieverExile: return "信徒放逐";
			case MetaRollService.KindCurse: return "诅咒";
			case MetaRollService.KindGrave: return "埋葬";
			case MetaRollService.KindDeathRattle: return "遗言";
			case MetaRollService.KindEnhance: return "强化";
			case MetaRollService.KindEnhanceReaction: return "强化反应";
			case MetaRollService.KindMultiAttack: return "多次攻击";
			case MetaRollService.KindPassive: return "被动";
			case MetaRollService.KindUtility: return "升级件";
			default: return "定向";
		}
	}

	/// <summary>The pack's own label; hover swaps it to 选择 (12-13 ruling: every pack reads the same).</summary>
	public static string OfferLabel(MetaOffer offer)
	{
		if (offer == null) return "";
		switch (offer.Kind)
		{
			case MetaOfferKind.Gold: return "✦✦✦";
			case MetaOfferKind.Mixed: return "随机";
			case MetaOfferKind.Meta: return "升级";
			default: return KindName(offer.DirectedKind);
		}
	}

	/// <summary>Stack depth of a pack: card packs by pick index, the 升级 pack by its roster cards.</summary>
	public static int PackDepth(MetaOffer offer, int pickIndex, MetaConfigSO cfg)
	{
		if (offer == null || cfg == null) return 1;
		if (offer.Kind == MetaOfferKind.Meta) return Mathf.Max(1, offer.MetaIds.Count);
		return Mathf.Max(1, MetaRollService.PackSize(pickIndex, cfg));
	}

	/// <summary>Header counter: the CURRENT pick (1-based) over this run-end's grant.</summary>
	public static string CounterUsedText(int pickNumber) { return pickNumber + "/"; }

	/// <summary>Completed picks = LV (the grant banked before this run-end + claimed this session).</summary>
	public static int CompletedPicks(MetaSettleSession session)
	{
		if (session == null) return 0;
		return session.FirstPickIndex - 1 + session.CurrentPick;
	}

	/// <summary>
	/// XP bar fill: progress from the last GRANTED threshold toward the next one. The whole run-end
	/// grant is banked before the first pick opens, so the bar is static during the walk (demo 12-13).
	/// </summary>
	public static float XpBar01(MetaProgress progress, MetaConfigSO cfg)
	{
		if (progress == null || cfg == null) return 0f;
		int next = MetaRollService.Need(progress.picksGranted + 1, cfg);
		if (next <= 0) return 1f;
		float from = MetaRollService.CumNeed(progress.picksGranted, cfg);
		return Mathf.Clamp01((progress.careerXp - from) / next);
	}

	/// <summary>Panel width: the widest pack row plus padding, never narrower than the bar row.</summary>
	public static float PanelWidthFor(int slots, float packWidth, float pitch, float pad)
	{
		float rowW = (Mathf.Max(1, slots) - 1) * pitch + packWidth;
		return Mathf.Max(9.4f, rowW + pad * 2f);
	}

	/// <summary>Roster display names (the pack faces and the graduation memorial).</summary>
	public static string MetaName(string id)
	{
		switch (id)
		{
			case "xp": return "经验增益";
			case "dir": return "定向强化";
			case "hp": return "生命上限";
			case "funds": return "起始资金";
			case "income": return "收入增加";
			case "refresh": return "卡包刷新";
			default: return id;
		}
	}

	// ------------------------------------------------------------------ stage build

	private static Sprite SpriteOf() { return ShopUXManager.Instance != null ? ShopUXManager.Instance.chromeSprite : null; }
	private static TMP_FontAsset FontOf() { return ShopUXManager.Instance != null ? ShopUXManager.Instance.chromeFont : null; }

	private void BuildStage()
	{
		if (_stage != null) Destroy(_stage.gameObject);
		var root = new GameObject("ShopSettleStage");
		_stage = root.transform;
		_stage.SetParent(transform, false);
		_stage.localPosition = new Vector3(0f, layout.stageY, 0f);

		Sprite sprite = SpriteOf();
		TMP_FontAsset font = FontOf();
		if (sprite == null || font == null)
		{
			TestManager.LogWarning("[ShopSettle] chrome sprite/font missing - stage visuals skipped");
			_stageOk = false;
			return;
		}
		_stageOk = true;

		BuildDim(sprite);
		float packW = 3.3f * _sz.x * layout.packScaleFactor;
		float panelWidth = PanelWidthFor(WidestRow(), packW, layout.packPitch, layout.panelSidePad);
		float panelHeight = layout.panelTopRel - layout.panelBottomRel;
		ShopWorldWidgets.CreateSliced(_stage, "Panel", sprite, GameColorPalette.ShopPanelBgColor,
			new Vector3(0f, (layout.panelTopRel + layout.panelBottomRel) * 0.5f, PanelZ),
			new Vector2(panelWidth, panelHeight));

		CreateHeader(font, panelWidth);
		_lvChip = ShopWorldWidgets.CreateChip(_stage, "LvChip", sprite, font,
			layout.lvChipWidth, layout.lvChipHeight, 1.7f, true);
		_lvChip.transform.localPosition = new Vector3(
			-panelWidth * 0.5f + 0.35f + layout.lvChipWidth * 0.5f, layout.barRel, PanelZ - 0.03f);
		CreateXpBar(sprite, panelWidth);

		_body = ShopWorldWidgets.CreateWorldLabel(_stage, "Body", font, string.Empty, 2.2f,
			GameColorPalette.TooltipTextColor, TextAlignmentOptions.Center,
			new Vector2(panelWidth - 0.8f, 3.6f), new Vector2(0.5f, 0.5f),
			new Vector3(0f, -0.35f, PanelZ - 0.04f));
		_body.enableWordWrapping = true;
		_body.gameObject.SetActive(false);

		CreateConfirm(font, sprite);
	}

	private int WidestRow()
	{
		int widest = 0;
		if (_session != null)
			for (int i = 0; i < _session.Picks.Count; i++)
				widest = Mathf.Max(widest, _session.Picks[i].Row.Count);
		return Mathf.Max(3, widest);
	}

	private void BuildDim(Sprite sprite)
	{
		Camera cam = Camera.main;
		float halfH = cam != null ? cam.orthographicSize : 6.06f;
		float halfW = cam != null ? halfH * cam.aspect : 10.7f;
		Vector3 camPos = cam != null ? cam.transform.position : Vector3.zero;
		float bottom = camPos.y - halfH - 0.5f;
		float top = ShopChrome.BandBottomWorldY();
		if (top > camPos.y + halfH || top <= bottom + 0.5f) top = camPos.y + halfH;
		Color dimColor = GameColorPalette.ShopPanelBgColor;
		dimColor.a = layout.dimAlpha;
		Vector3 world = new Vector3(camPos.x, (bottom + top) * 0.5f, 0f);
		ShopWorldWidgets.CreateSliced(_stage, "Dim", sprite, dimColor,
			world - _stage.position + new Vector3(0f, 0f, DimZ),
			new Vector2(halfW * 2f + 2f, top - bottom));
	}

	private void CreateHeader(TMP_FontAsset font, float panelWidth)
	{
		ShopWorldWidgets.CreateWorldLabel(_stage, "Header", font, "卡包", 3.2f,
			GameColorPalette.TooltipTextColor, TextAlignmentOptions.Left,
			new Vector2(3f, 0.9f), new Vector2(0f, 0.5f),
			new Vector3(-panelWidth * 0.5f + 0.35f, layout.headerRel, PanelZ - 0.04f));
		_counterUsed = ShopWorldWidgets.CreateWorldLabel(_stage, "CounterUsed", font, string.Empty, 5f,
			GameColorPalette.TooltipTextColor, TextAlignmentOptions.Right,
			new Vector2(2f, 0.9f), new Vector2(1f, 0.5f),
			new Vector3(panelWidth * 0.5f - 0.95f, layout.headerRel, PanelZ - 0.04f));
		_counterTotal = ShopWorldWidgets.CreateWorldLabel(_stage, "CounterTotal", font, string.Empty, 2.6f,
			GameColorPalette.TooltipTextColor, TextAlignmentOptions.Right,
			new Vector2(1.4f, 0.9f), new Vector2(1f, 0.5f),
			new Vector3(panelWidth * 0.5f - 0.3f, layout.headerRel, PanelZ - 0.04f));
	}

	private void CreateXpBar(Sprite sprite, float panelWidth)
	{
		_xpBarWidth = panelWidth - 2.4f;
		ShopWorldWidgets.CreateSliced(_stage, "XpTrack", sprite, GameColorPalette.ChipBgColor,
			new Vector3(0.9f, layout.barRel, PanelZ - 0.03f), new Vector2(_xpBarWidth, 0.5f));
		_xpFill = ShopWorldWidgets.CreateSliced(_stage, "XpFill", sprite, GameColorPalette.ChipTextColor,
			new Vector3(0.9f, layout.barRel, PanelZ - 0.04f), new Vector2(0.02f, 0.38f));
	}

	private void CreateConfirm(TMP_FontAsset font, Sprite sprite)
	{
		_confirm = ShopWorldWidgets.CreateWorldButton(_stage, "Confirm", font, sprite, "确 认",
			0f, layout.confirmRel, layout.confirmWidth, layout.confirmHeight, 2.4f, 0.06f, 0.1f, out _);
		_confirm.transform.localPosition = new Vector3(0f, layout.confirmRel, ConfirmZ);
		_confirm.SetWorldAction(OnConfirm);
		_confirm.SetDisabled(true);
		_confirm.gameObject.SetActive(false);
	}

	// ------------------------------------------------------------------ pick row

	private void RenderPick()
	{
		if (_session == null) { Exit(); return; }
		_endState = false;
		ClearPacks();
		ClearSpread();
		_body.gameObject.SetActive(false);
		if (_confirm != null) _confirm.SetWorldAction(OnConfirm);

		if (_session.Picks.Count == 0)
		{
			ShowNoPack();
			return;
		}
		if (_session.AllClaimed)
		{
			if (HasUnownedCards()) { Exit(); return; }
			ShowGraduation();
			return;
		}

		RefreshBar(_session.CurrentPick + 1);
		if (_confirm != null) _confirm.gameObject.SetActive(false);
		BuildPacks(_session.Picks[_session.CurrentPick].Row);
	}

	private void RefreshBar(int pickNumber)
	{
		if (_counterUsed == null || _counterTotal == null || _lvChip == null || _xpFill == null) return;
		_counterUsed.text = CounterUsedText(pickNumber);
		_counterTotal.text = _session.Picks.Count.ToString();
		_lvChip.SetText("LV" + Mathf.Min(CompletedPicks(_session), 31));
		float frac = XpBar01(MetaProgressStore.Current, _cfg);
		float w = Mathf.Max(0.02f, _xpBarWidth * frac);
		Vector2 size = _xpFill.size;
		_xpFill.size = new Vector2(w, size.y);
		Vector3 pos = _xpFill.transform.localPosition;
		_xpFill.transform.localPosition = new Vector3(0.9f - _xpBarWidth * 0.5f + 0.1f + w * 0.5f, pos.y, pos.z);
	}

	private void BuildPacks(List<MetaOffer> row)
	{
		Sprite sprite = SpriteOf();
		TMP_FontAsset font = FontOf();
		if (sprite == null || font == null || row == null) return;
		float packW = 3.3f * _sz.x * layout.packScaleFactor;
		float packH = 4.7f * _sz.y * layout.packScaleFactor;
		int pickIndex = _session.FirstPickIndex + _session.CurrentPick;
		for (int i = 0; i < row.Count; i++)
		{
			int index = i;
			var offer = row[i];
			string text = OfferLabel(offer);
			float x = (i - (row.Count - 1) * 0.5f) * layout.packPitch;
			var button = ShopWorldWidgets.CreateWorldButton(_stage, "Pack" + i, font, sprite, text,
				x, layout.packRel, packW, packH, 1.7f, 0.06f, 0.1f, out TextMeshPro labelTmp);
			button.transform.localPosition = new Vector3(x, layout.packRel, PackZ);
			button.SetWorldAction(() => OnChoosePack(index));

			Transform faceTr = button.transform.Find("Visual/Face");
			SpriteRenderer face = faceTr != null ? faceTr.GetComponent<SpriteRenderer>() : null;
			if (face != null)
			{
				face.color = GameColorPalette.OwnerCardColor;
				button.SetWorldFace(face);
			}
			BuildStack(button.transform.Find("Visual"), sprite, packW, packH,
				PackDepth(offer, pickIndex, _cfg));

			if (labelTmp != null)
			{
				labelTmp.rectTransform.pivot = new Vector2(0.5f, 1f);
				labelTmp.rectTransform.sizeDelta = new Vector2(packW + 1f, 0.8f);
				labelTmp.rectTransform.localPosition = new Vector3(0f, layout.labelRel - layout.packRel, 0f);
				labelTmp.alignment = TextAlignmentOptions.Top;
			}
			_packButtons.Add(button);
			_packLabels.Add(labelTmp);
			_packNames.Add(text);
		}
	}

	/// <summary>Card backs peeking out behind the face — the shop's duplicate-stack rhythm.</summary>
	private static void BuildStack(Transform visual, Sprite sprite, float packW, float packH, int depth)
	{
		if (visual == null) return;
		for (int layer = depth - 1; layer >= 1; layer--)
		{
			Color tint = Color.Lerp(GameColorPalette.OwnerCardColor, GameColorPalette.CardShadowColor,
				0.12f * layer);
			ShopWorldWidgets.CreateSliced(visual, "Back" + layer, sprite, tint,
				new Vector3(-0.1f * layer, 0.1f * layer, 0.02f + 0.008f * layer),
				new Vector2(packW, packH));
		}
	}

	private void ClearPacks()
	{
		foreach (var button in _packButtons)
		{
			if (button == null) continue;
			button.gameObject.SetActive(false);
			Destroy(button.gameObject);
		}
		_packButtons.Clear();
		_packLabels.Clear();
		_packNames.Clear();
	}

	// ------------------------------------------------------------------ claim + reveal

	private void OnChoosePack(int offerIndex)
	{
		if (_session == null || _session.AllClaimed) return;
		var pick = _session.Picks[_session.CurrentPick];
		if (offerIndex < 0 || offerIndex >= pick.Row.Count) return;
		var offer = pick.Row[offerIndex];
		Vector3 from = new Vector3((offerIndex - (pick.Row.Count - 1) * 0.5f) * layout.packPitch,
			layout.packRel, SpreadZ) + _stage.position;

		var claimed = MetaSettleService.ClaimPick(_session, MetaProgressStore.Current,
			MetaPoolProvider.Build(_pool), _cfg, offerIndex, Rng.Channel(RngChannel.Meta));
		ClearPacks();
		ShopInputGate.Block();
		_gateHeld = true;
		DOVirtual.DelayedCall(0.45f, ReleaseGate);
		RevealClaimed(claimed, offer, from);
	}

	private void RevealClaimed(List<string> claimed, MetaOffer offer, Vector3 from)
	{
		int n = claimed != null ? claimed.Count : 0;
		if (n == 0) { RenderPick(); return; }
		float spreadScale = _sz.x * layout.spreadScaleFactor;
		_spreadTotal = 0;
		_flipped = 0;
		for (int i = 0; i < n; i++)
		{
			Vector3 slot = new Vector3((i - (n - 1) * 0.5f) * layout.spreadPitch, layout.spreadRel, SpreadZ)
				+ _stage.position;
			bool spawned = offer != null && offer.Kind == MetaOfferKind.Meta
				? SpawnTile(claimed[i], slot, spreadScale, i)
				: SpawnCard(claimed[i], slot, spreadScale, from, i);
			if (spawned) _spreadTotal++;
		}
		// Nothing could be spawned (headless / unwired prefab): never leave the confirm unreachable.
		if (_spreadTotal == 0) { RenderPick(); return; }
		UpdateConfirm();
	}

	private bool SpawnCard(string typeID, Vector3 slot, float spreadScale, Vector3 from, int index)
	{
		var ux = ShopUXManager.Instance;
		CardScript script = FindCardScript(typeID);
		if (ux == null || ux.physicalCardPrefab == null || script == null) return false;
		GameObject card = Instantiate(ux.physicalCardPrefab, from, Quaternion.identity, _stage);
		card.name = "SettleCard_" + typeID;
		_cards.Add(card);
		var phys = card.GetComponent<CardPhysObjScript>();
		if (phys == null) return false;
		phys.cardImRepresenting = script;
		// Same desc path as the shop shelf (VISUAL-FIX 2026-06-30): raw <dmg> placeholders otherwise.
		if (phys.cardDescPrint != null) phys.cardDescPrint.text = script.GetCardDescForDisplay();
		phys.SetPositionImmediate(from);
		phys.SetScaleImmediate(_sz * layout.packScaleFactor);
		phys.SetFaceUp(false, false);
		float delay = index * 0.07f;
		DOVirtual.DelayedCall(delay, () =>
		{
			if (phys != null) phys.SetTargetPosition(slot, Ease.OutCubic, 0.42f);
		});
		phys.SetTargetScale(Vector3.one * spreadScale, Ease.OutBack, 0.42f, delay);
		card.AddComponent<ShopSettleFlipCard>().Bind(phys, OnCardFlipped);
		return true;
	}

	private bool SpawnTile(string metaId, Vector3 slot, float spreadScale, int index)
	{
		Sprite sprite = SpriteOf();
		TMP_FontAsset font = FontOf();
		if (sprite == null || font == null) return false;
		float w = 3.3f * spreadScale;
		float h = 4.7f * spreadScale;
		var root = new GameObject("SettleTile_" + metaId, typeof(BoxCollider2D));
		root.transform.SetParent(_stage, false);
		root.transform.position = slot;
		_tiles.Add(root);
		var back = ShopWorldWidgets.CreateSliced(root.transform, "Back", sprite,
			GameColorPalette.OwnerCardColor, new Vector3(0f, 0f, 0.02f), new Vector2(w, h));
		var face = new GameObject("Face");
		face.transform.SetParent(root.transform, false);
		ShopWorldWidgets.CreateSliced(face.transform, "Bg", sprite, GameColorPalette.ButtonFaceColor,
			new Vector3(0f, 0f, 0.02f), new Vector2(w, h));
		ShopWorldWidgets.CreateWorldLabel(face.transform, "Title", font, "升级", 1.8f,
			GameColorPalette.OwnerTextColor, TextAlignmentOptions.Center,
			new Vector2(w - 0.3f, 0.8f), new Vector2(0.5f, 0.5f), new Vector3(0f, h * 0.5f - 0.55f, 0.01f));
		ShopWorldWidgets.CreateWorldLabel(face.transform, "Name", font, MetaName(metaId), 2.4f,
			GameColorPalette.OwnerTextColor, TextAlignmentOptions.Center,
			new Vector2(w - 0.3f, 0.9f), new Vector2(0.5f, 0.5f), new Vector3(0f, 0.25f, 0.01f));
		ShopWorldWidgets.CreateWorldLabel(face.transform, "Effect", font, MetaEffect(metaId), 1.5f,
			GameColorPalette.CardTextSoftColor, TextAlignmentOptions.Center,
			new Vector2(w - 0.5f, 2.4f), new Vector2(0.5f, 0.5f), new Vector3(0f, -0.9f, 0.01f));
		face.SetActive(false);
		var box = root.GetComponent<BoxCollider2D>();
		box.size = new Vector2(w, h);
		root.AddComponent<ShopSettleFlipCard>().BindTile(back.gameObject, face, index * 0.07f, OnCardFlipped);
		return true;
	}

	/// <summary>Per-tier effect copy for the 升级 card face (amounts read from the config, never literals).</summary>
	private string MetaEffect(string id)
	{
		if (_cfg == null) return "";
		switch (id)
		{
			case "xp": return "胜场经验 +" + (_cfg.xpPerTierBonus * 100f).ToString("0.#") + "%";
			case "dir": return "定向包概率 +" + (_cfg.directedPerTier * 100f).ToString("0.#") + "%";
			case "hp": return "起始生命 +" + _cfg.hpPerTier;
			case "funds": return "起始资金 +" + _cfg.fundsPerTier;
			case "income": return "每店支付 +" + _cfg.incomePerTier;
			case "refresh": return "重掷当前卡包行";
			default: return "";
		}
	}

	/// <summary>
	/// Prefab lookup by typeID inside the SHOP POOL - the same DeckSO the roll materialized from.
	/// NOT `ShopUXManager.shopItems`: that is the current BOARD list, which is empty during the
	/// settle mode (the shelf is suppressed), so the spread would find nothing to show.
	/// </summary>
	private CardScript FindCardScript(string typeID)
	{
		if (_pool == null || _pool.deck == null || string.IsNullOrEmpty(typeID)) return null;
		foreach (var go in _pool.deck)
		{
			if (go == null) continue;
			var script = go.GetComponent<CardScript>();
			if (script != null && script.cardTypeID == typeID) return script;
		}
		return null;
	}

	private void OnCardFlipped()
	{
		_flipped++;
		UpdateConfirm();
	}

	private void UpdateConfirm()
	{
		if (_confirm == null) return;
		bool ready = _flipped >= _spreadTotal;
		_confirm.gameObject.SetActive(ready);
		_confirm.SetDisabled(!ready);
	}

	private void OnConfirm()
	{
		if (_endState) { Exit(); return; }
		if (_flipped < _spreadTotal) return;
		FlySpreadAway();
		RenderPick();
	}

	/// <summary>Confirmed cards fly toward the ❚❚ corner (demo 12-13) and are destroyed just off-screen.</summary>
	private void FlySpreadAway()
	{
		Camera cam = Camera.main;
		Vector3 target = cam != null
			? cam.ViewportToWorldPoint(new Vector3(0.94f, 0.9f, 10f))
			: new Vector3(9.2f, 4.6f, 0f);
		target.z = SpreadZ + _stage.position.z;
		foreach (var card in _cards)
		{
			if (card == null) continue;
			var phys = card.GetComponent<CardPhysObjScript>();
			if (phys == null) continue;
			phys.SetTargetPosition(target, Ease.InCubic, 0.3f);
			phys.SetTargetScale(Vector3.zero, Ease.InCubic, 0.3f);
		}
		foreach (var tile in _tiles)
			if (tile != null) tile.transform.DOScale(Vector3.zero, 0.3f).SetEase(Ease.InCubic);
		ClearSpreadDelayed();
	}

	private void ClearSpreadDelayed()
	{
		var cards = new List<GameObject>(_cards);
		var tiles = new List<GameObject>(_tiles);
		_cards.Clear();
		_tiles.Clear();
		DOVirtual.DelayedCall(0.32f, () =>
		{
			foreach (var go in cards) if (go != null) Destroy(go);
			foreach (var go in tiles) if (go != null) Destroy(go);
		});
	}

	private void ClearSpread()
	{
		foreach (var go in _cards) if (go != null) Destroy(go);
		foreach (var go in _tiles) if (go != null) Destroy(go);
		_cards.Clear();
		_tiles.Clear();
		_spreadTotal = 0;
		_flipped = 0;
	}

	// ------------------------------------------------------------------ end states

	private bool HasUnownedCards()
	{
		var pool = MetaPoolProvider.Build(_pool);
		return MetaRollService.AvailableKinds(MetaProgressStore.Current, pool).Count > 0;
	}

	private void ShowNoPack()
	{
		_endState = true;
		RefreshBar(0);
		if (_body != null)
		{
			_body.text = "本局无卡包\n<size=70%>获得 +" + _session.Xp.ToString("0.#") + " XP</size>\n"
				+ "<size=70%>距下一卡包还需 " + XpToNext() + " XP</size>";
			_body.gameObject.SetActive(true);
		}
		if (_confirm == null) return;
		_confirm.gameObject.SetActive(true);
		_confirm.SetDisabled(false);
	}

	private void ShowGraduation()
	{
		_endState = true;
		RefreshBar(_session.Picks.Count);
		var progress = MetaProgressStore.Current;
		var parts = new List<string>
		{
			"生命 " + TiersOf(progress, "hp"),
			"资金 " + TiersOf(progress, "funds"),
			"收入 " + TiersOf(progress, "income"),
			"增益 " + TiersOf(progress, "xp"),
			"定向 " + TiersOf(progress, "dir"),
			"刷新 " + TiersOf(progress, "refresh")
		};
		_body.text = "毕业 · 全收集纪念\n<size=70%>所有卡池耗尽, 卡包退场</size>\n"
			+ "<size=55%>" + string.Join(" · ", parts.ToArray()) + "</size>";
		if (_body != null) _body.gameObject.SetActive(true);		if (_confirm == null) return;
		_confirm.gameObject.SetActive(true);
		_confirm.SetDisabled(false);
	}

	private string TiersOf(MetaProgress progress, string id)
	{
		int tier = progress != null ? progress.MetaTier(id) : 0;
		int cap = _cfg != null ? _cfg.RosterCap(id) : 0;
		return tier + "/" + cap;
	}

	private string XpToNext()
	{
		var progress = MetaProgressStore.Current;
		if (progress == null || _cfg == null) return "?";
		float need = MetaRollService.CumNeed(progress.picksGranted + 1, _cfg);
		return Mathf.Max(0f, Mathf.Ceil(need - progress.careerXp)).ToString("0");
	}

	// ------------------------------------------------------------------ exit

	public void Exit()
	{
		// Plan E5: the settlement is final here - persist the mirror and post the commit BEFORE the
		// session is dropped (the openId lives only on it).
		if (_session != null)
		{
			MetaProgressStore.Save();
			MetaStateClient.CommitSettlement(_session, MetaProgressStore.Current);
		}
		ClearPacks();
		ClearSpread();
		if (_stage != null) Destroy(_stage.gameObject);
		_stage = null;
		ReleaseGate();
		DisableLeaveShop(false);
		_session = null;
		_endState = false;
		Active = false;
		MetaProgressStore.PendingSettlement = null;

		// ResetRun then rebuild the shelf for the new run inside the SAME visit (plan S1 exit).
		var phase = UnityEngine.Object.FindFirstObjectByType<PhaseManager>(FindObjectsInactive.Include);
		if (phase != null) phase.ResetRunForNewRun();
		if (_shop != null) _shop.RebuildShelfAfterSettle();
	}

	/// <summary>离开商店 is refused for the whole mode (plan S1): disabled = dim + deny wiggle.</summary>
	private void DisableLeaveShop(bool disabled)
	{
		if (disabled)
		{
			if (_leaveButton != null) return;
			_leaveButton = ShopChrome.FindLeaveShopButton();
			if (_leaveButton == null) return;
			_leaveWasDisabled = _leaveButton.IsDisabled;
			_leaveButton.SetDisabled(true);
			return;
		}
		if (_leaveButton != null && !_leaveWasDisabled) _leaveButton.SetDisabled(false);
		_leaveButton = null;
	}

	private void ReleaseGate()
	{
		if (!_gateHeld) return;
		_gateHeld = false;
		ShopInputGate.Unblock();
	}

	private void Update()
	{
		if (!Active || _packButtons.Count == 0) return;
		for (int i = 0; i < _packButtons.Count; i++)
		{
			var button = _packButtons[i];
			var label = i < _packLabels.Count ? _packLabels[i] : null;
			if (button == null || label == null) continue;
			string want = button.IsPointerOver ? "选择" : _packNames[i];
			if (label.text != want) label.text = want;
		}
	}
}
