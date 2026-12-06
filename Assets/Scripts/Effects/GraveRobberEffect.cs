using UnityEngine;

/// <summary>
/// GRAVE_ROBBER engine (4.0 step-5): "revive the enemy with the highest attack; this card's attack becomes that attack".
/// Ruling: SNAPSHOT — the attack value is copied once at revive resolution and
/// held on the carrier (CardScript.attackSnapshotValue), so later changes to the resurrected
/// enemy never ripple back into this card. Reuses the referenced ReviveEffect configured with
/// ReviveSortBy.MaxAttack; the revived card is read from CombatManager.lastCardRevived.
/// </summary>
public class GraveRobberEffect : EffectScript
{
	[Tooltip("ReviveEffect configured for enemy-side max-attack revive (same child GO)")]
	public ReviveEffect reviveEngine;

	public void ReviveStrongestEnemyAndSnapshot()
	{
		if (reviveEngine == null || myCardScript == null) return;
		reviveEngine.ReviveTheirCards(1);

		var revived = combatManager != null ? combatManager.lastCardRevived : null;
		if (revived == null) return;
		if (revived.myStatusRef == myCardScript.myStatusRef) return; // defensive: only enemy sources
		myCardScript.attackSnapshotValue = revived.GetAttack();
		// The snapshot REPLACES the card's attack identity — pre-snapshot buffs must not
		// survive as attackGrowth residue, or enhancedOnly / onlyEnhanced pools would still
		// count this card as "enhanced" after the hold masks everything.
		myCardScript.attackGrowth = 0;
		myCardScript.attackModThisRound = 0;
		CombatInfoDisplayer.me?.RefreshDeckInfo();
	}
}
