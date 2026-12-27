using DefaultNamespace;
using DefaultNamespace.SOScripts;
using UnityEngine;

/// <summary>
/// Attack settlement for the attack-attribute redesign.
/// Attack() resolves the card's current attack (GetAttack(), including permanent growth,
/// this-round modifiers and dynamic resolvers) and deals it per segment (GetAttackTimes()).
/// Each segment reuses the HPAlterEffect damage pipeline (immediate HP loss + Attack animation
/// + damage events + per-card stats), preserving the xN multi-hit rules.
/// Every segment raises the attack-action events (onAnyCardAttacked / onAnyFriendlyCardAttacked)
/// inside its own chain scope — per-segment attack events, see RaiseAttackEvents.
/// </summary>
public class AttackEffect : HPAlterEffect
{
	private bool _forceNextDrySwing;

	protected override int ComputeTotalDamage()
	{
		return (myCardScript != null ? myCardScript.GetAttack() : 0) + extraDmg;
	}

	/// <summary>
	/// Attack: one segment per attack-time on the card (attack xN).
	/// Swings dry-swing (no HP loss, still animates and raises attack events) when damage is <= 0.
	/// </summary>
	public void Attack()
	{
		if (myCardScript == null) return;
		AttackTimes(myCardScript.GetAttackTimes());
	}

	/// <summary>
	/// Arms a single forced dry swing consumed by the next Attack/AttackSelf (GRAVE_ROBBER miss).
	/// </summary>
	public void ForceDrySwingOnce()
	{
		_forceNextDrySwing = true;
	}

	/// <summary>
	/// Attack with an explicit segment count (e.g. a woken card attacking once with its own attack).
	/// Only myCardScript == null or times <= 0 no-ops; non-positive per-segment damage dry-swings.
	/// Per-segment attack events (plans/plan-per-segment-attack-events-2026-09-05.md): every
	/// segment opens its own chain scope, so attack-event reactions (RELIC_HIVE, RELIC_ATTACK_HEX,
	/// RELIC_ATTACK_BURIAL) fire once PER SEGMENT instead of once per attack action. The segment
	/// count is captured once here and never re-read mid-action — a reaction granting attack
	/// times must not grow the current action's segment count (anti-loop).
	/// </summary>
	public void AttackTimes(int times)
	{
		if (myCardScript == null || times <= 0) return;
		bool forceDrySwing = ConsumeForcedDrySwing();
		if (forceDrySwing) times = 1;
		var guard = CombatBudgetGuard.Me;
		if (guard != null)
		{
			times = guard.ConsumeCascadeWorkUpTo(times);
			if (times <= 0) return;
		}
		var chainManager = EffectChainManager.Me;
		for (int i = 0; i < times; i++)
		{
			if (guard != null && guard.CascadeWorkTripped) break;
			bool scopeActive = chainManager != null;
			if (scopeActive)
			{
				chainManager.BeginAttackSegmentScope(myCardScript.gameObject, gameObject);
			}
			if (forceDrySwing || ComputeTotalDamage() <= 0)
			{
				CaptureDrySwingAttackRequest(false);
			}
			// RELIC_BLOOD_PACT (ruling 2026-08-31): while armed, damaging friendly attacks on
			// the ENEMY player deal NO damage and instead enhance the enemy curse by the same
			// amount — self-damage (AttackSelfTimes -> DecreaseMyHp) is untouched. Dry swings
			// skip blood-pact conversion; attack events still raise below.
			else if (BloodPactConvertsDamage())
			{
				EnhanceCurseForBloodPact();
			}
			else
			{
				DecreaseTheirHp();
			}
			RaiseAttackEvents();
			if (scopeActive)
			{
				chainManager.EndAttackSegmentScope();
			}
		}
	}

	private bool BloodPactConvertsDamage()
	{
		if (myCardScript == null || combatManager == null || myCardScript.myStatusRef == null) return false;
		var tracker = ValueTrackerManager.me;
		if (tracker == null) return false;
		var flag = myCardScript.myStatusRef == combatManager.ownerPlayerStatusRef
			? tracker.bloodPactOwnerThisRoundRef
			: tracker.bloodPactEnemyThisRoundRef;
		return flag != null && flag.value > 0;
	}

	private void EnhanceCurseForBloodPact()
	{
		var storage = GameEventStorage.me;
		if (storage == null) return;
		int amount = myCardScript != null ? myCardScript.GetAttack() : 0;
		EnhanceEnemyCurseWithConfig(storage.curseCardTypeID, storage.curseCardPrefab, null, 0f, amount);
	}

	public void AttackSelf()
	{
		if (myCardScript == null) return;
		AttackSelfTimes(myCardScript.GetAttackTimes());
	}

	public void AttackSelfTimes(int times)
	{
		if (myCardScript == null || times <= 0) return;
		bool forceDrySwing = ConsumeForcedDrySwing();
		if (forceDrySwing) times = 1;
		var guard = CombatBudgetGuard.Me;
		if (guard != null)
		{
			times = guard.ConsumeCascadeWorkUpTo(times);
			if (times <= 0) return;
		}
		var chainManager = EffectChainManager.Me;
		for (int i = 0; i < times; i++)
		{
			if (guard != null && guard.CascadeWorkTripped) break;
			bool scopeActive = chainManager != null;
			if (scopeActive)
			{
				chainManager.BeginAttackSegmentScope(myCardScript.gameObject, gameObject);
			}
			if (forceDrySwing || ComputeTotalDamage() <= 0)
			{
				CaptureDrySwingAttackRequest(true);
			}
			else
			{
				DecreaseMyHp();
			}
			// Self-attacks are attack actions for both attack-action events; the
			// attack-reactive passives react to JU_ON / fatigue self-damage too
			// (user ruling 2026-12-15). Delivery stays faction-scoped below.
			RaiseAttackEvents();
			if (scopeActive)
			{
				chainManager.EndAttackSegmentScope();
			}
		}
	}

	/// <summary>
	/// Attack with one segment per opponent-buried-count tracker value
	/// (BONE_COMBINATION "attack x enemy cards buried this round"). Each hit deals the card's attack.
	/// </summary>
	public void AttackTimesBasedOnOpponentBuriedCount()
	{
		int times = 0;
		if (ValueTrackerManager.me != null)
		{
			if (myCardScript.myStatusRef == combatManager.ownerPlayerStatusRef)
			{
				if (ValueTrackerManager.me.enemyCardsBuriedCountRef != null)
				{
					times = ValueTrackerManager.me.enemyCardsBuriedCountRef.value;
				}
			}
			else
			{
				if (ValueTrackerManager.me.ownerCardsBuriedCountRef != null)
				{
					times = ValueTrackerManager.me.ownerCardsBuriedCountRef.value;
				}
			}
		}
		AttackTimes(times);
	}

	/// <summary>
	/// Attack with one segment per ownerIntSO/enemyIntSO value
	/// (BODY_CANON "attack per friendly card in the grave").
	/// </summary>
	public virtual void AttackTimesBasedOnIntSO()
	{
		IntSO intSO = GetIntSOForOwner(ownerIntSO, enemyIntSO);
		if (intSO == null) return;
		AttackTimes(intSO.value);
	}

	private bool ConsumeForcedDrySwing()
	{
		bool forced = _forceNextDrySwing;
		_forceNextDrySwing = false;
		return forced;
	}

	private void CaptureDrySwingAttackRequest(bool isSelfAttack)
	{
		if (myCard == null || myCardScript == null || combatManager == null) return;
		var targetStatus = isSelfAttack ? myCardScript.myStatusRef : myCardScript.theirStatusRef;
		bool isAttackingEnemy = targetStatus != combatManager.ownerPlayerStatusRef;
		var recorderGo = EffectChainManager.Me != null ? EffectChainManager.Me.currentEffectRecorder : null;
		var recorder = recorderGo != null ? recorderGo.GetComponent<EffectRecorder>() : null;
		if (recorder != null)
		{
			recorder.TryAddAnimationRequest(new AnimationRequest {
				type = AnimationRequestType.Attack,
				attackerCard = myCard,
				isAttackingEnemy = isAttackingEnemy,
				onHit = null,
				onComplete = null
			});
		}
	}

	/// <summary>
	/// Attack-action timepoint (once per SEGMENT, per-segment redesign — the caller
	/// wraps each segment in its own chain scope via BeginAttackSegmentScope/EndAttackSegmentScope,
	/// so a same-card reactor fires on every segment instead of being blocked by the chain pair guard).
	/// Both onAnyCardAttacked and onAnyFriendlyCardAttacked cover every attack action,
	/// including self-attacks (JU_ON curse, fatigue token; user ruling 2026-12-15).
	/// Both are delivered to the attacking card's faction: a friendly attacker raises
	/// RaiseOwner(), an enemy attacker raises RaiseOpponent() — an owner-side card's
	/// self-attack reaches only the owner-side listeners, and an enemy card's self-attack
	/// reaches only the enemy-side listeners.
	/// </summary>
	private void RaiseAttackEvents()
	{
		if (myCardScript == null || combatManager == null) return;
		combatManager.lastCardAttacked = myCardScript;

		var storage = GameEventStorage.me;
		if (storage == null) return;

		if (myCardScript.myStatusRef == combatManager.ownerPlayerStatusRef)
		{
			storage.onAnyCardAttacked?.RaiseOwner();
			storage.onAnyFriendlyCardAttacked?.RaiseOwner();
		}
		else
		{
			storage.onAnyCardAttacked?.RaiseOpponent();
			storage.onAnyFriendlyCardAttacked?.RaiseOpponent();
		}
	}
}
