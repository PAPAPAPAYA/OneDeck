using System.Collections.Generic;
using DefaultNamespace;
using DefaultNamespace.Managers;
using DefaultNamespace.SOScripts;
using UnityEngine;

namespace DefaultNamespace.Effects
{
	public class CurseEffect : EffectScript
	{
		[Header("Curse Config")]
		[Tooltip("Type ID of the curse target card")]
		public StringSO cardTypeID;
		[Tooltip("Friendly card type ID counted by EnhanceCurseTimes_BasedOnTypeIDCount (e.g. RIFT for believers)")]
		public StringSO countTypeID;
		
		[Tooltip("Card prefab to spawn when no target card exists in deck")]
		public GameObject cardPrefab;
		
		[Header("Status Effect Config")]
		[Tooltip("Status effect resolver prefab (optional)")]
		public GameObject statusEffectResolverPrefab;
		
		[Tooltip("Particle system to play when applying status effect (optional)")]
		public ParticleSystem statusEffectParticlePrefab;
		
		[Tooltip("Y-axis offset for the particle system")]
		public float particleYOffset = 0f;

		[Header("Coefficient Config")]
		[Tooltip("Coefficient: for every this much IntSO value, enhance enemy curse by 1")]
		public int powerCoefficient = 1;

		[Header("Based on IntSO")]
		[Tooltip("IntSO used when this card belongs to the owner/player")]
		public IntSO ownerIntSO;
		[Tooltip("IntSO used when this card belongs to the enemy")]
		public IntSO enemyIntSO;

		public void EnhanceCurse(int attackAmount)
		{
			EnhanceEnemyCurseWithConfig(cardTypeID, cardPrefab, statusEffectParticlePrefab, particleYOffset, attackAmount);
		}

		public virtual void EnhanceCurse_BasedOnIntSO()
		{
			IntSO intSO = GetIntSOForOwner(ownerIntSO, enemyIntSO);
			if (intSO == null) return;
			EnhanceCurse(intSO.value);
		}

		public virtual void EnhanceCurseTimes_BasedOnIntSO()
		{
			IntSO intSO = GetIntSOForOwner(ownerIntSO, enemyIntSO);
			if (intSO == null) return;
			int times = intSO.value;
			var guard = CombatBudgetGuard.Me;
			int allowed = guard != null ? guard.ConsumeCascadeWorkUpTo(times) : times;
			for (int i = 0; i < allowed; i++)
			{
				if (guard != null && guard.CascadeWorkTripped) break;
				EnhanceCurse(1);
			}
		}

		public virtual void EnhanceCurseTimes_BasedOnAttack()
		{
			int times = myCardScript != null ? myCardScript.GetAttack() : 0;
			var guard = CombatBudgetGuard.Me;
			int allowed = guard != null ? guard.ConsumeCascadeWorkUpTo(times) : times;
			for (int i = 0; i < allowed; i++)
			{
				if (guard != null && guard.CascadeWorkTripped) break;
				EnhanceCurse(1);
			}
		}

		public virtual void EnhanceCurseTimes_BasedOnTypeIDCount()
		{
			if (countTypeID == null || string.IsNullOrEmpty(countTypeID.value)) return;
			int times = 0;
			var deck = combatManager.combinedDeckZone;
			if (deck != null)
			{
				foreach (var cardObj in deck)
				{
					if (cardObj == null) continue;
					var cardScript = cardObj.GetComponent<CardScript>();
					if (cardScript == null) continue;
					if (cardScript.myStatusRef != myCardScript.myStatusRef) continue;
					if (cardScript.cardTypeID != countTypeID.value) continue;
					if (CombatManager.ShouldSkipEffectProcessing(cardScript)) continue;
					times++;
				}
			}
			if (combatManager.revealZone != null)
			{
				var revealScript = combatManager.revealZone.GetComponent<CardScript>();
				if (revealScript != null && revealScript.myStatusRef == myCardScript.myStatusRef &&
				    revealScript.cardTypeID == countTypeID.value &&
				    !CombatManager.ShouldSkipEffectProcessing(revealScript))
				{
					times++;
				}
			}
			var guard = CombatBudgetGuard.Me;
			int allowed = guard != null ? guard.ConsumeCascadeWorkUpTo(times) : times;
			for (int i = 0; i < allowed; i++)
			{
				if (guard != null && guard.CascadeWorkTripped) break;
				EnhanceCurse(1);
			}
		}

		public virtual void EnhanceCurseWithCoefficient_BasedOnIntSO()
		{
			IntSO intSO = GetIntSOForOwner(ownerIntSO, enemyIntSO);
			if (intSO == null) return;
			if (powerCoefficient <= 0)
			{
				return;
			}

			int calculatedPower = intSO.value / powerCoefficient;
			EnhanceCurse(calculatedPower);
		}

		public void EnhanceFriendlyCurse(int attackAmount)
		{
			if (cardTypeID == null || string.IsNullOrEmpty(cardTypeID.value)) return;
			if (attackAmount <= 0) return;

			CardScript targetCard = FindCardWithTypeID(cardTypeID.value, myCardScript.myStatusRef);
			bool isNewlyCreated = false;
			if (targetCard == null)
			{
				if (cardPrefab == null) return;
				targetCard = CreateCurseCardForSide(cardPrefab, myCardScript.myStatusRef);
				isNewlyCreated = true;
			}

			if (targetCard != null)
			{
				ApplyAttackToCardWithProjectileCore(targetCard, attackAmount, isNewlyCreated, statusEffectParticlePrefab, particleYOffset);
			}
		}

		public void ApplyAttackToCardWithProjectile(CardScript targetCard, int amount, bool isNewlyCreated = false)
		{
			ApplyAttackToCardWithProjectileCore(targetCard, amount, isNewlyCreated, statusEffectParticlePrefab, particleYOffset);
		}

		// VISUAL-FIX(2026-06-13): ConsumeHostileCursePower has no PopUp/SlotIn/Projectile animation
		//   Cause:    ConsumeHostileCursePower only captured StatusEffectChange per target, so players
		//             could barely see Power being absorbed from enemy curse cards.
		//   Affects:  CurseEffect, EffectScript, RecorderAnimationPlayer, CombatUXManager
		//   Regress:  Reveal CURSE_SUMMONER or PREMATURE when enemy curse cards carry Power
		//             Check: target curse cards pop up together, projectiles fly from each target
		//             toward statusEffectConsumePos with one projectile per consumed layer, status
		//             text updates after projectiles land, then all targets slot back in together.
		public void ConsumeEnemyCurseAttack(int amount)
		{
			if (cardTypeID == null || string.IsNullOrEmpty(cardTypeID.value))
			{
				return;
			}

			if (amount <= 0) return;

			var targetCards = FindAllEnemyCardsWithTypeID(cardTypeID.value);
			if (targetCards.Count == 0) return;

			int totalAttack = 0;
			foreach (var card in targetCards)
			{
				totalAttack += card.GetAttack();
			}

			if (totalAttack < amount) return;

			var recorderGo = EffectChainManager.Me != null ? EffectChainManager.Me.currentEffectRecorder : null;
			var recorder = recorderGo != null ? recorderGo.GetComponent<EffectRecorder>() : null;
			if (recorder != null && RecorderAnimationPlayer.me != null)
			{
				foreach (var card in targetCards)
				{
					card.SnapshotDisplayState();
				}
			}

			int amountToRemove = amount;
			var affectedTargets = new List<CardScript>();
			var removedAmounts = new List<int>();
			var guard = CombatBudgetGuard.Me;
			while (amountToRemove > 0)
			{
				if (guard != null && guard.CascadeWorkTripped) break;
				bool removedAny = false;
				foreach (var card in targetCards)
				{
					if (amountToRemove <= 0 || (guard != null && guard.CascadeWorkTripped)) break;

					if (card.GetAttack() <= 0) continue;

					card.ModifyAttack(-1);
					amountToRemove--;
					removedAny = true;

					int existingIndex = affectedTargets.IndexOf(card);
					if (existingIndex >= 0)
					{
						removedAmounts[existingIndex]++;
					}
					else
					{
						affectedTargets.Add(card);
						removedAmounts.Add(1);
					}
				}

				if (!removedAny) break;
			}

			if (affectedTargets.Count > 0)
			{
				Vector3 consumePos = CombatUXManager.me != null && CombatUXManager.me.statusEffectConsumePos != null
					? CombatUXManager.me.statusEffectConsumePos.position
					: myCardScript.transform.position;

				CaptureBatchStatusEffectConsumeAnimation(myCard, affectedTargets, EnumStorage.StatusEffect.Power, removedAmounts, consumePos);
			}

		}

		private List<CardScript> FindAllEnemyCardsWithTypeID(string typeID)
		{
			var result = new List<CardScript>();
			foreach (var card in combatManager.combinedDeckZone)
			{
				var cardScript = card.GetComponent<CardScript>();
				if (cardScript == null) continue;
				
				if (CombatManager.ShouldSkipEffectProcessing(cardScript)) continue;
				
				if (cardScript.myStatusRef == myCardScript.theirStatusRef && 
				    cardScript.cardTypeID == typeID)
				{
					result.Add(cardScript);
				}
			}

			if (combatManager.revealZone != null)
			{
				var revealCardScript = combatManager.revealZone.GetComponent<CardScript>();
				if (revealCardScript != null &&
				    !CombatManager.ShouldSkipEffectProcessing(revealCardScript) &&
				    revealCardScript.myStatusRef == myCardScript.theirStatusRef &&
				    revealCardScript.cardTypeID == typeID &&
				    !result.Exists(c => c.gameObject == combatManager.revealZone))
				{
					result.Add(revealCardScript);
				}
			}

			return result;
		}
	}
}
