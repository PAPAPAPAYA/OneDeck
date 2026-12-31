using System;
using System.Collections.Generic;
using DefaultNamespace.Managers;
using UnityEngine;

/// <summary>
/// Self-pick gift cards (G5/G7 settlement gifts) as a PARTIAL of ShopSettleMode. A gift is an
/// ordinary passive card face flying in the reveal spread - never a fixed-unlock tile - whose
/// flip grants the card once and folds into the same flip counter so forward unlocks normally.
/// </summary>
public partial class ShopSettleMode
{
	/// <summary>
	/// Gifts owed by the active session, keyed on session.FixedUnlockIds and the persisted
	/// GiftGranted flags (not on PendingFixedUnlockIds): quitting after flipping the unlock tile
	/// but before flipping its gift still re-mounts the gift on resume, and a granted gift never
	/// spawns again even if the fixed unlock id already reached progress.fixedUnlocks.
	/// </summary>
	private List<ShopSelfPickPendingGift> PendingGiftsForReveal()
	{
		return ShopSelfPickService.PendingGifts(_session);
	}

	/// <summary>
	/// Spawns one gift as a normal card with a private flip callback: grant is idempotent and the
	/// callback counts toward _flipped at most once even if the flip component fires twice.
	/// </summary>
	private bool SpawnSelfPickGiftCard(ShopSelfPickPendingGift gift, Vector3 slot, float spreadScale, Vector3 from, int index)
	{
		if (string.IsNullOrEmpty(gift.TypeID)) return false;
		bool counted = false;
		Action onFlipped = () =>
		{
			if (counted) return;
			counted = true;
			ShopSelfPickService.GrantSelfPickGift(_session, MetaProgressStore.Current, gift.TypeID, gift.Track);
			OnCardFlipped();
		};
		return SpawnCard(gift.TypeID, slot, spreadScale, from, index, onFlipped);
	}
}
