using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;

/// <summary>
/// EditMode guard for the UI element style drift pilot: Chip (Tpl_Chip) and WorldButton (Tpl_WorldButton).
/// Reads production prefabs and the committed baseline; injected-drift tests mutate in-memory instances only.
/// </summary>
public class UIElementStyleGuardTests
{
	private const string ChipIncomePath = "Assets/Prefabs/ShopHud/ChipIncome.prefab";
	private const string ChipMoneyPath = "Assets/Prefabs/ShopHud/ChipMoney.prefab";
	private const string RerollButtonPath = "Assets/Prefabs/ShopHud/RerollButton.prefab";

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
	public void BaselineValidation_FlagsStaleEntries_And_HardFailEntries()
	{
		Assert.IsNotNull(_baseline);
		List<UIElementStyleRegistry.StyleBaselineEntry> entries = _baseline.entries.Where(e => e.assetPath == ChipIncomePath).ToList();
		entries.Add(new UIElementStyleRegistry.StyleBaselineEntry
		{
			elementClass = UIElementStyleRegistry.ChipClass,
			assetPath = "Assets/Prefabs/ShopHud/ChipGone.prefab",
			ruleId = UIElementStyleRegistry.RuleProtectedStyleEqualsBase,
			targetPath = "Label",
			propertyPath = "m_fontSize",
			observed = "9",
			expected = "1.9"
		});
		entries.Add(new UIElementStyleRegistry.StyleBaselineEntry
		{
			elementClass = UIElementStyleRegistry.ChipClass,
			assetPath = ChipIncomePath,
			ruleId = UIElementStyleRegistry.RuleVariantOfBase,
			targetPath = "$root",
			propertyPath = "prefabAssetType",
			observed = "Base",
			expected = "Variant"
		});
		var baseline = new UIElementStyleRegistry.StyleBaselineDocument { schemaVersion = 1, entries = entries.ToArray() };

		GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ChipIncomePath);
		Assert.IsNotNull(prefab);
		GameObject instance = Object.Instantiate(prefab);
		try
		{
			UIElementStyleRegistry.GuardReport report = UIElementStyleRegistry.EvaluateInstance(UIElementStyleRegistry.ChipClass, instance, ChipIncomePath);
			List<string> errors = UIElementStyleRegistry.ValidateAgainstBaseline(report, baseline);
			string message = string.Join("\n", errors);
			Assert.That(message, Does.Contain("[StaleBaseline]").And.Contain("ChipGone.prefab"), "Removed violations must be reported as stale baseline entries.");
			Assert.That(message, Does.Contain("[InvalidBaseline]").And.Contain(UIElementStyleRegistry.RuleVariantOfBase), "Hard-fail rule entries must be rejected in the baseline.");
		}
		finally
		{
			Object.DestroyImmediate(instance);
		}
	}

	[Test]
	public void NegativeInjection_ChipFontSizeDrift_IsReported()
	{
		Assert.IsNotNull(_baseline);
		GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ChipIncomePath);
		Assert.IsNotNull(prefab);
		GameObject instance = Object.Instantiate(prefab);
		try
		{
			UIElementStyleRegistry.GuardReport clean = UIElementStyleRegistry.EvaluateInstance(UIElementStyleRegistry.ChipClass, instance, ChipIncomePath);
			List<string> cleanErrors = UIElementStyleRegistry.ValidateAgainstBaseline(clean, _baseline, ChipIncomePath);
			Assert.IsEmpty(cleanErrors, "Unmodified ChipIncome instance must pass against its committed baseline entries:\n" + string.Join("\n", cleanErrors));

			TMP_Text label = instance.GetComponentsInChildren<TMP_Text>(true).First(t => t.name == "Label");
			var serialized = new SerializedObject(label);
			SerializedProperty fontSize = serialized.FindProperty("m_fontSize");
			Assert.IsNotNull(fontSize, "TMP m_fontSize property must resolve.");
			fontSize.floatValue = 9.5f;
			serialized.ApplyModifiedPropertiesWithoutUndo();
			PrefabUtility.RecordPrefabInstancePropertyModifications(label);

			UIElementStyleRegistry.GuardReport injected = UIElementStyleRegistry.EvaluateInstance(UIElementStyleRegistry.ChipClass, instance, ChipIncomePath);
			List<string> errors = UIElementStyleRegistry.ValidateAgainstBaseline(injected, _baseline, ChipIncomePath);
			string message = string.Join("\n", errors);
			Assert.IsNotEmpty(errors, "Injected font-size drift must be reported as a new/changed violation.");
			Assert.That(message, Does.Contain("[ChangedViolation]").And.Contain("m_fontSize").And.Contain("observed=9.5").And.Contain("expected=1.9").And.Contain(ChipIncomePath));
		}
		finally
		{
			Object.DestroyImmediate(instance);
		}
	}

	[Test]
	public void NegativeInjection_ChipPanelColorLiteralOverride_IsReported()
	{
		Assert.IsNotNull(_baseline);
		GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ChipIncomePath);
		Assert.IsNotNull(prefab);
		GameObject instance = Object.Instantiate(prefab);
		try
		{
			UIElementStyleRegistry.GuardReport clean = UIElementStyleRegistry.EvaluateInstance(UIElementStyleRegistry.ChipClass, instance, ChipIncomePath);
			Assert.IsEmpty(UIElementStyleRegistry.ValidateAgainstBaseline(clean, _baseline, ChipIncomePath), "Unmodified ChipIncome instance must pass before injection.");

			Transform panel = instance.transform.Find("Panel");
			Assert.IsNotNull(panel);
			SpriteRenderer renderer = panel.GetComponent<SpriteRenderer>();
			Assert.IsNotNull(renderer);
			var serialized = new SerializedObject(renderer);
			SerializedProperty color = serialized.FindProperty("m_Color");
			Assert.IsNotNull(color, "Panel m_Color property must resolve.");
			color.colorValue = new Color(0.5f, 0.25f, 0.125f, 0.75f);
			serialized.ApplyModifiedPropertiesWithoutUndo();
			PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);

			UIElementStyleRegistry.GuardReport injected = UIElementStyleRegistry.EvaluateInstance(UIElementStyleRegistry.ChipClass, instance, ChipIncomePath);
			List<string> errors = UIElementStyleRegistry.ValidateAgainstBaseline(injected, _baseline, ChipIncomePath);
			string message = string.Join("\n", errors);
			Assert.IsNotEmpty(errors, "Injected literal Panel color override must be reported.");
			Assert.That(message, Does.Contain(UIElementStyleRegistry.RuleNoLiteralPaletteOverride).And.Contain("m_Color").And.Contain(ChipIncomePath));
			Assert.IsTrue(injected.Violations.Any(v => v.RuleId == UIElementStyleRegistry.RuleNoLiteralPaletteOverride && v.TargetPath == "Panel" && v.PropertyPath == "m_Color" && !v.Redundant), "Injected Panel color override must be reported as a divergent (non-redundant) literal override.");
		}
		finally
		{
			Object.DestroyImmediate(instance);
		}
	}

	[Test]
	public void NegativeInjection_ChipPaletteSlotChange_IsHardFail()
	{
		GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ChipMoneyPath);
		Assert.IsNotNull(prefab);
		GameObject instance = Object.Instantiate(prefab);
		try
		{
			PaletteTint tint = instance.transform.Find("Label").GetComponent<PaletteTint>();
			Assert.IsNotNull(tint);
			var serialized = new SerializedObject(tint);
			SerializedProperty slot = serialized.FindProperty("slot");
			Assert.IsNotNull(slot);
			slot.intValue = (int)PaletteTint.Slot.OwnerText;
			serialized.ApplyModifiedPropertiesWithoutUndo();
			PrefabUtility.RecordPrefabInstancePropertyModifications(tint);

			UIElementStyleRegistry.GuardReport injected = UIElementStyleRegistry.EvaluateInstance(UIElementStyleRegistry.ChipClass, instance, ChipMoneyPath);
			UIElementStyleRegistry.StyleViolation violation = injected.Violations.FirstOrDefault(v => v.RuleId == UIElementStyleRegistry.RulePaletteSlotBinding && v.TargetPath == "Label");
			Assert.IsNotNull(violation, "Changed PaletteTint.slot must raise a PaletteSlotBinding violation.");
			Assert.IsTrue(violation.HardFail, "PaletteSlotBinding must be a hard failure.");
			Assert.AreEqual("4 (OwnerText)", violation.Observed);
			Assert.AreEqual("12 (ChipText)", violation.Expected);
		}
		finally
		{
			Object.DestroyImmediate(instance);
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
		Assert.That(reportText, Does.Contain("baseline").Or.Contain("baseline=OK"));
		Assert.That(_report.CleanupCandidates.Any(c => c.AssetPath.EndsWith("RerollButton.prefab", System.StringComparison.Ordinal) && c.PropertyPath == "hoverLift"), Is.True, "RerollButton hoverLift redundant override must be listed as a cleanup candidate.");
		Assert.That(_report.CleanupCandidates.Any(c => c.AssetPath.EndsWith("PriceButton.prefab", System.StringComparison.Ordinal) && c.PropertyPath == "denyShift"), Is.True, "PriceButton denyShift redundant override must be listed as a cleanup candidate.");
		Assert.That(_report.CleanupCandidates.Any(c => c.AssetPath.EndsWith("ChipMoney.prefab", System.StringComparison.Ordinal) && c.TargetPath == "Label" && c.PropertyPath == "m_fontColor"), Is.True, "ChipMoney redundant Label fontColor override must be listed as a cleanup candidate.");
		Assert.That(_report.CleanupCandidates.Any(c => c.AssetPath.EndsWith("ChipHearts.prefab", System.StringComparison.Ordinal) && c.TargetPath == "Panel" && c.PropertyPath == "m_Color"), Is.True, "ChipHearts redundant Panel color override must be listed as a cleanup candidate.");
		Assert.That(_report.Violations.Any(v => v.ElementClass == UIElementStyleRegistry.ChipClass && v.RuleId == UIElementStyleRegistry.RuleProtectedStyleEqualsBase && v.PropertyPath == "m_fontSize"), Is.True, "Chip font-size drift must be visible in the report.");
	}

	private static string DescribeViolation(UIElementStyleRegistry.StyleViolation violation)
	{
		return violation.ElementClass + " " + violation.AssetPath + " " + violation.RuleId + " " + violation.TargetPath + "." + violation.PropertyPath + " observed=" + violation.Observed + " expected=" + violation.Expected;
	}
}
