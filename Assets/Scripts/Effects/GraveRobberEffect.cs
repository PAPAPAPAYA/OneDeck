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
	[Tooltip("AttackEffect on the same child GO that follows this effect in the container chain")]
	public AttackEffect attackEffect;

	public void ReviveStrongestEnemyAndSnapshot()
	{
		if (myCardScript == null || combatManager == null) return;
		ResolveReviveEngine()?.ReviveTheirCards(1);

		var revived = combatManager.lastCardRevived;
		if (revived != null
			&& revived.gameObject != myCard
			&& revived.myStatusRef != null
			&& revived.myStatusRef != myCardScript.myStatusRef)
		{
			myCardScript.attackSnapshotValue = revived.GetAttack();
			// The snapshot REPLACES the card's attack identity — pre-snapshot buffs must not
			// survive as attackGrowth residue, or enhancedOnly / onlyEnhanced pools would still
			// count this card as "enhanced" after the hold masks everything.
			myCardScript.attackGrowth = 0;
			myCardScript.attackModThisRound = 0;
			return;
		}

		ResolveAttackEffect()?.ForceDrySwingOnce();
	}

	private ReviveEffect ResolveReviveEngine()
	{
		if (reviveEngine != null) return reviveEngine;
		var local = GetComponent<ReviveEffect>();
		return local != null ? local : myCardScript.GetComponentInChildren<ReviveEffect>(true);
	}

	private AttackEffect ResolveAttackEffect()
	{
		if (attackEffect != null) return attackEffect;
		var local = GetComponent<AttackEffect>();
		return local != null ? local : myCardScript.GetComponentInChildren<AttackEffect>(true);
	}
}
