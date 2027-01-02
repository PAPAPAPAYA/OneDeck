using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Editor-only manifest, rule evaluator and baseline checker for the UI element style drift pilot:
/// Chip resolved live usage-point tiers (ShopHudPage.prefab) and WorldButton (Tpl_WorldButton).
/// Evaluation is read-only: prefabs are never modified or saved; the Console report only prints
/// the current drift, redundant override cleanup candidates and unclassified override warnings.
/// </summary>
public static class UIElementStyleRegistry
{
	public const string ChipClass = "Chip";
	public const string WorldButtonClass = "WorldButton";
	public const string BaselineFileName = "UIElementStyleBaseline.json";
	public const string BaselineAssetPath = "Assets/Scripts/Editor/UIElementStyleBaseline.json";
	public const string ChipBasePrefabPath = "Assets/Prefabs/ShopHud/Tpl_Chip.prefab";
	public const string ChipLivePagePath = "Assets/Prefabs/ShopHud/ShopHudPage.prefab";
	public const string WorldButtonBasePrefabPath = "Assets/Prefabs/ShopHud/Tpl_WorldButton.prefab";
	public const string ChipSearchFolder = "Assets/Prefabs/ShopHud";
	public const string ChipVariantFilePrefix = "Chip";
	public const string ChipTierRarity = "Rarity";
	public const string ChipTierMoney = "Money";
	public const string ChipTierWins = "Wins";
	public const string ChipTierWideStat = "WideStat";

	public const string RuleVariantOfBase = "VariantOfBase";
	public const string RulePaletteSlotBinding = "PaletteSlotBinding";
	public const string RuleProtectedStyleEqualsBase = "ProtectedStyleEqualsBase";
	public const string RuleUsagePointTierDeclared = "UsagePointTierDeclared";
	public const string RuleUsagePointTierStyle = "UsagePointTierStyle";
	public const string RuleFontRegistered = "FontRegistered";
	public const string RuleNoLiteralPaletteOverride = "NoLiteralPaletteOverride";
	public const string RuleMotionEqualsShared = "MotionEqualsShared";
	public const string RuleLabelAlignmentMidline = "LabelAlignmentMidline";

	public const float FloatTolerance = 1e-4f;
	private const float MotionTolerance = 1e-5f;
	private const int ChipLabelSlot = (int)PaletteTint.Slot.ChipText;
	private const int ChipPanelSlot = (int)PaletteTint.Slot.ChipBg;

	private static readonly string[] MotionFields = { "restShadow", "hoverLift", "hoverDuration", "pressDuration", "hoverOvershoot" };

	private static readonly string[] IgnoredPhysButtonFields =
	{
		"m_Script", "m_ObjectHideFlags", "m_CorrespondingSourceObject", "m_PrefabInstance", "m_PrefabAsset",
		"m_GameObject", "m_Enabled", "m_EditorHideFlags", "m_Name", "m_EditorClassIdentifier"
	};

	private static readonly string[] WhitelistedPropertyPrefixes =
	{
		"m_LocalPosition.", "m_LocalRotation.", "m_LocalEulerAnglesHint.", "m_LocalScale.",
		"m_AnchoredPosition.", "m_AnchoredPosition3D.", "m_SizeDelta.", "m_Size.", "m_Pivot.",
		"m_AnchorMin.", "m_AnchorMax."
	};

	private static readonly string[] WhitelistedPropertyNames = { "m_Name", "m_text", "m_Text", "key", "format", "m_IsActive", "m_Enabled" };

	[Serializable]
	public sealed class RegisteredFont
	{
		public string displayName;
		public string guid;
		public string assetPath;
	}

	public static readonly RegisteredFont[] RegisteredFonts =
	{
		new RegisteredFont
		{
			displayName = "RobotoCondensed-Regular SDF",
			guid = "78f0e9d33a94e0a4f9407b45d9e9a88f",
			assetPath = "Assets/TextMesh Pro/Resources/Fonts & Materials/RobotoCondensed-Regular SDF.asset"
		},
		new RegisteredFont
		{
			displayName = "RobotoCondensed-Bold SDF",
			guid = "3a6b8ccac21066a49a28aab8bed39aeb",
			assetPath = "Assets/TextMesh Pro/Resources/Fonts & Materials/RobotoCondensed-Bold SDF.asset"
		}
	};

	[Serializable]
	public sealed class ChipTierStyleSpec
	{
		public string tier;
		public string fontAssetPath = "Assets/TextMesh Pro/Resources/Fonts & Materials/RobotoCondensed-Bold SDF.asset";
		public int fontStyle;
		public float fontSize;
		public float lineSpacing;
		public float characterSpacing;
		public int horizontalAlignment = 2;
		public int verticalAlignment = 512;
		public string fontColorHex = "#D1CDC8FF";
		public string panelSpritePath = "Assets/Resources/Sprites/RoundedCorner.png";
		public string panelColorHex = "#1A3037FF";
		public int panelDrawMode = 1;
		public float labelSizeDeltaX;
		public float labelSizeDeltaY;
		public float labelAnchoredPositionX;
		public float labelAnchoredPositionY;
		public float labelLocalScale = 1f;
		public float panelSizeX;
		public float panelSizeY;
		public float panelLocalScale = 0.8f;
		public float rootLocalScale = 1f;
	}

	[Serializable]
	public sealed class ChipUsagePointDefinition
	{
		public string instanceName;
		public string tier;
	}

	public static readonly ChipTierStyleSpec[] ChipTierSpecs =
	{
		new ChipTierStyleSpec { tier = ChipTierRarity, fontSize = 5f, lineSpacing = -50f, labelSizeDeltaX = 1.51f, labelSizeDeltaY = 0.74f, labelAnchoredPositionY = 0.02f, panelSizeX = 2f, panelSizeY = 1.5f },
		new ChipTierStyleSpec { tier = ChipTierMoney, fontSize = 10f, lineSpacing = 0f, labelSizeDeltaX = 2.25f, labelSizeDeltaY = 0.62f, labelAnchoredPositionY = 0f, panelSizeX = 2.3f, panelSizeY = 1.5f },
		new ChipTierStyleSpec { tier = ChipTierWins, fontSize = 5f, lineSpacing = -50f, labelSizeDeltaX = 0.7f, labelSizeDeltaY = 0.5f, labelAnchoredPositionY = 0.02f, panelSizeX = 0.85f, panelSizeY = 1.5f },
		new ChipTierStyleSpec { tier = ChipTierWideStat, fontSize = 5f, lineSpacing = 0f, labelSizeDeltaX = 2.05f, labelSizeDeltaY = 0.5f, labelAnchoredPositionY = 0f, panelSizeX = 2.1f, panelSizeY = 1.5f }
	};

	// Explicit usage-point declarations: tiers are never inferred from numeric proximity.
	public static readonly ChipUsagePointDefinition[] ChipUsagePoints =
	{
		new ChipUsagePointDefinition { instanceName = "ChipRarityCommon", tier = ChipTierRarity },
		new ChipUsagePointDefinition { instanceName = "ChipRarityUncommon", tier = ChipTierRarity },
		new ChipUsagePointDefinition { instanceName = "ChipRarityRare", tier = ChipTierRarity },
		new ChipUsagePointDefinition { instanceName = "ChipMoney", tier = ChipTierMoney },
		new ChipUsagePointDefinition { instanceName = "ChipWinsV2", tier = ChipTierWins },
		new ChipUsagePointDefinition { instanceName = "ChipTotal", tier = ChipTierWideStat },
		new ChipUsagePointDefinition { instanceName = "ChipIncome", tier = ChipTierWideStat }
	};

	[Serializable]
	public sealed class StyleRuleDefinition
	{
		public string id;
		public bool hardFail;
		public string description;
	}

	public static readonly StyleRuleDefinition[] Rules =
	{
		new StyleRuleDefinition { id = RuleVariantOfBase, hardFail = true, description = "Every candidate prefab must be a prefab variant whose source chain reaches the element base prefab; the base itself must be a non-variant prefab." },
		new StyleRuleDefinition { id = RulePaletteSlotBinding, hardFail = true, description = "Chip Label PaletteTint.slot must be ChipText (12) and Panel PaletteTint.slot must be ChipBg (11), both enabled." },
		new StyleRuleDefinition { id = RuleProtectedStyleEqualsBase, hardFail = false, description = "Resolved non-motion PhysButton serialized fields of WorldButton variants must equal the resolved base style." },
		new StyleRuleDefinition { id = RuleUsagePointTierDeclared, hardFail = true, description = "Every live HudChip in ShopHudPage.prefab must declare one of the four Chip tiers, and every declaration must resolve to a live chip; legacy V2 chips are excluded." },
		new StyleRuleDefinition { id = RuleUsagePointTierStyle, hardFail = false, description = "Resolved live Chip usage-point styles must match their declared tier spec: TMP font/fontStyle/size/lineSpacing/characterSpacing/alignment/color, Label sizeDelta/anchoredPosition/scale, Panel sprite/drawMode/size/color/scale and root scale; placement/order and format/content are excluded." },
		new StyleRuleDefinition { id = RuleFontRegistered, hardFail = true, description = "Every TMP label font asset must be one of the registered RobotoCondensed SDF fonts." },
		new StyleRuleDefinition { id = RuleNoLiteralPaletteOverride, hardFail = false, description = "PaletteTint-driven fields (Chip Label m_fontColor, Panel m_Color) must not serialize literal overrides; redundant (== base) overrides are baselined cleanup candidates." },
		new StyleRuleDefinition { id = RuleMotionEqualsShared, hardFail = true, description = "Base and every WorldButton variant PhysButton motion fields must equal the PhysButton.Shared* constants." },
		new StyleRuleDefinition { id = RuleLabelAlignmentMidline, hardFail = true, description = "WorldButton Label TMP alignment must be Horizontal=Center + Vertical=Geometry and its rect center must coincide with the rest Face center (tolerance 0.001)." }
	};

	[Serializable]
	public sealed class ElementClassDefinition
	{
		public string elementClass;
		public string basePrefabPath;
		public string variantFilePrefix;
		public string[] variantSearchFolders;
		public string[] knownVariants;
		public string[] rules;
	}

	public static readonly ElementClassDefinition[] Manifest =
	{
		new ElementClassDefinition
		{
			elementClass = ChipClass,
			basePrefabPath = ChipBasePrefabPath,
			variantFilePrefix = ChipVariantFilePrefix,
			variantSearchFolders = new[] { ChipSearchFolder },
			knownVariants = new[]
			{
				"Assets/Prefabs/ShopHud/ChipHearts.prefab",
				"Assets/Prefabs/ShopHud/ChipWins.prefab",
				"Assets/Prefabs/ShopHud/ChipMoney.prefab",
				"Assets/Prefabs/ShopHud/ChipRarityCommon.prefab",
				"Assets/Prefabs/ShopHud/ChipWinsV2.prefab",
				"Assets/Prefabs/ShopHud/ChipRarityUncommon.prefab",
				"Assets/Prefabs/ShopHud/ChipTotal.prefab",
				"Assets/Prefabs/ShopHud/ChipIncome.prefab",
				"Assets/Prefabs/ShopHud/ChipRarityRare.prefab"
			},
			rules = new[] { RuleVariantOfBase, RulePaletteSlotBinding, RuleUsagePointTierDeclared, RuleUsagePointTierStyle, RuleFontRegistered, RuleNoLiteralPaletteOverride }
		},
		new ElementClassDefinition
		{
			elementClass = WorldButtonClass,
			basePrefabPath = WorldButtonBasePrefabPath,
			variantFilePrefix = null,
			variantSearchFolders = new[] { "Assets/Prefabs/ShopHud", "Assets/Prefabs" },
			knownVariants = new[]
			{
				"Assets/Prefabs/ShopHud/RerollButton.prefab",
				"Assets/Prefabs/ShopHud/PriceButton.prefab",
				"Assets/Prefabs/ShopHud/ExitButton.prefab",
				"Assets/Prefabs/ShopHud/OptionsButton.prefab",
				"Assets/Prefabs/ShopHud/SelectButton.prefab"
			},
			rules = new[] { RuleVariantOfBase, RuleMotionEqualsShared, RuleLabelAlignmentMidline, RuleFontRegistered, RuleProtectedStyleEqualsBase }
		}
	};

	[Serializable]
	public sealed class StyleBaselineEntry
	{
		public string elementClass;
		public string assetPath;
		public string ruleId;
		public string targetPath;
		public string propertyPath;
		public string observed;
		public string expected;
	}

	[Serializable]
	public sealed class StyleBaselineDocument
	{
		public int schemaVersion = 1;
		public string description;
		public StyleBaselineEntry[] entries = new StyleBaselineEntry[0];
	}

	public sealed class StyleViolation
	{
		public string ElementClass;
		public string AssetPath;
		public string RuleId;
		public string TargetPath;
		public string PropertyPath;
		public string Observed;
		public string Expected;
		public bool HardFail;
		public bool Redundant;

		public string Key
		{
			get { return MakeKey(ElementClass, AssetPath, RuleId, TargetPath, PropertyPath); }
		}

		public StyleBaselineEntry ToBaselineEntry()
		{
			return new StyleBaselineEntry
			{
				elementClass = ElementClass,
				assetPath = AssetPath,
				ruleId = RuleId,
				targetPath = TargetPath,
				propertyPath = PropertyPath,
				observed = Observed,
				expected = Expected
			};
		}

		public string ToBaselineJson()
		{
			return JsonUtility.ToJson(ToBaselineEntry(), true);
		}
	}

	public sealed class StyleWarning
	{
		public string ElementClass;
		public string AssetPath;
		public string TargetPath;
		public string PropertyPath;
		public string Value;
	}

	public sealed class CleanupCandidate
	{
		public string ElementClass;
		public string AssetPath;
		public string TargetPath;
		public string PropertyPath;
		public string Observed;
		public string BaseValue;
		public string Note;
	}

	public sealed class ElementClassResult
	{
		public ElementClassDefinition Definition;
		public int DiscoveredVariantCount;
		public List<string> VariantPaths = new List<string>();
		public List<string> KnownVariantsMissing = new List<string>();
	}

	public sealed class GuardReport
	{
		public List<ElementClassResult> Classes = new List<ElementClassResult>();
		public List<StyleViolation> Violations = new List<StyleViolation>();
		public List<StyleWarning> Warnings = new List<StyleWarning>();
		public List<CleanupCandidate> CleanupCandidates = new List<CleanupCandidate>();

		public int TotalVariantCount
		{
			get { return Classes.Sum(c => c.DiscoveredVariantCount); }
		}
	}

	public static ElementClassDefinition GetDefinition(string elementClass)
	{
		return Manifest.FirstOrDefault(d => d.elementClass == elementClass);
	}

	public static bool IsHardFailRule(string ruleId)
	{
		return Rules.Any(r => r.id == ruleId && r.hardFail);
	}

	public static string MakeKey(string elementClass, string assetPath, string ruleId, string targetPath, string propertyPath)
	{
		return elementClass + "|" + assetPath + "|" + ruleId + "|" + targetPath + "|" + propertyPath;
	}

	public static string BaselinePathOnDisk
	{
		get { return Path.Combine(Application.dataPath, "Scripts", "Editor", BaselineFileName); }
	}

	public static StyleBaselineDocument LoadBaseline()
	{
		string fullPath = BaselinePathOnDisk;
		if (!File.Exists(fullPath)) return null;
		return ParseBaseline(File.ReadAllText(fullPath));
	}

	public static StyleBaselineDocument ParseBaseline(string json)
	{
		if (string.IsNullOrWhiteSpace(json)) return null;
		try
		{
			var document = JsonUtility.FromJson<StyleBaselineDocument>(json);
			if (document == null) return null;
			if (document.entries == null) document.entries = new StyleBaselineEntry[0];
			return document;
		}
		catch (Exception)
		{
			return null;
		}
	}

	public static GuardReport EvaluateRepository()
	{
		var report = new GuardReport();
		foreach (var definition in Manifest)
		{
			var classResult = new ElementClassResult { Definition = definition };
			report.Classes.Add(classResult);

			GameObject basePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(definition.basePrefabPath);
			if (basePrefab == null)
			{
				AddViolation(report, definition.elementClass, definition.basePrefabPath, RuleVariantOfBase, "$root", "prefab", "<missing>", definition.basePrefabPath, true);
				continue;
			}

			if (PrefabUtility.GetPrefabAssetType(basePrefab) == PrefabAssetType.Variant)
			{
				AddViolation(report, definition.elementClass, definition.basePrefabPath, RuleVariantOfBase, "$root", "prefabAssetType", "Variant", "non-variant base prefab", true);
			}

			foreach (string candidatePath in DiscoverCandidatePaths(definition))
			{
				if (candidatePath == definition.basePrefabPath) continue;
				GameObject candidate = AssetDatabase.LoadAssetAtPath<GameObject>(candidatePath);
				if (candidate == null) continue;
				bool isVariant = PrefabUtility.GetPrefabAssetType(candidate) == PrefabAssetType.Variant && IsVariantOf(candidate, definition.basePrefabPath);
				if (!isVariant)
				{
					if (!string.IsNullOrEmpty(definition.variantFilePrefix))
					{
						AddViolation(report, definition.elementClass, candidatePath, RuleVariantOfBase, "$root", "prefabAssetType", DescribePrefabType(candidate), "Variant of " + definition.basePrefabPath, true);
					}
					continue;
				}
				classResult.VariantPaths.Add(candidatePath);
			}

			classResult.VariantPaths.Sort(StringComparer.Ordinal);
			classResult.DiscoveredVariantCount = classResult.VariantPaths.Count;
			if (definition.knownVariants != null)
			{
				foreach (string known in definition.knownVariants)
				{
					if (!classResult.VariantPaths.Contains(known)) classResult.KnownVariantsMissing.Add(known);
				}
			}

			EvaluateRootHardChecks(definition, basePrefab, definition.basePrefabPath, report);
			foreach (string variantPath in classResult.VariantPaths)
			{
				GameObject variantPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(variantPath);
				EvaluateVariant(definition, basePrefab, variantPrefab, variantPath, report);
			}
			if (definition.elementClass == ChipClass)
			{
				EvaluateLiveChipUsagePoints(report);
			}
		}
		return report;
	}

	/// <summary>
	/// Evaluates an in-memory instance (for example an instantiated variant with an injected edit) against
	/// the same rules and the base prefab values. The instance is never saved.
	/// </summary>
	public static GuardReport EvaluateInstance(string elementClass, GameObject instance, string reportAssetPath)
	{
		var report = new GuardReport();
		ElementClassDefinition definition = GetDefinition(elementClass);
		if (definition == null || instance == null) return report;
		GameObject basePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(definition.basePrefabPath);
		if (basePrefab == null) return report;

		EvaluateRootHardChecks(definition, instance, reportAssetPath, report);
		if (elementClass == ChipClass)
		{
			EvaluateChipUsagePointStyle(instance, GetDeclaredChipTier(instance.name), reportAssetPath, report);
		}
		else if (elementClass == WorldButtonClass)
		{
			CompareWorldButtonPhysButtonFields(instance, basePrefab, reportAssetPath, report);
		}
		CollectWarnings(definition, reportAssetPath, instance, report);
		return report;
	}

	private static IEnumerable<string> DiscoverCandidatePaths(ElementClassDefinition definition)
	{
		string[] folders = definition.variantSearchFolders ?? new[] { "Assets/Prefabs" };
		var paths = new HashSet<string>(StringComparer.Ordinal);
		foreach (string guid in AssetDatabase.FindAssets("t:Prefab", folders))
		{
			string path = AssetDatabase.GUIDToAssetPath(guid);
			if (string.IsNullOrEmpty(path) || !path.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase)) continue;
			if (!string.IsNullOrEmpty(definition.variantFilePrefix))
			{
				string fileName = Path.GetFileName(path);
				if (!fileName.StartsWith(definition.variantFilePrefix, StringComparison.Ordinal)) continue;
			}
			paths.Add(path.Replace('\\', '/'));
		}
		return paths.OrderBy(p => p, StringComparer.Ordinal);
	}

	private static string DescribePrefabType(GameObject prefab)
	{
		PrefabAssetType assetType = PrefabUtility.GetPrefabAssetType(prefab);
		return assetType == PrefabAssetType.Variant ? "Variant with unrelated source chain" : assetType.ToString();
	}

	private static bool IsVariantOf(GameObject prefab, string basePrefabPath)
	{
		UnityEngine.Object current = prefab;
		int guard = 0;
		while (current != null && guard++ < 64)
		{
			if (AssetDatabase.GetAssetPath(current).Replace('\\', '/') == basePrefabPath) return true;
			current = PrefabUtility.GetCorrespondingObjectFromSource(current);
		}
		return false;
	}

	private static void EvaluateRootHardChecks(ElementClassDefinition definition, GameObject root, string assetPath, GuardReport report)
	{
		if (definition.elementClass == ChipClass)
		{
			EvaluatePaletteSlotBindings(assetPath, root, report);
		}
		if (definition.elementClass == WorldButtonClass)
		{
			EvaluateMotionEqualsShared(assetPath, root, report);
			EvaluateWorldButtonLabelAlignment(assetPath, root, report);
		}
		EvaluateFontRegistered(definition.elementClass, assetPath, root, report);
	}

	private static void EvaluateVariant(ElementClassDefinition definition, GameObject basePrefab, GameObject variantPrefab, string variantPath, GuardReport report)
	{
		if (variantPrefab == null) return;
		if (definition.elementClass == ChipClass)
		{
			EvaluatePaletteSlotBindings(variantPath, variantPrefab, report);
			EvaluateFontRegistered(definition.elementClass, variantPath, variantPrefab, report);
			EvaluateLiteralPaletteOverrides(variantPrefab, basePrefab, variantPath, report);
		}
		else if (definition.elementClass == WorldButtonClass)
		{
			EvaluateMotionEqualsShared(variantPath, variantPrefab, report);
			EvaluateWorldButtonLabelAlignment(variantPath, variantPrefab, report);
			EvaluateFontRegistered(definition.elementClass, variantPath, variantPrefab, report);
			CompareWorldButtonPhysButtonFields(variantPrefab, basePrefab, variantPath, report);
			CollectWorldButtonCleanupCandidates(variantPath, variantPrefab, basePrefab, report);
		}
		CollectWarnings(definition, variantPath, variantPrefab, report);
	}

	private static void EvaluatePaletteSlotBindings(string assetPath, GameObject root, GuardReport report)
	{
		CheckPaletteSlot(assetPath, root, "Label", ChipLabelSlot, "ChipText", report);
		CheckPaletteSlot(assetPath, root, "Panel", ChipPanelSlot, "ChipBg", report);
	}

	private static void CheckPaletteSlot(string assetPath, GameObject root, string childPath, int expectedSlot, string expectedSlotName, GuardReport report)
	{
		Transform child = root.transform.Find(childPath);
		if (child == null)
		{
			AddViolation(report, ChipClass, assetPath, RulePaletteSlotBinding, childPath, "child", "<missing>", "child with enabled PaletteTint slot " + expectedSlot + " (" + expectedSlotName + ")", true);
			return;
		}
		PaletteTint tint = child.GetComponent<PaletteTint>();
		if (tint == null)
		{
			AddViolation(report, ChipClass, assetPath, RulePaletteSlotBinding, childPath, "PaletteTint", "<missing>", "enabled PaletteTint slot " + expectedSlot + " (" + expectedSlotName + ")", true);
			return;
		}
		var serialized = new SerializedObject(tint);
		SerializedProperty slotProperty = serialized.FindProperty("slot");
		int actualSlot = slotProperty != null ? slotProperty.intValue : (int)tint.slot;
		if (actualSlot != expectedSlot)
		{
			AddViolation(report, ChipClass, assetPath, RulePaletteSlotBinding, childPath, "PaletteTint.slot", actualSlot + " (" + (PaletteTint.Slot)actualSlot + ")", expectedSlot + " (" + expectedSlotName + ")", true);
		}
		SerializedProperty enabledProperty = serialized.FindProperty("m_Enabled");
		bool enabled = enabledProperty != null ? enabledProperty.boolValue : tint.enabled;
		if (!enabled)
		{
			AddViolation(report, ChipClass, assetPath, RulePaletteSlotBinding, childPath, "PaletteTint.enabled", "false", "true", true);
		}
	}

	/// <summary>
	/// Hard guard for Geometry E + Face-centered Label on WorldButton prefabs and instances.
	/// Compares Label rect center against Face rect center in their shared Visual parent space.
	/// </summary>
	private static void EvaluateWorldButtonLabelAlignment(string assetPath, GameObject root, GuardReport report)
	{
		if (root == null) return;
		PhysButton button = root.GetComponent<PhysButton>();
		TMP_Text label = button != null && button.label != null
			? button.label
			: (root.transform.Find("Visual/Label") != null ? root.transform.Find("Visual/Label").GetComponent<TMP_Text>() : null);
		Transform face = root.transform.Find("Visual/Face");
		if (label == null || face == null)
		{
			AddViolation(report, WorldButtonClass, assetPath, RuleLabelAlignmentMidline, "Visual/Label", "Label",
				"<missing label or face>", "Visual/Label + Visual/Face", true);
			return;
		}
		if (label.horizontalAlignment != HorizontalAlignmentOptions.Center || label.verticalAlignment != VerticalAlignmentOptions.Geometry)
		{
			AddViolation(report, WorldButtonClass, assetPath, RuleLabelAlignmentMidline, "Visual/Label", "alignment",
				"H=" + label.horizontalAlignment + ",V=" + label.verticalAlignment,
				"H=Center,V=Geometry", true);
		}
		RectTransform labelRect = label.rectTransform;
		Vector3 faceOriginInLabelParent = labelRect.parent != null
			? labelRect.parent.InverseTransformPoint(face.position)
			: face.localPosition;
		Vector3 labelOriginInLabelParent = labelRect.localPosition;
		float dx = labelOriginInLabelParent.x - faceOriginInLabelParent.x;
		float dy = labelOriginInLabelParent.y - faceOriginInLabelParent.y;
		if (Mathf.Abs(dx) > 0.001f || Mathf.Abs(dy) > 0.001f)
		{
			AddViolation(report, WorldButtonClass, assetPath, RuleLabelAlignmentMidline, "Visual/Label", "localCenter",
				"(" + FormatFloat(labelOriginInLabelParent.x) + ", " + FormatFloat(labelOriginInLabelParent.y) + ")",
				"(" + FormatFloat(faceOriginInLabelParent.x) + ", " + FormatFloat(faceOriginInLabelParent.y) + ")", true);
		}
	}
	private static void EvaluateFontRegistered(string elementClass, string assetPath, GameObject root, GuardReport report)
	{
		TMP_Text[] labels = root.GetComponentsInChildren<TMP_Text>(true);
		if (labels.Length == 0)
		{
			AddViolation(report, elementClass, assetPath, RuleFontRegistered, "$root", "TMP_Text", "<none>", "at least one TMP_Text using a registered font", true);
			return;
		}
		foreach (TMP_Text label in labels)
		{
			var serialized = new SerializedObject(label);
			SerializedProperty fontProperty = serialized.FindProperty("m_fontAsset");
			UnityEngine.Object font = fontProperty != null ? fontProperty.objectReferenceValue : null;
			if (!IsRegisteredFont(font))
			{
				string observed = font == null ? "<null>" : AssetDatabase.GetAssetPath(font);
				AddViolation(report, elementClass, assetPath, RuleFontRegistered, GetTargetPath(label), "m_fontAsset", observed, "registered RobotoCondensed SDF font (" + string.Join(" | ", RegisteredFonts.Select(f => f.displayName)) + ")", true);
			}
		}
	}

	private static bool IsRegisteredFont(UnityEngine.Object font)
	{
		if (font == null) return false;
		string fontPath = AssetDatabase.GetAssetPath(font);
		string guid;
		long localId;
		bool hasGuid = AssetDatabase.TryGetGUIDAndLocalFileIdentifier(font, out guid, out localId);
		foreach (RegisteredFont registered in RegisteredFonts)
		{
			if (hasGuid && string.Equals(guid, registered.guid, StringComparison.OrdinalIgnoreCase)) return true;
			if (!string.IsNullOrEmpty(fontPath) && AssetDatabase.GUIDToAssetPath(registered.guid) == fontPath) return true;
		}
		return false;
	}

	private static void EvaluateMotionEqualsShared(string assetPath, GameObject root, GuardReport report)
	{
		PhysButton button = root.GetComponent<PhysButton>();
		if (button == null)
		{
			AddViolation(report, WorldButtonClass, assetPath, RuleMotionEqualsShared, "$root", "PhysButton", "<missing>", "PhysButton component", true);
			return;
		}
		var serialized = new SerializedObject(button);
		CheckMotionField(serialized, assetPath, "restShadow", PhysButton.SharedRestShadow, report);
		CheckMotionField(serialized, assetPath, "hoverLift", PhysButton.SharedHoverLift, report);
		CheckMotionField(serialized, assetPath, "hoverDuration", PhysButton.SharedHoverDuration, report);
		CheckMotionField(serialized, assetPath, "pressDuration", PhysButton.SharedPressDuration, report);
		CheckMotionField(serialized, assetPath, "hoverOvershoot", PhysButton.SharedHoverOvershoot, report);
	}

	private static void CheckMotionField(SerializedObject serialized, string assetPath, string propertyName, float sharedValue, GuardReport report)
	{
		SerializedProperty property = serialized.FindProperty(propertyName);
		if (property == null)
		{
			AddViolation(report, WorldButtonClass, assetPath, RuleMotionEqualsShared, "$root", propertyName, "<missing>", FormatFloat(sharedValue), true);
			return;
		}
		if (Mathf.Abs(property.floatValue - sharedValue) > MotionTolerance)
		{
			AddViolation(report, WorldButtonClass, assetPath, RuleMotionEqualsShared, "$root", propertyName, FormatFloat(property.floatValue), FormatFloat(sharedValue), true);
		}
	}

	public static ChipTierStyleSpec GetChipTierSpec(string tier)
	{
		return ChipTierSpecs.FirstOrDefault(s => s.tier == tier);
	}

	public static string GetDeclaredChipTier(string instanceName)
	{
		ChipUsagePointDefinition usage = ChipUsagePoints.FirstOrDefault(u => u.instanceName == instanceName);
		return usage != null ? usage.tier : null;
	}

	public static GuardReport EvaluateChipUsagePoint(GameObject instance, string declaredTier, string reportAssetPath)
	{
		var report = new GuardReport();
		if (instance == null) return report;
		EvaluateChipUsagePointStyle(instance, declaredTier, reportAssetPath, report);
		return report;
	}

	private static void EvaluateLiveChipUsagePoints(GuardReport report)
	{
		GameObject page = AssetDatabase.LoadAssetAtPath<GameObject>(ChipLivePagePath);
		if (page == null)
		{
			AddViolation(report, ChipClass, ChipLivePagePath, RuleUsagePointTierDeclared, "$root", "livePage", "<missing>", ChipLivePagePath, true);
			return;
		}
		HudChip[] chips = page.GetComponentsInChildren<HudChip>(true);
		var seenNames = new HashSet<string>(StringComparer.Ordinal);
		foreach (HudChip chip in chips)
		{
			GameObject chipObject = chip.gameObject;
			string instanceName = chipObject.name;
			if (!seenNames.Add(instanceName))
			{
				AddViolation(report, ChipClass, ChipLivePagePath, RuleUsagePointTierDeclared, instanceName, "instanceName", "duplicate", "unique live HudChip instance name", true);
			}
			EvaluateChipUsagePointStyle(chipObject, GetDeclaredChipTier(instanceName), ChipLivePagePath, report);
		}
		foreach (ChipUsagePointDefinition usage in ChipUsagePoints)
		{
			if (!seenNames.Contains(usage.instanceName))
			{
				AddViolation(report, ChipClass, ChipLivePagePath, RuleUsagePointTierDeclared, usage.instanceName, "instanceName", "<missing>", "live HudChip instance declared as tier " + usage.tier, true);
			}
		}
	}

	private static void EvaluateChipUsagePointStyle(GameObject instance, string declaredTier, string assetPath, GuardReport report)
	{
		if (string.IsNullOrEmpty(declaredTier))
		{
			AddViolation(report, ChipClass, assetPath, RuleUsagePointTierDeclared, "$root", "tier", "<undeclared>", "declared tier (" + string.Join(" | ", ChipTierSpecs.Select(s => s.tier)) + ")", true);
			return;
		}
		ChipTierStyleSpec spec = GetChipTierSpec(declaredTier);
		if (spec == null)
		{
			AddViolation(report, ChipClass, assetPath, RuleUsagePointTierDeclared, "$root", "tier", declaredTier, "declared tier (" + string.Join(" | ", ChipTierSpecs.Select(s => s.tier)) + ")", true);
			return;
		}

		string rootPath = instance.name;
		Vector3 resolvedRootScale = instance.transform.localScale;
		CheckChipVector2(report, assetPath, rootPath, "m_LocalScale", new Vector2(resolvedRootScale.x, resolvedRootScale.y), new Vector2(spec.rootLocalScale, spec.rootLocalScale));

		string labelPath = rootPath + "/Label";
		Transform label = instance.transform.Find("Label");
		if (label == null)
		{
			AddViolation(report, ChipClass, assetPath, RuleUsagePointTierStyle, labelPath, "child", "<missing>", "Label child", false);
		}
		else
		{
			TMP_Text tmp = label.GetComponent<TMP_Text>();
			if (tmp == null)
			{
				AddViolation(report, ChipClass, assetPath, RuleUsagePointTierStyle, labelPath, "TMP_Text", "<missing>", "TMP_Text component", false);
			}
			else
			{
				var serialized = new SerializedObject(tmp);
				CheckChipAssetReference(report, assetPath, labelPath, serialized, "m_fontAsset", spec.fontAssetPath);
				CheckChipEnum(report, assetPath, labelPath, serialized, "m_fontStyle", spec.fontStyle, FormatFontStyle(spec.fontStyle), FormatFontStyle);
				CheckChipFloat(report, assetPath, labelPath, serialized, "m_fontSize", spec.fontSize);
				CheckChipFloat(report, assetPath, labelPath, serialized, "m_fontSizeBase", spec.fontSize);
				CheckChipFloat(report, assetPath, labelPath, serialized, "m_lineSpacing", spec.lineSpacing);
				CheckChipFloat(report, assetPath, labelPath, serialized, "m_characterSpacing", spec.characterSpacing);
				CheckChipEnum(report, assetPath, labelPath, serialized, "m_HorizontalAlignment", spec.horizontalAlignment, FormatHorizontalAlignment(spec.horizontalAlignment), FormatHorizontalAlignment);
				CheckChipEnum(report, assetPath, labelPath, serialized, "m_VerticalAlignment", spec.verticalAlignment, FormatVerticalAlignment(spec.verticalAlignment), FormatVerticalAlignment);
				CheckChipColor(report, assetPath, labelPath, serialized, "m_fontColor", spec.fontColorHex);
			}

			RectTransform labelRect = label as RectTransform;
			if (labelRect == null)
			{
				AddViolation(report, ChipClass, assetPath, RuleUsagePointTierStyle, labelPath, "RectTransform", "<missing>", "RectTransform component", false);
			}
			else
			{
				CheckChipVector2(report, assetPath, labelPath, "m_SizeDelta", labelRect.sizeDelta, new Vector2(spec.labelSizeDeltaX, spec.labelSizeDeltaY));
				CheckChipFloatValue(report, assetPath, labelPath, "m_AnchoredPosition.x", labelRect.anchoredPosition.x, spec.labelAnchoredPositionX);
				CheckChipFloatValue(report, assetPath, labelPath, "m_AnchoredPosition.y", labelRect.anchoredPosition.y, spec.labelAnchoredPositionY);
				CheckChipVector2(report, assetPath, labelPath, "m_LocalScale", new Vector2(labelRect.localScale.x, labelRect.localScale.y), new Vector2(spec.labelLocalScale, spec.labelLocalScale));
			}
		}

		string panelPath = rootPath + "/Panel";
		Transform panel = instance.transform.Find("Panel");
		if (panel == null)
		{
			AddViolation(report, ChipClass, assetPath, RuleUsagePointTierStyle, panelPath, "child", "<missing>", "Panel child", false);
		}
		else
		{
			SpriteRenderer renderer = panel.GetComponent<SpriteRenderer>();
			if (renderer == null)
			{
				AddViolation(report, ChipClass, assetPath, RuleUsagePointTierStyle, panelPath, "SpriteRenderer", "<missing>", "SpriteRenderer component", false);
			}
			else
			{
				var serialized = new SerializedObject(renderer);
				CheckChipAssetReference(report, assetPath, panelPath, serialized, "m_Sprite", spec.panelSpritePath);
				CheckChipEnum(report, assetPath, panelPath, serialized, "m_DrawMode", spec.panelDrawMode, FormatDrawMode(spec.panelDrawMode), FormatDrawMode);
				SerializedProperty sizeProperty = serialized.FindProperty("m_Size");
				if (sizeProperty == null)
				{
					AddViolation(report, ChipClass, assetPath, RuleUsagePointTierStyle, panelPath, "m_Size", "<missing>", FormatVector2(new Vector2(spec.panelSizeX, spec.panelSizeY)), false);
				}
				else
				{
					CheckChipVector2Value(report, assetPath, panelPath, "m_Size", sizeProperty.vector2Value, new Vector2(spec.panelSizeX, spec.panelSizeY));
				}
				CheckChipColor(report, assetPath, panelPath, serialized, "m_Color", spec.panelColorHex);
			}
			CheckChipVector2(report, assetPath, panelPath, "m_LocalScale", new Vector2(panel.localScale.x, panel.localScale.y), new Vector2(spec.panelLocalScale, spec.panelLocalScale));
		}
	}

	private static void CheckChipAssetReference(GuardReport report, string assetPath, string targetPath, SerializedObject serialized, string propertyPath, string expectedPath)
	{
		SerializedProperty property = serialized.FindProperty(propertyPath);
		string observed = property == null ? "<missing>" : FormatAssetReference(property.objectReferenceValue);
		if (property == null || !string.Equals(observed, expectedPath, StringComparison.Ordinal))
		{
			AddViolation(report, ChipClass, assetPath, RuleUsagePointTierStyle, targetPath, propertyPath, observed, expectedPath, false);
		}
	}

	private static void CheckChipEnum(GuardReport report, string assetPath, string targetPath, SerializedObject serialized, string propertyPath, int expected, string expectedLabel, Func<int, string> formatter)
	{
		SerializedProperty property = serialized.FindProperty(propertyPath);
		if (property == null)
		{
			AddViolation(report, ChipClass, assetPath, RuleUsagePointTierStyle, targetPath, propertyPath, "<missing>", expectedLabel, false);
			return;
		}
		if (property.intValue != expected)
		{
			AddViolation(report, ChipClass, assetPath, RuleUsagePointTierStyle, targetPath, propertyPath, formatter(property.intValue), expectedLabel, false);
		}
	}

	private static void CheckChipFloat(GuardReport report, string assetPath, string targetPath, SerializedObject serialized, string propertyPath, float expected)
	{
		SerializedProperty property = serialized.FindProperty(propertyPath);
		if (property == null)
		{
			AddViolation(report, ChipClass, assetPath, RuleUsagePointTierStyle, targetPath, propertyPath, "<missing>", FormatFloat(expected), false);
			return;
		}
		CheckChipFloatValue(report, assetPath, targetPath, propertyPath, property.floatValue, expected);
	}

	private static void CheckChipFloatValue(GuardReport report, string assetPath, string targetPath, string propertyPath, float observed, float expected)
	{
		if (Mathf.Abs(observed - expected) > FloatTolerance)
		{
			AddViolation(report, ChipClass, assetPath, RuleUsagePointTierStyle, targetPath, propertyPath, FormatFloat(observed), FormatFloat(expected), false);
		}
	}

	private static void CheckChipVector2(GuardReport report, string assetPath, string targetPath, string propertyPath, Vector2 observed, Vector2 expected)
	{
		CheckChipVector2Value(report, assetPath, targetPath, propertyPath, observed, expected);
	}

	private static void CheckChipVector2Value(GuardReport report, string assetPath, string targetPath, string propertyPath, Vector2 observed, Vector2 expected)
	{
		if (Mathf.Abs(observed.x - expected.x) > FloatTolerance || Mathf.Abs(observed.y - expected.y) > FloatTolerance)
		{
			AddViolation(report, ChipClass, assetPath, RuleUsagePointTierStyle, targetPath, propertyPath, FormatVector2(observed), FormatVector2(expected), false);
		}
	}

	private static void CheckChipColor(GuardReport report, string assetPath, string targetPath, SerializedObject serialized, string propertyPath, string expectedHex)
	{
		Color expected;
		if (!ColorUtility.TryParseHtmlString(expectedHex, out expected))
		{
			AddViolation(report, ChipClass, assetPath, RuleUsagePointTierStyle, targetPath, propertyPath, "<invalid expected color>", expectedHex, false);
			return;
		}
		SerializedProperty property = serialized.FindProperty(propertyPath);
		if (property == null)
		{
			AddViolation(report, ChipClass, assetPath, RuleUsagePointTierStyle, targetPath, propertyPath, "<missing>", expectedHex.ToUpperInvariant(), false);
			return;
		}
		Color observed = property.colorValue;
		if (!ColorsEqual(observed, expected))
		{
			AddViolation(report, ChipClass, assetPath, RuleUsagePointTierStyle, targetPath, propertyPath, FormatColorHex(observed), expectedHex.ToUpperInvariant(), false);
		}
	}

	private static string FormatColorHex(Color color)
	{
		return "#" + ColorUtility.ToHtmlStringRGBA(color);
	}

	private static string FormatVector2(Vector2 value)
	{
		return "(" + FormatFloat(value.x) + ", " + FormatFloat(value.y) + ")";
	}

	private static string FormatFontStyle(int value)
	{
		return value + " (" + (FontStyles)value + ")";
	}

	private static string FormatHorizontalAlignment(int value)
	{
		return value + " (" + (HorizontalAlignmentOptions)value + ")";
	}

	private static string FormatVerticalAlignment(int value)
	{
		return value + " (" + (VerticalAlignmentOptions)value + ")";
	}

	private static string FormatDrawMode(int value)
	{
		return value + " (" + (SpriteDrawMode)value + ")";
	}

	private static string FormatAssetReference(UnityEngine.Object asset)
	{
		if (asset == null) return "<null>";
		string path = AssetDatabase.GetAssetPath(asset);
		return string.IsNullOrEmpty(path) ? asset.name : path;
	}

	private static Component FindRenderer(Transform child)
	{
		SpriteRenderer spriteRenderer = child.GetComponent<SpriteRenderer>();
		if (spriteRenderer != null) return spriteRenderer;
		return child.GetComponent<Image>();
	}

	private static void EvaluateLiteralPaletteOverrides(GameObject variantRoot, GameObject baseRoot, string variantPath, GuardReport report)
	{
		PropertyModification[] modifications = PrefabUtility.GetPropertyModifications(variantRoot);
		bool hasLabelFontColor = false;
		bool hasPanelColor = false;
		if (modifications != null)
		{
			foreach (PropertyModification modification in modifications)
			{
				if (modification == null || modification.target == null) continue;
				string targetPath = GetTargetPath(modification.target);
				if (targetPath == "Label" && modification.propertyPath.StartsWith("m_fontColor", StringComparison.Ordinal)) hasLabelFontColor = true;
				if (targetPath == "Panel" && modification.propertyPath.StartsWith("m_Color", StringComparison.Ordinal)) hasPanelColor = true;
			}
		}
		else
		{
			// Plain scene instances do not expose an override list; fall back to resolved divergence so injected literal edits still fail.
			Color? labelColor = ReadLabelFontColor(variantRoot);
			Color? baseLabelColor = ReadLabelFontColor(baseRoot);
			hasLabelFontColor = labelColor.HasValue && baseLabelColor.HasValue && !ColorsEqual(labelColor.Value, baseLabelColor.Value);
			Color? panelColor = ReadPanelColor(variantRoot);
			Color? basePanelColor = ReadPanelColor(baseRoot);
			hasPanelColor = panelColor.HasValue && basePanelColor.HasValue && !ColorsEqual(panelColor.Value, basePanelColor.Value);
		}
		if (hasLabelFontColor)
		{
			ReportLiteralPaletteOverride("Label", "m_fontColor", ReadLabelFontColor(variantRoot), ReadLabelFontColor(baseRoot), variantPath, report);
		}
		if (hasPanelColor)
		{
			ReportLiteralPaletteOverride("Panel", "m_Color", ReadPanelColor(variantRoot), ReadPanelColor(baseRoot), variantPath, report);
		}
	}

	private static void ReportLiteralPaletteOverride(string targetPath, string propertyPath, Color? resolved, Color? baseColor, string variantPath, GuardReport report)
	{
		bool redundant = resolved.HasValue && baseColor.HasValue && ColorsEqual(resolved.Value, baseColor.Value);
		string observed = (resolved.HasValue ? FormatColor(resolved.Value) : "<missing>") + (redundant ? " (redundant ==base)" : " (divergent)");
		AddViolation(report, ChipClass, variantPath, RuleNoLiteralPaletteOverride, targetPath, propertyPath, observed, "no serialized literal override; PaletteTint drives this field", false, redundant);
		if (redundant)
		{
			report.CleanupCandidates.Add(new CleanupCandidate
			{
				ElementClass = ChipClass,
				AssetPath = variantPath,
				TargetPath = targetPath,
				PropertyPath = propertyPath,
				Observed = FormatColor(resolved.Value),
				BaseValue = FormatColor(baseColor.Value),
				Note = "redundant PaletteTint-driven literal override (equals base); zero-risk cleanup candidate"
			});
		}
	}

	private static Color? ReadLabelFontColor(GameObject root)
	{
		Transform labelTransform = root.transform.Find("Label");
		if (labelTransform == null) return null;
		TMP_Text label = labelTransform.GetComponent<TMP_Text>();
		if (label == null) return null;
		SerializedProperty property = new SerializedObject(label).FindProperty("m_fontColor");
		return property != null ? property.colorValue : (Color?)null;
	}

	private static Color? ReadPanelColor(GameObject root)
	{
		Transform panelTransform = root.transform.Find("Panel");
		if (panelTransform == null) return null;
		Component renderer = FindRenderer(panelTransform);
		if (renderer == null) return null;
		SerializedProperty property = new SerializedObject(renderer).FindProperty("m_Color");
		return property != null ? property.colorValue : (Color?)null;
	}

	private static void CompareWorldButtonPhysButtonFields(GameObject variantRoot, GameObject baseRoot, string variantPath, GuardReport report)
	{
		PhysButton variantButton = variantRoot.GetComponent<PhysButton>();
		PhysButton baseButton = baseRoot.GetComponent<PhysButton>();
		if (variantButton == null || baseButton == null) return;
		var variantSerialized = new SerializedObject(variantButton);
		var baseSerialized = new SerializedObject(baseButton);
		SerializedProperty iterator = variantSerialized.GetIterator();
		bool enterChildren = true;
		while (iterator.NextVisible(enterChildren))
		{
			enterChildren = false;
			string propertyName = iterator.name;
			if (IgnoredPhysButtonFields.Contains(propertyName) || MotionFields.Contains(propertyName)) continue;
			SerializedProperty baseProperty = baseSerialized.FindProperty(iterator.propertyPath);
			if (baseProperty == null)
			{
				AddViolation(report, WorldButtonClass, variantPath, RuleProtectedStyleEqualsBase, "$root", iterator.propertyPath, FormatSerializedProperty(iterator, variantRoot), "<missing on base>", false);
				continue;
			}
			if (!SerializedPropertyValuesEqual(iterator, baseProperty, variantRoot, baseRoot))
			{
				AddViolation(report, WorldButtonClass, variantPath, RuleProtectedStyleEqualsBase, "$root", iterator.propertyPath, FormatSerializedProperty(iterator, variantRoot), FormatSerializedProperty(baseProperty, baseRoot), false);
			}
		}
	}

	private static bool SerializedPropertyValuesEqual(SerializedProperty a, SerializedProperty b, GameObject aRoot, GameObject bRoot)
	{
		if (a.propertyType != b.propertyType) return false;
		switch (a.propertyType)
		{
			case SerializedPropertyType.Float:
				return Mathf.Abs(a.floatValue - b.floatValue) <= FloatTolerance;
			case SerializedPropertyType.Integer:
				return a.intValue == b.intValue;
			case SerializedPropertyType.Boolean:
				return a.boolValue == b.boolValue;
			case SerializedPropertyType.String:
				return string.Equals(a.stringValue, b.stringValue, StringComparison.Ordinal);
			case SerializedPropertyType.ObjectReference:
				return string.Equals(FormatObjectReference(a.objectReferenceValue, aRoot), FormatObjectReference(b.objectReferenceValue, bRoot), StringComparison.Ordinal);
			case SerializedPropertyType.Color:
				return ColorsEqual(a.colorValue, b.colorValue);
			case SerializedPropertyType.Enum:
				return a.intValue == b.intValue;
			default:
				return string.Equals(a.ToString(), b.ToString(), StringComparison.Ordinal);
		}
	}

	private static string FormatSerializedProperty(SerializedProperty property, GameObject root)
	{
		switch (property.propertyType)
		{
			case SerializedPropertyType.Float:
				return FormatFloat(property.floatValue);
			case SerializedPropertyType.Integer:
				return property.intValue.ToString(CultureInfo.InvariantCulture);
			case SerializedPropertyType.Boolean:
				return property.boolValue ? "True" : "False";
			case SerializedPropertyType.String:
				return property.stringValue.Length == 0 ? "<empty>" : property.stringValue;
			case SerializedPropertyType.ObjectReference:
				return FormatObjectReference(property.objectReferenceValue, root);
			case SerializedPropertyType.Color:
				return FormatColor(property.colorValue);
			case SerializedPropertyType.Enum:
				return property.intValue.ToString(CultureInfo.InvariantCulture);
			default:
				return property.ToString();
		}
	}

	private static string FormatObjectReference(UnityEngine.Object value, GameObject root)
	{
		if (value == null) return "<null>";
		Transform valueTransform = value is GameObject go ? go.transform : (value as Component) != null ? ((Component)value).transform : null;
		if (valueTransform != null && root != null)
		{
			bool inside = false;
			Transform cursor = valueTransform;
			while (cursor != null)
			{
				if (cursor == root.transform)
				{
					inside = true;
					break;
				}
				cursor = cursor.parent;
			}
			if (inside)
			{
				string relativePath = GetRelativePath(valueTransform, root.transform);
				Component component = value as Component;
				return component != null ? relativePath + " (" + component.GetType().Name + ")" : relativePath;
			}
		}
		string assetPath = AssetDatabase.GetAssetPath(value);
		return string.IsNullOrEmpty(assetPath) ? value.name : assetPath;
	}

	private static string GetRelativePath(Transform transform, Transform root)
	{
		var parts = new List<string>();
		Transform cursor = transform;
		while (cursor != null && cursor != root)
		{
			parts.Add(cursor.name);
			cursor = cursor.parent;
		}
		if (cursor != root) return transform.name;
		parts.Reverse();
		return parts.Count == 0 ? "$root" : string.Join("/", parts);
	}

	private static void CollectWorldButtonCleanupCandidates(string variantPath, GameObject variantRoot, GameObject baseRoot, GuardReport report)
	{
		PropertyModification[] modifications = PrefabUtility.GetPropertyModifications(variantRoot);
		if (modifications == null) return;
		PhysButton variantButton = variantRoot.GetComponent<PhysButton>();
		PhysButton baseButton = baseRoot.GetComponent<PhysButton>();
		if (variantButton == null || baseButton == null) return;
		var variantSerialized = new SerializedObject(variantButton);
		var baseSerialized = new SerializedObject(baseButton);
		foreach (PropertyModification modification in modifications)
		{
			if (modification == null || modification.target == null) continue;
			if (!(modification.target is PhysButton)) continue;
			SerializedProperty variantProperty = variantSerialized.FindProperty(modification.propertyPath);
			SerializedProperty baseProperty = baseSerialized.FindProperty(modification.propertyPath);
			if (variantProperty == null || baseProperty == null) continue;
			string note;
			if (MotionFields.Contains(modification.propertyPath))
			{
				if (Mathf.Abs(variantProperty.floatValue - baseProperty.floatValue) > MotionTolerance) continue;
				note = "redundant PhysButton motion override (equals base); zero-risk cleanup candidate";
			}
			else
			{
				if (IgnoredPhysButtonFields.Contains(modification.propertyPath)) continue;
				SerializedPropertyType type = variantProperty.propertyType;
				if (type != SerializedPropertyType.Float && type != SerializedPropertyType.Integer && type != SerializedPropertyType.Boolean
					&& type != SerializedPropertyType.String && type != SerializedPropertyType.Enum) continue;
				if (!SerializedPropertyValuesEqual(variantProperty, baseProperty, variantRoot, baseRoot)) continue;
				note = "redundant PhysButton override (equals base); zero-risk cleanup candidate";
			}
			report.CleanupCandidates.Add(new CleanupCandidate
			{
				ElementClass = WorldButtonClass,
				AssetPath = variantPath,
				TargetPath = "$root",
				PropertyPath = modification.propertyPath,
				Observed = FormatSerializedProperty(variantProperty, variantRoot),
				BaseValue = FormatSerializedProperty(baseProperty, baseRoot),
				Note = note
			});
		}
	}

	private static void CollectWarnings(ElementClassDefinition definition, string assetPath, GameObject root, GuardReport report)
	{
		PropertyModification[] modifications = PrefabUtility.GetPropertyModifications(root);
		if (modifications == null) return;
		foreach (PropertyModification modification in modifications)
		{
			if (modification == null || modification.target == null) continue;
			string targetPath = GetTargetPath(modification.target);
			string propertyPath = modification.propertyPath;
			if (IsWhitelistedOverride(propertyPath)) continue;
			if (definition.elementClass == ChipClass && IsChipRuleManagedOverride(targetPath, propertyPath, modification.target)) continue;
			if (definition.elementClass == WorldButtonClass && modification.target is PhysButton) continue;
			string value = modification.value ?? string.Empty;
			report.Warnings.Add(new StyleWarning
			{
				ElementClass = definition.elementClass,
				AssetPath = assetPath,
				TargetPath = targetPath,
				PropertyPath = propertyPath,
				Value = value
			});
		}
	}

	private static bool IsWhitelistedOverride(string propertyPath)
	{
		if (WhitelistedPropertyNames.Contains(propertyPath)) return true;
		foreach (string prefix in WhitelistedPropertyPrefixes)
		{
			if (propertyPath.StartsWith(prefix, StringComparison.Ordinal)) return true;
		}
		return false;
	}

	private static bool IsChipRuleManagedOverride(string targetPath, string propertyPath, UnityEngine.Object target)
	{
		if (targetPath == "Label")
		{
			if (propertyPath == "m_fontSize" || propertyPath == "m_fontSizeBase" || propertyPath == "m_fontAsset" || propertyPath == "m_lineSpacing" || propertyPath == "m_characterSpacing" || propertyPath == "m_fontStyle" || propertyPath == "m_HorizontalAlignment" || propertyPath == "m_VerticalAlignment") return true;
			if (propertyPath.StartsWith("m_fontColor", StringComparison.Ordinal)) return true;
		}
		if (targetPath == "Panel")
		{
			if (propertyPath.StartsWith("m_Color", StringComparison.Ordinal) || propertyPath == "m_Sprite" || propertyPath == "m_DrawMode" || propertyPath == "m_Size") return true;
			if (propertyPath == "m_Materials.Array.data[0]") return true;
		}
		if (target != null && target.GetType().Name == "PaletteTint" && propertyPath == "slot") return true;
		return false;
	}

	private static string GetTargetPath(UnityEngine.Object target)
	{
		Transform transform = target is GameObject gameObject ? gameObject.transform : (target as Component) != null ? ((Component)target).transform : null;
		if (transform == null) return "$external";
		var parts = new List<string>();
		Transform cursor = transform;
		while (cursor != null && cursor.parent != null)
		{
			parts.Add(cursor.name);
			cursor = cursor.parent;
		}
		parts.Reverse();
		return parts.Count == 0 ? "$root" : string.Join("/", parts);
	}

	private static StyleViolation AddViolation(GuardReport report, string elementClass, string assetPath, string ruleId, string targetPath, string propertyPath, string observed, string expected, bool hardFail, bool redundant = false)
	{
		var violation = new StyleViolation
		{
			ElementClass = elementClass,
			AssetPath = assetPath,
			RuleId = ruleId,
			TargetPath = targetPath,
			PropertyPath = propertyPath,
			Observed = observed,
			Expected = expected,
			HardFail = hardFail || IsHardFailRule(ruleId),
			Redundant = redundant
		};
		report.Violations.Add(violation);
		return violation;
	}

	private static string FormatFloat(float value)
	{
		return value.ToString("R", CultureInfo.InvariantCulture);
	}

	private static string FormatColor(Color color)
	{
		return "(r=" + FormatFloat(color.r) + ", g=" + FormatFloat(color.g) + ", b=" + FormatFloat(color.b) + ", a=" + FormatFloat(color.a) + ")";
	}

	private static bool ColorsEqual(Color a, Color b)
	{
		return Mathf.Abs(a.r - b.r) <= FloatTolerance
			&& Mathf.Abs(a.g - b.g) <= FloatTolerance
			&& Mathf.Abs(a.b - b.b) <= FloatTolerance
			&& Mathf.Abs(a.a - b.a) <= FloatTolerance;
	}

	public static List<string> ValidateAgainstBaseline(GuardReport report, StyleBaselineDocument baseline, string onlyAssetPath = null)
	{
		var errors = new List<string>();
		if (report == null) return errors;
		if (baseline == null)
		{
			errors.Add("[Baseline] " + BaselineAssetPath + " is missing or not valid JSON.");
			return errors;
		}

		StyleBaselineEntry[] rawEntries = baseline.entries ?? new StyleBaselineEntry[0];
		var baselineByKey = new Dictionary<string, StyleBaselineEntry>(StringComparer.Ordinal);
		foreach (StyleBaselineEntry entry in rawEntries)
		{
			if (entry == null) continue;
			if (onlyAssetPath != null && entry.assetPath != onlyAssetPath) continue;
			string key = MakeKey(entry.elementClass, entry.assetPath, entry.ruleId, entry.targetPath, entry.propertyPath);
			if (IsHardFailRule(entry.ruleId))
			{
				errors.Add("[InvalidBaseline] hard-fail rule '" + entry.ruleId + "' cannot be baselined: " + DescribeEntry(entry) + "\n  Delete this entry; hard-fail rules must stay at zero violations.");
				continue;
			}
			if (baselineByKey.ContainsKey(key))
			{
				errors.Add("[DuplicateBaseline] duplicate baseline key " + key + ":\n" + Indent(JsonUtility.ToJson(entry, true)));
				continue;
			}
			baselineByKey.Add(key, entry);
		}

		var currentKeys = new HashSet<string>(StringComparer.Ordinal);
		foreach (StyleViolation violation in report.Violations)
		{
			if (onlyAssetPath != null && violation.AssetPath != onlyAssetPath) continue;
			if (violation.HardFail)
			{
				errors.Add("[HardFail] " + DescribeViolation(violation) + "\n  Hard-fail rules cannot be baselined; fix the asset.");
				continue;
			}
			string key = violation.Key;
			currentKeys.Add(key);
			StyleBaselineEntry baselineEntry;
			if (!baselineByKey.TryGetValue(key, out baselineEntry))
			{
				errors.Add("[NewViolation] " + DescribeViolation(violation) + "\n  Paste this entry into " + BaselineAssetPath + ":\n" + Indent(violation.ToBaselineJson()));
			}
			else if (!string.Equals(violation.Observed, baselineEntry.observed, StringComparison.Ordinal) || !string.Equals(violation.Expected, baselineEntry.expected, StringComparison.Ordinal))
			{
				errors.Add("[ChangedViolation] " + DescribeViolation(violation) + "\n  baseline observed=" + baselineEntry.observed + " expected=" + baselineEntry.expected + "\n  Replace the matching baseline entry with:\n" + Indent(violation.ToBaselineJson()));
			}
		}

		foreach (KeyValuePair<string, StyleBaselineEntry> pair in baselineByKey)
		{
			if (currentKeys.Contains(pair.Key)) continue;
			errors.Add("[StaleBaseline] baseline entry no longer matches any current violation: " + DescribeEntry(pair.Value) + "\n  Delete this entry from " + BaselineAssetPath + ":\n" + Indent(JsonUtility.ToJson(pair.Value, true)));
		}
		return errors;
	}

	private static string DescribeViolation(StyleViolation violation)
	{
		return violation.ElementClass + " " + violation.AssetPath + " :: " + violation.RuleId + " " + violation.TargetPath + "." + violation.PropertyPath + " observed=" + violation.Observed + " expected=" + violation.Expected;
	}

	private static string DescribeEntry(StyleBaselineEntry entry)
	{
		return entry.elementClass + " " + entry.assetPath + " :: " + entry.ruleId + " " + entry.targetPath + "." + entry.propertyPath + " observed=" + entry.observed + " expected=" + entry.expected;
	}

	private static string Indent(string text)
	{
		return "    " + (text ?? string.Empty).Replace("\n", "\n    ").Replace("\r", string.Empty);
	}

	public static string BuildBaselineJson(GuardReport report)
	{
		var entries = report.Violations
			.Where(v => !v.HardFail)
			.Select(v => v.ToBaselineEntry())
			.OrderBy(e => MakeKey(e.elementClass, e.assetPath, e.ruleId, e.targetPath, e.propertyPath), StringComparer.Ordinal)
			.ToArray();
		var document = new StyleBaselineDocument
		{
			schemaVersion = 1,
			description = "Existing UI element style drift accepted by the UIElementStyleGuardTests ratchet. New drift must fail; stale entries must be deleted. Regenerate per-entry snippets from the test failure message or the Tools/UI/UI Style Drift Report menu.",
			entries = entries
		};
		return JsonUtility.ToJson(document, true);
	}

	public static string BuildReportText(GuardReport report, StyleBaselineDocument baseline = null)
	{
		var builder = new StringBuilder();
		builder.AppendLine("=== UI Element Style Drift Report ===");
		if (report == null)
		{
			builder.AppendLine("No report available.");
			return builder.ToString();
		}
		builder.AppendLine("Discovered variants: " + report.TotalVariantCount);
		foreach (ElementClassResult classResult in report.Classes)
		{
			builder.AppendLine("  [" + classResult.Definition.elementClass + "] variants=" + classResult.DiscoveredVariantCount + " known=" + (classResult.Definition.knownVariants == null ? 0 : classResult.Definition.knownVariants.Length) + " missingKnown=" + classResult.KnownVariantsMissing.Count);
			foreach (string missing in classResult.KnownVariantsMissing)
			{
				builder.AppendLine("    MISSING known variant: " + missing);
			}
		}

		int hardFailCount = report.Violations.Count(v => v.HardFail);
		int baselinableCount = report.Violations.Count(v => !v.HardFail);
		builder.AppendLine("Violations: " + report.Violations.Count + " (hard-fail=" + hardFailCount + ", baselined-eligible=" + baselinableCount + ")");
		var grouped = report.Violations
			.GroupBy(v => v.ElementClass + " | " + v.AssetPath)
			.OrderBy(g => g.Key, StringComparer.Ordinal);
		foreach (var group in grouped)
		{
			builder.AppendLine("  " + group.Key);
			foreach (StyleViolation violation in group.OrderBy(v => v.RuleId, StringComparer.Ordinal).ThenBy(v => v.TargetPath, StringComparer.Ordinal).ThenBy(v => v.PropertyPath, StringComparer.Ordinal))
			{
				builder.AppendLine("    " + (violation.HardFail ? "[HARD-FAIL] " : "[baseline] ") + violation.RuleId + " " + violation.TargetPath + "." + violation.PropertyPath + ": observed=" + violation.Observed + " expected=" + violation.Expected + (violation.Redundant ? " [redundant ==base]" : string.Empty));
			}
		}

		builder.AppendLine("Cleanup candidates (redundant overrides equal to base; zero-risk, not failing): " + report.CleanupCandidates.Count);
		foreach (CleanupCandidate candidate in report.CleanupCandidates.OrderBy(c => c.AssetPath, StringComparer.Ordinal).ThenBy(c => c.PropertyPath, StringComparer.Ordinal))
		{
			builder.AppendLine("  [" + candidate.ElementClass + "] " + candidate.AssetPath + " :: " + candidate.TargetPath + "." + candidate.PropertyPath + " = " + candidate.Observed + " (base=" + candidate.BaseValue + ") - " + candidate.Note);
		}

		builder.AppendLine("Unclassified overrides (warnings only, non-failing): " + report.Warnings.Count);
		foreach (StyleWarning warning in report.Warnings.OrderBy(w => w.AssetPath, StringComparer.Ordinal).ThenBy(w => w.TargetPath, StringComparer.Ordinal).ThenBy(w => w.PropertyPath, StringComparer.Ordinal))
		{
			builder.AppendLine("  [" + warning.ElementClass + "] " + warning.AssetPath + " :: " + warning.TargetPath + "." + warning.PropertyPath + " = " + warning.Value);
		}

		if (baseline != null)
		{
			List<string> errors = ValidateAgainstBaseline(report, baseline);
			builder.AppendLine("Baseline: entries=" + (baseline.entries == null ? 0 : baseline.entries.Length) + ", status=" + (errors.Count == 0 ? "OK" : errors.Count + " issue(s)"));
			foreach (string error in errors)
			{
				builder.AppendLine("  " + error.Replace("\r", string.Empty).Replace("\n", "\n  "));
			}
		}
		else
		{
			builder.AppendLine("Baseline: not loaded (" + BaselineAssetPath + ").");
		}
		return builder.ToString();
	}

	[MenuItem("Tools/UI/UI Style Drift Report")]
	public static void LogStyleDriftReport()
	{
		GuardReport report = EvaluateRepository();
		StyleBaselineDocument baseline = LoadBaseline();
		Debug.Log(BuildReportText(report, baseline));
	}
}
