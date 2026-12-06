using System.Collections.Generic;
using Unity.VisualScripting;
using UnityEngine;

namespace DefaultNamespace.Effects
{
	public class ConsumeStatusEffect : EffectScript
	{
		public EnumStorage.StatusEffect statusEffectToConsume;
		// VISUAL-FIX(2026-06-12): ConsumeOwnStatusEffect missing projectile animation
		//   Cause:    ConsumeOwnStatusEffect only captured PopUp -> StatusEffectChange -> SlotIn,
		//             giving no clear visual feedback that the status effect was consumed.
		//   Affects:  ConsumeStatusEffect, AnimationRequest, RecorderAnimationPlayer, CombatUXManager
		//   Regress:  Reveal a card whose effect calls ConsumeOwnStatusEffect (e.g. OVERCHARGED_SUMMONER)
		//             Check: card pops up, projectile flies toward statusEffectConsumePos, status text updates, then slots back in.
		//   Updated(2026-06-21): Status text now updates when the projectile spawns (flight starts).
		public void ConsumeOwnStatusEffect(int amount)
		{
			if (!EnumStorage.DoesListContainAmountOfStatusEffect(myCardScript.myStatusEffects, amount, statusEffectToConsume)) return;
			// Snapshot display state before mutating so card text updates are deferred until animation completes
			var recorderGo = EffectChainManager.Me != null ? EffectChainManager.Me.currentEffectRecorder : null;
			var recorder = recorderGo != null ? recorderGo.GetComponent<EffectRecorder>() : null;
			if (recorder != null && RecorderAnimationPlayer.me != null)
			{
				myCardScript.SnapshotDisplayState();
			}
			var amountRemoved = 0;
			for (var i = myCardScript.myStatusEffects.Count - 1; i >= 0; i--)
			{
				if (myCardScript.myStatusEffects[i] == statusEffectToConsume && amountRemoved < amount)
				{
					myCardScript.myStatusEffects.RemoveAt(i);
					amountRemoved++;
				}
			}
			if (recorder != null)
			{
				recorder.animationRequests.Add(new AnimationRequest
				{
					type = AnimationRequestType.PopUp,
					targetCard = myCardScript.gameObject
				});

				Vector3 consumePos = CombatUXManager.me != null && CombatUXManager.me.statusEffectConsumePos != null
					? CombatUXManager.me.statusEffectConsumePos.position
					: myCardScript.transform.position;

				recorder.animationRequests.Add(new AnimationRequest
				{
					type = AnimationRequestType.StatusEffectProjectile,
					attackerCard = myCard,
					targetCard = myCardScript.gameObject,
					customProjectileEndPosition = consumePos,
					projectileCount = amountRemoved
				});

				recorder.animationRequests.Add(new AnimationRequest
				{
					type = AnimationRequestType.StatusEffectChange,
					targetCard = myCardScript.gameObject,
					statusEffect = statusEffectToConsume,
					statusEffectAmount = -amountRemoved,
					statusEffectDelta = -amountRemoved,
					deferDisplayCommit = true,
					applyDisplayDeltaOnProjectileSpawn = true
				});

				recorder.animationRequests.Add(new AnimationRequest
				{
					type = AnimationRequestType.SlotIn,
					targetCard = myCardScript.gameObject
				});
			}
			else
			{
				CapturePopUpStatusEffectChangeSlotIn(myCardScript.gameObject, statusEffectToConsume, -amountRemoved);
			}
			CombatInfoDisplayer.me.RefreshDeckInfo();
		}

		// VISUAL-FIX(2026-06-13): ConsumeRandomEnemyCardsStatusEffect missing batch projectile animation
		//   Cause:    Method captured PopUp -> StatusEffectChange -> SlotIn per target, causing sequential
		//             animation queue and no visible projectile when consuming from multiple enemy cards.
		//             Projectiles also flew source->target instead of target->source for an absorb effect.
		//   Affects:  ConsumeStatusEffect, EffectScript, RecorderAnimationPlayer, CombatUXManager
		//   Regress:  Reveal POWER_TRANSFER when multiple enemy cards have Power
		//             Check: targets pop up together, projectiles fly from each target back to source in parallel,
		//             status text updates, then all targets slot back in together.
		//   Updated(2026-06-21): Target cards now update status text when projectiles spawn.
		public void ConsumeRandomEnemyCardsStatusEffect(int amount)
		{
			var eligibleCards = new List<CardScript>();
			foreach (var card in CombatManager.Me.combinedDeckZone)
			{
				if (card == null) continue;
				var cardScript = card.GetComponent<CardScript>();
				if (cardScript == null) continue;
				if (CombatManager.ShouldSkipEffectProcessing(cardScript)) continue;
				if (cardScript.myStatusRef == myCardScript.myStatusRef) continue;
				if (!cardScript.myStatusEffects.Contains(statusEffectToConsume)) continue;
				eligibleCards.Add(cardScript);
			}

			if (CombatManager.Me.revealZone != null)
			{
				var revealCardScript = CombatManager.Me.revealZone.GetComponent<CardScript>();
				if (revealCardScript != null &&
				    !CombatManager.ShouldSkipEffectProcessing(revealCardScript) &&
				    revealCardScript.myStatusRef != myCardScript.myStatusRef &&
				    revealCardScript.myStatusEffects.Contains(statusEffectToConsume) &&
				    !eligibleCards.Exists(c => c.gameObject == CombatManager.Me.revealZone))
				{
					eligibleCards.Add(revealCardScript);
				}
			}

			if (eligibleCards.Count == 0) return;

			eligibleCards = UtilityFuncManagerScript.ShuffleList(eligibleCards);
			var targetCount = Mathf.Min(amount, eligibleCards.Count);

			var selectedTargets = new List<CardScript>();
			for (var i = 0; i < targetCount; i++)
			{
				selectedTargets.Add(eligibleCards[i]);
			}

			// Snapshot display state before mutating so card text updates are deferred until animation completes
			var recorderGo = EffectChainManager.Me != null ? EffectChainManager.Me.currentEffectRecorder : null;
			var recorder = recorderGo != null ? recorderGo.GetComponent<EffectRecorder>() : null;
			if (recorder != null && RecorderAnimationPlayer.me != null)
			{
				foreach (var targetCard in selectedTargets)
				{
					targetCard.SnapshotDisplayState();
				}
			}

			foreach (var targetCard in selectedTargets)
			{
				targetCard.myStatusEffects.Remove(statusEffectToConsume);
			}

			CaptureBatchStatusEffectConsumeAnimation(myCard, selectedTargets, statusEffectToConsume, 1);

			CombatInfoDisplayer.me.RefreshDeckInfo();
		}

		public void DestroySelf()
		{
			Destroy(gameObject);
		}

		public void ConsumeOwnAttack(int amount)
		{
			if (myCardScript.GetAttack() < amount) return;
			// Snapshot display state before mutating so the face stays consistent until animation completes
			var recorderGo = EffectChainManager.Me != null ? EffectChainManager.Me.currentEffectRecorder : null;
			var recorder = recorderGo != null ? recorderGo.GetComponent<EffectRecorder>() : null;
			if (recorder != null && RecorderAnimationPlayer.me != null)
			{
				myCardScript.SnapshotDisplayState();
			}

			myCardScript.ModifyAttack(-amount);

			if (recorder != null)
			{
				recorder.animationRequests.Add(new AnimationRequest
				{
					type = AnimationRequestType.PopUp,
					targetCard = myCardScript.gameObject
				});

				Vector3 consumePos = CombatUXManager.me != null && CombatUXManager.me.statusEffectConsumePos != null
					? CombatUXManager.me.statusEffectConsumePos.position
					: myCardScript.transform.position;

				recorder.animationRequests.Add(new AnimationRequest
				{
					type = AnimationRequestType.StatusEffectProjectile,
					attackerCard = myCard,
					targetCard = myCardScript.gameObject,
					customProjectileEndPosition = consumePos,
					projectileCount = amount
				});

				recorder.animationRequests.Add(new AnimationRequest
				{
					type = AnimationRequestType.AttackChange,
					targetCard = myCardScript.gameObject,
					statusEffectAmount = -amount,
					applyDisplayDeltaOnProjectileSpawn = true
				});

				recorder.animationRequests.Add(new AnimationRequest
				{
					type = AnimationRequestType.SlotIn,
					targetCard = myCardScript.gameObject
				});
			}
			CombatInfoDisplayer.me.RefreshDeckInfo();
		}

		public void ConsumeRandomEnemyCardsAttack(int amount)
		{
			var eligibleCards = new List<CardScript>();
			foreach (var card in CombatManager.Me.combinedDeckZone)
			{
				if (card == null) continue;
				var cardScript = card.GetComponent<CardScript>();
				if (cardScript == null) continue;
				if (CombatManager.ShouldSkipEffectProcessing(cardScript)) continue;
				if (cardScript.myStatusRef == myCardScript.myStatusRef) continue;
				if (cardScript.GetAttack() <= 0) continue;
				if (cardScript.IgnoresAttackBuffs) continue;
				eligibleCards.Add(cardScript);
			}

			if (CombatManager.Me.revealZone != null)
			{
				var revealCardScript = CombatManager.Me.revealZone.GetComponent<CardScript>();
				if (revealCardScript != null &&
				    !CombatManager.ShouldSkipEffectProcessing(revealCardScript) &&
				    revealCardScript.myStatusRef != myCardScript.myStatusRef &&
				    revealCardScript.GetAttack() > 0 &&
				    !revealCardScript.IgnoresAttackBuffs &&
				    !eligibleCards.Exists(c => c.gameObject == CombatManager.Me.revealZone))
				{
					eligibleCards.Add(revealCardScript);
				}
			}

			if (eligibleCards.Count == 0) return;

			eligibleCards = UtilityFuncManagerScript.ShuffleList(eligibleCards);
			var targetCount = Mathf.Min(amount, eligibleCards.Count);

			var selectedTargets = new List<CardScript>();
			for (var i = 0; i < targetCount; i++)
			{
				selectedTargets.Add(eligibleCards[i]);
			}

			var recorderGo = EffectChainManager.Me != null ? EffectChainManager.Me.currentEffectRecorder : null;
			var recorder = recorderGo != null ? recorderGo.GetComponent<EffectRecorder>() : null;
			if (recorder != null && RecorderAnimationPlayer.me != null)
			{
				foreach (var targetCard in selectedTargets)
				{
					targetCard.SnapshotDisplayState();
				}
			}

			foreach (var targetCard in selectedTargets)
			{
				targetCard.ModifyAttack(-1);
			}

			CaptureBatchStatusEffectConsumeAnimation(myCard, selectedTargets, EnumStorage.StatusEffect.Power, 1);

			CombatInfoDisplayer.me.RefreshDeckInfo();
		}

		public void ConsumeEnemyCardWithMaxAttack(int amount)
		{
			if (amount <= 0) return;

			var target = CardScript.FindCardWithMaxAttack(
				CombatManager.Me.combinedDeckZone,
				CombatManager.Me.revealZone,
				c => !CombatManager.ShouldSkipEffectProcessing(c) &&
				     c.myStatusRef != myCardScript.myStatusRef &&
				     c.GetAttack() > 0 &&
				     !c.IgnoresAttackBuffs); // a rule-defined attack cannot be weakened
			if (target == null) return;

			// Snapshot display state before mutating so card text updates are deferred until animation completes
			var recorderGo = EffectChainManager.Me != null ? EffectChainManager.Me.currentEffectRecorder : null;
			var recorder = recorderGo != null ? recorderGo.GetComponent<EffectRecorder>() : null;
			if (recorder != null && RecorderAnimationPlayer.me != null)
			{
				target.SnapshotDisplayState();
			}

			int amountToRemove = Mathf.Min(amount, target.GetAttack());
			target.ModifyAttack(-amountToRemove);

			CaptureBatchStatusEffectConsumeAnimation(myCard, new List<CardScript> { target }, EnumStorage.StatusEffect.Power, amountToRemove);

			CombatInfoDisplayer.me.RefreshDeckInfo();
		}
	}
}
