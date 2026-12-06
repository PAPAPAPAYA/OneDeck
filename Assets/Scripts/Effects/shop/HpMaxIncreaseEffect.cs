using UnityEngine;

/// <summary>
/// HP-max meter card effect: each purchase adds <c>amount</c> max HP AND the same
/// amount to a run-persistent purchase-bonus counter, so the shop-entry formula
/// (hpMaxOg + per-session growth + deck HP passives + purchases) reproduces the live max on
/// every recompute. The card never enters the player deck: ShopManager.BuyFunc treats it as a
/// self-exile meter card (no ceiling, repeatable, same family as the other meter cards (deck-size / upgrade-cap)).
/// </summary>
public class HpMaxIncreaseEffect : EffectScript
{
	[Tooltip("Run-persistent accumulated max-HP bonus (reset at run start), bumped by the same amount.")]
	public IntSO hpMaxPurchaseBonusRef;

	public void IncreaseHpMaxBy(int amount)
	{
		if (hpMaxPurchaseBonusRef != null)
		{
			hpMaxPurchaseBonusRef.value += amount;
		}
		// Resolve lazily: OnEnable is not guaranteed to have run in EditMode tests / preview scenes.
		var script = myCardScript != null
			? myCardScript
			: (transform.parent != null ? transform.parent.GetComponent<CardScript>() : null);
		var status = script != null ? script.myStatusRef : null;
		if (status != null)
		{
			status.hpMax += amount;
			status.hp = status.hpMax; // shop invariant: full HP during the shop phase
		}
	}
}
