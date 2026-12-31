using UnityEngine;

namespace DefaultNamespace.Managers
{
	/// <summary>
	/// The meta roster's run-start effects (plan E4, economy doc 8). The 14-slot roster's hp / funds /
	/// income tiers are permanent run power, so every consumer reads them through here:
	///   - hp     -> additive input into UtilityShopBonus.ComputeHpMax (recomputed on every shop
	///              entry / buy / sell, so a one-shot write would be overwritten);
	///   - funds  -> one-shot after PhaseManager's purse reset (the purse is never recomputed);
	///   - income -> additive input into UtilityShopBonus.ComputePayday.
	///   - sreroll -> additive free shop rerolls per visit (ShopManager.FreeRerollsLeft / Reroll).
	/// xp and dir are consumed by MetaRollService (RunXp / DirectedP) directly.
	/// </summary>
	public static class MetaBonuses
	{
		private static MetaConfigSO _cfg;

		/// <summary>The scene's MetaConfigSO (cached; a null read re-resolves, so a late scene build is fine).</summary>
		public static MetaConfigSO Config
		{
			get
			{
				if (_cfg == null)
				{
					var phase = UnityEngine.Object.FindFirstObjectByType<PhaseManager>(FindObjectsInactive.Include);
					_cfg = phase != null ? phase.metaConfig : null;
				}
				return _cfg;
			}
		}

		public static void ResetForTests()
		{
			_cfg = null;
		}

		public static int HpBonus(MetaProgress progress, MetaConfigSO cfg)
		{
			if (progress == null || cfg == null) return 0;
			return Mathf.Max(0, progress.MetaTier("hp")) * Mathf.Max(0, cfg.hpPerTier);
		}

		public static int FundsBonus(MetaProgress progress, MetaConfigSO cfg)
		{
			if (progress == null || cfg == null) return 0;
			return Mathf.Max(0, progress.MetaTier("funds")) * Mathf.Max(0, cfg.fundsPerTier);
		}

		public static int IncomeBonus(MetaProgress progress, MetaConfigSO cfg)
		{
			if (progress == null || cfg == null) return 0;
			return Mathf.Max(0, progress.MetaTier("income")) * Mathf.Max(0, cfg.incomePerTier);
		}

		public static int ShopFreeRerolls(MetaProgress progress, MetaConfigSO cfg)
		{
			if (progress == null || cfg == null) return 0;
			return Mathf.Max(0, progress.MetaTier("sreroll")) * Mathf.Max(0, cfg.srerollPerTier);
		}

		public static int HpBonus() { return HpBonus(MetaProgressStore.Current, Config); }
		public static int FundsBonus() { return FundsBonus(MetaProgressStore.Current, Config); }
		public static int IncomeBonus() { return IncomeBonus(MetaProgressStore.Current, Config); }
		public static int ShopFreeRerolls() { return ShopFreeRerolls(MetaProgressStore.Current, Config); }
	}
}
