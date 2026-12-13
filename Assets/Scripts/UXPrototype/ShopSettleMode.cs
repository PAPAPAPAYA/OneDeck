using System.Collections.Generic;
using DefaultNamespace.Managers;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// S1 (plan E2a): the shop's SETTLE MODE. A run-end landing suppresses the shelf and walks the stored
/// MetaSettleSession: one row of offers per pick -> claim -> [确认] -> next pick -> ResetRunForNewRun()
/// -> the shelf regenerates for the new run. E2a builds a plain uGUI overlay so the whole loop is
/// playable and the seams are testable; E2b replaces the visuals with the physical pack stack and the
/// shared spread/flip reveal without touching these seams.
/// </summary>
public class ShopSettleMode : MonoBehaviour
{
	public static ShopSettleMode Me { get; private set; }

	/// <summary>Shelf generation is suppressed while this is true (ShopManager checks it).</summary>
	public static bool Active { get; private set; }

	private MetaSettleSession _session;
	private ShopManager _shop;
	private Canvas _canvas;
	private RectTransform _panel;
	private TMP_Text _header;
	private TMP_Text _lv;
	private TMP_Text _reveal;
	private Button _confirm;
	private readonly List<GameObject> _offerButtons = new List<GameObject>();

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
		Active = true;
		BuildOverlay();
		RenderPick();
	}

	// ------------------------------------------------------------------ overlay (E2a visuals)

	private void BuildOverlay()
	{
		var canvasGo = new GameObject("ShopSettleCanvas", typeof(RectTransform));
		canvasGo.transform.SetParent(transform, false);
		_canvas = canvasGo.AddComponent<Canvas>();
		_canvas.renderMode = RenderMode.ScreenSpaceOverlay;
		_canvas.sortingOrder = 250;
		var scaler = canvasGo.AddComponent<CanvasScaler>();
		scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
		scaler.referenceResolution = new Vector2(1920f, 1080f);
		scaler.matchWidthOrHeight = 0.5f;
		canvasGo.AddComponent<GraphicRaycaster>();

		var dim = new GameObject("Dim", typeof(RectTransform), typeof(Image));
		dim.transform.SetParent(canvasGo.transform, false);
		var dimRect = (RectTransform)dim.transform;
		dimRect.anchorMin = Vector2.zero; dimRect.anchorMax = Vector2.one;
		dimRect.offsetMin = Vector2.zero; dimRect.offsetMax = Vector2.zero;
		dim.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.55f);

		var panelGo = new GameObject("SettlePanel", typeof(RectTransform), typeof(Image));
		panelGo.transform.SetParent(canvasGo.transform, false);
		_panel = (RectTransform)panelGo.transform;
		_panel.anchorMin = new Vector2(0.5f, 0.5f);
		_panel.anchorMax = new Vector2(0.5f, 0.5f);
		_panel.sizeDelta = new Vector2(900f, 620f);
		_panel.anchoredPosition = Vector2.zero;
		panelGo.GetComponent<Image>().color = new Color(0.10f, 0.19f, 0.22f, 0.96f);

		_header = MakeText(_panel, new Vector2(0f, 250f), 40, TextAlignmentOptions.Center);
		_lv = MakeText(_panel, new Vector2(0f, 190f), 26, TextAlignmentOptions.Center);
		_reveal = MakeText(_panel, new Vector2(0f, -80f), 24, TextAlignmentOptions.Center);
		_reveal.text = "";

		var confirmGo = new GameObject("Confirm", typeof(RectTransform), typeof(Image));
		confirmGo.transform.SetParent(_panel, false);
		var confirmRect = (RectTransform)confirmGo.transform;
		confirmRect.anchorMin = new Vector2(0.5f, 0f);
		confirmRect.anchorMax = new Vector2(0.5f, 0f);
		confirmRect.sizeDelta = new Vector2(240f, 64f);
		confirmRect.anchoredPosition = new Vector2(0f, 40f);
		confirmGo.GetComponent<Image>().color = new Color(0.82f, 0.80f, 0.78f, 1f);
		_confirm = confirmGo.AddComponent<Button>();
		var label = MakeText(confirmRect, Vector2.zero, 26, TextAlignmentOptions.Center);
		label.text = "确 认";
		_confirm.onClick.AddListener(OnConfirm);
		_confirm.gameObject.SetActive(false);
	}

	private static TMP_Text MakeText(RectTransform parent, Vector2 position, float size, TextAlignmentOptions align)
	{
		var go = new GameObject("Text", typeof(RectTransform));
		go.transform.SetParent(parent, false);
		var rect = (RectTransform)go.transform;
		rect.anchorMin = new Vector2(0.5f, 0.5f);
		rect.anchorMax = new Vector2(0.5f, 0.5f);
		rect.sizeDelta = new Vector2(820f, 120f);
		rect.anchoredPosition = position;
		var text = go.AddComponent<TextMeshProUGUI>();
		text.font = TMP_Settings.defaultFontAsset;
		text.fontSize = size;
		text.alignment = align;
		text.color = Color.white;
		text.raycastTarget = false;
		return text;
	}

	// ------------------------------------------------------------------ pick queue

	private void RenderPick()
	{
		if (_session == null) { Exit(); return; }
		ClearOfferButtons();
		_reveal.text = "";
		_confirm.gameObject.SetActive(false);

		_header.text = "卡包 " + Mathf.Min(_session.CurrentPick + 1, _session.Picks.Count) + "/" + _session.Picks.Count;
		_lv.text = "LV" + _session.CurrentPick;
		var pick = _session.Picks[_session.CurrentPick];
		for (int i = 0; i < pick.Row.Count; i++)
		{
			int index = i;
			var offer = pick.Row[i];
			var go = new GameObject("Offer" + i, typeof(RectTransform), typeof(Image));
			go.transform.SetParent(_panel, false);
			var rect = (RectTransform)go.transform;
			rect.anchorMin = new Vector2(0.5f, 0.5f);
			rect.anchorMax = new Vector2(0.5f, 0.5f);
			rect.sizeDelta = new Vector2(240f, 90f);
			float step = 260f;
			rect.anchoredPosition = new Vector2((i - (pick.Row.Count - 1) / 2f) * step, 60f);
			go.GetComponent<Image>().color = new Color(0.82f, 0.80f, 0.78f, 1f);
			var button = go.AddComponent<Button>();
			button.onClick.AddListener(() => OnOffer(index));
			var label = MakeText(rect, Vector2.zero, 24, TextAlignmentOptions.Center);
			label.text = OfferLabel(offer);
			_offerButtons.Add(go);
		}
	}

	private static string OfferLabel(MetaOffer offer)
	{
		switch (offer.Kind)
		{
			case MetaOfferKind.Gold: return "✦✦✦";
			case MetaOfferKind.Mixed: return "随机";
			case MetaOfferKind.Meta: return "升级";
			default: return "定向包";
		}
	}

	private void ClearOfferButtons()
	{
		foreach (var go in _offerButtons)
			if (go != null) DestroyNow(go);
		_offerButtons.Clear();
	}

	private void OnOffer(int offerIndex)
	{
		if (_session == null) return;
		var claimed = MetaSettleService.ClaimPick(_session, MetaProgressStore.Current, CurrentPool(),
			MetaConfigOf(), offerIndex, Rng.Channel(RngChannel.Meta));
		ClearOfferButtons();
		if (claimed.Count == 0) { RenderPick(); return; }
		_reveal.text = "获得：" + string.Join("、", claimed);
		_confirm.gameObject.SetActive(true);
	}

	private void OnConfirm()
	{
		_confirm.gameObject.SetActive(false);
		if (_session == null || _session.AllClaimed) Exit();
		else RenderPick();
	}

	private static MetaConfigSO MetaConfigOf()
	{
		var phase = Object.FindFirstObjectByType<PhaseManager>(FindObjectsInactive.Include);
		return phase != null ? phase.metaConfig : null;
	}

	private static List<MetaCardRef> CurrentPool()
	{
		var shop = ShopManager.me;
		return MetaPoolProvider.Build(shop != null ? shop.shopPoolRef : null);
	}

	// ------------------------------------------------------------------ exit

	public void Exit()
	{
		ClearOfferButtons();
		if (_canvas != null) DestroyNow(_canvas.gameObject);
		_canvas = null;
		_session = null;
		Active = false;
		MetaProgressStore.PendingSettlement = null;

		// ResetRun then rebuild the shelf for the new run inside the SAME visit (plan S1 exit).
		var phase = Object.FindFirstObjectByType<PhaseManager>(FindObjectsInactive.Include);
		if (phase != null) phase.ResetRunForNewRun();
		if (_shop != null) _shop.RebuildShelfAfterSettle();
	}

	private static void DestroyNow(Object target)
	{
		if (target == null) return;
		if (Application.isPlaying) Destroy(target);
		else DestroyImmediate(target);
	}
}
