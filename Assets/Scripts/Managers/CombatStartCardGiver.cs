using UnityEngine;
using Random = UnityEngine.Random;

namespace DefaultNamespace.Managers
{
	public class CombatStartCardGiver : MonoBehaviour
	{
		[Header("Pool Config")]
		[Tooltip("Source pool to randomly select cards from")]
		public DeckSO rewardPoolDeck;
		
		[Tooltip("Player deck (target)")]
		public DeckSO playerDeck;
		
		[Header("Optional Limits")]
		[Tooltip("Whether to check deck size limit")]
		public bool checkDeckSizeLimit = true;
		
		[Tooltip("Deck size limit reference (if checkDeckSizeLimit is true)")]
		public IntSO deckSizeLimit;
		
		[Tooltip("How many cards to add per trigger")]
		public int cardsToGive = 1;
		
		[Header("Trigger Settings")]
		[Tooltip("Only trigger on first shop enter")]
		public bool onlyFirstTime = true;
		
		[Header("Debug")]
		public bool logAddedCard = true;

		private bool _hasGivenCard = false;

		private void OnEnable()
		{
			_hasGivenCard = false;
		}

		public void GiveRandomCardFromPool()
		{
			if (onlyFirstTime && _hasGivenCard)
			{
				return;
			}
			
			if (rewardPoolDeck == null || rewardPoolDeck.deck.Count == 0)
			{
				return;
			}
			
			if (playerDeck == null)
			{
				return;
			}
			
			_hasGivenCard = true;
			
			for (int i = 0; i < cardsToGive; i++)
			{
				if (checkDeckSizeLimit && deckSizeLimit != null)
				{
					int currentSize = UtilityFuncManagerScript.CountSlotOccupyingCards(playerDeck);
					if (currentSize >= deckSizeLimit.value)
					{
						return;
					}
				}
				
				int randomIndex = Rng.Next(RngChannel.Setup, rewardPoolDeck.deck.Count);
				GameObject cardToAdd = rewardPoolDeck.deck[randomIndex];
				
				playerDeck.deck.Add(cardToAdd);
				
				if (logAddedCard)
				{
				}
			}
		}
		
		public void ResetTriggerState()
		{
			_hasGivenCard = false;
		}
	}
}
