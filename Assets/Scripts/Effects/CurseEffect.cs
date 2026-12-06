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
			if (cardTypeID == null || string.IsNullOrEmpty(cardTypeID.value))
			{
				return;
			}

			if (attackAmount <= 0)
			{
				return;
			}

			CardScript targetCard = FindEnemyCardWithTypeID(cardTypeID.value);

			bool isNewlyCreated = false;
			if (targetCard == null)
			{
				if (cardPrefab == null)
				{
					return;
				}
				targetCard = CreateEnemyCard(cardPrefab);
				isNewlyCreated = true;
			}

			if (targetCard != null)
			{
				ApplyAttackToCardWithProjectile(targetCard, attackAmount, isNewlyCreated);
			}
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
			for (int i = 0; i < times; i++)
			{
				EnhanceCurse(1);
			}
		}

		public virtual void EnhanceCurseTimes_BasedOnAttack()
		{
			int times = myCardScript != null ? myCardScript.GetAttack() : 0;
			for (int i = 0; i < times; i++)
			{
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
			for (int i = 0; i < times; i++)
			{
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
			if (cardTypeID == null || string.IsNullOrEmpty(cardTypeID.value))
			{
				return;
			}

			if (attackAmount <= 0)
			{
				return;
			}

			CardScript targetCard = FindFriendlyCardWithTypeID(cardTypeID.value);

			bool isNewlyCreated = false;
			if (targetCard == null)
			{
				if (cardPrefab == null)
				{
					return;
				}
				targetCard = CreateFriendlyCard(cardPrefab);
				isNewlyCreated = true;
			}

			if (targetCard != null)
			{
				ApplyAttackToCardWithProjectile(targetCard, attackAmount, isNewlyCreated);
			}
		}

		private CardScript FindFriendlyCardWithTypeID(string typeID)
		{
			foreach (var card in combatManager.combinedDeckZone)
			{
				var cardScript = card.GetComponent<CardScript>();
				if (cardScript == null) continue;
				
				if (CombatManager.ShouldSkipEffectProcessing(cardScript)) continue;
				
				if (cardScript.myStatusRef == myCardScript.myStatusRef && 
				    cardScript.cardTypeID == typeID)
				{
					return cardScript;
				}
			}

			if (combatManager.revealZone != null)
			{
				var revealCardScript = combatManager.revealZone.GetComponent<CardScript>();
				if (revealCardScript != null &&
				    !CombatManager.ShouldSkipEffectProcessing(revealCardScript) &&
				    revealCardScript.myStatusRef == myCardScript.myStatusRef &&
				    revealCardScript.cardTypeID == typeID)
				{
					return revealCardScript;
				}
			}

			return null;
		}

		private CardScript FindEnemyCardWithTypeID(string typeID)
		{
			foreach (var card in combatManager.combinedDeckZone)
			{
				var cardScript = card.GetComponent<CardScript>();
				if (cardScript == null) continue;
				
				if (CombatManager.ShouldSkipEffectProcessing(cardScript)) continue;
				
				if (cardScript.myStatusRef == myCardScript.theirStatusRef && 
				    cardScript.cardTypeID == typeID)
				{
					return cardScript;
				}
			}

			if (combatManager.revealZone != null)
			{
				var revealCardScript = combatManager.revealZone.GetComponent<CardScript>();
				if (revealCardScript != null &&
				    !CombatManager.ShouldSkipEffectProcessing(revealCardScript) &&
				    revealCardScript.myStatusRef == myCardScript.theirStatusRef &&
				    revealCardScript.cardTypeID == typeID)
				{
					return revealCardScript;
				}
			}

			return null;
		}

		private CardScript CreateFriendlyCard(GameObject cardToCreate)
		{
			CombatFuncs.me.AddCard_TargetSpecific(cardToCreate, myCardScript.myStatusRef, myCardScript);
			
			if (combatManager.combinedDeckZone.Count > 0)
			{
				var newCard = combatManager.combinedDeckZone[0];
				var newCardScript = newCard.GetComponent<CardScript>();
				
				var thisCardOwnerString = GetMyCardOwnerPrefix();
				string thisCardColor = GetMyCardOwnerColor();
				
				AppendLog(
					"// " + thisCardOwnerString +
					"<color=" + thisCardColor + ">" + myCard.name + "</color>]诅咒并创建了" +
					GameColorPalette.Me.friendly.OpenTag + "友方</color>[" + GameColorPalette.Me.friendly.OpenTag + newCard.name + "</color>]");
				
				return newCardScript;
			}
			return null;
		}

		private CardScript CreateEnemyCard(GameObject cardToCreate)
		{
			CombatFuncs.me.AddCard_TargetSpecific(cardToCreate, myCardScript.theirStatusRef, myCardScript);
			
			if (combatManager.combinedDeckZone.Count > 0)
			{
				var newCard = combatManager.combinedDeckZone[0];
				var newCardScript = newCard.GetComponent<CardScript>();
				
				var thisCardOwnerString = GetMyCardOwnerPrefix();
				string thisCardColor = GetMyCardOwnerColor();
				
				AppendLog(
					"// " + thisCardOwnerString +
					"<color=" + thisCardColor + ">" + myCard.name + "</color>]诅咒并创建了" +
					GameColorPalette.Me.enemy.OpenTag + "敌方</color>[" + GameColorPalette.Me.enemy.OpenTag + newCard.name + "</color>]");
				
				return newCardScript;
			}
			return null;
		}

		public void ApplyAttackToCardWithProjectile(CardScript targetCard, int amount, bool isNewlyCreated = false)
		{
			if (targetCard == null || amount <= 0) return;

			if (!ApplyAttackToCardInternal(targetCard, amount)) return;

			var recorderGo = EffectChainManager.Me != null ? EffectChainManager.Me.currentEffectRecorder : null;
			var recorder = recorderGo != null ? recorderGo.GetComponent<EffectRecorder>() : null;
			if (recorder != null)
			{
				if (isNewlyCreated)
				{
					// New card: fly from newCardPosition to deck peak (like AddTempCard)
					int deckIndex = CombatManager.Me != null ? CombatManager.Me.combinedDeckZone.IndexOf(targetCard.gameObject) : -1;
					if (deckIndex < 0) deckIndex = 0;

					recorder.animationRequests.Add(new AnimationRequest
					{
						type = AnimationRequestType.MoveToPopUpPosition,
						targetCard = targetCard.gameObject,
						targetIndex = deckIndex
					});
				}
				else
				{
					recorder.animationRequests.Add(new AnimationRequest
					{
						type = AnimationRequestType.PopUp,
						targetCard = targetCard.gameObject
					});
				}

				recorder.animationRequests.Add(new AnimationRequest
				{
					type = AnimationRequestType.StatusEffectProjectile,
					attackerCard = myCard,
					targetCard = targetCard.gameObject,
					projectileCount = amount
				});

				recorder.animationRequests.Add(new AnimationRequest
				{
					type = AnimationRequestType.SlotIn,
					targetCard = targetCard.gameObject
				});
			}
		}

		private bool ApplyAttackToCardInternal(CardScript targetCard, int amount)
		{
			bool applied = ApplyAttackCore(targetCard, amount, statusEffectParticlePrefab, particleYOffset);

			if (applied && targetCard.cardTypeID == GameEventStorage.me?.curseCardTypeID?.value)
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
			return applied;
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
			while (amountToRemove > 0)
			{
				bool removedAny = false;
				foreach (var card in targetCards)
				{
					if (amountToRemove <= 0) break;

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

			var thisCardOwnerString = myCardScript.myStatusRef == combatManager.ownerPlayerStatusRef ?
				GameColorPalette.Me.friendly.OpenTag + "Your</color> [" : GameColorPalette.Me.enemy.OpenTag + "Enemy's</color> [";
			string thisCardColor = GetMyCardOwnerColor();

			AppendLog(
				"// " + thisCardOwnerString +
				"<color=" + thisCardColor + ">" + myCard.name + "</color>]从被诅咒的卡牌中吸收了" +
				GameColorPalette.Me.highlight.OpenTag + amount + "</color>点攻击力");

			CombatInfoDisplayer.me?.RefreshDeckInfo();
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
