using System.Collections.Generic;
using DefaultNamespace;
using DefaultNamespace.SOScripts;
using UnityEngine;
using DefaultNamespace.Managers;

public class EffectScript : MonoBehaviour
{
	/// <summary>
	/// Creature membership filter for movement-effect pools (4.0 step-5): BuryEffect and
	/// StageEffect use this; ReviveEffect keeps its own nested CreatureFilter enum.
	/// Append-only: effects serialize this as ints - inserting or reordering corrupts existing assets.
	/// Creature selects CardType.Creature; Phenomenon (renamed from NonCreature)
	/// selects CardType.None ONLY - tokens are a third bucket matched by neither side.
	/// Token (renamed from Status): selects CardType.Token cards
	/// (tokens: RIFT believers + JU_ON curses), never creatures.
	/// Damager (plan-card-selector-targeting §3.1/A.5): damage-capability
	/// predicate (IsCreature || HasAttackAttribute) — the Giver-family filter
	/// (StatusEffectGiverEffect.PassesDamageFilter). Read by CardSelectorSolver only;
	/// legacy PassesCreatureFilter implementations deliberately do not handle it (a
	/// serialized Damager on a legacy component falls through to Any behavior — frozen path).
	/// </summary>
	public enum EffectCreatureFilter { Any, Creature, Phenomenon, Token, Damager }

	protected CombatManager combatManager;
	protected GameObject myCard;
	protected CardScript myCardScript;
	protected virtual void OnEnable()
	{
		combatManager = CombatManager.Me;		myCard = transform.parent.gameObject;
		myCardScript = myCard.GetComponent<CardScript>();
	}

	#region Helper Methods - Card Ownership & Colors
	protected IntSO GetIntSOForOwner(IntSO ownerIntSO, IntSO enemyIntSO)
	{
		if (myCardScript == null || combatManager == null) return null;
		return myCardScript.myStatusRef == combatManager.ownerPlayerStatusRef
			? ownerIntSO
			: enemyIntSO;
	}
	#endregion

	#region Helper Methods - Status Effect Application Core
	protected void ApplyStatusEffectCore(
		CardScript targetCardScript,
		EnumStorage.StatusEffect effect,
		int amount,
		GameObject resolverPrefab,
		ParticleSystem particlePrefab,
		float particleYOffset,
		int resolverCount)
	{
		if (effect == EnumStorage.StatusEffect.None) return;
		if (CombatBudgetGuard.Me != null)
		{
			if (CombatBudgetGuard.Me.CascadeWorkTripped) return;
			amount = CombatBudgetGuard.Me.ConsumeCascadeWorkUpTo(amount);
			if (amount <= 0 || CombatBudgetGuard.Me.CascadeWorkTripped) return;
		}

		if (ValueTrackerManager.me != null)
		{
			if (ValueTrackerManager.me.lastAppliedStatusEffectRef != null)
				ValueTrackerManager.me.lastAppliedStatusEffectRef.value = effect;
			if (ValueTrackerManager.me.lastAppliedStatusEffectAmountRef != null)
				ValueTrackerManager.me.lastAppliedStatusEffectAmountRef.value = amount;
		}

		combatManager.lastCardGotStatusEffect = targetCardScript;
		GameEventStorage.me?.onMeGotStatusEffect?.RaiseSpecific(targetCardScript.gameObject);

		if (effect == EnumStorage.StatusEffect.Power)
		{
			CombatPerCardStatsTracker.Me?.RecordPowerGiven(myCardScript, amount);
			CombatPerCardStatsTracker.Me?.RecordPowerReceived(targetCardScript, amount);

			combatManager.lastCardGotPower = targetCardScript;
			GameEventStorage.me?.onAnyCardGotPower?.Raise();
			GameEventStorage.me?.onMeGotPower?.RaiseSpecific(targetCardScript.gameObject);
			if (targetCardScript.myStatusRef == combatManager.ownerPlayerStatusRef)
			{
				GameEventStorage.me?.onFriendlyCardGotPower?.RaiseOwner();
				GameEventStorage.me?.onEnemyCardGotPower?.RaiseOpponent();
			}
			else
			{
				GameEventStorage.me?.onFriendlyCardGotPower?.RaiseOpponent();
				GameEventStorage.me?.onEnemyCardGotPower?.RaiseOwner();
			}

			// Transitional invariant (attack-attribute phases 2/3): a card must never hold
			// both Power layers and the attack attribute — AttackEffect does not count Power
			// layers (ComputeTotalDamage bypasses DmgCalculator), so a mixed card silently
			// loses damage. Flag any violation; the mix-use prefab audit test backs this up.
			if (targetCardScript.HasAttackAttribute)
			{
				TestManager.LogError("[AttackAttribute] Card '" + targetCardScript.gameObject.name +
					"' gained Power while having the attack attribute (mixed Power + attack); Power layers will not contribute damage.");
			}
		}

		// Snapshot display state before mutating so card text updates are deferred until animation completes
		var recorderGo = EffectChainManager.Me != null ? EffectChainManager.Me.currentEffectRecorder : null;
		var recorder = recorderGo != null ? recorderGo.GetComponent<EffectRecorder>() : null;
		if (recorder != null && RecorderAnimationPlayer.me != null)
		{
			targetCardScript.SnapshotDisplayState();
		}

		for (int i = 0; i < amount; i++)
		{
			targetCardScript.myStatusEffects.Add(effect);
		}

		if (resolverPrefab != null)
		{
			for (int i = 0; i < resolverCount; i++)
			{
				var tagResolver = Instantiate(resolverPrefab, targetCardScript.transform);
				GameEventStorage.me?.onThisTagResolverAttached?.RaiseSpecific(tagResolver);
			}
		}

		recorderGo = EffectChainManager.Me != null ? EffectChainManager.Me.currentEffectRecorder : null;
		recorder = recorderGo != null ? recorderGo.GetComponent<EffectRecorder>() : null;
		if (recorder != null)
		{
			TestManager.Log("[ApplyStatusEffectCore] Capturing StatusEffectChange for " + targetCardScript?.name + ". Recorder has " + recorder.animationRequests.Count + " requests before add.");
			recorder.TryAddAnimationRequest(new AnimationRequest
			{
				type = AnimationRequestType.StatusEffectChange,
				targetCard = targetCardScript.gameObject,
				statusEffect = effect,
				statusEffectAmount = amount,
				statusEffectDelta = amount,
				statusEffectParticlePrefab = particlePrefab,
				statusEffectParticleYOffset = particleYOffset
			});
		}

	}

	// VISUAL-FIX(2026-11-26): masked-attack cards (IgnoresAttackBuffs) still played the grant
	//   projectile after the display guard — the face never moved, but a projectile flew and
	//   the log/stats claimed a grant the settlement never deals.
	//   Cause:    ApplyAttackCore applied stats/events/growth/capture unconditionally; only
	//             GetAttackForDisplay() knew about the mask.
	//   Affects:  EffectScript.ApplyAttackCore (returns bool now) + every caller's batch
	//             animation capture (AttackGiverEffect family / AttackGainReactionEffect /
	//             CurseEffect inline capture) + selector pools pre-excluding masked cards.
	//   Regress:  Deterministic grant onto a masked card (override-armed curse enhancement,
	//             masked self-gain): NO projectile/particle, face unchanged, log shows the
	//             immune line; grants onto normal cards and the attack-times axis unchanged.
	protected bool ApplyAttackCore(
		CardScript targetCardScript,
		int amount,
		ParticleSystem particlePrefab,
		float particleYOffset)
	{
		if (CombatBudgetGuard.Me != null && CombatBudgetGuard.Me.CascadeWorkTripped) return false;
		if (targetCardScript == null || amount == 0) return false;

		if (targetCardScript.IgnoresAttackBuffs) return false;

		CombatPerCardStatsTracker.Me?.RecordAttackGiven(myCardScript, amount);
		CombatPerCardStatsTracker.Me?.RecordAttackReceived(targetCardScript, amount);

		combatManager.lastCardGainedAttack = targetCardScript;
		combatManager.lastAttackGainedAmount = amount;
		GameEventStorage.me?.onAnyCardGainedAttack?.Raise();
		GameEventStorage.me?.onMeGainedAttack?.RaiseSpecific(targetCardScript.gameObject);
		if (targetCardScript.myStatusRef == combatManager.ownerPlayerStatusRef)
		{
			GameEventStorage.me?.onFriendlyCardGainedAttack?.RaiseOwner();
			GameEventStorage.me?.onEnemyCardGainedAttack?.RaiseOpponent();
		}
		else
		{
			GameEventStorage.me?.onFriendlyCardGainedAttack?.RaiseOpponent();
			GameEventStorage.me?.onEnemyCardGainedAttack?.RaiseOwner();
		}

		targetCardScript.ModifyAttack(amount);

		var recorderGo = EffectChainManager.Me != null ? EffectChainManager.Me.currentEffectRecorder : null;
		var recorder = recorderGo != null ? recorderGo.GetComponent<EffectRecorder>() : null;
		if (recorder != null)
		{
			recorder.TryAddAnimationRequest(new AnimationRequest
			{
				type = AnimationRequestType.AttackChange,
				targetCard = targetCardScript.gameObject,
				statusEffectAmount = amount,
				statusEffectParticlePrefab = particlePrefab,
				statusEffectParticleYOffset = particleYOffset
			});
		}

		return true;
	}

	// Shared curse-strengthening core for CurseEffect components and AttackEffect's blood-pact
	// conversion (attack cards carry no CurseEffect of their own; the config comes from GameEventStorage).
	protected void EnhanceEnemyCurseWithConfig(StringSO curseCardTypeID, GameObject curseCardPrefab,
		ParticleSystem particlePrefab, float particleYOffset, int attackAmount)
	{
		if (CombatBudgetGuard.Me != null && CombatBudgetGuard.Me.CascadeWorkTripped) return;
		if (curseCardTypeID == null || string.IsNullOrEmpty(curseCardTypeID.value)) return;
		if (attackAmount <= 0) return;

		CardScript targetCard = FindCardWithTypeID(curseCardTypeID.value, myCardScript.theirStatusRef);
		bool isNewlyCreated = false;
		if (targetCard == null)
		{
			if (curseCardPrefab == null) return;
			targetCard = CreateCurseCardForSide(curseCardPrefab, myCardScript.theirStatusRef);
			isNewlyCreated = true;
		}
		if (targetCard != null)
		{
			ApplyAttackToCardWithProjectileCore(targetCard, attackAmount, isNewlyCreated, particlePrefab, particleYOffset);
		}
	}

	protected CardScript FindCardWithTypeID(string typeID, PlayerStatusSO side)
	{
		if (combatManager == null || myCardScript == null) return null;
		foreach (var card in combatManager.combinedDeckZone)
		{
			var cardScript = card != null ? card.GetComponent<CardScript>() : null;
			if (cardScript == null) continue;
			if (CombatManager.ShouldSkipEffectProcessing(cardScript)) continue;
			if (cardScript.myStatusRef == side && cardScript.cardTypeID == typeID)
			{
				return cardScript;
			}
		}

		if (combatManager.revealZone != null)
		{
			var revealCardScript = combatManager.revealZone.GetComponent<CardScript>();
			if (revealCardScript != null &&
			    !CombatManager.ShouldSkipEffectProcessing(revealCardScript) &&
			    revealCardScript.myStatusRef == side &&
			    revealCardScript.cardTypeID == typeID)
			{
				return revealCardScript;
			}
		}
		return null;
	}

	protected CardScript CreateCurseCardForSide(GameObject cardToCreate, PlayerStatusSO targetSide)
	{
		CombatFuncs.me.AddCard_TargetSpecific(cardToCreate, targetSide, myCardScript);
		if (combatManager.combinedDeckZone.Count > 0)
		{
			var newCard = combatManager.combinedDeckZone[0];
			var newCardScript = newCard.GetComponent<CardScript>();
			return newCardScript;
		}
		return null;
	}

	protected bool ApplyAttackToCardWithProjectileCore(CardScript targetCard, int amount, bool isNewlyCreated,
		ParticleSystem particlePrefab, float particleYOffset)
	{
		if (CombatBudgetGuard.Me != null && CombatBudgetGuard.Me.CascadeWorkTripped) return false;
		if (targetCard == null || amount <= 0) return false;
		if (!ApplyAttackCore(targetCard, amount, particlePrefab, particleYOffset)) return false;

		if (targetCard.cardTypeID == GameEventStorage.me?.curseCardTypeID?.value)
		{
			if (targetCard.myStatusRef == combatManager.enemyPlayerStatusRef)
			{
				GameEventStorage.me?.onEnemyCurseCardGainedAttack?.RaiseOwner();
			}
			else
			{
				GameEventStorage.me?.onEnemyCurseCardGainedAttack?.RaiseOpponent();
			}
		}

		var recorderGo = EffectChainManager.Me != null ? EffectChainManager.Me.currentEffectRecorder : null;
		var recorder = recorderGo != null ? recorderGo.GetComponent<EffectRecorder>() : null;
		if (recorder != null)
		{
			if (isNewlyCreated)
			{
				int deckIndex = CombatManager.Me != null ? CombatManager.Me.combinedDeckZone.IndexOf(targetCard.gameObject) : -1;
				if (deckIndex < 0) deckIndex = 0;

				recorder.TryAddAnimationRequest(new AnimationRequest
				{
					type = AnimationRequestType.MoveToPopUpPosition,
					targetCard = targetCard.gameObject,
					targetIndex = deckIndex
				});
			}
			else
			{
				recorder.TryAddAnimationRequest(new AnimationRequest
				{
					type = AnimationRequestType.PopUp,
					targetCard = targetCard.gameObject
				});
			}

			recorder.TryAddAnimationRequest(new AnimationRequest
			{
				type = AnimationRequestType.StatusEffectProjectile,
				attackerCard = myCard,
				targetCard = targetCard.gameObject,
				projectileCount = amount
			});

			recorder.TryAddAnimationRequest(new AnimationRequest
			{
				type = AnimationRequestType.SlotIn,
				targetCard = targetCard.gameObject
			});
		}
		return true;
	}

	#endregion

	#region Helper Methods - Visuals
	protected void TriggerTintForStatusEffect(CardScript targetCard, EnumStorage.StatusEffect effect)
	{
		if (effect != EnumStorage.StatusEffect.Infected && effect != EnumStorage.StatusEffect.Power) return;
		CombatManager.Me?.visuals?.ApplyStatusTint(targetCard, effect);
	}

	protected void CaptureStatusEffectChangeAnimationRequest(GameObject targetCard, EnumStorage.StatusEffect effect, int amount)
	{
		var recorderGo = EffectChainManager.Me != null ? EffectChainManager.Me.currentEffectRecorder : null;
		var recorder = recorderGo != null ? recorderGo.GetComponent<EffectRecorder>() : null;
		if (recorder != null && RecorderAnimationPlayer.me != null)
		{
			recorder.TryAddAnimationRequest(new AnimationRequest
			{
				type = AnimationRequestType.StatusEffectChange,
				targetCard = targetCard,
				statusEffect = effect,
				statusEffectAmount = amount,
				statusEffectDelta = amount
			});
		}
		else
		{
			var targetCardScript = targetCard.GetComponent<CardScript>();
			if (targetCardScript != null)
			{
				TriggerTintForStatusEffect(targetCardScript, effect);
			}
		}
	}

	protected void CapturePopUpStatusEffectChangeSlotIn(GameObject targetCard, EnumStorage.StatusEffect effect, int amount)
	{
		var recorderGo = EffectChainManager.Me != null ? EffectChainManager.Me.currentEffectRecorder : null;
		var recorder = recorderGo != null ? recorderGo.GetComponent<EffectRecorder>() : null;
		if (recorder == null) return;

		recorder.TryAddAnimationRequest(new AnimationRequest
		{
			type = AnimationRequestType.PopUp,
			targetCard = targetCard
		});

		recorder.TryAddAnimationRequest(new AnimationRequest
		{
			type = AnimationRequestType.StatusEffectChange,
			targetCard = targetCard,
			statusEffect = effect,
			statusEffectAmount = amount,
			statusEffectDelta = amount
		});

		recorder.TryAddAnimationRequest(new AnimationRequest
		{
			type = AnimationRequestType.SlotIn,
			targetCard = targetCard
		});
	}
	#endregion


	protected void CaptureBatchStatusEffectConsumeAnimation(
		GameObject sourceCard,
		List<CardScript> targetCards,
		EnumStorage.StatusEffect effect,
		int amountPerTarget)
	{
		var amounts = new List<int>();
		if (targetCards != null)
		{
			for (int i = 0; i < targetCards.Count; i++) amounts.Add(amountPerTarget);
		}
		CaptureBatchStatusEffectConsumeAnimation(sourceCard, targetCards, effect, amounts, null);
	}

	// VISUAL-FIX(2026-06-13): ConsumeHostileCursePower needs batch consume animation with per-target amounts
	//   Cause:    ConsumeHostileCursePower can consume a variable number of Power layers from each
	//             enemy curse card and the absorbed power should fly toward statusEffectConsumePos,
	//             but no batch animation helper supported per-target counts or a custom end position.
	//   Affects:  CurseEffect, EffectScript, RecorderAnimationPlayer, CombatUXManager, AnimationRequest
	//   Regress:  Reveal CURSE_SUMMONER or PREMATURE when multiple enemy curse cards carry Power
	//             Check: all target curse cards pop up together, projectiles fly from each target
	//             toward statusEffectConsumePos with one projectile per consumed layer, status text
	//             updates after projectiles land, then all targets slot back in together.
	//   Updated(2026-06-21): Source cards now update status text when projectiles spawn.
	protected void CaptureBatchStatusEffectConsumeAnimation(
		GameObject sourceCard,
		List<CardScript> targetCards,
		EnumStorage.StatusEffect effect,
		List<int> amountsPerTarget,
		Vector3? customProjectileEndPosition = null)
	{
		var recorderGo = EffectChainManager.Me != null ? EffectChainManager.Me.currentEffectRecorder : null;
		var recorder = recorderGo != null ? recorderGo.GetComponent<EffectRecorder>() : null;
		if (recorder == null || targetCards == null || targetCards.Count == 0) return;

		var targetGameObjects = new List<GameObject>();
		var filteredAmounts = new List<int>();
		for (int i = 0; i < targetCards.Count; i++)
		{
			var target = targetCards[i];
			if (target == null) continue;
			int amount = (amountsPerTarget != null && i < amountsPerTarget.Count) ? amountsPerTarget[i] : 0;
			if (amount <= 0) continue;
			targetGameObjects.Add(target.gameObject);
			filteredAmounts.Add(amount);
		}
		if (targetGameObjects.Count == 0) return;

		for (int i = 0; i < targetGameObjects.Count; i++)
		{
			recorder.TryAddAnimationRequest(new AnimationRequest
			{
				type = AnimationRequestType.StatusEffectChange,
				targetCard = targetGameObjects[i],
				statusEffect = effect,
				statusEffectAmount = -filteredAmounts[i],
				statusEffectDelta = -filteredAmounts[i],
				deferDisplayCommit = true,
				applyDisplayDeltaOnProjectileSpawn = true
			});
		}

		recorder.TryAddAnimationRequest(new AnimationRequest
		{
			type = AnimationRequestType.PopUpBatch,
			targetCards = new List<GameObject>(targetGameObjects)
		});

		int maxProjectileCount = 1;
		foreach (var amount in filteredAmounts)
		{
			if (amount > maxProjectileCount) maxProjectileCount = amount;
		}

		recorder.TryAddAnimationRequest(new AnimationRequest
		{
			type = AnimationRequestType.StatusEffectProjectile,
			attackerCard = sourceCard,
			targetCards = new List<GameObject>(targetGameObjects),
			projectileCount = maxProjectileCount,
			projectileCountsPerTarget = filteredAmounts,
			reverseProjectile = true,
			customProjectileEndPosition = customProjectileEndPosition
		});

		recorder.TryAddAnimationRequest(new AnimationRequest
		{
			type = AnimationRequestType.SlotInBatch,
			targetCards = new List<GameObject>(targetGameObjects)
		});
	}

	// VISUAL-FIX(2026-06-13): TransferStatusEffectEffect has no PopUp/SlotIn/Projectile animation
	//   Cause:    TransferAllStatusEffectToHostileCurse and TransferOneStatusEffectToSelf
	//             only captured StatusEffectChange, giving no visible feedback that status
	//             effects were moved from source cards to a target card.
	//   Affects:  TransferStatusEffectEffect, EffectScript, RecorderAnimationPlayer, CombatUXManager
	//   Regress:  Reveal CROW_CROWD (transfer all Power to hostile curse) or POWER_SIPHONER
	//             (transfer 1 Power from each source to self). Check: source cards pop up together,
	//             projectiles fly from each source to the target card, status text updates after
	//             projectiles land, then all cards slot back in together.
	//   Updated(2026-06-21): Source cards now update status text when the projectile spawns;
	//             target card still updates after the last projectile lands.
	protected void CaptureBatchStatusEffectTransferAnimation(
		List<CardScript> sourceCards,
		CardScript targetCard,
		EnumStorage.StatusEffect effect,
		List<int> amountsPerSource)
	{
		var recorderGo = EffectChainManager.Me != null ? EffectChainManager.Me.currentEffectRecorder : null;
		var recorder = recorderGo != null ? recorderGo.GetComponent<EffectRecorder>() : null;
		if (recorder == null || sourceCards == null || sourceCards.Count == 0 || targetCard == null) return;

		var sourceGameObjects = new List<GameObject>();
		var filteredAmounts = new List<int>();
		for (int i = 0; i < sourceCards.Count; i++)
		{
			var source = sourceCards[i];
			if (source == null) continue;
			int amount = (amountsPerSource != null && i < amountsPerSource.Count) ? amountsPerSource[i] : 0;
			if (amount <= 0) continue;
			sourceGameObjects.Add(source.gameObject);
			filteredAmounts.Add(amount);
		}
		if (sourceGameObjects.Count == 0) return;

		recorder.TryAddAnimationRequest(new AnimationRequest
		{
			type = AnimationRequestType.PopUpBatch,
			targetCards = new List<GameObject>(sourceGameObjects)
		});

		recorder.TryAddAnimationRequest(new AnimationRequest
		{
			type = AnimationRequestType.PopUp,
			targetCard = targetCard.gameObject
		});

		recorder.TryAddAnimationRequest(new AnimationRequest
		{
			type = AnimationRequestType.StatusEffectProjectile,
			attackerCards = new List<GameObject>(sourceGameObjects),
			targetCard = targetCard.gameObject,
			projectileCountsPerTarget = filteredAmounts,
			reverseProjectile = true
		});

		recorder.TryAddAnimationRequest(new AnimationRequest
		{
			type = AnimationRequestType.SlotInBatch,
			targetCards = new List<GameObject>(sourceGameObjects)
		});

		recorder.TryAddAnimationRequest(new AnimationRequest
		{
			type = AnimationRequestType.SlotIn,
			targetCard = targetCard.gameObject
		});

		for (int i = 0; i < sourceGameObjects.Count; i++)
		{
			recorder.TryAddAnimationRequest(new AnimationRequest
			{
				type = AnimationRequestType.StatusEffectChange,
				targetCard = sourceGameObjects[i],
				statusEffect = effect,
				statusEffectAmount = -filteredAmounts[i],
				statusEffectDelta = -filteredAmounts[i],
				deferDisplayCommit = true,
				applyDisplayDeltaOnProjectileSpawn = true
			});
		}
	}

	protected void PerformAttackAs(CardScript attackerCard)
	{
		if (attackerCard == null) return;
		var attackEffect = attackerCard.GetComponentInChildren<AttackEffect>(true);
		if (attackEffect == null)
		{
#if UNITY_EDITOR
			// Why-only: forced-attack drivers used to no-op silently when target had no AttackEffect, masking miswired cards.
			Debug.LogWarning("[PerformAttackAs] " + attackerCard.name + " (cardTypeID="
				+ attackerCard.cardTypeID + ") has no AttackEffect; forced attack did nothing.", attackerCard.gameObject);
#endif
			return;
		}
		CaptureDriverPopUpForStrikeFeedback();
		if (EffectChainManager.Me != null)
		{
			EffectChainManager.Me.MakeANewEffectRecorder(attackerCard.gameObject, attackEffect.gameObject);
		}
		attackEffect.Attack();
		if (EffectChainManager.Me != null)
		{
			EffectChainManager.Me.PopCurrentRecorder();
		}
	}

	private void CaptureDriverPopUpForStrikeFeedback()
	{
		if (myCardScript == null || CombatManager.Me == null) return;
		if (CombatManager.Me.revealZone == myCardScript.gameObject) return;
		var recorderGo = EffectChainManager.Me != null ? EffectChainManager.Me.currentEffectRecorder : null;
		var recorder = recorderGo != null ? recorderGo.GetComponent<EffectRecorder>() : null;
		if (recorder == null) return;
		recorder.TryAddAnimationRequest(new AnimationRequest
		{
			type = AnimationRequestType.PopUp,
			targetCard = myCardScript.gameObject
		});
	}

}
