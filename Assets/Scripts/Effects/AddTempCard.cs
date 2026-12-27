using System.Collections.Generic;
using System.Linq;
using DefaultNamespace;
using DefaultNamespace.Managers;
using DefaultNamespace.SOScripts;
using UnityEngine;

namespace DefaultNamespace.Effects
{
	public class AddTempCard : EffectScript
	{
		public int cardCount = 1;
		
		[Header("Curse Card Copy")]
		[Tooltip("Cursed card type ID to copy (empty string means disabled)")]
		public StringSO curseCardTypeID;

		public void AddCardToMe(GameObject cardToAdd)
		{
			for (int i = 0; i < cardCount; i++)
			{
				GameObject newCard = CombatFuncs.me.AddCard_TargetSpecific(cardToAdd, myCardScript.myStatusRef, myCardScript);
				CapturePopUpSlotInForNewCard(newCard);
			}
		}

		public void AddCardToMe_BasedOnAttack(GameObject cardToAdd)
		{
			int count = myCardScript != null ? myCardScript.GetAttack() : 0;
			var guard = CombatBudgetGuard.Me;
			int allowed = guard != null ? guard.ConsumeCascadeWorkUpTo(count) : count;
			for (int i = 0; i < allowed; i++)
			{
				if (guard != null && guard.CascadeWorkTripped) break;
				GameObject newCard = CombatFuncs.me.AddCard_TargetSpecific(cardToAdd, myCardScript.myStatusRef, myCardScript);
				CapturePopUpSlotInForNewCard(newCard);
			}
		}

		public void AddCardToThem(GameObject cardToAdd)
		{
			for (int i = 0; i < cardCount; i++)
			{
				GameObject newCard = CombatFuncs.me.AddCard_TargetSpecific(cardToAdd, myCardScript.theirStatusRef, myCardScript);
				CapturePopUpSlotInForNewCard(newCard);
			}
		}

		public void AddSelfToMe()
		{
			for (int i = 0; i < cardCount; i++)
			{
				GameObject newCard = CombatFuncs.me.AddCard_TargetSpecific(myCard, myCardScript.myStatusRef, myCardScript);
				CapturePopUpSlotInForNewCard(newCard);
			}
		}

		public void AddSelfToThem()
		{
			for (int i = 0; i < cardCount; i++)
			{
				GameObject newCard = CombatFuncs.me.AddCard_TargetSpecific(myCard, myCardScript.theirStatusRef, myCardScript);
				CapturePopUpSlotInForNewCard(newCard);
			}
		}

		private void CapturePopUpSlotInForNewCard(GameObject newCard)
		{
			if (newCard == null) return;
			var recorderGo = EffectChainManager.Me != null ? EffectChainManager.Me.currentEffectRecorder : null;
			var recorder = recorderGo != null ? recorderGo.GetComponent<EffectRecorder>() : null;
			if (recorder == null) return;

			int deckIndex = CombatManager.Me != null ? CombatManager.Me.combinedDeckZone.IndexOf(newCard) : -1;
			if (deckIndex < 0) deckIndex = 0;

			recorder.TryAddAnimationRequest(new AnimationRequest
			{
				type = AnimationRequestType.MoveToPopUpPosition,
				targetCard = newCard,
				targetIndex = deckIndex
			});
			recorder.TryAddAnimationRequest(new AnimationRequest
			{
				type = AnimationRequestType.SlotIn,
				targetCard = newCard
			});
		}
		
		public void CopyEnemyCurseCardToThem()
		{
			if (curseCardTypeID == null || string.IsNullOrEmpty(curseCardTypeID.value))
			{
				return;
			}
			
			List<CardScript> enemyCards = CombatFuncs.me.ReturnEnemyCardScripts();
			
			List<CardScript> matchingCards = enemyCards
				.Where(card => card.cardTypeID == curseCardTypeID?.value)
				.ToList();
			
			if (matchingCards.Count == 0)
			{
				return;
			}
			
			CardScript selectedCard = matchingCards[Rng.Next(RngChannel.Target, matchingCards.Count)];
			GameObject cardPrefab = selectedCard.gameObject;
			
			List<EnumStorage.StatusEffect> originalStatusEffects = selectedCard.myStatusEffects;
			
			for (int i = 0; i < cardCount; i++)
			{
				GameObject newCard = CombatFuncs.me.AddCard_TargetSpecific(cardPrefab, myCardScript.theirStatusRef, myCardScript);
				
				if (newCard != null)
				{
					CardScript newCardScript = newCard.GetComponent<CardScript>();
					if (newCardScript != null && originalStatusEffects != null)
					{
						newCardScript.myStatusEffects = new List<EnumStorage.StatusEffect>(originalStatusEffects);
					}
				}
			}
		}
	}
}
