using System;
using System.Collections.Generic;
using DefaultNamespace;
using UnityEditor;
using UnityEngine;

/// <summary>
/// One prefab listener row shown by Card Bench. This is the prefab's declared wiring, not a
/// live execution trace.
/// </summary>
public sealed class CardBenchWiringEntry
{
	public string EventName = "";
	public string EventAssetPath = "";
	public string ListenerPath = "";
	public readonly List<string> Responses = new List<string>();
}

/// <summary>Read-only card metadata collected from an active 4.0 card prefab.</summary>
public sealed class CardBenchCardInfo
{
	public string AssetPath = "";
	public string CardTypeId = "";
	public string DisplayName = "";
	public string Description = "";
	public string CardType = "";
	public int PrintedAttack;
	public int ExtraAttackTimes;
	public int LifeMax;
	public readonly List<CardBenchWiringEntry> Listeners = new List<CardBenchWiringEntry>();
	public readonly List<string> EffectWiring = new List<string>();
	private string _searchableText;

	public string SearchableText()
	{
		if (_searchableText == null)
			_searchableText = (CardTypeId + " " + DisplayName + " " + AssetPath + " " + Description).ToLowerInvariant();
		return _searchableText;
	}
}

/// <summary>
/// The active card pool is the real 4.0 prefab tree. Test-only prefabs under a -1_Test folder
/// are excluded so this prototype never offers fixtures as playable cards.
/// </summary>
public static class CardBenchCatalog
{
	public const string ActivePoolRoot = "Assets/Prefabs/Cards/4.0";

	private static List<CardBenchCardInfo> _cache;

	public static IReadOnlyList<CardBenchCardInfo> ActiveCards
	{
		get
		{
			if (_cache == null) _cache = Scan();
			return _cache;
		}
	}

	public static void Refresh()
	{
		_cache = null;
	}

	public static CardBenchCardInfo Find(string cardTypeId)
	{
		foreach (CardBenchCardInfo info in ActiveCards)
		{
			if (string.Equals(info.CardTypeId, cardTypeId, StringComparison.OrdinalIgnoreCase))
				return info;
		}
		return null;
	}

	public static List<CardBenchCardInfo> Scan()
	{
		var result = new List<CardBenchCardInfo>();
		string[] guids = AssetDatabase.FindAssets("t:Prefab", new[] { ActivePoolRoot });
		foreach (string guid in guids)
		{
			string path = AssetDatabase.GUIDToAssetPath(guid).Replace('\\', '/');
			if (path.IndexOf("/-1_Test/", StringComparison.OrdinalIgnoreCase) >= 0) continue;
			GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
			CardBenchCardInfo info = BuildInfo(prefab, path);
			if (info != null) result.Add(info);
		}
		result.Sort((a, b) =>
		{
			int byId = string.Compare(a.CardTypeId, b.CardTypeId, StringComparison.OrdinalIgnoreCase);
			return byId != 0 ? byId : string.Compare(a.AssetPath, b.AssetPath, StringComparison.Ordinal);
		});
		return result;
	}

	private static CardBenchCardInfo BuildInfo(GameObject prefab, string path)
	{
		if (prefab == null) return null;
		CardScript card = prefab.GetComponent<CardScript>();
		if (card == null) return null;

		var info = new CardBenchCardInfo
		{
			AssetPath = path,
			CardTypeId = string.IsNullOrEmpty(card.cardTypeID) ? prefab.name : card.cardTypeID,
			DisplayName = string.IsNullOrEmpty(card.displayName) ? card.GetDisplayName() : card.displayName,
			Description = string.IsNullOrEmpty(card.cardDesc) ? "(no description)" : card.cardDesc,
			CardType = card.cardType.ToString(),
			PrintedAttack = card.printedAttack,
			ExtraAttackTimes = card.extraAttackTimes,
			LifeMax = card.lifeMax,
		};

		foreach (GameEventListener listener in prefab.GetComponentsInChildren<GameEventListener>(true))
		{
			var entry = new CardBenchWiringEntry
			{
				EventName = listener.@event != null ? listener.@event.name : "(unassigned)",
				EventAssetPath = listener.@event != null ? AssetDatabase.GetAssetPath(listener.@event) : "",
				ListenerPath = RelativePath(prefab.transform, listener.transform),
			};
			for (int i = 0; i < listener.response.GetPersistentEventCount(); i++)
			{
				UnityEngine.Object target = listener.response.GetPersistentTarget(i);
				entry.Responses.Add(DescribeObject(prefab.transform, target)
					+ " -> " + listener.response.GetPersistentMethodName(i));
			}
			info.Listeners.Add(entry);
		}

		foreach (CostNEffectContainer container in prefab.GetComponentsInChildren<CostNEffectContainer>(true))
		{
			string containerPath = RelativePath(prefab.transform, container.transform);
			for (int i = 0; i < container.effectEvent.GetPersistentEventCount(); i++)
			{
				UnityEngine.Object target = container.effectEvent.GetPersistentTarget(i);
				info.EffectWiring.Add(containerPath + " -> " + DescribeObject(prefab.transform, target)
					+ "." + container.effectEvent.GetPersistentMethodName(i));
			}
		}
		return info;
	}

	private static string DescribeObject(Transform root, UnityEngine.Object target)
	{
		if (target == null) return "(null)";
		var component = target as Component;
		if (component == null) return target.name + " (" + target.GetType().Name + ")";
		return RelativePath(root, component.transform) + " (" + target.GetType().Name + ")";
	}

	private static string RelativePath(Transform root, Transform target)
	{
		if (target == null || target == root) return "(root)";
		var parts = new List<string>();
		Transform cursor = target;
		while (cursor != null && cursor != root)
		{
			parts.Add(cursor.name);
			cursor = cursor.parent;
		}
		parts.Reverse();
		return parts.Count == 0 ? "(root)" : string.Join("/", parts);
	}
}
