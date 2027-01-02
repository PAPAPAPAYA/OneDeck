using System.Collections.Generic;
using DefaultNamespace.Managers;
using UnityEngine;

/// <summary>
/// Fixed unlock tiles (plan-meta-fixed-unlock-cards-2026-12-21 §4.4) as a PARTIAL of
/// ShopSettleMode: the pending-id snapshot, the tile spawner (catalog copy, never the upgrade
/// switch), mounting on the first reveal spread happens in RevealClaimed, and the no-pack unlock
/// scene. Kept out of the main file per the clean-as-you-code rule.
/// </summary>
public partial class ShopSettleMode
{
	/// <summary>
	/// Distinct catalog-known ids from session.FixedUnlockIds that are not yet in obtained, in
	/// session order. FixedUnlocksPresented is deliberately ignored: it is a UI mount flag, whereas
	/// fixedUnlocks membership is the obtained truth - after a crash, partial flip or partial spawn,
	/// only the un-obtained remainder may be presented.
	/// </summary>
	public static List<string> PendingFixedUnlocksForSession(MetaSettleSession session, ICollection<string> obtained)
	{
		var ids = new List<string>();
		if (session == null || session.FixedUnlockIds == null) return ids;
		var seen = new HashSet<string>();
		for (int i = 0; i < session.FixedUnlockIds.Count; i++)
		{
			string id = session.FixedUnlockIds[i];
			if (string.IsNullOrEmpty(id) || seen.Contains(id) || !MetaFixedUnlockCatalog.IsKnown(id)) continue;
			if (obtained != null && obtained.Contains(id)) continue;
			seen.Add(id);
			ids.Add(id);
		}
		return ids;
	}

	/// <summary>The ids this visit still has to mount or obtain (empty with no session).</summary>
	private List<string> PendingFixedUnlockIds()
	{
		return PendingFixedUnlocksForSession(_session,
			MetaProgressStore.Current != null ? MetaProgressStore.Current.fixedUnlocks : null);
	}

	/// <summary>
	/// Spawn one fixed unlock tile through the shared meta-card builder with Inspector copy (or
	/// catalog fallback, never the MetaEffect upgrade switch) and the 解锁 caption. Caller
	/// increments _spreadTotal on success. A missing art asset skips the tile: the id stays
	/// un-obtained and re-presents at the next settlement (self-healing, plan §9).
	/// </summary>
	private bool SpawnFixedUnlockTile(string unlockId, Vector3 slot, float spreadScale, int index)
	{
		var def = MetaFixedUnlockCatalog.Resolve(unlockId);
		if (def == null) return false;
		var ux = ShopUXManager.Instance;
		Sprite art = MetaCardFaceView.LoadArt(def.IconKey);
		if (ux == null || ux.metaCardPrefab == null || art == null)
		{
			Debug.LogWarning("[ShopSettleMode] Missing fixed unlock card-face asset for '" + unlockId + "'; tile skipped.");
			return false;
		}
		string displayName, effect;
		ResolveFixedUnlockCopy(_cfg, def, out displayName, out effect);
		string capturedId = unlockId;
		return SpawnMetaTile("SettleUnlock_" + unlockId, displayName, MetaFixedUnlockCatalog.Caption,
			effect, art, slot, spreadScale, index, () => OnUnlockTileFlipped(capturedId));
	}

	/// <summary>
	/// Fixed unlock face copy seam: the NAME always goes through MetaCardDisplayName (Inspector
	/// copy name as the base, LV suffix on same-named rungs - copy data cannot drop the suffix);
	/// effect templates format {0} with live xpPerTierBonus percent (50 without a config). An
	/// empty effect falls back to the legacy default (live xp line for XpGainId when config exists).
	/// </summary>
	public static void ResolveFixedUnlockCopy(MetaConfigSO cfg, MetaFixedUnlockDef def, out string displayName, out string effect)
	{
		displayName = MetaCardDisplayName.FixedUnlockDisplayName(cfg, def);
		effect = def != null ? def.Effect : "";
		if (def == null) return;

		string customName = null, customEffect = null;
		bool hasCopy = cfg != null && cfg.TryGetFixedUnlockCopy(def.Id, out customName, out customEffect);

		float xpBonus = cfg != null ? cfg.xpPerTierBonus : 0.5f;
		string xpArg0 = (xpBonus * 100f).ToString("0.#");
		if (hasCopy && !string.IsNullOrEmpty(customEffect))
			effect = MetaConfigSO.FormatCopyEffect(customEffect, xpArg0);
		else if (def.Id == MetaFixedUnlockCatalog.XpGainId && cfg != null)
			effect = MetaConfigSO.FormatCopyEffect("胜场经验 +{0}%", xpArg0);
	}

	/// <summary>
	/// Flip callback: the shared flip bookkeeping first (the forward gate counts this tile like any
	/// spread card), then the obtain record + immediate mirror save (plan §4.3 - a crash right
	/// after the flip keeps it; a stale/duplicate callback is a no-op by id).
	/// </summary>
	private void OnUnlockTileFlipped(string unlockId)
	{
		OnCardFlipped();
		MetaSettleService.MarkFixedUnlockObtained(_session, MetaProgressStore.Current, unlockId);
	}

	/// <summary>
	/// No-pack counterpart of the reveal spread (plan §4.4.2): a run-end with nothing to claim (or
	/// a pool exhausted before the first reveal) must still mount its due unlock tiles instead of
	/// exiting. Uses the shared reveal dim and bottom confirm button: forward stays disabled until
	/// every tile flipped; then OnCardFlipped lights 开始新局 on the confirm button and OnForward's
	/// _endState branch exits as usual (also on the zero-spawn fallback;
	/// plan-settle-reveal-confirm-2026-12-27).
	/// No new scene/prefab - same world camera, spread buckets and flip cards as the pack reveal.
	/// </summary>
	private void ShowFixedUnlockReveal()
	{
		_endState = true;
		SetForward(false);
		ClearSpread();
		if (_packPanel != null) _packPanel.gameObject.SetActive(false);
		ApplyPackHeader(false, false, 0, 0);
		RefreshBar(CompletedPicks(_session));
		Camera cam = Camera.main;
		Vector3 stagePos = _stage != null ? _stage.position : Vector3.zero;
		Vector3 center = cam != null
			? cam.transform.position
			: stagePos + new Vector3(0f, PackFirstRowCenterYFor(layout, FaceScaleForPanel(), PanelTopPad(), PanelHeaderHeight()), 0f);
		float orthographicSize = cam != null ? cam.orthographicSize : 1f;
		float aspect = cam != null ? cam.aspect : 1f;
		var ux = ShopUXManager.Instance;
		float baseSpreadScale = ux != null && ux.physCardEnlargeSize > 0f ? ux.physCardEnlargeSize : _sz.x;
		var fixedIds = PendingFixedUnlockIds();
		// Gifts ride right after the fixed unlock tiles in the same spread; their slots count
		// toward total so pitch, auto-settle timing and the forward gate include them.
		List<ShopSelfPickPendingGift> gifts = PendingGiftsForReveal();
		int total = fixedIds.Count + gifts.Count;
		float spreadScale, pitch;
		SpreadFitFor(total, baseSpreadScale, layout.spreadGap, orthographicSize * 2f * aspect,
			layout.spreadSideMargin, out spreadScale, out pitch);
		_revealSpreadScale = spreadScale;
		_spreadTotal = 0;
		_flipped = 0;
		for (int j = 0; j < fixedIds.Count; j++)
		{
			Vector3 slot = new Vector3(SpreadSlotX(j, total, center.x, pitch), center.y,
				stagePos.z + SpreadZ);
			if (SpawnFixedUnlockTile(fixedIds[j], slot, spreadScale, j)) _spreadTotal++;
		}
		for (int k = 0; k < gifts.Count; k++)
		{
			int slotIndex = fixedIds.Count + k;
			Vector3 slot = new Vector3(SpreadSlotX(slotIndex, total, center.x, pitch), center.y,
				stagePos.z + SpreadZ);
			if (SpawnSelfPickGiftCard(gifts[k], slot, spreadScale, slot, slotIndex)) _spreadTotal++;
		}
		// Persist that these tiles were mounted once; resume still filters by obtained so a quit
		// between mount and flip brings back every tile the player had not flipped yet.
		if (_session != null && fixedIds.Count > 0)
		{
			_session.FixedUnlocksPresented = true;
			MetaProgressStore.Save();
		}
		_autoSettleRevealAt = _spreadTotal > 0
			? Time.unscaledTime + 0.5f + Mathf.Max(0, total - 1) * 0.07f
			: 0f;
		ShowRevealDim(center, orthographicSize, aspect);
		if (_spreadTotal == 0)
		{
			// Nothing could be spawned (headless / missing assets): never strand the reset.
			// Un-obtained ids stay un-obtained and re-present on the next visit.
			SetForward(true, StartNewRunText);
			return;
		}
		SetForward(false);
	}

	/// <summary>The no-pack gate (plan §4.4.2): due tiles go to their own reveal scene, never an exit.</summary>
	private void ShowNoPackOrUnlockReveal()
	{
		if (PendingFixedUnlockIds().Count > 0 || PendingGiftsForReveal().Count > 0)
		{
			ShowFixedUnlockReveal();
			return;
		}
		ShowNoPack();
	}
}
