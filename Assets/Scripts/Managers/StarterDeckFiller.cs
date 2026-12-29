using UnityEngine;

/// <summary>
/// Pure helper that tops up a new run's deck with its default-deck template card up to the
/// effective starting slot count (base + meta slot grants). Later-session slot growth is left
/// for the player to buy into; callers gate on session 0.
/// </summary>
public static class StarterDeckFiller
{
	public static int FillToSlotLimit(DeckSO deck, GameObject templateCard, int targetSlots, bool duplicateShareSlot)
	{
		if (deck == null || deck.deck == null || templateCard == null || targetSlots <= 0) return 0;
		CardScript script = templateCard.GetComponent<CardScript>();
		// Slot-free templates (e.g. HP passives) must never be multiplied by slot count:
		// duplicating them would stack passive bonuses the player never earned.
		if (script == null || !script.occupiesDeckSlot) return 0;

		int added = 0;
		// Hard bound on iterations: shared slots or pre-existing cards can never spin this loop.
		for (int i = 0; i < targetSlots; i++)
		{
			if (UtilityFuncManagerScript.CountSlotOccupyingCards(deck, duplicateShareSlot) >= targetSlots) break;
			// A duplicate type under shared slots occupies no extra slot, so adding it would pile
			// up cards without advancing occupancy toward targetSlots.
			if (duplicateShareSlot && !string.IsNullOrEmpty(script.cardTypeID)
				&& UtilityFuncManagerScript.DeckContainsCardType(deck, script.cardTypeID))
			{
				break;
			}
			deck.deck.Add(templateCard);
			added++;
		}
		return added;
	}
}
