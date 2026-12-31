using System;
using UnityEngine;

namespace DefaultNamespace.Managers
{
	[Serializable]
	public class MetaRosterEntry
	{
		public string id;
		public int cap;
		public string displayName;
		public string effect;
	}

	[Serializable]
	public class MetaFixedUnlockCopy
	{
		public string id;
		public string displayName;
		public string effect;
	}

	/// <summary>
	/// Tunable data for the outer loop (docs/OuterLoop_Design_Of_Record.md 4.6/5/6.2/8). Every number
	/// the roll/XP layer reads lives here, never hardcoded - the caps are the user's "keep it adjustable"
	/// requirement. The asset is Assets/SORefs/OuterLoop/MetaConfig.asset; tests build a default instance.
	/// </summary>
	[CreateAssetMenu(menuName = "OneDeck/Meta Config", fileName = "MetaConfig")]
	public class MetaConfigSO : ScriptableObject
	{
		[Header("XP (economy doc 6.2)")]
		public int winXp = 1;
		public float lossXp = 0.25f;
		public float slope = 0.5f;
		[Tooltip("Graded XP multiplier: overflow wins (>= target + 2, 1 = no overflow bonus) / on target / below target.")]
		public float gradeOverflow = 1f;
		public float gradeOnTarget = 1f;
		public float gradeBelow = 0.5f;

		[Header("Offer row (economy doc 4.6)")]
		public int rowWidth = 3;
		public int rowWidthWide = 4;
		[Tooltip("Reference metadata only (catalog alignment test); runtime row width reads obtained fixed_g8_row_width (plan-ftue-unlock-pacing-2026-12-22 §2.2).")]
		public int wideRowFromGame = 8;
		[Range(0f, 1f)] public float goldChance = 0.09f;
		[Tooltip("Reference metadata only (catalog alignment test); runtime gold packs read obtained fixed_g2_gold_pack (plan-ftue-unlock-pacing-2026-12-22 §2.2).")]
		public int goldFromGame = 2;
		[Tooltip("Reference metadata only (catalog alignment test); runtime directed packs read obtained fixed_g1_directed_packs (plan-ftue-unlock-pacing-2026-12-22 §2.2).")]
		public int directedFromGame = 1;
		[Range(0f, 1f)] public float directedChance = 0.3f;
		public float directedPerTier = 0.1f;
		public float directedCap = 0.5f;
		[Tooltip("Reference metadata only (catalog alignment test); runtime meta packs read obtained fixed_g11_meta_pool (plan-ftue-unlock-pacing-2026-12-22 §2.2).")]
		public int metaPoolFromGame = 10;

		[Header("Meta supply (economy doc 8)")]
		[Range(0f, 1f)] public float metaChancePerSlot = 0.10f;
		public int metaCardsPerPack = 2;

		[Header("Pack rarity weights (U = 1)")]
		[Tooltip("Rare weight vs U=1 on a Directed pack's kind slot only. Gold's guaranteed Rare slot is unaffected.")]
		[Range(0f, 1f)] public float directedRareWeight = 0.2f;
		[Tooltip("Rare weight vs U=1 on global fill slots of every card pack. Zero falls back to remaining cards when no U is drawable.")]
		[Range(0f, 1f)] public float rareFillWeight = 0.2f;

		[Header("Roster per-tier amounts (read by MetaBonuses + the 升级 pack face copy)")]
		public int hpPerTier = 2;
		public int fundsPerTier = 2;
		public int incomePerTier = 1;
		[Tooltip("Free shop rerolls granted per shop visit per 转运 tier.")]
		public int srerollPerTier = 1;
		[Tooltip("Win-XP multiplier added per 更加老练 tier (0.5 = +50%).")]
		public float xpPerTierBonus = 0.5f;

		[Header("Pack size by pick index")]
		public int packSizeEarly = 2;
		public int packSizeLate = 3;
		public int earlyPickCount = 5;

		[Header("Utility target gating")]
		[Tooltip("How many unlocked stable target cards a rarity/tag utility needs before it can be offered. 0 disables the gate.")]
		public int utilityStableTargetMin = 5;

		[Header("Fixed unlock offers")]
		[Tooltip("Max due fixed-unlock tiles presented per settlement UI (0 or less = unlimited). Unpresented rungs stay un-obtained and are offered by later settlements.")]
		public int fixedUnlockOfferCap = 3;

		[Header("Roster (14 slots in 6 kinds; empty copy falls back to built-in labels)")]
		public MetaRosterEntry[] roster = CreateDefaultRoster();

		[Header("Copy (Inspector-editable card face text)")]
		[Tooltip("Fixed unlock card copy matched by catalog id. Leave displayName/effect empty to use the catalog fallback. {0} in effect is replaced by the live per-tier value.")]
		public MetaFixedUnlockCopy[] fixedUnlockCopy = CreateDefaultFixedUnlockCopy();

		public int RosterCap(string id)
		{
			if (roster == null) return 0;
			for (int i = 0; i < roster.Length; i++)
				if (roster[i] != null && roster[i].id == id) return roster[i].cap;
			return 0;
		}

		public bool TryGetRosterCopy(string id, out string name, out string effect)
		{
			name = null;
			effect = null;
			if (string.IsNullOrEmpty(id) || roster == null) return false;
			for (int i = 0; i < roster.Length; i++)
			{
				var entry = roster[i];
				if (entry == null || entry.id != id) continue;
				name = entry.displayName;
				effect = entry.effect;
				return true;
			}
			return false;
		}

		public bool TryGetFixedUnlockCopy(string id, out string name, out string effect)
		{
			name = null;
			effect = null;
			if (string.IsNullOrEmpty(id) || fixedUnlockCopy == null) return false;
			for (int i = 0; i < fixedUnlockCopy.Length; i++)
			{
				var entry = fixedUnlockCopy[i];
				if (entry == null || entry.id != id) continue;
				name = entry.displayName;
				effect = entry.effect;
				return true;
			}
			return false;
		}

		/// <summary>
		/// Literal {0} replacement instead of string.Format so user templates containing other
		/// braces (e.g. rich-text tags or stray "{") never throw a FormatException.
		/// </summary>
		public static string FormatCopyEffect(string template, string arg0)
		{
			if (string.IsNullOrEmpty(template)) return template;
			return template.Replace("{0}", arg0 ?? "");
		}

		[ContextMenu("Reset Copy To Defaults")]
		public void ResetCopyToDefaults()
		{
			// Rebuild from defaults so removed roster ids (refresh) disappear and new ones (sreroll)
			// appear, while preserving per-id cap customizations keyed by id.
			var oldRoster = roster;
			var defaults = CreateDefaultRoster();
			if (oldRoster != null)
			{
				for (int j = 0; j < defaults.Length; j++)
				{
					for (int i = 0; i < oldRoster.Length; i++)
					{
						if (oldRoster[i] == null || oldRoster[i].id != defaults[j].id) continue;
						defaults[j].cap = oldRoster[i].cap;
						break;
					}
				}
			}
			roster = defaults;
			fixedUnlockCopy = CreateDefaultFixedUnlockCopy();
		}

		private static MetaRosterEntry[] CreateDefaultRoster()
		{
			return new[]
			{
				new MetaRosterEntry { id = "xp", cap = 2, displayName = "更加老练", effect = "胜场经验 +{0}%" },
				new MetaRosterEntry { id = "dir", cap = 2, displayName = "洞察强化", effect = "定向包概率 +{0}%" },
				new MetaRosterEntry { id = "hp", cap = 3, displayName = "永久增强", effect = "起始生命 +{0}" },
				new MetaRosterEntry { id = "funds", cap = 3, displayName = "富有", effect = "起始资金 +{0}" },
				new MetaRosterEntry { id = "income", cap = 3, displayName = "搜刮", effect = "收入 +{0}" },
				new MetaRosterEntry { id = "sreroll", cap = 1, displayName = "转运", effect = "每店免费重掷 {0} 次" }
			};
		}

		private static MetaFixedUnlockCopy[] CreateDefaultFixedUnlockCopy()
		{
			return new[]
			{
				new MetaFixedUnlockCopy { id = MetaFixedUnlockCatalog.DirectedPackId, displayName = "洞察", effect = "现在有可能出现必定带有特定tag卡片的卡包" },
				new MetaFixedUnlockCopy { id = MetaFixedUnlockCatalog.GoldPackId, displayName = "灵视", effect = "现在有可能出现必定带有✦✦✦卡片的卡包" },
				new MetaFixedUnlockCopy { id = MetaFixedUnlockCatalog.SlotG4Id, displayName = "永久扩容", effect = "初始卡组与商店升级槽位 +1" },
				new MetaFixedUnlockCopy { id = MetaFixedUnlockCatalog.CeilingG4Id, displayName = "界限提升", effect = "卡组与商店升级上限 +1" },
				new MetaFixedUnlockCopy { id = MetaFixedUnlockCatalog.RunShapeG4Id, displayName = "夜长梦多", effect = "7 场战斗" },
				new MetaFixedUnlockCopy { id = MetaFixedUnlockCatalog.SettleRerollId, displayName = "反悔", effect = "每次结算可重掷 1 次卡包行" },
				new MetaFixedUnlockCopy { id = MetaFixedUnlockCatalog.SelfPickDeckG5Id, displayName = "自择", effect = "开局可自选 1 张已解锁的 ✦✦ 被动" },
				new MetaFixedUnlockCopy { id = MetaFixedUnlockCatalog.CeilingG6Id, displayName = "界限提升", effect = "卡组与商店升级上限 +1" },
				new MetaFixedUnlockCopy { id = MetaFixedUnlockCatalog.SelfPickUpgradeG7Id, displayName = "点化", effect = "开局可自选 1 张已解锁的 ✦✦ 商店被动" },
				new MetaFixedUnlockCopy { id = MetaFixedUnlockCatalog.SlotG8Id, displayName = "永久扩容", effect = "初始卡组与商店升级槽位 +1" },
				new MetaFixedUnlockCopy { id = MetaFixedUnlockCatalog.RowWidthId, displayName = "抉择", effect = "商店卡包位 +1" },
				new MetaFixedUnlockCopy { id = MetaFixedUnlockCatalog.RunShapeG8Id, displayName = "夜长梦多", effect = "10 场战斗" },
				new MetaFixedUnlockCopy { id = MetaFixedUnlockCatalog.SelfPickDeckRangeG9Id, displayName = "自择", effect = "开局自选被动范围增加 ✦✦✦" },
				new MetaFixedUnlockCopy { id = MetaFixedUnlockCatalog.CeilingG10Id, displayName = "界限提升", effect = "卡组与商店升级上限 +1" },
				new MetaFixedUnlockCopy { id = MetaFixedUnlockCatalog.XpGainId, displayName = "老练", effect = "胜场经验 +{0}%" },
				new MetaFixedUnlockCopy { id = MetaFixedUnlockCatalog.MetaPoolId, displayName = "继续成长", effect = "现在有可能出现升级卡包" },
				new MetaFixedUnlockCopy { id = MetaFixedUnlockCatalog.CeilingG20Id, displayName = "界限提升", effect = "卡组与商店升级上限 +1" }
			};
		}
	}
}
