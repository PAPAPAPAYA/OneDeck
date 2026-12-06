using UnityEngine;

namespace DefaultNamespace.Managers
{
	public class StartingCardManager : MonoBehaviour
	{
		[Header("Starting Card Pool Config")]
		[Tooltip("DeckSO containing all possible starting cards, one is randomly selected")]
		public DeckSO startingCardPool;
		
		[Header("Player Deck")]
		[Tooltip("Player's DeckSO, starting cards will be added here")]
		public DeckSO playerDeck;
		
		[Header("Game State")]
		[Tooltip("Current session number reference, used to determine if it's the first session")]
		public IntSO sessionNum;
		
		private bool _hasGivenStartingCardThisRun;

		private void OnEnable()
		{
			_hasGivenStartingCardThisRun = false;
		}

		public void TryGiveStartingCard()
		{
			if (_hasGivenStartingCardThisRun)
			{
				return;
			}

			if (sessionNum.value != 0)
			{
				return;
			}

			if (startingCardPool == null)
			{
				return;
			}

			if (playerDeck == null)
			{
				return;
			}

			GameObject selectedCard = GetRandomCardFromPool();
			if (selectedCard == null)
			{
				return;
			}

			playerDeck.deck.Add(selectedCard);
			_hasGivenStartingCardThisRun = true;
			
		}

		private GameObject GetRandomCardFromPool()
		{
			if (startingCardPool.deck == null || startingCardPool.deck.Count == 0)
			{
				return null;
			}

			int randomIndex = Rng.Next(RngChannel.Setup, startingCardPool.deck.Count);
			return startingCardPool.deck[randomIndex];
		}
		
		public void ResetForNewRun()
		{
			_hasGivenStartingCardThisRun = false;
		}
	}
}
