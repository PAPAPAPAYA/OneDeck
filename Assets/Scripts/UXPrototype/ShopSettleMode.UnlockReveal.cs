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
	/// <summary>The ids this visit still has to mount (empty once presented or with no session).</summary>
	private List<string> PendingFixedUnlockIds()
	{
		var ids = new List<string>();
		if (_session == null || _session.FixedUnlocksPresented) return ids;
		ids.AddRange(_session.FixedUnlockIds);
		return ids;
	}

	/// <summary>
	/// Spawn one fixed unlock tile through the shared meta-card builder with the catalog as the
	/// copy source (never the MetaEffect upgrade switch) and the 解锁 caption. Caller increments
	/// _spreadTotal on success. A missing art asset skips the tile: the id stays un-obtained and
	/// re-presents at the next settlement (self-healing, plan §9).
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
		// The xp gain face formats its % from the live config (the catalog string is only the
		// config-less fallback - the catalog stores no live number).
		string effect = def.Id == MetaFixedUnlockCatalog.XpGainId && _cfg != null
			? "胜场经验 +" + (_cfg.xpPerTierBonus * 100f).ToString("0.#") + "%"
			: def.Effect;
		string capturedId = unlockId;
		return SpawnMetaTile("SettleUnlock_" + unlockId, def.DisplayName, MetaFixedUnlockCatalog.Caption,
			effect, art, slot, spreadScale, index, () => OnUnlockTileFlipped(capturedId));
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
	/// exiting. Forward stays disabled until every tile flipped; then OnCardFlipped lights
	/// 开始新局 and OnForward's _endState branch exits as usual. No new scene/prefab - same world
	/// camera, spread buckets and flip cards as the pack reveal.
	/// </summary>
	private void ShowFixedUnlockReveal()
	{
		_endState = true;
		if (_packPanel != null) _packPanel.gameObject.SetActive(false);
		if (_header != null) _header.gameObject.SetActive(false);
		RefreshBar(CompletedPicks(_session));
		Camera cam = Camera.main;
		Vector3 center = cam != null
			? cam.transform.position
			: _stage.position + new Vector3(0f, layout.packRel, 0f);
		float orthographicSize = cam != null ? cam.orthographicSize : 1f;
		float aspect = cam != null ? cam.aspect : 1f;
		var ux = ShopUXManager.Instance;
		float spreadScale = ux != null && ux.physCardEnlargeSize > 0f ? ux.physCardEnlargeSize : _sz.x;
		float cardWidth = CardFaceWidthFactor * spreadScale;
		var fixedIds = PendingFixedUnlockIds();
		int total = fixedIds.Count;
		float pitch = SpreadPitchFor(total, cardWidth, layout.spreadGap, orthographicSize * 2f * aspect);
		_spreadTotal = 0;
		_flipped = 0;
		for (int j = 0; j < total; j++)
		{
			Vector3 slot = new Vector3(SpreadSlotX(j, total, center.x, pitch), center.y,
				_stage.position.z + SpreadZ);
			if (SpawnFixedUnlockTile(fixedIds[j], slot, spreadScale, j)) _spreadTotal++;
		}
		if (_spreadTotal == 0)
		{
			// Nothing could be spawned (headless / missing assets): keep the legacy walk so the
			// reset never strands - the unlocks stay un-obtained and re-present next settlement.
			SetForward(true, StartNewRunText);
			return;
		}
		_session.FixedUnlocksPresented = true;
		_autoSettleRevealAt = Time.unscaledTime + 0.5f + Mathf.Max(0, total - 1) * 0.07f;
		ShowRevealDim(center, orthographicSize, aspect);
		SetForward(false);
	}

	/// <summary>The no-pack gate (plan §4.4.2): due tiles go to their own reveal scene, never an exit.</summary>
	private void ShowNoPackOrUnlockReveal()
	{
		if (_session != null && !_session.FixedUnlocksPresented && _session.FixedUnlockIds.Count > 0)
		{
			ShowFixedUnlockReveal();
			return;
		}
		ShowNoPack();
	}
}
