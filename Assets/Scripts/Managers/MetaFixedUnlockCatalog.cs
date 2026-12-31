using System.Collections.Generic;

namespace DefaultNamespace.Managers
{
	/// <summary>
	/// One fixed (G-ladder) unlock: the display copy of a milestone card. Ids are persistence keys
	/// (local mirror + player_fixed_unlocks) - never rename or reuse them. Reaching rung G only decides
	/// whether a tile is due for presentation (Due); numeric and pool effects read obtained fixedUnlocks
	/// (IsActive / MetaActiveSnapshot) (plan-ftue-unlock-pacing-2026-12-22 §2).
	/// </summary>
	public sealed class MetaFixedUnlockDef
	{
		public string Id;
		public int Games;
		public string DisplayName;
		public string Effect;
		public string IconKey;
	}

	public static class MetaFixedUnlockCatalog
	{
		/// <summary>Eyebrow caption of a fixed unlock face (upgrade tiles keep "升级").</summary>
		public const string Caption = "解锁";

		/// <summary>Persistence keys referenced by the snapshot/count helpers; values must match All.</summary>
		public const string DirectedPackId = "fixed_g1_directed_packs";
		public const string GoldPackId = "fixed_g2_gold_pack";
		public const string SlotG4Id = "fixed_g4_slots";
		public const string CeilingG4Id = "fixed_g4_ceilings";
		public const string RunShapeG4Id = "fixed_g4_run_shape";
		public const string SettleRerollId = "fixed_g5_settle_reroll";
		public const string SelfPickDeckG5Id = "fixed_g5_self_pick_u_deck";
		public const string CeilingG6Id = "fixed_g6_ceilings";
		public const string SelfPickUpgradeG7Id = "fixed_g7_self_pick_u_upgrade";
		public const string SlotG8Id = "fixed_g8_slots";
		public const string RowWidthId = "fixed_g8_row_width";
		public const string RunShapeG8Id = "fixed_g8_run_shape";
		public const string SelfPickDeckRangeG9Id = "fixed_g9_self_pick_ur_deck";
		public const string CeilingG10Id = "fixed_g10_ceilings";
		/// <summary>
		/// Flipping this card grants the xp tier once (idempotent tier guard in MetaSettleService);
		/// settlement itself never writes the tier before the player obtains the card.
		/// </summary>
		public const string XpGainId = "fixed_g10_xp_gain";
		public const string MetaPoolId = "fixed_g11_meta_pool";
		public const string CeilingG20Id = "fixed_g20_ceilings";
		public const int XpGainGrantGames = 10;

		/// <summary>
		/// Display order = append order inside one settlement's spread. Thresholds must stay in
		/// lockstep with PhaseManager.runTierStartGames / slotCeilingGames and the MetaConfigSO
		/// reference metadata - MetaFixedUnlockCatalogTests guards the pairing.
		/// </summary>
		public static readonly List<MetaFixedUnlockDef> All = new List<MetaFixedUnlockDef>
		{
			new MetaFixedUnlockDef { Id = DirectedPackId, Games = 1, DisplayName = "洞察", Effect = "现在有可能出现必定带有特定tag卡片的卡包", IconKey = "directed_pack" },
			new MetaFixedUnlockDef { Id = GoldPackId, Games = 2, DisplayName = "灵视", Effect = "现在有可能出现必定带有✦✦✦卡片的卡包", IconKey = "gold_pack" },
			new MetaFixedUnlockDef { Id = SlotG4Id, Games = 4, DisplayName = "永久扩容", Effect = "初始卡组与商店升级槽位 +1", IconKey = "slots" },
			new MetaFixedUnlockDef { Id = CeilingG4Id, Games = 4, DisplayName = "界限提升", Effect = "卡组与商店升级上限 +1", IconKey = "caps" },
			new MetaFixedUnlockDef { Id = RunShapeG4Id, Games = 4, DisplayName = "夜长梦多", Effect = "7 场战斗", IconKey = "run_shape" },
			new MetaFixedUnlockDef { Id = SettleRerollId, Games = 5, DisplayName = "反悔", Effect = "每次结算可重掷 1 次卡包行", IconKey = "row_width" },
			new MetaFixedUnlockDef { Id = SelfPickDeckG5Id, Games = 5, DisplayName = "自择", Effect = "开局可自选 1 张已解锁的 ✦✦ 被动", IconKey = "self_pick" },
			new MetaFixedUnlockDef { Id = CeilingG6Id, Games = 6, DisplayName = "界限提升", Effect = "卡组与商店升级上限 +1", IconKey = "caps" },
			new MetaFixedUnlockDef { Id = SelfPickUpgradeG7Id, Games = 7, DisplayName = "点化", Effect = "开局可自选 1 张已解锁的 ✦✦ 商店被动", IconKey = "self_pick" },
			new MetaFixedUnlockDef { Id = SlotG8Id, Games = 8, DisplayName = "永久扩容", Effect = "初始卡组与商店升级槽位 +1", IconKey = "slots" },
			new MetaFixedUnlockDef { Id = RowWidthId, Games = 8, DisplayName = "抉择", Effect = "商店卡包位 +1", IconKey = "row_width" },
			new MetaFixedUnlockDef { Id = RunShapeG8Id, Games = 8, DisplayName = "夜长梦多", Effect = "10 场战斗", IconKey = "run_shape" },
			new MetaFixedUnlockDef { Id = SelfPickDeckRangeG9Id, Games = 9, DisplayName = "自择", Effect = "开局自选被动范围增加 ✦✦✦", IconKey = "self_pick" },
			new MetaFixedUnlockDef { Id = CeilingG10Id, Games = 10, DisplayName = "界限提升", Effect = "卡组与商店升级上限 +1", IconKey = "caps" },
			// Effect copy is formatted from MetaConfigSO.xpPerTierBonus at the face-build seam; this
			// string is only the config-less fallback (the catalog stores no live number).
			new MetaFixedUnlockDef { Id = XpGainId, Games = XpGainGrantGames, DisplayName = "老练", Effect = "胜场经验 +50%", IconKey = "xp_gain" },
			new MetaFixedUnlockDef { Id = MetaPoolId, Games = 11, DisplayName = "继续成长", Effect = "现在有可能出现升级卡包", IconKey = "meta_pool" },
			new MetaFixedUnlockDef { Id = CeilingG20Id, Games = 20, DisplayName = "界限提升", Effect = "卡组与商店升级上限 +1", IconKey = "caps" },
		};

		public static MetaFixedUnlockDef Resolve(string id)
		{
			if (string.IsNullOrEmpty(id)) return null;
			for (int i = 0; i < All.Count; i++)
				if (All[i].Id == id) return All[i];
			return null;
		}

		public static bool IsKnown(string id)
		{
			return Resolve(id) != null;
		}

		/// <summary>Obtained check for numeric/pool gates: unknown or un-obtained ids are never active.</summary>
		public static bool IsActive(string id, ICollection<string> obtained)
		{
			return !string.IsNullOrEmpty(id) && obtained != null && obtained.Contains(id) && IsKnown(id);
		}

		/// <summary>Counts distinct ids among ids that are active in obtained.</summary>
		public static int CountActive(ICollection<string> obtained, params string[] ids)
		{
			if (obtained == null || ids == null) return 0;
			var seen = new HashSet<string>();
			int count = 0;
			for (int i = 0; i < ids.Length; i++)
			{
				string id = ids[i];
				if (!IsActive(id, obtained) || !seen.Add(id)) continue;
				count++;
			}
			return count;
		}

		public static int RunShapeTier(ICollection<string> obtained)
		{
			return CountActive(obtained, RunShapeG4Id, RunShapeG8Id);
		}

		public static int SlotGrantCount(ICollection<string> obtained)
		{
			return CountActive(obtained, SlotG4Id, SlotG8Id);
		}

		public static int SlotCeilingCount(ICollection<string> obtained)
		{
			return CountActive(obtained, CeilingG4Id, CeilingG6Id, CeilingG10Id, CeilingG20Id);
		}

		/// <summary>Every known unlock whose rung is reached and that is not obtained yet, in All order (uncapped).</summary>
		public static List<MetaFixedUnlockDef> Due(int games, ICollection<string> obtained)
		{
			return Due(games, obtained, 0);
		}

		/// <summary>
		/// Capped Due overload for settlement presentation. Unpresented rungs are not marked obtained,
		/// so capping needs no deferral ledger: un-obtained ids remain due for the next settlement.
		/// maxCount &lt;= 0 means unlimited.
		/// </summary>
		public static List<MetaFixedUnlockDef> Due(int games, ICollection<string> obtained, int maxCount)
		{
			var result = new List<MetaFixedUnlockDef>();
			for (int i = 0; i < All.Count; i++)
			{
				if (maxCount > 0 && result.Count >= maxCount) break;
				MetaFixedUnlockDef def = All[i];
				if (games < def.Games) continue;
				if (obtained != null && obtained.Contains(def.Id)) continue;
				result.Add(def);
			}
			return result;
		}
	}
}
