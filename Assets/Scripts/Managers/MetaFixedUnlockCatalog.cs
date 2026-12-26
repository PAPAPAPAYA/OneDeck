using System.Collections.Generic;

namespace DefaultNamespace.Managers
{
	/// <summary>
	/// One fixed (G-ladder) unlock: the display copy of a milestone card. Ids are persistence keys
	/// (local mirror + player_fixed_unlocks) - never rename or reuse them. The numeric effects stay
	/// on their existing read points (PhaseManager ladders / MetaConfigSO gates); this catalog only
	/// declares what gets announced and flipped at each rung (plan-meta-fixed-unlock-cards-2026-12-21 §2).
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

		/// <summary>
		/// The xp multiplier's #1 supply became a FREE G10 grant (supersedes the old games == 10 row
		/// injection, which cost a pick and had three silent-drop holes). The tier write lives in
		/// MetaSettleService.ApplyRunEnd; the flip only records the card.
		/// </summary>
		public const string XpGainId = "fixed_g10_xp_gain";
		public const int XpGainGrantGames = 10;

		/// <summary>
		/// Display order = append order inside one settlement's spread. Thresholds must stay in
		/// lockstep with PhaseManager.runTierStartGames / slotCeilingGames and the MetaConfigSO
		/// gates - MetaFixedUnlockCatalogTests guards the pairing.
		/// </summary>
		public static readonly List<MetaFixedUnlockDef> All = new List<MetaFixedUnlockDef>
		{
			new MetaFixedUnlockDef { Id = "fixed_g1_directed_packs", Games = 1, DisplayName = "定向卡包", Effect = "定向卡包上线", IconKey = "directed_pack" },
			new MetaFixedUnlockDef { Id = "fixed_g2_gold_pack", Games = 2, DisplayName = "金色卡包", Effect = "金色卡包上线", IconKey = "gold_pack" },
			new MetaFixedUnlockDef { Id = "fixed_g4_slots", Games = 4, DisplayName = "槽位 +1", Effect = "卡组与升级槽位 +1", IconKey = "slots" },
			new MetaFixedUnlockDef { Id = "fixed_g4_ceilings", Games = 4, DisplayName = "上限 +1", Effect = "卡组与升级上限 +1", IconKey = "caps" },
			new MetaFixedUnlockDef { Id = "fixed_g4_run_shape", Games = 4, DisplayName = "新局形式", Effect = "7 场战斗 · 目标 4 胜", IconKey = "run_shape" },
			new MetaFixedUnlockDef { Id = "fixed_g6_ceilings", Games = 6, DisplayName = "上限 +1", Effect = "卡组与升级上限 +1", IconKey = "caps" },
			new MetaFixedUnlockDef { Id = "fixed_g8_slots", Games = 8, DisplayName = "槽位 +1", Effect = "卡组与升级槽位 +1", IconKey = "slots" },
			// "3 -> 4" planned copy: U+2192 has no glyph in any card-face font, so the settled text
			// reads 变 instead (same glyph-probe rule that retired the fullwidth brackets).
			new MetaFixedUnlockDef { Id = "fixed_g8_row_width", Games = 8, DisplayName = "卡包行 +1", Effect = "商店卡包位 3 变 4", IconKey = "row_width" },
			new MetaFixedUnlockDef { Id = "fixed_g8_run_shape", Games = 8, DisplayName = "新局形式", Effect = "10 场战斗 · 目标 6 胜", IconKey = "run_shape" },
			new MetaFixedUnlockDef { Id = "fixed_g10_ceilings", Games = 10, DisplayName = "上限 +1", Effect = "卡组与升级上限 +1", IconKey = "caps" },
			// Effect copy is formatted from MetaConfigSO.xpPerTierBonus at the face-build seam; this
			// string is only the config-less fallback (the catalog stores no live number).
			new MetaFixedUnlockDef { Id = XpGainId, Games = XpGainGrantGames, DisplayName = "经验增益", Effect = "胜场经验 +50%", IconKey = "xp_gain" },
			new MetaFixedUnlockDef { Id = "fixed_g11_meta_pool", Games = 11, DisplayName = "升级卡包", Effect = "升级卡包加入卡池", IconKey = "meta_pool" },
			new MetaFixedUnlockDef { Id = "fixed_g20_ceilings", Games = 20, DisplayName = "上限 +1", Effect = "卡组与升级上限 +1", IconKey = "caps" },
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

		/// <summary>Every known unlock whose rung is reached and that is not obtained yet, in All order.</summary>
		public static List<MetaFixedUnlockDef> Due(int games, ICollection<string> obtained)
		{
			var result = new List<MetaFixedUnlockDef>();
			for (int i = 0; i < All.Count; i++)
			{
				MetaFixedUnlockDef def = All[i];
				if (games < def.Games) continue;
				if (obtained != null && obtained.Contains(def.Id)) continue;
				result.Add(def);
			}
			return result;
		}
	}
}
