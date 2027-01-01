using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using DefaultNamespace.Managers;
using UnityEngine;

/// <summary>Which catalog axis an entry belongs to: authored cards vs the 局外 meta unlocks.</summary>
public enum CompendiumEntryKind
{
	Card,
	FixedUnlock,
	RosterUpgrade,
}

/// <summary>Which compendium scope tab is active: authored cards vs the 局外 meta unlocks.</summary>
public enum CompendiumScope
{
	Cards,
	Meta,
}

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
	/// <summary>Catalog axis of this entry; cards keep the default.</summary>
	public CompendiumEntryKind Kind { get; internal set; }
	/// <summary>Fixed-unlock or roster id for 局外 entries; null for cards.</summary>
	public string MetaId { get; internal set; }
	/// <summary>Roster tier this entry's face shows (fixed unlocks stay 0; never the cap).</summary>
	public int MetaLevel { get; internal set; }
	/// <summary>Reveal queue key: CardTypeID for cards, meta:/upgrade: namespaced ids otherwise.</summary>
	public string RevealKey { get; internal set; }
	/// <summary>Face eyebrow caption (解锁 / 升级) for 局外 entries; null for cards.</summary>
	public string Caption { get; internal set; }
	/// <summary>Face effect copy for 局外 entries; null for cards.</summary>
	public string EffectText { get; internal set; }
	/// <summary>MetaCardArt sprite key for 局外 entries (Art mirrors the loaded sprite, may be null).</summary>
	public string ArtKey { get; internal set; }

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
				RevealKey = card.cardTypeID,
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

	/// <summary>
	/// Builds the 局外 (meta) catalog: the 17 fixed unlocks in MetaFixedUnlockCatalog.All order
	/// followed by the roster upgrades in config order. Face names go through MetaCardDisplayName,
	/// the same exit the settle faces use, so both render the identical LV-suffixed string; the
	/// compendium shows an upgrade's LATEST tier (progress.MetaTier). Unlock truth: fixedUnlocks
	/// membership for fixed unlocks, MetaTier &gt;= 1 for roster upgrades. Locked entries stay
	/// anonymous - no name, no stars, no hint - so the locked card back reveals nothing about the
	/// milestone it hides.
	/// </summary>
	public static List<CompendiumEntry> BuildMeta(MetaConfigSO cfg, MetaProgress progress)
	{
		var entries = new List<CompendiumEntry>();
		var unlocks = progress != null ? progress.fixedUnlocks : null;
		var all = MetaFixedUnlockCatalog.All;
		for (int i = 0; i < all.Count; i++)
		{
			var def = all[i];
			bool unlocked = unlocks != null && unlocks.Contains(def.Id);
			string displayName = null, effect = null;
			ShopSettleMode.ResolveFixedUnlockCopy(cfg, def, out displayName, out effect);
			string artKey = def.IconKey;
			entries.Add(new CompendiumEntry
			{
				Kind = CompendiumEntryKind.FixedUnlock,
				MetaId = def.Id,
				CardTypeID = def.Id,
				RevealKey = "meta:" + def.Id,
				DisplayName = unlocked ? displayName : string.Empty,
				Description = string.Empty,
				RarityStars = string.Empty,
				RarityRank = 0,
				SourceIndex = entries.Count,
				IsUnlocked = unlocked,
				MetaLevel = unlocked ? 1 : 0,
				IsPending = false,
				PendingHint = string.Empty,
				ShowAttack = false,
				AttackText = string.Empty,
				Tags = new List<EnumStorage.Tag>(),
				Caption = MetaFixedUnlockCatalog.Caption,
				EffectText = unlocked ? effect : string.Empty,
				ArtKey = artKey,
				Art = MetaCardFaceView.LoadArt(artKey)
			});
		}
		var roster = cfg != null ? cfg.roster : null;
		if (roster != null)
		{
			for (int i = 0; i < roster.Length; i++)
			{
				var slot = roster[i];
				if (slot == null || string.IsNullOrEmpty(slot.id)) continue;
				int tier = progress != null ? progress.MetaTier(slot.id) : 0;
				bool unlocked = tier >= 1;
				string artKey = slot.id;
				entries.Add(new CompendiumEntry
				{
					Kind = CompendiumEntryKind.RosterUpgrade,
					MetaId = slot.id,
					CardTypeID = slot.id,
					RevealKey = "upgrade:" + slot.id,
					DisplayName = unlocked ? MetaCardDisplayName.UpgradeDisplayName(cfg, slot.id, tier) : string.Empty,
					Description = string.Empty,
					RarityStars = string.Empty,
					RarityRank = 0,
					SourceIndex = entries.Count,
				IsUnlocked = unlocked,
				MetaLevel = tier,
				IsPending = false,
					PendingHint = string.Empty,
					ShowAttack = false,
					AttackText = string.Empty,
					Tags = new List<EnumStorage.Tag>(),
					Caption = MetaCardFaceView.UpgradeCaption,
					EffectText = unlocked ? ShopSettleMode.MetaEffect(slot.id, cfg) : string.Empty,
					ArtKey = artKey,
					Art = MetaCardFaceView.LoadArt(artKey)
				});
			}
		}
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
