using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Session-scoped queue of cards unlocked after a run or a server merge. The compendium removes
/// an id only after that card's reveal finishes, so closing mid-flip shows it again next time.
/// </summary>
public static class CompendiumUnlockNotice
{
	private static readonly HashSet<string> Pending = new HashSet<string>();

	public static int PendingCount => Pending.Count;

	[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
	private static void ResetRuntimeState()
	{
		Pending.Clear();
	}

	public static void MarkUnlocked(string cardTypeID)
	{
		if (!string.IsNullOrEmpty(cardTypeID)) Pending.Add(cardTypeID);
	}

	public static bool IsPending(string cardTypeID)
	{
		return !string.IsNullOrEmpty(cardTypeID) && Pending.Contains(cardTypeID);
	}

	public static List<string> Snapshot()
	{
		return new List<string>(Pending);
	}

	public static void ConsumeUnlocked(IEnumerable<string> cardTypeIDs)
	{
		if (cardTypeIDs == null) return;
		foreach (string id in cardTypeIDs) Pending.Remove(id);
	}

	public static void ClearForTests()
	{
		Pending.Clear();
	}
}
