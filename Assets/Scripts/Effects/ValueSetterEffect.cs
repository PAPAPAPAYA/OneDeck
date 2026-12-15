using UnityEngine;

/// <summary>
/// Generic IntSO setter effect (4.0 step-5): sets the configured IntSO to a fixed value when
/// the bound event fires. Used by RELIC_GRAVE_LORD to arm its side's per-round grave-creature
/// aura on each shuffle (ValueTrackerManager.graveCreatureAura*ThisRoundRef, reset at round
/// start before afterShuffle re-arms it).
/// </summary>
public class ValueSetterEffect : EffectScript
{
	[Tooltip("IntSO to set when the card belongs to the owner (player) side")]
	public IntSO targetIntSO;
	[Tooltip("IntSO to set when the card belongs to the enemy side; falls back to targetIntSO when unset")]
	public IntSO enemySideIntSO;
	[Tooltip("Value to write")]
	public int value = 1;

	public void SetIntSO()
	{
		IntSO target = ResolveTargetIntSO();
		if (target != null)
		{
			target.value = value;
		}
	}

	private IntSO ResolveTargetIntSO()
	{
		if (enemySideIntSO == null || myCardScript == null) return targetIntSO;
		var cm = combatManager != null ? combatManager : CombatManager.Me;
		if (cm == null) return targetIntSO;
		return myCardScript.myStatusRef == cm.ownerPlayerStatusRef ? targetIntSO : enemySideIntSO;
	}
}
