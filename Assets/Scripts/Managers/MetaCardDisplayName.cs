using UnityEngine;

namespace DefaultNamespace.Managers
{
	/// <summary>
	/// Single exit for meta-card face names (settlement reveal faces AND the compendium): upgrade
	/// faces read "base LVn" from the roster base name plus the live tier, and fixed unlock faces
	/// append an LV suffix to same-named catalog rungs in MetaFixedUnlockCatalog.All order. Why one
	/// helper: the settle card face and the compendium entry must render the identical string, so
	/// the grouping and lv formatting rules live in exactly one place. Effect copy intentionally
	/// stays per-tier increments without any level number.
	/// </summary>
	public static class MetaCardDisplayName
	{
		/// <summary>
		/// 1-based LV index of def within its same-DisplayName group, in catalog (milestone) order;
		/// 0 = unique name, so no LV suffix is appended. Grouping keys on the catalog DisplayName,
		/// never on an Inspector copy name, so a custom base name cannot shift or hide the suffix.
		/// </summary>
		public static int FixedUnlockLvOrdinal(MetaFixedUnlockDef def)
		{
			if (def == null) return 0;
			int ordinal = 0;
			var all = MetaFixedUnlockCatalog.All;
			int groupSize = 0;
			for (int i = 0; i < all.Count; i++)
			{
				if (all[i].DisplayName != def.DisplayName) continue;
				groupSize++;
				if (all[i].Id == def.Id) ordinal = groupSize;
			}
			// A unique name is its own whole group: no rung, so no LV suffix.
			return groupSize > 1 ? ordinal : 0;
		}

		/// <summary>
		/// Fixed unlock face name: base = non-empty Inspector fixedUnlockCopy name, else the catalog
		/// DisplayName; same-named rungs read "base LVn". The LV suffix is appended here (never by
		/// callers or copy data), so a custom name can only replace the base part.
		/// </summary>
		public static string FixedUnlockDisplayName(MetaConfigSO cfg, MetaFixedUnlockDef def)
		{
			if (def == null) return "";
			// Initialized: the && short-circuit can skip TryGet, and definite-assignment does not
			// survive being funneled through the hasCopy bool.
			string customName = null, customEffect = null;
			bool hasCopy = cfg != null && cfg.TryGetFixedUnlockCopy(def.Id, out customName, out customEffect);
			string baseName = hasCopy && !string.IsNullOrEmpty(customName) ? customName : def.DisplayName;
			int lv = FixedUnlockLvOrdinal(def);
			return lv > 0 ? baseName + " LV" + lv : baseName;
		}

		/// <summary>Roster base name without any LV suffix: non-empty Inspector displayName wins, else the built-in fallback.</summary>
		public static string RosterBaseName(MetaConfigSO cfg, string id)
		{
			if (cfg != null)
			{
				string customName, customEffect;
				if (cfg.TryGetRosterCopy(id, out customName, out customEffect) && !string.IsNullOrEmpty(customName))
					return customName;
			}
			switch (id)
			{
				case "xp": return "更加老练";
				case "dir": return "洞察强化";
				case "hp": return "永久增强";
				case "funds": return "富有";
				case "income": return "搜刮";
				case "sreroll": return "转运";
				default: return id;
			}
		}

		/// <summary>
		/// Upgrade face name: "base LVn". The tier floors at 1 so a face never renders LV0 - tier
		/// writes happen before the face spawns (ClaimPick / bypass AddMetaTier precede the reveal).
		/// </summary>
		public static string UpgradeDisplayName(MetaConfigSO cfg, string id, int tier)
		{
			return RosterBaseName(cfg, id) + " LV" + Mathf.Max(1, tier);
		}
	}
}
