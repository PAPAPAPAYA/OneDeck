using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Net.WebSockets;
using UnityEngine;
using UnityEngine.Events;
using Random = UnityEngine.Random;

public static class UtilityFuncManagerScript
{
	#region SINGLETON


	#endregion
	
	public static float ConvertV2ToAngle(Vector2 dir)
	{
		return Mathf.Atan2(dir.x, dir.y) * (180 / Mathf.PI);
	}

	// shuffle given list
	// Deterministic: reads from the Rng service channel instead of UnityEngine.Random.
	// Default Target = effect target picks; deck-order callers pass RngChannel.Deck explicitly.
	public static List<T> ShuffleList<T>(List<T> list, RngChannel channel = RngChannel.Target)
	{
		return Rng.Shuffle(channel, list);
	}

	public static void CopyGameObjectList(List<GameObject> from, List<GameObject> to, bool clearTargetList)
	{
		if (clearTargetList) to.Clear();
		foreach (var gO in from)
		{
			to.Add(gO);
		}
	}

	public static int CountSlotOccupyingCards(DeckSO deck)
	{
		return CountSlotOccupyingCards(deck, false);
	}

	public static int CountSlotOccupyingCards(DeckSO deck, bool duplicatesShareSlot)
	{
		if (deck == null || deck.deck == null) return 0;

		int count = 0;
		HashSet<string> countedTypeIDs = duplicatesShareSlot ? new HashSet<string>() : null;
		foreach (var card in deck.deck)
		{
			if (card == null) continue;
			var cardScript = card.GetComponent<CardScript>();
			if (cardScript == null || !cardScript.occupiesDeckSlot) continue;
			if (countedTypeIDs != null && !string.IsNullOrEmpty(cardScript.cardTypeID)
				&& !countedTypeIDs.Add(cardScript.cardTypeID))
			{
				continue; // duplicate copy: free
			}
			count++;
		}
		return count;
	}

	public static int CountUpgradeCards(DeckSO deck)
	{
		if (deck == null || deck.deck == null) return 0;

		int count = 0;
		foreach (var card in deck.deck)
		{
			if (card == null) continue;
			var cardScript = card.GetComponent<CardScript>();
			if (cardScript != null && cardScript.IsUtilityPassive) count++;
		}
		return count;
	}

	public static bool DeckContainsCardType(DeckSO deck, string cardTypeID)
	{
		if (deck == null || deck.deck == null || string.IsNullOrEmpty(cardTypeID)) return false;

		foreach (var card in deck.deck)
		{
			if (card == null) continue;
			var cardScript = card.GetComponent<CardScript>();
			if (cardScript != null && cardScript.cardTypeID == cardTypeID)
			{
				return true;
			}
		}
		return false;
	}

	public static void CopyList<T>(List<T> from, List<T> to, bool clearTargetList)
	{
		if (clearTargetList) to.Clear();
		foreach (var gO in from)
		{
			to.Add(gO);
		}
	}

	public static float GaussianRandom(float mean, float stdDev, RngChannel channel)
	{
		return Rng.Gaussian(channel, mean, stdDev);
	}

	public static Vector3 RandomPointOnUnitCircle(float radius)
	{
		float angle = Random.Range(0f, Mathf.PI * 2);
		float x = Mathf.Sin(angle) * radius;
		float y = Mathf.Cos(angle) * radius;

		return new Vector3(x, y, 0);
	}
}
