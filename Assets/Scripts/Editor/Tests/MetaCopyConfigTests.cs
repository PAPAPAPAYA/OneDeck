using System.Reflection;
using DefaultNamespace.Managers;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Inspector-editable card copy on MetaConfigSO: prefilled defaults (on CreateInstance and on
/// the shipped MetaConfig.asset), {0} formatting, empty-field fallback and Reset Copy To Defaults.
/// Exercises the static resolution seams SpawnTile and SpawnFixedUnlockTile actually call.
/// </summary>
public class MetaCopyConfigTests
{
	private const string AssetPath = "Assets/SORefs/OuterLoop/MetaConfig.asset";

	private MetaConfigSO cfg;

	private static readonly string[] RosterIds = { "xp", "dir", "hp", "funds", "income", "sreroll" };
	private static readonly string[] RosterNames = { "更加老练", "洞察强化", "永久增强", "富有", "搜刮", "转运" };
	private static readonly string[] RosterEffects = { "胜场经验 +{0}%", "定向包概率 +{0}%", "起始生命 +{0}", "起始资金 +{0}", "收入 +{0}", "每店免费重掷 {0} 次" };

	private static readonly string[] UnlockNames =
	{
		"洞察", "灵视", "永久扩容", "界限提升", "夜长梦多", "反悔", "自择", "界限提升", "点化",
		"永久扩容", "抉择", "夜长梦多", "自择", "界限提升", "老练", "继续成长", "界限提升"
	};
	private static readonly string[] UnlockEffects =
	{
		"现在有可能出现必定带有特定tag卡片的卡包", "现在有可能出现必定带有✦✦✦卡片的卡包", "初始卡组与商店升级槽位 +1",
		"卡组与商店升级上限 +1", "7 场战斗", "每次结算可重掷 1 次卡包行", "开局可自选 1 张已解锁的 ✦✦ 被动",
		"卡组与商店升级上限 +1", "开局可自选 1 张已解锁的 ✦✦ 商店被动", "初始卡组与商店升级槽位 +1",
		"商店卡包位 +1", "10 场战斗", "开局自选被动范围增加 ✦✦✦", "卡组与商店升级上限 +1",
		"胜场经验 +{0}%", "现在有可能出现升级卡包", "卡组与商店升级上限 +1"
	};

	[SetUp]
	public void SetUp()
	{
		cfg = ScriptableObject.CreateInstance<MetaConfigSO>();
	}

	[TearDown]
	public void TearDown()
	{
		if (cfg != null) Object.DestroyImmediate(cfg);
	}

	private static void AssertDefaultCopy(MetaConfigSO target)
	{
		Assert.IsNotNull(target.roster);
		Assert.AreEqual(6, target.roster.Length);
		for (int i = 0; i < 6; i++)
		{
			Assert.AreEqual(RosterIds[i], target.roster[i].id);
			Assert.AreEqual(RosterNames[i], target.roster[i].displayName, "roster name " + RosterIds[i]);
			Assert.AreEqual(RosterEffects[i], target.roster[i].effect, "roster effect " + RosterIds[i]);
		}

		Assert.IsNotNull(target.fixedUnlockCopy);
		Assert.AreEqual(MetaFixedUnlockCatalog.All.Count, target.fixedUnlockCopy.Length);
		Assert.AreEqual(17, target.fixedUnlockCopy.Length);
		for (int i = 0; i < target.fixedUnlockCopy.Length; i++)
		{
			Assert.AreEqual(MetaFixedUnlockCatalog.All[i].Id, target.fixedUnlockCopy[i].id, "order follows catalog");
			Assert.AreEqual(UnlockNames[i], target.fixedUnlockCopy[i].displayName, "unlock name " + i);
			Assert.AreEqual(UnlockEffects[i], target.fixedUnlockCopy[i].effect, "unlock effect " + i);
		}
	}

	private static void AssertGlyphSafe(string text)
	{
		Assert.IsFalse(text.Contains("→"), "arrow glyph missing on card font: " + text);
		Assert.IsFalse(text.Contains("："), "fullwidth colon missing on card font: " + text);
		Assert.IsFalse(text.Contains("，"), "fullwidth comma missing on card font: " + text);
		Assert.IsFalse(text.Contains("【"), "fullwidth bracket missing on card font: " + text);
		Assert.IsFalse(text.Contains("】"), "fullwidth bracket missing on card font: " + text);
	}

	[Test]
	public void DefaultInstance_PrefillsAllCopy_GlyphSafe()
	{
		AssertDefaultCopy(cfg);
		foreach (var entry in cfg.roster)
		{
			AssertGlyphSafe(entry.displayName);
			AssertGlyphSafe(entry.effect);
		}
		foreach (var entry in cfg.fixedUnlockCopy)
		{
			AssertGlyphSafe(entry.displayName);
			AssertGlyphSafe(entry.effect);
		}
	}

	[Test]
	public void ShippedAsset_HasPrefilledCopy_AndMatchesLegacyFaceText()
	{
		var asset = AssetDatabase.LoadAssetAtPath<MetaConfigSO>(AssetPath);
		Assert.IsNotNull(asset, "shipped MetaConfig.asset loads");
		AssertDefaultCopy(asset);

		string[] expectedEffects =
		{
			"胜场经验 +" + (asset.xpPerTierBonus * 100f).ToString("0.#") + "%",
			"定向包概率 +" + (asset.directedPerTier * 100f).ToString("0.#") + "%",
			"起始生命 +" + asset.hpPerTier,
			"起始资金 +" + asset.fundsPerTier,
			"收入 +" + asset.incomePerTier,
			"每店免费重掷 " + asset.srerollPerTier + " 次"
		};
		for (int i = 0; i < RosterIds.Length; i++)
		{
			Assert.AreEqual(RosterNames[i], ShopSettleMode.MetaName(RosterIds[i], asset));
			Assert.AreEqual(expectedEffects[i], ShopSettleMode.MetaEffect(RosterIds[i], asset));
		}

		foreach (var def in MetaFixedUnlockCatalog.All)
		{
			string name, effect;
			ShopSettleMode.ResolveFixedUnlockCopy(asset, def, out name, out effect);
			int lv = MetaCardDisplayName.FixedUnlockLvOrdinal(def);
			string expectedName = lv > 0 ? def.DisplayName + " LV" + lv : def.DisplayName;
			Assert.AreEqual(expectedName, name, "display name matches catalog default for " + def.Id);
			string expectedEffect = def.Id == MetaFixedUnlockCatalog.XpGainId
				? "胜场经验 +" + (asset.xpPerTierBonus * 100f).ToString("0.#") + "%"
				: def.Effect;
			Assert.AreEqual(expectedEffect, effect, "effect matches default for " + def.Id);
		}
	}

	[Test]
	public void MetaName_UsesCustomName_AndFallsBackWhenBlankOrNullConfig()
	{
		cfg.roster[0].displayName = "自定义经验";
		Assert.AreEqual("自定义经验", ShopSettleMode.MetaName("xp", cfg));

		cfg.roster[0].displayName = "";
		Assert.AreEqual("更加老练", ShopSettleMode.MetaName("xp", cfg));
		cfg.roster[0].displayName = null;
		Assert.AreEqual("更加老练", ShopSettleMode.MetaName("xp", cfg));
		Assert.AreEqual("更加老练", ShopSettleMode.MetaName("xp", null));
		Assert.AreEqual("mystery", ShopSettleMode.MetaName("mystery", cfg));
	}

	[Test]
	public void MetaEffect_FormatsPlaceholderFromLiveNumbers()
	{
		cfg.xpPerTierBonus = 0.25f;
		cfg.directedPerTier = 0.125f;
		cfg.hpPerTier = 5;
		cfg.fundsPerTier = 9;
		cfg.incomePerTier = 4;

		Assert.AreEqual("XP+25%", FormatRoster("xp", "XP+{0}%"));
		Assert.AreEqual("12.5%定向", FormatRoster("dir", "{0}%定向"));
		Assert.AreEqual("HP 5 / 5", FormatRoster("hp", "HP {0} / {0}"));
		Assert.AreEqual("金币+9", FormatRoster("funds", "金币+{0}"));
		Assert.AreEqual("支付+4", FormatRoster("income", "支付+{0}"));
		Assert.AreEqual("文案里没有占位符", FormatRoster("income", "文案里没有占位符"));
		cfg.srerollPerTier = 4;
		Assert.AreEqual("每店免费重掷 4 次", FormatRoster("sreroll", "每店免费重掷 {0} 次"));
		Assert.AreEqual("重掷 +4", FormatRoster("sreroll", "重掷 +{0}"));
		Assert.AreEqual("<b>25</b> {1} {", FormatRoster("xp", "<b>{0}</b> {1} {"), "non-{0} braces never throw FormatException");
	}

	private string FormatRoster(string id, string template)
	{
		for (int i = 0; i < cfg.roster.Length; i++)
			if (cfg.roster[i].id == id) cfg.roster[i].effect = template;
		return ShopSettleMode.MetaEffect(id, cfg);
	}

	[Test]
	public void MetaEffect_EmptyOrNullTemplateFallsBackToLegacySwitch()
	{
		cfg.xpPerTierBonus = 0.75f;
		cfg.hpPerTier = 6;
		cfg.roster[0].effect = "";
		Assert.AreEqual("胜场经验 +75%", ShopSettleMode.MetaEffect("xp", cfg));
		cfg.roster[0].effect = null;
		Assert.AreEqual("胜场经验 +75%", ShopSettleMode.MetaEffect("xp", cfg));

		cfg.roster[2].effect = "";
		Assert.AreEqual("起始生命 +6", ShopSettleMode.MetaEffect("hp", cfg));
		Assert.AreEqual("", ShopSettleMode.MetaEffect("xp", null));

		// Instance methods must forward the instance's _cfg to the static seam.
		var go = new GameObject("MetaCopyConfigTestsShopSettle");
		try
		{
			var mode = go.AddComponent<ShopSettleMode>();
			typeof(ShopSettleMode).GetField("_cfg", BindingFlags.Instance | BindingFlags.NonPublic)
				.SetValue(mode, cfg);
			Assert.AreEqual("胜场经验 +75%", mode.MetaEffect("xp"));
			Assert.AreEqual("永久增强", mode.MetaName("hp"));
			cfg.roster[0].displayName = "实例名称";
			Assert.AreEqual("实例名称", mode.MetaName("xp"));
		}
		finally
		{
			Object.DestroyImmediate(go);
		}
	}

	[Test]
	public void FixedUnlockCopy_CustomOverrides_Win_AndEmptyFallsBack()
	{
		var slots = MetaFixedUnlockCatalog.Resolve(MetaFixedUnlockCatalog.SlotG4Id);
		string name, effect;

		cfg.fixedUnlockCopy[2].displayName = "扩充格位";
		cfg.fixedUnlockCopy[2].effect = "多拿 {0} 格 · {0}";
		cfg.xpPerTierBonus = 0.8f;
		ShopSettleMode.ResolveFixedUnlockCopy(cfg, slots, out name, out effect);
		Assert.AreEqual("扩充格位 LV1", name,
			"a custom name replaces only the base part; the rung suffix always stays");
		Assert.AreEqual("多拿 80 格 · 80", effect);

		cfg.fixedUnlockCopy[2].displayName = "";
		cfg.fixedUnlockCopy[2].effect = "不含占位符的描述";
		ShopSettleMode.ResolveFixedUnlockCopy(cfg, slots, out name, out effect);
		Assert.AreEqual(slots.DisplayName + " LV" + MetaCardDisplayName.FixedUnlockLvOrdinal(slots), name);
		Assert.AreEqual("不含占位符的描述", effect);

		cfg.fixedUnlockCopy[2].effect = "";
		ShopSettleMode.ResolveFixedUnlockCopy(cfg, slots, out name, out effect);
		Assert.AreEqual(slots.Effect, effect);

		cfg.fixedUnlockCopy = null;
		ShopSettleMode.ResolveFixedUnlockCopy(cfg, slots, out name, out effect);
		Assert.AreEqual(slots.DisplayName + " LV" + MetaCardDisplayName.FixedUnlockLvOrdinal(slots), name);
		Assert.AreEqual(slots.Effect, effect);
	}

	[Test]
	public void XpGainUnlock_UsesUnifiedPlaceholder_NotHardcodedBranch()
	{
		var xpDef = MetaFixedUnlockCatalog.Resolve(MetaFixedUnlockCatalog.XpGainId);
		cfg.xpPerTierBonus = 1.25f;

		string name, effect;
		ShopSettleMode.ResolveFixedUnlockCopy(cfg, xpDef, out name, out effect);
		Assert.AreEqual("老练", name);
		Assert.AreEqual("胜场经验 +125%", effect, "prefilled template formats {0} from live xpPerTierBonus");

		for (int i = 0; i < cfg.fixedUnlockCopy.Length; i++)
			if (cfg.fixedUnlockCopy[i].id == MetaFixedUnlockCatalog.XpGainId)
				cfg.fixedUnlockCopy[i].effect = "经验加成:{0}点";
		ShopSettleMode.ResolveFixedUnlockCopy(cfg, xpDef, out name, out effect);
		Assert.AreEqual("经验加成:125点", effect);

		// Empty template falls back to legacy default logic (live number with cfg, catalog text without).
		for (int i = 0; i < cfg.fixedUnlockCopy.Length; i++)
			if (cfg.fixedUnlockCopy[i].id == MetaFixedUnlockCatalog.XpGainId)
				cfg.fixedUnlockCopy[i].effect = "";
		ShopSettleMode.ResolveFixedUnlockCopy(cfg, xpDef, out name, out effect);
		Assert.AreEqual("胜场经验 +125%", effect);
		ShopSettleMode.ResolveFixedUnlockCopy(null, xpDef, out name, out effect);
		Assert.AreEqual(xpDef.DisplayName, name);
		Assert.AreEqual("胜场经验 +50%", effect);
	}

	[Test]
	public void TryGetCopyAndResetCopyToDefaults_PreserveCapsAndNumbers()
	{
		string name, effect;
		Assert.IsTrue(cfg.TryGetFixedUnlockCopy(MetaFixedUnlockCatalog.RowWidthId, out name, out effect));
		Assert.AreEqual("抉择", name);
		Assert.IsFalse(cfg.TryGetFixedUnlockCopy("nope", out name, out effect));
		Assert.IsNull(name);
		Assert.IsFalse(cfg.TryGetRosterCopy("nope", out name, out effect));

		cfg.roster[0].cap = 9;
		cfg.roster[0].displayName = "脏数据";
		cfg.roster[1].effect = "";
		cfg.fixedUnlockCopy[0].effect = "改了";
		cfg.hpPerTier = 11;
		cfg.ResetCopyToDefaults();

		AssertDefaultCopy(cfg);
		Assert.AreEqual(9, cfg.roster[0].cap, "Reset Copy must not reset tunable cap values");
		Assert.AreEqual(11, cfg.hpPerTier, "Reset Copy must not touch numeric tuning");
	}
}
