using System;
using System.Collections.Generic;
using DefaultNamespace.Managers;
using UnityEngine;

// Session-0 self-pick compendium overlay: reuses the single CompendiumPage without entering
// pause (GamePause stays closed, no overlay, time keeps running) and pairs ShopInputGate.
public partial class PauseMenu
{
	private const string SelfPickDeckHeader = "选择 1 张被动加入卡组";
	private const string SelfPickUpgradeHeader = "选择 1 张商店被动";

	private bool _compendiumSelfPick;
	private ShopSelfPickTrack _selfPickTrack;
	private bool _selfPickInputGateHeld;

	public bool IsSelfPickCompendiumOpen => _compendiumSelfPick;

	/// <summary>Opens the self-pick selection page for the given track's pending session-0 slot.</summary>
	public void OpenSelfPickCompendium(ShopSelfPickTrack track)
	{
		if (_exiting || IsCompendiumOpen || _compendiumSelfPick || _compendiumPage == null) return;
		ShopManager shop = ShopManager.me;
		if (shop == null) return;
		ShopSelfPickService.EnsureSynced(shop.GetSessionNum());
		if (!ShopSelfPickService.IsSlotPending(track)) return;
		bool includeRare = track == ShopSelfPickTrack.Deck && ShopSelfPickService.DeckIncludesRare;
		IList<GameObject> pool = ShopSelfPickService.CollectPool(ShopSelfPickService.ResolvePoolPrefabs(), track, includeRare);
		if (pool == null || pool.Count == 0) return;
		List<CompendiumEntry> entries = BuildSelfPickEntries(pool, track, includeRare);
		if (entries.Count == 0) return;
		string header = track == ShopSelfPickTrack.Deck ? SelfPickDeckHeader : SelfPickUpgradeHeader;
		bool showTagFilters = track == ShopSelfPickTrack.Deck;
		ShopSelfPickTrack capturedTrack = track;
		if (!_compendiumPage.OpenSelfPick(entries, header, showTagFilters,
			view => ConfirmSelfPickFromCompendium(capturedTrack, view))) return;
		_compendiumSelfPick = true;
		_selfPickTrack = track;
		if (_overlay != null) _overlay.SetActive(false);
		ClearUiSelection();
		ShopInputGate.Block();
		_selfPickInputGateHeld = true;
		Sfx.Play(SfxCue.CP01);
	}

	/// <summary>Handles the self-pick branch of CloseCompendium; returns false for the normal path.</summary>
	private bool CloseCompendiumSelfPick()
	{
		if (!_compendiumSelfPick) return false;
		_compendiumSelfPick = false;
		_selfPickTrack = default;
		_compendiumPage.Close();
		if (_overlay != null) _overlay.SetActive(false);
		ClearUiSelection();
		Sfx.Play(SfxCue.CP02);
		if (_selfPickInputGateHeld)
		{
			_selfPickInputGateHeld = false;
			ShopInputGate.Unblock();
		}
		ShopUXManager.Instance?.RefreshSelfPickSlotUI();
		return true;
	}

	private void ConfirmSelfPickFromCompendium(ShopSelfPickTrack track, CompendiumCardView view)
	{
		if (!_compendiumSelfPick || view == null || view.Entry == null) return;
		string cardTypeID = view.Entry.CardTypeID;
		ShopSelfPickService.MarkCompleted(track);
		ShopManager shop = ShopManager.me;
		ShopUXManager ux = ShopUXManager.Instance;
		float targetZ = ux != null ? ux.GetSelfPickSlotWorldPosition(track).z : 0f;
		GameObject flying = _compendiumPage.DetachFocusedCardForFlight(view, targetZ,
			out Vector3 startPosition, out Vector3 startScale);
		CloseCompendium();
		if (ux != null)
		{
			ux.LaunchSelfPickCardFlight(flying, startPosition, startScale, 0, track, cardTypeID);
			return;
		}
		if (flying != null) Destroy(flying);
		if (shop != null)
		{
			GameObject prefab = FindSelfPickPrefab(cardTypeID, track);
			if (prefab != null) shop.GrantSelfPickedCardToDeck(prefab);
		}
	}

	private static GameObject FindSelfPickPrefab(string cardTypeID, ShopSelfPickTrack track)
	{
		bool includeRare = track == ShopSelfPickTrack.Deck && ShopSelfPickService.DeckIncludesRare;
		IList<GameObject> pool = ShopSelfPickService.CollectPool(ShopSelfPickService.ResolvePoolPrefabs(), track, includeRare);
		if (pool == null) return null;
		for (int i = 0; i < pool.Count; i++)
		{
			CardScript script = pool[i] != null ? pool[i].GetComponent<CardScript>() : null;
			if (script != null && script.cardTypeID == cardTypeID) return pool[i];
		}
		return null;
	}

	// Builds entries from the catalog so rarity stars, tags, card prefabs and pending hints stay
	// identical to the regular compendium; only the unlocked predicate is forced to owned-only.
	private static List<CompendiumEntry> BuildSelfPickEntries(IList<GameObject> poolPrefabs,
		ShopSelfPickTrack track, bool includeRare)
	{
		HashSet<string> candidateIds = new HashSet<string>(StringComparer.Ordinal);
		for (int i = 0; i < poolPrefabs.Count; i++)
		{
			GameObject prefab = poolPrefabs[i];
			CardScript script = prefab != null ? prefab.GetComponent<CardScript>() : null;
			if (script == null || string.IsNullOrEmpty(script.cardTypeID)) continue;
			bool candidate = track == ShopSelfPickTrack.Deck
				? ShopSelfPickService.IsDeckCandidate(script, includeRare)
				: ShopSelfPickService.IsUpgradeCandidate(script);
			if (candidate) candidateIds.Add(script.cardTypeID);
		}
		MetaProgress progress = MetaProgressStore.Current;
		HashSet<string> owned = progress != null && progress.owned != null
			? new HashSet<string>(progress.owned, StringComparer.Ordinal)
			: new HashSet<string>(StringComparer.Ordinal);

		DeckSO catalogPool = ResolveCompendiumPool();
		if (catalogPool != null && catalogPool.deck != null && catalogPool.deck.Count > 0)
		{
			List<CompendiumEntry> all = CompendiumCatalog.Build(catalogPool);
			List<CompendiumEntry> filtered = new List<CompendiumEntry>();
			for (int i = 0; i < all.Count; i++)
			{
				CompendiumEntry entry = all[i];
				if (entry == null || !candidateIds.Contains(entry.CardTypeID)) continue;
				bool unlocked = owned.Contains(entry.CardTypeID);
				entry.IsUnlocked = unlocked;
				if (unlocked)
				{
					entry.IsPending = false;
					entry.PendingHint = string.Empty;
				}
				filtered.Add(entry);
			}
			if (filtered.Count > 0) return filtered;
		}
		return CompendiumCatalog.Build(new List<GameObject>(poolPrefabs), card => owned.Contains(card.cardTypeID), null);
	}
}
