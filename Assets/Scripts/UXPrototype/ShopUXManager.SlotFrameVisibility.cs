using System.Collections.Generic;
using UnityEngine;

// VISUAL-FIX(2027-01-02): raised shop cards exposed the dark recessed slot frame under them
//   Cause:    every shelf / deck / utility slot carries an EmptyCardSpaceParent frame
//             (LockedWell + LockedShadow at z+0.10 / z+0.12) including occupied slots; a hover
//             lift or settle-mode raise moves the card face away and exposes the recess
//   Affects:  ShopUXManager (this partial), ShopUXManager.cs slot assignment + slot spawn
//             wiring, ShopUXManager.ShelfSlots.cs RebuildShelfSlots / ClearSpawnedShopSlots
//   Regress:  RC-20270102-shop-slot-frame-hover-visibility — hover a shelf card: no recess
//             shows under it; buy a card: its slot shows the empty recess; hover a deck / upgrade
//             card (incl. settle raise): no recess under it; self-pick pending slot 0 stays visible
//   Related:  plan-shop-empty-slot-compendium-style-2027-01-01.md,
//             RC-20270101-shop-empty-slot-compendium-style
//
// Plan A: the frame only belongs to a truly empty slot. Occupied slots keep the frame object
// (root active, CardPhysObjScript / TargetPosition and the slot lists still drive panel sizing
// and counters) and only disable the two chrome renderers; the card face fully covers the chrome
// at rest (same 2.56 x 3.68 rect), so hiding it changes nothing until the card lifts off.
public partial class ShopUXManager
{
	private const string SlotFrameWellPath = "EmptyCardSpace/LockedWell";
	private const string SlotFrameShadowPath = "EmptyCardSpace/LockedShadow";

	private struct SlotFrameChrome
	{
		public SpriteRenderer Well;
		public SpriteRenderer Shadow;
	}

	private readonly Dictionary<int, SlotFrameChrome> _slotFrameChromeByFrameId = new Dictionary<int, SlotFrameChrome>();
	private readonly HashSet<int> _occupiedDeckSlots = new HashSet<int>();
	private readonly HashSet<int> _occupiedUtilitySlots = new HashSet<int>();

	/// <summary>Drops the per-refresh slot occupancy sets before a relayout or teardown re-derives them.</summary>
	private void ResetDeckSlotOccupancy()
	{
		_occupiedDeckSlots.Clear();
		_occupiedUtilitySlots.Clear();
	}

	/// <summary>Records the logical slot the assigner gave a deck or utility card (stacked copies share one slot).</summary>
	private void MarkDeckSlotOccupied(bool occupiesDeckSlot, int slotIndex)
	{
		if (slotIndex < 0) return;
		if (occupiesDeckSlot)
		{
			_occupiedDeckSlots.Add(slotIndex);
		}
		else
		{
			_occupiedUtilitySlots.Add(slotIndex);
		}
	}

	/// <summary>Re-syncs chrome visibility for all three slot frame lists from the current occupancy.</summary>
	private void RefreshSlotFrameVisibility()
	{
		RefreshShelfSlotFrameVisibility();
		ApplySlotFrameVisibility(_spawnedEmptySlots, _occupiedDeckSlots);
		ApplySlotFrameVisibility(_spawnedUtilitySlots, _occupiedUtilitySlots);
	}

	private void RefreshShelfSlotFrameVisibility()
	{
		if (_spawnedShopSlots.Count == 0) return;
		var occupiedSlots = new HashSet<int>();
		foreach (var card in _spawnedShopCards)
		{
			if (card == null) continue;
			CardPhysObjScript physObj = card.GetComponent<CardPhysObjScript>();
			if (physObj == null || physObj.shopItemIndex < 0 || physObj.shopSlotIndex < 0) continue;
			occupiedSlots.Add(physObj.shopSlotIndex);
		}
		ApplySlotFrameVisibility(_spawnedShopSlots, occupiedSlots);
	}

	private void ApplySlotFrameVisibility(List<GameObject> frames, HashSet<int> occupiedSlots)
	{
		for (int i = 0; i < frames.Count; i++)
		{
			GameObject frame = frames[i];
			if (frame == null) continue;
			bool visible = !occupiedSlots.Contains(i);
			SlotFrameChrome chrome = ResolveSlotFrameChrome(frame);
			if (chrome.Well != null) chrome.Well.enabled = visible;
			if (chrome.Shadow != null) chrome.Shadow.enabled = visible;
		}
	}

	private SlotFrameChrome ResolveSlotFrameChrome(GameObject frame)
	{
		int frameId = frame.GetInstanceID();
		if (_slotFrameChromeByFrameId.TryGetValue(frameId, out SlotFrameChrome chrome)) return chrome;
		Transform well = frame.transform.Find(SlotFrameWellPath);
		Transform shadow = frame.transform.Find(SlotFrameShadowPath);
		chrome.Well = well != null ? well.GetComponent<SpriteRenderer>() : null;
		chrome.Shadow = shadow != null ? shadow.GetComponent<SpriteRenderer>() : null;
		_slotFrameChromeByFrameId[frameId] = chrome;
		return chrome;
	}

	/// <summary>Frames were destroyed or replaced: their cached renderer pairs are stale.</summary>
	private void ClearSlotFrameChromeCache()
	{
		_slotFrameChromeByFrameId.Clear();
	}
}
