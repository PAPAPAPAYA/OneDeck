using System;
using UnityEngine;

namespace DefaultNamespace.Managers
{
	[Serializable]
	public class MetaRosterEntry
	{
		public string id;
		public int cap;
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
		[Tooltip("Win-XP multiplier added per 经验增益 tier (0.5 = +50%).")]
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

		[Header("Roster (14 slots in 6 kinds; labels live in the UI)")]
		public MetaRosterEntry[] roster =
		{
			new MetaRosterEntry { id = "xp", cap = 2 },
			new MetaRosterEntry { id = "dir", cap = 2 },
			new MetaRosterEntry { id = "hp", cap = 3 },
			new MetaRosterEntry { id = "funds", cap = 3 },
			new MetaRosterEntry { id = "income", cap = 3 },
			new MetaRosterEntry { id = "refresh", cap = 1 }
		};

		public int RosterCap(string id)
		{
			if (roster == null) return 0;
			for (int i = 0; i < roster.Length; i++)
				if (roster[i] != null && roster[i].id == id) return roster[i].cap;
			return 0;
		}
	}
}
