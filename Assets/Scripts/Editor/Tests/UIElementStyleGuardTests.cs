using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;

/// <summary>
/// EditMode guard for the UI element style drift pilot: Chip resolved live usage-point tiers in
/// ShopHudPage.prefab and WorldButton (Tpl_WorldButton). Reads production prefabs and the committed
/// baseline; injected-drift tests mutate in-memory instances only.
/// </summary>
public class UIElementStyleGuardTests
{
	private const string ChipLivePagePath = UIElementStyleRegistry.ChipLivePagePath;
	private const string ChipIncomePath = "Assets/Prefabs/ShopHud/ChipIncome.prefab";
	private const string ChipMoneyPath = "Assets/Prefabs/ShopHud/ChipMoney.prefab";
	private const string RerollButtonPath = "Assets/Prefabs/ShopHud/RerollButton.prefab";
	private const string ShopHudPageV2Path = "Assets/Prefabs/ShopHud/ShopHudPageV2.prefab";

	private UIElementStyleRegistry.GuardReport _report;
	private UIElementStyleRegistry.StyleBaselineDocument _baseline;

	[OneTimeSetUp]
	public void OneTimeSetUp()
	{
		_report = UIElementStyleRegistry.EvaluateRepository();
		_baseline = UIElementStyleRegistry.LoadBaseline();
	}

	[Test]
	public void RepositoryState_MatchesBaseline_AndHardFailRulesAreClean()
	{
		Assert.IsNotNull(_baseline, "Missing baseline JSON: " + UIElementStyleRegistry.BaselinePathOnDisk);
		List<string> errors = UIElementStyleRegistry.ValidateAgainstBaseline(_report, _baseline);
		Assert.IsEmpty(errors, "UI element style guard failed:\n" + string.Join("\n", errors));
	}

	[Test]
	public void VariantDiscovery_IsNonEmpty_AndCoversManifestLists()
	{
		Assert.IsNotNull(_report, "Repository evaluation must run.");
		Assert.Greater(_report.TotalVariantCount, 0, "Variant discovery must never be empty (false-green guard).");

		foreach (UIElementStyleRegistry.ElementClassDefinition definition in UIElementStyleRegistry.Manifest)
		{
			UIElementStyleRegistry.ElementClassResult classResult = _report.Classes.FirstOrDefault(c => c.Definition.elementClass == definition.elementClass);
			Assert.IsNotNull(classResult, "Missing evaluation result for " + definition.elementClass);
			Assert.Greater(classResult.DiscoveredVariantCount, 0, definition.elementClass + " variant discovery returned zero prefabs.");
			Assert.AreEqual(definition.knownVariants.Length, classResult.DiscoveredVariantCount, definition.elementClass + " discovered variant count must equal the manifest known variant list. Update UIElementStyleRegistry.Manifest.knownVariants when adding or removing a variant.");
			Assert.IsEmpty(classResult.KnownVariantsMissing, definition.elementClass + " missing known variants: " + string.Join(", ", classResult.KnownVariantsMissing));
			CollectionAssert.IsSubsetOf(definition.knownVariants, classResult.VariantPaths);
		}

		UIElementStyleRegistry.ElementClassResult chip = _report.Classes.First(c => c.Definition.elementClass == UIElementStyleRegistry.ChipClass);
		Assert.AreEqual(9, chip.DiscoveredVariantCount, "Chip discovery must cover all 9 ShopHud Chip* variants (Tpl_Chip base excluded).");
		UIElementStyleRegistry.ElementClassResult worldButton = _report.Classes.First(c => c.Definition.elementClass == UIElementStyleRegistry.WorldButtonClass);
		Assert.AreEqual(5, worldButton.DiscoveredVariantCount, "WorldButton discovery must cover Reroll/Price/Exit/Options/Select variants.");
		CollectionAssert.Contains(worldButton.VariantPaths, "Assets/Prefabs/ShopHud/RerollButton.prefab");
		CollectionAssert.Contains(worldButton.VariantPaths, "Assets/Prefabs/ShopHud/PriceButton.prefab");
		CollectionAssert.Contains(worldButton.VariantPaths, "Assets/Prefabs/ShopHud/ExitButton.prefab");
		CollectionAssert.Contains(worldButton.VariantPaths, "Assets/Prefabs/ShopHud/OptionsButton.prefab");
		CollectionAssert.Contains(worldButton.VariantPaths, "Assets/Prefabs/ShopHud/SelectButton.prefab");
	}

	[Test]
	public void HardFailRules_HaveNoRepositoryViolations()
	{
		List<UIElementStyleRegistry.StyleViolation> hardFailures = _report.Violations.Where(v => v.HardFail).ToList();
		Assert.IsEmpty(hardFailures, "Hard-fail violations cannot be baselined:\n" + string.Join("\n", hardFailures.Select(DescribeViolation)));
	}

	[Test]
	public void Baseline_ContainsNoHardFailRuleEntries()
	{
		Assert.IsNotNull(_baseline);
		foreach (UIElementStyleRegistry.StyleBaselineEntry entry in _baseline.entries)
		{
			Assert.IsFalse(UIElementStyleRegistry.IsHardFailRule(entry.ruleId), "Hard-fail rule '" + entry.ruleId + "' must not appear in the baseline: " + entry.assetPath + " " + entry.propertyPath);
		}
	}

	[Test]
	public void Baseline_ContainsExactlyThreeChipTierDebts_AndNoChipBaseRule()
	{
		Assert.IsNotNull(_baseline);
		Assert.AreEqual(12, _baseline.entries.Length, "Baseline must contain 8 retained palette literal entries, 3 Chip tier migration debts, and 1 WorldButton entry.");
		List<UIElementStyleRegistry.StyleBaselineEntry> chipTierEntries = _baseline.entries.Where(e => e.elementClass == UIElementStyleRegistry.ChipClass && e.ruleId == UIElementStyleRegistry.RuleUsagePointTierStyle).ToList();
		CollectionAssert.AreEquivalent(
			new[] { "ChipRarityUncommon/Label|m_SizeDelta", "ChipRarityRare/Label|m_SizeDelta", "ChipTotal/Label|m_AnchoredPosition.y" },
			chipTierEntries.Select(e => e.targetPath + "|" + e.propertyPath).ToArray());
		Assert.IsTrue(chipTierEntries.All(e => e.assetPath == ChipLivePagePath), "Chip tier debts belong to the live ShopHudPage usage points, never to variant body prefabs.");
		Assert.IsFalse(_baseline.entries.Any(e => e.elementClass == UIElementStyleRegistry.ChipClass && e.ruleId == UIElementStyleRegistry.RuleProtectedStyleEqualsBase), "Old Chip base-style baseline entries must be removed.");
		Assert.IsTrue(_baseline.entries.Any(e => e.elementClass == UIElementStyleRegistry.WorldButtonClass && e.ruleId == UIElementStyleRegistry.RuleProtectedStyleEqualsBase), "WorldButton's existing ProtectedStyleEqualsBase baseline must remain untouched.");
		Assert.AreEqual(8, _baseline.entries.Count(e => e.elementClass == UIElementStyleRegistry.ChipClass && e.ruleId == UIElementStyleRegistry.RuleNoLiteralPaletteOverride), "Existing palette literal cleanup baselines must be retained.");
	}

	[Test]
	public void LivePage_ResolvesSevenInstances_AcrossFourDeclaredTiers()
	{
		GameObject pageAsset = AssetDatabase.LoadAssetAtPath<GameObject>(ChipLivePagePath);
		Assert.IsNotNull(pageAsset, "Live page prefab must load.");
		HudChip[] chips = pageAsset.GetComponentsInChildren<HudChip>(true);
		Assert.AreEqual(7, chips.Length, "ShopHudPage.prefab must contain exactly 7 live HudChip instances.");
		string[] names = chips.Select(c => c.gameObject.name).OrderBy(n => n, System.StringComparer.Ordinal).ToArray();
		CollectionAssert.AreEquivalent(
			new[] { "ChipIncome", "ChipMoney", "ChipRarityCommon", "ChipRarityRare", "ChipRarityUncommon", "ChipTotal", "ChipWinsV2" },
			names);
		foreach (HudChip chip in chips)
		{
			string tier = UIElementStyleRegistry.GetDeclaredChipTier(chip.gameObject.name);
			Assert.IsNotNull(tier, "Every live chip must have an explicit usage-point tier declaration: " + chip.gameObject.name);
			Assert.IsNotNull(UIElementStyleRegistry.GetChipTierSpec(tier), "Declared tier must have a spec: " + tier);
		}
		Assert.AreEqual(3, chips.Count(c => UIElementStyleRegistry.GetDeclaredChipTier(c.gameObject.name) == UIElementStyleRegistry.ChipTierRarity), "Rarity live group must stay 1/2/3.");
		Assert.AreEqual(1, chips.Count(c => UIElementStyleRegistry.GetDeclaredChipTier(c.gameObject.name) == UIElementStyleRegistry.ChipTierMoney), "Money must remain its own tier.");
		Assert.AreEqual(1, chips.Count(c => UIElementStyleRegistry.GetDeclaredChipTier(c.gameObject.name) == UIElementStyleRegistry.ChipTierWins), "Wins must remain its own tier.");
		Assert.AreEqual(2, chips.Count(c => UIElementStyleRegistry.GetDeclaredChipTier(c.gameObject.name) == UIElementStyleRegistry.ChipTierWideStat), "WideStat live group must stay 6/7.");

		HudChip money = FindLiveChip(pageAsset, "ChipMoney");
		Assert.IsNotNull(money);
		TMP_Text moneyLabel = money.transform.Find("Label").GetComponent<TMP_Text>();
		var moneySerialized = new SerializedObject(moneyLabel);
		AssertFloat(10f, moneySerialized.FindProperty("m_fontSize").floatValue, "ChipMoney resolved fontSize");
		AssertFloat(0f, moneySerialized.FindProperty("m_lineSpacing").floatValue, "ChipMoney resolved lineSpacing");
		AssertFloat(0f, moneySerialized.FindProperty("m_characterSpacing").floatValue, "ChipMoney resolved characterSpacing");
		Assert.AreEqual(2, moneySerialized.FindProperty("m_HorizontalAlignment").intValue, "Resolved alignment must be Center.");
		Assert.AreEqual(512, moneySerialized.FindProperty("m_VerticalAlignment").intValue, "Resolved vertical alignment must be Middle.");
		Assert.That(AssetDatabase.GetAssetPath(moneySerialized.FindProperty("m_fontAsset").objectReferenceValue), Does.Contain("RobotoCondensed-Bold SDF"));

		HudChip rare = FindLiveChip(pageAsset, "ChipRarityRare");
		Assert.IsNotNull(rare);
		RectTransform rareLabel = (RectTransform)rare.transform.Find("Label");
		AssertVector2(new Vector2(1.49f, 0.75f), rareLabel.sizeDelta, "ChipRarityRare resolved Label sizeDelta");
		AssertVector2(new Vector2(1f, 1f), new Vector2(rareLabel.localScale.x, rareLabel.localScale.y), "ChipRarityRare resolved Label localScale");
		AssertVector2(new Vector2(0.8f, 0.8f), new Vector2(rare.transform.Find("Panel").localScale.x, rare.transform.Find("Panel").localScale.y), "ChipRarityRare resolved Panel localScale");

		HudChip wins = FindLiveChip(pageAsset, "ChipWinsV2");
		Assert.IsNotNull(wins);
		RectTransform winsLabel = (RectTransform)wins.transform.Find("Label");
		AssertVector2(new Vector2(0.7f, 0.5f), winsLabel.sizeDelta, "ChipWinsV2 resolved Label sizeDelta");
		AssertFloat(0.02f, winsLabel.anchoredPosition.y, "ChipWinsV2 resolved anchoredPosition.y");
		SpriteRenderer winsPanel = wins.transform.Find("Panel").GetComponent<SpriteRenderer>();
		var winsPanelSerialized = new SerializedObject(winsPanel);
		AssertVector2(new Vector2(0.85f, 1.5f), winsPanelSerialized.FindProperty("m_Size").vector2Value, "ChipWinsV2 resolved Panel size");
		Assert.That(AssetDatabase.GetAssetPath(winsPanelSerialized.FindProperty("m_Sprite").objectReferenceValue), Does.Contain("RoundedCorner.png"));
		Assert.AreEqual(1, winsPanelSerialized.FindProperty("m_DrawMode").intValue, "Panel must be 9-sliced.");

		HudChip total = FindLiveChip(pageAsset, "ChipTotal");
		HudChip income = FindLiveChip(pageAsset, "ChipIncome");
		Assert.IsNotNull(total);
		Assert.IsNotNull(income);
		TMP_Text totalLabel = total.transform.Find("Label").GetComponent<TMP_Text>();
		TMP_Text incomeLabel = income.transform.Find("Label").GetComponent<TMP_Text>();
		AssertFloat(0f, new SerializedObject(totalLabel).FindProperty("m_lineSpacing").floatValue, "ChipTotal resolved lineSpacing");
		AssertFloat(0.02f, ((RectTransform)total.transform.Find("Label")).anchoredPosition.y, "ChipTotal resolved anchoredPosition.y");
		AssertFloat(0f, ((RectTransform)income.transform.Find("Label")).anchoredPosition.y, "ChipIncome resolved anchoredPosition.y");
		AssertFloat(-50f, new SerializedObject(FindLiveChip(pageAsset, "ChipRarityCommon").transform.Find("Label").GetComponent<TMP_Text>()).FindProperty("m_lineSpacing").floatValue, "ChipRarityCommon resolved lineSpacing");
	}

	[Test]
	public void AllLiveChips_PassDeclaredTierValidation_WithOnlyAcceptedDebts()
	{
		GameObject page = InstantiateLivePage();
		try
		{
			foreach (HudChip chip in page.GetComponentsInChildren<HudChip>(true))
			{
				string name = chip.gameObject.name;
				string tier = UIElementStyleRegistry.GetDeclaredChipTier(name);
				UIElementStyleRegistry.GuardReport report = UIElementStyleRegistry.EvaluateInstance(UIElementStyleRegistry.ChipClass, chip.gameObject, ChipLivePagePath);
				Assert.IsFalse(report.Violations.Any(v => v.HardFail), name + " must not raise hard failures: " + string.Join("\n", report.Violations.Where(v => v.HardFail).Select(DescribeViolation)));
				List<UIElementStyleRegistry.StyleViolation> tierViolations = report.Violations.Where(v => v.RuleId == UIElementStyleRegistry.RuleUsagePointTierStyle).ToList();
				if (name == "ChipRarityCommon" || tier == UIElementStyleRegistry.ChipTierMoney || name == "ChipWinsV2" || name == "ChipIncome")
				{
					Assert.IsEmpty(tierViolations, name + " must match its declared tier without debt: " + string.Join("\n", tierViolations.Select(DescribeViolation)));
				}
				else if (name == "ChipRarityUncommon" || name == "ChipRarityRare")
				{
					Assert.AreEqual(1, tierViolations.Count, name + " has exactly one accepted Rarity rectSize debt.");
					Assert.AreEqual("m_SizeDelta", tierViolations[0].PropertyPath);
				}
				else if (name == "ChipTotal")
				{
					Assert.AreEqual(1, tierViolations.Count, "ChipTotal has exactly one accepted WideStat anchoredPosition.y debt.");
					Assert.AreEqual("m_AnchoredPosition.y", tierViolations[0].PropertyPath);
				}
				else
				{
					Assert.Fail("Unexpected live chip instance: " + name);
				}
			}
		}
		finally
		{
			Object.DestroyImmediate(page);
		}
	}

	[Test]
	public void CrossTierDifferences_AreAllowed_ForDeclaredTierMatches()
	{
		Assert.IsNotNull(UIElementStyleRegistry.GetChipTierSpec(UIElementStyleRegistry.ChipTierRarity));
		Assert.IsNotNull(UIElementStyleRegistry.GetChipTierSpec(UIElementStyleRegistry.ChipTierMoney));
		Assert.IsNotNull(UIElementStyleRegistry.GetChipTierSpec(UIElementStyleRegistry.ChipTierWins));
		Assert.IsNotNull(UIElementStyleRegistry.GetChipTierSpec(UIElementStyleRegistry.ChipTierWideStat));
		Assert.AreNotEqual(UIElementStyleRegistry.GetChipTierSpec(UIElementStyleRegistry.ChipTierRarity).fontSize, UIElementStyleRegistry.GetChipTierSpec(UIElementStyleRegistry.ChipTierMoney).fontSize, "Money font size must remain distinct from Rarity.");
		Assert.AreNotEqual(UIElementStyleRegistry.GetChipTierSpec(UIElementStyleRegistry.ChipTierWideStat).lineSpacing, UIElementStyleRegistry.GetChipTierSpec(UIElementStyleRegistry.ChipTierRarity).lineSpacing, "WideStat line spacing must remain distinct from Rarity.");
		Assert.AreNotEqual(UIElementStyleRegistry.GetChipTierSpec(UIElementStyleRegistry.ChipTierWideStat).panelSizeX, UIElementStyleRegistry.GetChipTierSpec(UIElementStyleRegistry.ChipTierWins).panelSizeX, "WideStat panel width must remain distinct from Wins.");

		GameObject page = InstantiateLivePage();
		try
		{
			UIElementStyleRegistry.GuardReport money = UIElementStyleRegistry.EvaluateInstance(UIElementStyleRegistry.ChipClass, FindLiveChip(page, "ChipMoney").gameObject, ChipLivePagePath);
			UIElementStyleRegistry.GuardReport wins = UIElementStyleRegistry.EvaluateInstance(UIElementStyleRegistry.ChipClass, FindLiveChip(page, "ChipWinsV2").gameObject, ChipLivePagePath);
			UIElementStyleRegistry.GuardReport rare = UIElementStyleRegistry.EvaluateInstance(UIElementStyleRegistry.ChipClass, FindLiveChip(page, "ChipRarityCommon").gameObject, ChipLivePagePath);
			UIElementStyleRegistry.GuardReport income = UIElementStyleRegistry.EvaluateInstance(UIElementStyleRegistry.ChipClass, FindLiveChip(page, "ChipIncome").gameObject, ChipLivePagePath);
			Assert.IsEmpty(money.Violations, "Money tier differences are legal, not drift.");
			Assert.IsEmpty(wins.Violations, "Wins tier differences are legal, not drift.");
			Assert.IsEmpty(rare.Violations, "Rarity canonical instance has no debt.");
			Assert.IsEmpty(income.Violations, "WideStat canonical instance has no debt.");
		}
		finally
		{
			Object.DestroyImmediate(page);
		}
	}

	[Test]
	public void SameTierDrift_IsReported_ForFontAlignmentLabelAndPanelFields()
	{
		Assert.IsNotNull(_baseline);
		GameObject page = InstantiateLivePage();
		try
		{
			HudChip chip = FindLiveChip(page, "ChipIncome");
			Assert.IsNotNull(chip);
			TMP_Text label = chip.transform.Find("Label").GetComponent<TMP_Text>();
			Assert.IsNotNull(label);
			var labelSerialized = new SerializedObject(label);
			labelSerialized.FindProperty("m_fontSize").floatValue = 6.5f;
			labelSerialized.FindProperty("m_characterSpacing").floatValue = 5f;
			labelSerialized.FindProperty("m_HorizontalAlignment").intValue = 1;
			labelSerialized.ApplyModifiedPropertiesWithoutUndo();

			RectTransform labelRect = (RectTransform)chip.transform.Find("Label");
			labelRect.localScale = new Vector3(0.9f, 1f, 1f);

			SpriteRenderer panel = chip.transform.Find("Panel").GetComponent<SpriteRenderer>();
			Assert.IsNotNull(panel);
			var panelSerialized = new SerializedObject(panel);
			panelSerialized.FindProperty("m_Size").vector2Value = new Vector2(2.5f, 1.5f);
			panelSerialized.FindProperty("m_Color").colorValue = new Color(0.5f, 0.25f, 0.125f, 0.75f);
			panelSerialized.ApplyModifiedPropertiesWithoutUndo();

			UIElementStyleRegistry.GuardReport report = UIElementStyleRegistry.EvaluateInstance(UIElementStyleRegistry.ChipClass, chip.gameObject, ChipLivePagePath);
			List<UIElementStyleRegistry.StyleViolation> violations = report.Violations.Where(v => v.RuleId == UIElementStyleRegistry.RuleUsagePointTierStyle).ToList();
			Assert.IsTrue(violations.Any(v => v.TargetPath == "ChipIncome/Label" && v.PropertyPath == "m_fontSize" && v.Observed == "6.5" && v.Expected == "5"), "Same-tier fontSize drift must be reported.");
			Assert.IsTrue(violations.Any(v => v.TargetPath == "ChipIncome/Label" && v.PropertyPath == "m_characterSpacing" && v.Observed == "5" && v.Expected == "0"), "Same-tier characterSpacing drift must be reported.");
			Assert.IsTrue(violations.Any(v => v.TargetPath == "ChipIncome/Label" && v.PropertyPath == "m_HorizontalAlignment" && v.Observed == "1 (Left)" && v.Expected == "2 (Center)"), "Same-tier alignment drift must be reported.");
			Assert.IsTrue(violations.Any(v => v.TargetPath == "ChipIncome/Label" && v.PropertyPath == "m_LocalScale" && v.Observed == "(0.9, 1)" && v.Expected == "(1, 1)"), "Same-tier Label localScale drift must be reported.");
			Assert.IsTrue(violations.Any(v => v.TargetPath == "ChipIncome/Panel" && v.PropertyPath == "m_Size" && v.Observed == "(2.5, 1.5)" && v.Expected == "(2.1, 1.5)"), "Same-tier Panel size drift must be reported.");
			Assert.IsTrue(violations.Any(v => v.TargetPath == "ChipIncome/Panel" && v.PropertyPath == "m_Color"), "Same-tier Panel color drift must be reported.");

			List<string> errors = UIElementStyleRegistry.ValidateAgainstBaseline(report, _baseline, ChipLivePagePath);
			string message = string.Join("\n", errors);
			Assert.That(message, Does.Contain("[NewViolation]").And.Contain("ChipIncome/Label.m_fontSize").And.Contain("observed=6.5").And.Contain("expected=5"));
		}
		finally
		{
			Object.DestroyImmediate(page);
		}
	}

	[Test]
	public void UnclassifiedLiveChip_IsHardFail()
	{
		GameObject page = InstantiateLivePage();
		try
		{
			HudChip chip = FindLiveChip(page, "ChipMoney");
			Assert.IsNotNull(chip);
			chip.gameObject.name = "ChipMystery";
			UIElementStyleRegistry.GuardReport report = UIElementStyleRegistry.EvaluateInstance(UIElementStyleRegistry.ChipClass, chip.gameObject, ChipLivePagePath);
			UIElementStyleRegistry.StyleViolation violation = report.Violations.FirstOrDefault(v => v.RuleId == UIElementStyleRegistry.RuleUsagePointTierDeclared);
			Assert.IsNotNull(violation, "An undeclared live chip instance must be rejected.");
			Assert.IsTrue(violation.HardFail, "Undeclared live chip must be a hard failure.");
			Assert.AreEqual("<undeclared>", violation.Observed);
			List<string> errors = UIElementStyleRegistry.ValidateAgainstBaseline(report, _baseline, ChipLivePagePath);
			string message = string.Join("\n", errors);
			Assert.That(message, Does.Contain("[HardFail]").And.Contain(UIElementStyleRegistry.RuleUsagePointTierDeclared));
		}
		finally
		{
			Object.DestroyImmediate(page);
		}
	}

	[Test]
	public void WrongDeclaredTier_IsReported()
	{
		Assert.IsNotNull(_baseline);
		GameObject page = InstantiateLivePage();
		try
		{
			HudChip chip = FindLiveChip(page, "ChipMoney");
			Assert.IsNotNull(chip);
			UIElementStyleRegistry.GuardReport clean = UIElementStyleRegistry.EvaluateChipUsagePoint(chip.gameObject, UIElementStyleRegistry.ChipTierMoney, ChipLivePagePath);
			Assert.IsEmpty(clean.Violations, "ChipMoney must pass when declared as Money.");

			UIElementStyleRegistry.GuardReport wrong = UIElementStyleRegistry.EvaluateChipUsagePoint(chip.gameObject, UIElementStyleRegistry.ChipTierRarity, ChipLivePagePath);
			List<UIElementStyleRegistry.StyleViolation> violations = wrong.Violations.Where(v => v.RuleId == UIElementStyleRegistry.RuleUsagePointTierStyle).ToList();
			Assert.IsTrue(violations.Any(v => v.TargetPath == "ChipMoney/Label" && v.PropertyPath == "m_fontSize" && v.Observed == "10" && v.Expected == "5"), "Reassigning ChipMoney to Rarity must report the fontSize mismatch.");
			Assert.IsTrue(violations.Any(v => v.TargetPath == "ChipMoney/Panel" && v.PropertyPath == "m_Size" && v.Observed == "(2.3, 1.5)" && v.Expected == "(2, 1.5)"), "Reassigning ChipMoney to Rarity must report the Panel size mismatch.");
			List<string> errors = UIElementStyleRegistry.ValidateAgainstBaseline(wrong, _baseline, ChipLivePagePath);
			string message = string.Join("\n", errors);
			Assert.That(message, Does.Contain("[NewViolation]").And.Contain("ChipMoney/Label.m_fontSize"));
		}
		finally
		{
			Object.DestroyImmediate(page);
		}
	}

	[Test]
	public void PrefabBodyDefaults_DifferFromLivePage_ButDoNotCauseGuardViolations()
	{
		GameObject incomePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(ChipIncomePath);
		Assert.IsNotNull(incomePrefab);
		TMP_Text bodyLabel = incomePrefab.transform.Find("Label").GetComponent<TMP_Text>();
		Assert.IsNotNull(bodyLabel);
		float bodyFontSize = new SerializedObject(bodyLabel).FindProperty("m_fontSize").floatValue;
		AssertFloat(3.19f, bodyFontSize, "ChipIncome variant body default fontSize");

		GameObject page = InstantiateLivePage();
		try
		{
			HudChip liveIncome = FindLiveChip(page, "ChipIncome");
			Assert.IsNotNull(liveIncome);
			TMP_Text liveLabel = liveIncome.transform.Find("Label").GetComponent<TMP_Text>();
			float liveFontSize = new SerializedObject(liveLabel).FindProperty("m_fontSize").floatValue;
			AssertFloat(5f, liveFontSize, "ChipIncome live resolved fontSize");
			Assert.AreNotEqual(bodyFontSize, liveFontSize, "Variant body defaults intentionally differ from the live page override.");

			Assert.IsFalse(_report.Violations.Any(v => v.ElementClass == UIElementStyleRegistry.ChipClass && v.RuleId == UIElementStyleRegistry.RuleProtectedStyleEqualsBase), "Chip variant bodies must no longer be compared to Tpl_Chip.");
			Assert.IsFalse(_report.Violations.Any(v => v.RuleId == UIElementStyleRegistry.RuleUsagePointTierStyle && v.AssetPath != ChipLivePagePath), "Tier style violations must only target live usage points in ShopHudPage.prefab.");
			Assert.IsEmpty(UIElementStyleRegistry.ValidateAgainstBaseline(_report, _baseline), "Repository evaluation must stay green despite body/live default differences.");

			UIElementStyleRegistry.GuardReport liveReport = UIElementStyleRegistry.EvaluateInstance(UIElementStyleRegistry.ChipClass, liveIncome.gameObject, ChipLivePagePath);
			Assert.IsEmpty(liveReport.Violations, "Live ChipIncome resolves to its WideStat tier and passes.");
		}
		finally
		{
			Object.DestroyImmediate(page);
		}
	}

	[Test]
	public void LegacyV2Chips_AreExcludedFromLiveTierCoverage()
	{
		Assert.IsNotNull(_report);
		Assert.IsFalse(UIElementStyleRegistry.ChipUsagePoints.Any(u => u.instanceName == "ChipHearts" || u.instanceName == "ChipWins"), "Legacy ChipHearts/ChipWins must not be declared live usage points.");
		GameObject v2 = AssetDatabase.LoadAssetAtPath<GameObject>(ShopHudPageV2Path);
		Assert.IsNotNull(v2, "Legacy ShopHudPageV2.prefab must remain loadable for this exclusion check.");
		HudChip[] v2Chips = v2.GetComponentsInChildren<HudChip>(true);
		Assert.IsTrue(v2Chips.Any(c => c.gameObject.name == "ChipHearts"), "Legacy V2 page is expected to reference ChipHearts.");
		Assert.IsTrue(v2Chips.Any(c => c.gameObject.name == "ChipWins"), "Legacy V2 page is expected to reference ChipWins.");

		GameObject page = AssetDatabase.LoadAssetAtPath<GameObject>(ChipLivePagePath);
		Assert.IsNotNull(page);
		HudChip[] liveChips = page.GetComponentsInChildren<HudChip>(true);
		Assert.IsFalse(liveChips.Any(c => c.gameObject.name == "ChipHearts" || c.gameObject.name == "ChipWins"), "Legacy chips must not appear in live ShopHudPage.prefab.");
		Assert.IsFalse(_report.Violations.Any(v => v.AssetPath.EndsWith("ShopHudPageV2.prefab", System.StringComparison.Ordinal) || v.TargetPath.Contains("ChipHearts") || v.TargetPath.Contains("ChipWins")), "Legacy V2 page references must be outside live tier coverage.");
	}

	[Test]
	public void BaselineValidation_FlagsStaleChipDebt_AndHardFailEntries()
	{
		Assert.IsNotNull(_baseline);
		List<UIElementStyleRegistry.StyleBaselineEntry> entries = _baseline.entries.Where(e => e.assetPath == ChipLivePagePath).ToList();
		entries.Add(new UIElementStyleRegistry.StyleBaselineEntry
		{
			elementClass = UIElementStyleRegistry.ChipClass,
			assetPath = ChipLivePagePath,
			ruleId = UIElementStyleRegistry.RuleUsagePointTierStyle,
			targetPath = "ChipGone/Label",
			propertyPath = "m_fontSize",
			observed = "9",
			expected = "5"
		});
		entries.Add(new UIElementStyleRegistry.StyleBaselineEntry
		{
			elementClass = UIElementStyleRegistry.ChipClass,
			assetPath = ChipLivePagePath,
			ruleId = UIElementStyleRegistry.RuleVariantOfBase,
			targetPath = "ChipIncome",
			propertyPath = "prefabAssetType",
			observed = "Base",
			expected = "Variant"
		});
		var baseline = new UIElementStyleRegistry.StyleBaselineDocument { schemaVersion = 1, entries = entries.ToArray() };

		GameObject page = InstantiateLivePage();
		try
		{
			HudChip chip = FindLiveChip(page, "ChipIncome");
			Assert.IsNotNull(chip);
			UIElementStyleRegistry.GuardReport report = UIElementStyleRegistry.EvaluateInstance(UIElementStyleRegistry.ChipClass, chip.gameObject, ChipLivePagePath);
			List<string> errors = UIElementStyleRegistry.ValidateAgainstBaseline(report, baseline, ChipLivePagePath);
			string message = string.Join("\n", errors);
			Assert.That(message, Does.Contain("[StaleBaseline]").And.Contain("ChipGone/Label"), "Removed tier debt must be reported as a stale baseline entry.");
			Assert.That(message, Does.Contain("[InvalidBaseline]").And.Contain(UIElementStyleRegistry.RuleVariantOfBase), "Hard-fail rule entries must be rejected in the baseline.");
		}
		finally
		{
			Object.DestroyImmediate(page);
		}
	}

	[Test]
	public void NegativeInjection_LiveChipPaletteSlotChange_IsHardFail()
	{
		GameObject page = InstantiateLivePage();
		try
		{
			HudChip chip = FindLiveChip(page, "ChipMoney");
			Assert.IsNotNull(chip);
			PaletteTint tint = chip.transform.Find("Label").GetComponent<PaletteTint>();
			Assert.IsNotNull(tint);
			var serialized = new SerializedObject(tint);
			SerializedProperty slot = serialized.FindProperty("slot");
			Assert.IsNotNull(slot);
			slot.intValue = (int)PaletteTint.Slot.OwnerText;
			serialized.ApplyModifiedPropertiesWithoutUndo();
			PrefabUtility.RecordPrefabInstancePropertyModifications(tint);

			UIElementStyleRegistry.GuardReport injected = UIElementStyleRegistry.EvaluateInstance(UIElementStyleRegistry.ChipClass, chip.gameObject, ChipLivePagePath);
			UIElementStyleRegistry.StyleViolation violation = injected.Violations.FirstOrDefault(v => v.RuleId == UIElementStyleRegistry.RulePaletteSlotBinding && v.TargetPath == "Label");
			Assert.IsNotNull(violation, "Changed PaletteTint.slot must raise a PaletteSlotBinding violation.");
			Assert.IsTrue(violation.HardFail, "PaletteSlotBinding must be a hard failure.");
			Assert.AreEqual("4 (OwnerText)", violation.Observed);
			Assert.AreEqual("12 (ChipText)", violation.Expected);
		}
		finally
		{
			Object.DestroyImmediate(page);
		}
	}

	[Test]
	public void NegativeInjection_WorldButtonMotionDrift_IsHardFail()
	{
		Assert.IsNotNull(_baseline);
		GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(RerollButtonPath);
		Assert.IsNotNull(prefab);
		GameObject instance = Object.Instantiate(prefab);
		try
		{
			UIElementStyleRegistry.GuardReport clean = UIElementStyleRegistry.EvaluateInstance(UIElementStyleRegistry.WorldButtonClass, instance, RerollButtonPath);
			Assert.IsEmpty(UIElementStyleRegistry.ValidateAgainstBaseline(clean, _baseline, RerollButtonPath), "Unmodified RerollButton instance must pass before injection.");

			PhysButton button = instance.GetComponent<PhysButton>();
			Assert.IsNotNull(button);
			var serialized = new SerializedObject(button);
			SerializedProperty restShadow = serialized.FindProperty("restShadow");
			Assert.IsNotNull(restShadow);
			restShadow.floatValue = 0.21f;
			serialized.ApplyModifiedPropertiesWithoutUndo();
			PrefabUtility.RecordPrefabInstancePropertyModifications(button);

			UIElementStyleRegistry.GuardReport injected = UIElementStyleRegistry.EvaluateInstance(UIElementStyleRegistry.WorldButtonClass, instance, RerollButtonPath);
			UIElementStyleRegistry.StyleViolation violation = injected.Violations.FirstOrDefault(v => v.RuleId == UIElementStyleRegistry.RuleMotionEqualsShared && v.PropertyPath == "restShadow");
			Assert.IsNotNull(violation, "Injected PhysButton motion drift must raise MotionEqualsShared.");
			Assert.IsTrue(violation.HardFail, "MotionEqualsShared must be a hard failure.");
			Assert.AreEqual("0.21", violation.Observed);
			Assert.AreEqual("0.075", violation.Expected);
		}
		finally
		{
			Object.DestroyImmediate(instance);
		}
	}

	[Test]
	public void Report_GroupsDriftCleanupCandidatesAndWarnings()
	{
		Assert.IsNotNull(_report);
		string reportText = UIElementStyleRegistry.BuildReportText(_report, _baseline);
		Assert.That(reportText, Does.Contain("=== UI Element Style Drift Report ==="));
		Assert.That(reportText, Does.Contain("Violations:").And.Contain("Cleanup candidates").And.Contain("Unclassified overrides"));
		Assert.That(reportText, Does.Contain("Baseline: entries=12, status=OK"));
		Assert.That(_report.CleanupCandidates.Any(c => c.AssetPath.EndsWith("RerollButton.prefab", System.StringComparison.Ordinal) && c.PropertyPath == "hoverLift"), Is.True, "RerollButton hoverLift redundant override must be listed as a cleanup candidate.");
		Assert.That(_report.CleanupCandidates.Any(c => c.AssetPath.EndsWith("PriceButton.prefab", System.StringComparison.Ordinal) && c.PropertyPath == "denyShift"), Is.True, "PriceButton denyShift redundant override must be listed as a cleanup candidate.");
		Assert.That(_report.CleanupCandidates.Any(c => c.AssetPath.EndsWith("ChipMoney.prefab", System.StringComparison.Ordinal) && c.TargetPath == "Label" && c.PropertyPath == "m_fontColor"), Is.True, "ChipMoney redundant Label fontColor override must be listed as a cleanup candidate.");
		Assert.That(_report.CleanupCandidates.Any(c => c.AssetPath.EndsWith("ChipHearts.prefab", System.StringComparison.Ordinal) && c.TargetPath == "Panel" && c.PropertyPath == "m_Color"), Is.True, "ChipHearts redundant Panel color override must be listed as a cleanup candidate.");
		Assert.That(_report.Violations.Any(v => v.ElementClass == UIElementStyleRegistry.ChipClass && v.RuleId == UIElementStyleRegistry.RuleUsagePointTierStyle && v.PropertyPath == "m_SizeDelta"), Is.True, "Chip tier rectangle debt must be visible in the report.");
		Assert.IsFalse(_report.Violations.Any(v => v.ElementClass == UIElementStyleRegistry.ChipClass && v.RuleId == UIElementStyleRegistry.RuleProtectedStyleEqualsBase), "Old Chip base-style violations must no longer be reported.");
	}

	private static GameObject InstantiateLivePage()
	{
		GameObject page = AssetDatabase.LoadAssetAtPath<GameObject>(ChipLivePagePath);
		Assert.IsNotNull(page, "Live page prefab must load: " + ChipLivePagePath);
		return Object.Instantiate(page);
	}

	private static HudChip FindLiveChip(GameObject pageRoot, string instanceName)
	{
		return pageRoot.GetComponentsInChildren<HudChip>(true).FirstOrDefault(c => c.gameObject.name == instanceName);
	}

	private static void AssertFloat(float expected, float actual, string label)
	{
		Assert.AreEqual(expected, actual, 1e-4f, label);
	}

	private static void AssertVector2(Vector2 expected, Vector2 actual, string label)
	{
		Assert.AreEqual(expected.x, actual.x, 1e-4f, label + " x");
		Assert.AreEqual(expected.y, actual.y, 1e-4f, label + " y");
	}

	private static string DescribeViolation(UIElementStyleRegistry.StyleViolation violation)
	{
		return violation.ElementClass + " " + violation.AssetPath + " " + violation.RuleId + " " + violation.TargetPath + "." + violation.PropertyPath + " observed=" + violation.Observed + " expected=" + violation.Expected;
	}
}
