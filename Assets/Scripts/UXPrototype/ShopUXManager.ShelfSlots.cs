using System.Collections.Generic;
using UnityEngine;
using DG.Tweening;

// Shelf persistent empty slot frames (plan-shop-shelf-empty-slot-frames-2026-12-21): one
// EmptyCardSpace frame per shelf card of the current board, sitting behind the cards at the
// same grid positions. The Shop panel / header / reroll button are sized on cards + frames,
// so purchases within a visit never shrink or hide them — only entry / reroll rebuild the
// frames for the new board count. Display-only split file; the ShopUXManager.cs main file
// keeps only the wiring per the clean-as-you-code rule.
public partial class ShopUXManager : MonoBehaviour
{
	// VISUAL-FIX(2026-12-21): a bought-out shelf collapsed the Shop panel trio entirely
	//   Cause:    RefreshLayout fed the Shop panel only SpawnedShopCards, so every purchase
	//             shrank the content bounds; the last purchase left zero bounds, which
	//             FitPanel turns into SetActive(false) on panel + header + reroll button
	//   Affects:  ShopUXManager.ShelfSlots (this partial: RebuildShelfSlots /
	//             ClearSpawnedShopSlots), the ShopUXManager spawn / purchase / relayout
	//             wiring (see the VISUAL-FIX(2026-12-21) block at RemoveFromShopCards),
	//             ShopSectionPanels.RefreshLayout shop targets
	//   Regress:  Buy any shelf card: no card moves, panel geometry unchanged; buy all:
	//             N empty frames stay, panel / header / reroll stay active; reroll with a
	//             new count: frames rebuild to the new count and the deck band rows follow;
	//             settle visit: no frames (board suppressed) and the trio stays hidden by
	//             SetShelfVisible(false)
	//   Related:  plan-shop-shelf-empty-slot-frames-2026-12-21 (replaces the 2026-09-22
	//             "empty shelf hides the trio" ruling), SpawnEmptySlots / SpawnUtilitySlots

	private List<GameObject> _spawnedShopSlots = new List<GameObject>();

	/// <summary>Persistent empty-slot frames behind the shelf cards; list order = slot index.</summary>
	public IReadOnlyList<GameObject> SpawnedShopSlots => _spawnedShopSlots;

	public int SpawnedShopSlotCount => _spawnedShopSlots.Count;

	/// <summary>
	/// Rebuild the shelf frames for `count` slots (the current board's card count). Called by
	/// InstantiateShopPhysCards (shop entry / settle exit) and SpawnShopCardsInternal (reroll)
	/// so both board paths rebuild exactly once; the settle visit keeps zero frames because
	/// its suppressed board early-returns before the rebuild.
	/// </summary>
	private void RebuildShelfSlots(int count)
	{
		ClearSpawnedShopSlots();
		if (emptyCardSpacePrefab == null || count <= 0) return;

		for (int i = 0; i < count; i++)
		{
			Vector3 slotPosition = GetShopItemSlotPosition(i) + new Vector3(0f, 0f, emptySlotZOffset);
			GameObject emptySpace = Instantiate(emptyCardSpacePrefab, slotPosition, Quaternion.identity, spawnParent);

			CardPhysObjScript physObjScript = emptySpace.GetComponent<CardPhysObjScript>();
			if (physObjScript != null)
			{
				physObjScript.SetPositionImmediate(slotPosition);
				// Same entry ripple as the deck/utility frames; once the board settles the
				// zero-distance retarget is a no-op, mirroring SpawnEmptySlots.
				physObjScript.SetScaleImmediate(Vector3.zero);
				physObjScript.SetTargetScale(physCardSize, Ease.OutBack, emptySlotSpawnDuration, i * emptySlotSpawnStagger);
			}
			else
			{
				emptySpace.transform.localScale = physCardSize;
			}

			_spawnedShopSlots.Add(emptySpace);
		}
		RefreshSlotFrameVisibility();
	}

	/// <summary>Destroy all shelf frames; paired with ClearSpawnedShopCards so frames and cards share the same lifecycle gates (OwnsDeckCards deferral included).</summary>
	private void ClearSpawnedShopSlots()
	{
		foreach (var slot in _spawnedShopSlots)
		{
			if (slot != null)
			{
				Destroy(slot);
			}
		}
		_spawnedShopSlots.Clear();
		ClearSlotFrameChromeCache();
	}
}
