using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using DefaultNamespace.Managers;
using UnityEngine;

/// <summary>Immutable presentation snapshot for one compendium card. No live combat state.</summary>
public sealed class CompendiumEntry
{
	public string CardTypeID { get; internal set; }
	public string DisplayName { get; internal set; }
	public string Description { get; internal set; }
	public EnumStorage.Rarity Rarity { get; internal set; }
	public string RarityStars { get; internal set; }
	public int RarityRank { get; internal set; }
	public int SourceIndex { get; internal set; }
	public bool IsUnlocked { get; internal set; }
	public bool IsPending { get; internal set; }
	public string PendingHint { get; internal set; }
	public bool ShowAttack { get; internal set; }
	public string AttackText { get; internal set; }
	public IReadOnlyList<EnumStorage.Tag> Tags { get; internal set; }
	public Sprite Art { get; internal set; }
	/// <summary>Authored card prefab component used by the world-space compendium preview.</summary>
	public CardScript Card { get; internal set; }

	public bool HasTag(EnumStorage.Tag tag)
	{
		if (tag == EnumStorage.Tag.None) return true;
		for (int i = 0; i < Tags.Count; i++)
		{
			if (Tags[i] == tag) return true;
		}
		return false;
	}
}

/// <summary>
/// Builds the read-only compendium snapshot from the authored shop pool. The snapshot sorts
/// Commons first, then Uncommons, then Rares, keeping the pool order inside each rarity.
/// </summary>
public static class CompendiumCatalog
{
	private static readonly Regex TagReferencePattern = new Regex("<tag:\\s*([A-Za-z]+)\\s*>", RegexOptions.Compiled);

	// The demo's filter order: the eleven authored tags before the trailing Passive bucket.
	public static readonly EnumStorage.Tag[] FilterTagOrder =
	{
		EnumStorage.Tag.Revive,
		EnumStorage.Tag.Awaken,
		EnumStorage.Tag.Believer,
		EnumStorage.Tag.Exile,
		EnumStorage.Tag.Curse,
		EnumStorage.Tag.Bury,
		EnumStorage.Tag.DeathRattle,
		EnumStorage.Tag.Enhance,
		EnumStorage.Tag.EnhanceReaction,
		EnumStorage.Tag.MultiAttack,
		EnumStorage.Tag.Passive
	};

	/// <summary>Production snapshot: default-open Commons plus the mirrored owned set.</summary>
	public static List<CompendiumEntry> Build(DeckSO pool)
	{
		if (pool == null) return new List<CompendiumEntry>();
		var refs = MetaPoolProvider.Build(pool);
		var progress = MetaProgressStore.Current;
		var cfg = MetaBonuses.Config;
		return Build(pool.deck,
			card => PlayerMetaCache.IsUnlocked(card, refs, cfg),
			card => BuildPendingHint(MetaPoolProvider.Describe(card), progress, refs, cfg));
	}

	/// <summary>Testable snapshot: the caller supplies the unlock predicate.</summary>
	public static List<CompendiumEntry> Build(IReadOnlyList<GameObject> cards, Func<CardScript, bool> isUnlocked,
		Func<CardScript, string> pendingHintOf = null)
	{
		var entries = new List<CompendiumEntry>();
		if (cards == null) return entries;
		for (int i = 0; i < cards.Count; i++)
		{
			GameObject go = cards[i];
			if (go == null) continue;
			CardScript card = go.GetComponent<CardScript>();
			if (card == null) continue;
			var tags = new List<EnumStorage.Tag>();
			if (card.myTags != null)
			{
				for (int t = 0; t < card.myTags.Count; t++)
				{
					EnumStorage.Tag tag = card.myTags[t];
					if (tag != EnumStorage.Tag.None && !tags.Contains(tag)) tags.Add(tag);
				}
			}
			string description = FormatDescription(card.cardDesc);
			string pendingHint = pendingHintOf != null ? pendingHintOf(card) : null;
			entries.Add(new CompendiumEntry
			{
				CardTypeID = card.cardTypeID,
				DisplayName = card.GetDisplayName(),
				Description = string.IsNullOrEmpty(description) ? string.Empty : "> " + description,
				Rarity = card.rarity,
				RarityStars = GetRarityStars(card.rarity),
				RarityRank = GetRarityRank(card.rarity),
				SourceIndex = i,
				IsUnlocked = isUnlocked != null && isUnlocked(card),
				IsPending = !string.IsNullOrEmpty(pendingHint),
				PendingHint = pendingHint ?? string.Empty,
				ShowAttack = card.HasAttackDisplay,
				AttackText = card.printedAttack.ToString(),
				Tags = tags,
				Art = card.ownerCardFaceSprite,
				Card = card
			});
		}
		entries.Sort((a, b) =>
		{
			int rarity = a.RarityRank.CompareTo(b.RarityRank);
			return rarity != 0 ? rarity : a.SourceIndex.CompareTo(b.SourceIndex);
		});
		return entries;
	}

	private static string BuildPendingHint(MetaCardRef card, MetaProgress progress, IList<MetaCardRef> pool, MetaConfigSO cfg)
	{
		if (!UtilityAvailability.IsPending(card, progress, pool, cfg)) return null;
		int minimum = UtilityAvailability.MinStableTargets(cfg);
		var requirements = UtilityAvailability.RequirementsOf(card);
		if (requirements.Count == 0) return "待激活";
		var lines = new List<string> { "待激活" };
		for (int i = 0; i < requirements.Count; i++)
		{
			var requirement = requirements[i];
			int current = UtilityAvailability.CountStableTargets(requirement, progress, pool);
			if (current >= minimum) continue;
			string target = requirement.Kind == UtilityAvailability.RequirementKind.Rarity
				? GetRarityStars(requirement.Rarity) + "卡"
				: TagTooltipDatabaseSO.GetTagDisplayName(requirement.Tag) + "卡";
			lines.Add(target + " " + current + "/" + minimum);
		}
		return string.Join("\n", lines);
	}

	public static string FormatDescription(string raw)
	{
		if (string.IsNullOrEmpty(raw)) return string.Empty;
		string formatted = TagReferencePattern.Replace(raw, match =>
		{
			EnumStorage.Tag tag;
			if (!Enum.TryParse(match.Groups[1].Value, true, out tag)) return match.Value;
			return TagTooltipDatabaseSO.GetTagDisplayName(tag);
		});
		return formatted.TrimEnd();
	}

	public static string GetRarityStars(EnumStorage.Rarity rarity)
	{
		switch (rarity)
		{
			case EnumStorage.Rarity.Common: return "✦";
			case EnumStorage.Rarity.Uncommon: return "✦✦";
			case EnumStorage.Rarity.Rare: return "✦✦✦";
			default: return string.Empty;
		}
	}

	public static int GetRarityRank(EnumStorage.Rarity rarity)
	{
		switch (rarity)
		{
			case EnumStorage.Rarity.Common: return 0;
			case EnumStorage.Rarity.Uncommon: return 1;
			case EnumStorage.Rarity.Rare: return 2;
			default: return int.MaxValue;
		}
	}

	public static List<EnumStorage.Tag> GetPresentFilterTags(IReadOnlyList<CompendiumEntry> entries)
	{
		var result = new List<EnumStorage.Tag>();
		if (entries == null) return result;
		for (int i = 0; i < FilterTagOrder.Length; i++)
		{
			EnumStorage.Tag tag = FilterTagOrder[i];
			for (int e = 0; e < entries.Count; e++)
			{
				if (entries[e].HasTag(tag))
				{
					result.Add(tag);
					break;
				}
			}
		}
		return result;
	}
}
