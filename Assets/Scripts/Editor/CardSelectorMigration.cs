using System;
using System.Collections.Generic;
using System.Linq;
using DefaultNamespace;
using UnityEditor;
using UnityEngine;

/// <summary>Result of mapping one legacy effect's serialized fields to a CardSelector spec.</summary>
public sealed class CardSelectorMigrationResult
{
	public bool IsSelectorFamily;
	public bool AlreadySelector;
	public bool IsMigratable;
	public CardSelector Spec;
	public readonly List<string> BoundMethods = new List<string>();
	public readonly List<string> SelectorEntries = new List<string>();
	public readonly List<string> Errors = new List<string>();
	public readonly List<string> Notes = new List<string>();
}

/// <summary>
/// Pure legacy-to-selector mapping for prefab migration. It only produces a candidate spec or
/// blocking conflicts; CardSelectorMigrationTool owns asset reads/writes and menu actions.
/// The rules mirror the per-entry patches in BuryEffect/StageEffect/ExileEffect/ReviveEffect.
/// </summary>
public static class CardSelectorMigration
{
	private static readonly string[] BuryEntries =
	{
		"BuryCardsWithTag", "BuryMyCards", "BuryCardWithMaxAttack", "BuryCardWithMinAttack",
		"BuryMyCardsWithTag", "BuryTheirCards", "BuryTheirCardsWithTag", "BuryAllMyCards", "BuryNextXCards"
	};

	private static readonly string[] StageEntries =
	{
		"StageCardsWithTag", "StageMyCards", "StageMyTokens", "StageMyCardsWithTag",
		"StageTheirCardsWithTag", "StageAllFriendlyMinion", "StageTheirSpecificCard", "StageCardWithMaxAttack"
	};

	private static readonly string[] ExileEntries =
	{
		"ExileMyCards", "ExileTheirCards", "ExileRandomCards", "ExileMyCardsWithTag",
		"ExileTheirCardsWithTag", "ExileCardsWithTag", "ExileMyMinions", "ExileTheirMinions", "ExileMyCardsWithTypeID"
	};

	private static readonly string[] ReviveEntries =
	{
		"ReviveMyCards", "ReviveMyCardsWithTag", "ReviveTheirCards", "ReviveTheirCardsWithTag"
	};

	private static readonly string[] BuryTagEntries =
	{
		"BuryCardsWithTag", "BuryMyCardsWithTag", "BuryTheirCardsWithTag"
	};

	private static readonly string[] StageTagEntries =
	{
		"StageCardsWithTag", "StageMyCardsWithTag", "StageTheirCardsWithTag"
	};

	private static readonly string[] ReviveTagEntries =
	{
		"ReviveMyCardsWithTag", "ReviveTheirCardsWithTag"
	};

	public static CardSelectorMigrationResult Analyze(EffectScript effect, IEnumerable<string> boundMethodNames)
	{
		var result = new CardSelectorMigrationResult();
		var names = new List<string>();
		if (boundMethodNames != null)
		{
			foreach (var raw in boundMethodNames)
			{
				var name = NormalizeMethodName(raw);
				if (name != null && !names.Contains(name)) names.Add(name);
			}
		}
		names.Sort(StringComparer.Ordinal);
		result.BoundMethods.AddRange(names);
		if (effect == null)
		{
			result.Errors.Add("Effect is null.");
			return result;
		}

		Dictionary<string, string[]> aliases;
		HashSet<string> nonSelectors;
		if (effect is BuryEffect)
		{
			aliases = BuildAliases(BuryEntries, new Dictionary<string, string[]>
			{
				{ "BuryNextXCards_BasedOnAttack", new[] { "BuryNextXCards" } },
				{ "BuryMyCards_CountBasedOnFriendlyBuried", new[] { "BuryMyCards" } },
				{ "BuryMyCards_BasedOnIntSO", new[] { "BuryMyCards" } },
				{ "BuryTheirCards_BasedOnIntSO", new[] { "BuryTheirCards" } }
			});
			nonSelectors = new HashSet<string> { "BurySelf" };
		}
		else if (effect is StageEffect)
		{
			aliases = BuildAliases(StageEntries, new Dictionary<string, string[]>
			{
				{ "StageMyCards_BasedOnIntSO", new[] { "StageMyCards" } }
			});
			nonSelectors = new HashSet<string> { "StageSelf", "StageCardWithMostStatusEffect" };
		}
		else if (effect is ExileEffect)
		{
			aliases = BuildAliases(ExileEntries, new Dictionary<string, string[]>
			{
				{ "ExileMyCards_BasedOnIntSO", new[] { "ExileMyCards" } },
				{ "ExileTheirCards_BasedOnIntSO", new[] { "ExileTheirCards" } }
			});
			nonSelectors = new HashSet<string> { "ExileSelf" };
		}
		else if (effect is ReviveEffect)
		{
			aliases = BuildAliases(ReviveEntries, new Dictionary<string, string[]>
			{
				{ "ReviveMyCardsIfArmed", new[] { "ReviveMyCards" } },
				{ "FriendRiftRevealOrOverride", new[] { "ReviveTheirCards", "ReviveMyCards" } }
			});
			nonSelectors = new HashSet<string> { "ReviveSelf", "ArmRoundEndRevive" };
		}
		else
		{
			result.Notes.Add("Not a selector-capable effect: " + effect.GetType().Name);
			return result;
		}

		result.IsSelectorFamily = true;
		var entries = new HashSet<string>();
		foreach (var name in names)
		{
			string[] mapped;
			if (aliases.TryGetValue(name, out mapped))
			{
				foreach (var entry in mapped) entries.Add(entry);
			}
			else if (!nonSelectors.Contains(name))
			{
				result.Errors.Add("Unsupported bound method '" + name + "' on " + effect.GetType().Name +
					"; manual review required.");
			}
		}
		var orderedEntries = entries.OrderBy(e => e, StringComparer.Ordinal).ToList();
		result.SelectorEntries.AddRange(orderedEntries);

		result.AlreadySelector = GetUseTargetSelector(effect);
		if (result.AlreadySelector)
		{
			result.Notes.Add("Already uses targetSelector; skipped.");
			return result;
		}
		if (orderedEntries.Count == 0)
		{
			if (result.Errors.Count == 0)
				result.Notes.Add("No selector-capable methods are bound; no migration needed.");
			return result;
		}

		if (effect is BuryEffect buryEffect)
			BuildBurySpec(buryEffect, entries, result);
		else if (effect is StageEffect stageEffect)
			BuildStageSpec(stageEffect, entries, result);
		else if (effect is ExileEffect exileEffect)
			BuildExileSpec(exileEffect, entries, result);
		else if (effect is ReviveEffect reviveEffect)
			BuildReviveSpec(reviveEffect, entries, result);

		result.IsMigratable = result.Errors.Count == 0 && result.Spec != null;
		return result;
	}

	private static Dictionary<string, string[]> BuildAliases(string[] identities, Dictionary<string, string[]> wrappers)
	{
		var aliases = new Dictionary<string, string[]>();
		foreach (var entry in identities) aliases[entry] = new[] { entry };
		foreach (var pair in wrappers) aliases[pair.Key] = pair.Value;
		return aliases;
	}

	private static string NormalizeMethodName(string raw)
	{
		if (string.IsNullOrWhiteSpace(raw)) return null;
		var name = raw.Trim();
		var paren = name.IndexOf('(');
		if (paren > 0) name = name.Substring(0, paren).Trim();
		var dot = name.LastIndexOf('.');
		if (dot >= 0) name = name.Substring(dot + 1).Trim();
		return name.Length == 0 ? null : name;
	}

	private static bool GetUseTargetSelector(EffectScript effect)
	{
		if (effect is BuryEffect bury) return bury.useTargetSelector;
		if (effect is StageEffect stage) return stage.useTargetSelector;
		if (effect is ExileEffect exile) return exile.useTargetSelector;
		if (effect is ReviveEffect revive) return revive.useTargetSelector;
		return false;
	}

	private static bool HasAny(HashSet<string> entries, string[] names)
	{
		foreach (var name in names) if (entries.Contains(name)) return true;
		return false;
	}

	private static List<EnumStorage.Tag> CopyTags(List<EnumStorage.Tag> tags)
	{
		return tags != null ? new List<EnumStorage.Tag>(tags) : null;
	}

	private static void BuildBurySpec(BuryEffect effect, HashSet<string> entries, CardSelectorMigrationResult result)
	{
		var spec = new CardSelector
		{
			zone = CardSelector.SelectorZone.DeckSide,
			excludeBottomSlot = true,
			excludeTopSlot = false,
			includeRevealZone = false,
			minionMode = CardSelector.SelectorMinion.Exclude,
			excludeNeutral = true,
			excludeSelf = effect.excludeSelf,
			rarityFilter = CardSelector.SelectorRarity.Any,
			typeIDFilter = "",
			enhancedOnly = false,
			positiveAttackOnly = false,
			sort = CardSelector.SelectorSort.Random
		};
		var creatureReaders = new HashSet<string>
		{
			"BuryMyCards", "BuryTheirCards", "BuryCardWithMaxAttack", "BuryCardWithMinAttack"
		};
		spec.creatureFilter = entries.Any(creatureReaders.Contains)
			? effect.creatureFilter : EffectScript.EffectCreatureFilter.Any;
		if (entries.Contains("BuryCardWithMaxAttack") || entries.Contains("BuryCardWithMinAttack"))
			spec.side = effect.targetFriendly ? CardSelector.SelectorSide.Friendly : CardSelector.SelectorSide.Enemy;
		if (HasAny(entries, BuryTagEntries)) spec.tagFilter = CopyTags(effect.tagsToCheck);
		result.Spec = spec;
	}

	private static void BuildStageSpec(StageEffect effect, HashSet<string> entries, CardSelectorMigrationResult result)
	{
		var spec = new CardSelector
		{
			zone = CardSelector.SelectorZone.Anywhere,
			excludeTopSlot = true,
			excludeBottomSlot = false,
			includeRevealZone = false,
			minionMode = CardSelector.SelectorMinion.Exclude,
			excludeNeutral = true,
			excludeSelf = effect.excludeSelf,
			creatureFilter = EffectScript.EffectCreatureFilter.Any,
			rarityFilter = CardSelector.SelectorRarity.Any,
			sort = CardSelector.SelectorSort.Random,
			typeIDFilter = "",
			enhancedOnly = false,
			positiveAttackOnly = false
		};
		if (entries.Contains("StageMyCards"))
			spec.creatureFilter = effect.creatureFilter;
		if (entries.Contains("StageCardWithMaxAttack"))
		{
			var maxPickerFilter = effect.creatureOnly
				? EffectScript.EffectCreatureFilter.Creature : EffectScript.EffectCreatureFilter.Any;
			if (entries.Contains("StageMyCards") && effect.creatureFilter != maxPickerFilter)
			{
				result.Errors.Add("Stage creatureFilter conflict: StageMyCards needs legacy creatureFilter=" +
					effect.creatureFilter + " but StageCardWithMaxAttack needs legacy creatureOnly=" + effect.creatureOnly +
					" (creatureFilter=" + maxPickerFilter + "). Split these entries onto separate components or migrate manually.");
			}
			spec.creatureFilter = maxPickerFilter;
			spec.side = effect.targetFriendly ? CardSelector.SelectorSide.Friendly : CardSelector.SelectorSide.Enemy;
		}
		if (HasAny(entries, StageTagEntries))
			spec.tagFilter = new List<EnumStorage.Tag> { effect.tagToCheck };
		result.Spec = spec;
	}

	private static void BuildExileSpec(ExileEffect effect, HashSet<string> entries, CardSelectorMigrationResult result)
	{
		var spec = new CardSelector
		{
			zone = CardSelector.SelectorZone.Anywhere,
			excludeSelf = false,
			minionMode = CardSelector.SelectorMinion.Any,
			excludeBottomSlot = false,
			excludeTopSlot = false,
			includeRevealZone = false,
			excludeNeutral = true,
			creatureFilter = EffectScript.EffectCreatureFilter.Any,
			rarityFilter = CardSelector.SelectorRarity.Any,
			sort = CardSelector.SelectorSort.Random,
			typeIDFilter = "",
			enhancedOnly = false,
			positiveAttackOnly = false
		};
		if (entries.Contains("ExileCardsWithTag") || entries.Contains("ExileMyCardsWithTag") ||
			entries.Contains("ExileTheirCardsWithTag"))
			spec.tagFilter = new List<EnumStorage.Tag> { effect.tagToCheck };

		if (entries.Contains("ExileMyCardsWithTypeID"))
		{
			var so = effect.cardTypeIDSO;
			if (so == null)
			{
				result.Errors.Add("ExileMyCardsWithTypeID has no cardTypeIDSO: legacy matched nothing, but an empty " +
					"selector typeIDFilter means no filter (would match everything). Wire the StringSO before migrating.");
			}
			else if (string.IsNullOrEmpty(so.value))
			{
				result.Errors.Add("ExileMyCardsWithTypeID cardTypeIDSO.value is empty: legacy compared cardTypeID to " +
					"the empty string, while an empty selector typeIDFilter means no filter. Cannot preserve parity.");
			}
			else
			{
				spec.typeIDFilter = so.value;
				var otherEntries = entries.Where(e => e != "ExileMyCardsWithTypeID").OrderBy(e => e, StringComparer.Ordinal).ToList();
				if (otherEntries.Count > 0)
				{
					result.Errors.Add("Exile typeIDFilter conflict: ExileMyCardsWithTypeID needs typeIDFilter='" + so.value +
						"' but other bound entries (" + string.Join(", ", otherEntries) +
						") would inherit that serialized filter and change legacy behavior. Split them or migrate manually.");
				}
			}
		}
		result.Spec = spec;
	}

	private static void BuildReviveSpec(ReviveEffect effect, HashSet<string> entries, CardSelectorMigrationResult result)
	{
		var spec = new CardSelector
		{
			zone = CardSelector.SelectorZone.GraveSide,
			side = CardSelector.SelectorSide.Friendly,
			minionMode = CardSelector.SelectorMinion.Exclude,
			excludeNeutral = true,
			excludePassive = true,
			includeRevealZone = false,
			excludeBottomSlot = false,
			excludeTopSlot = false,
			excludeSelf = effect.excludeSelf,
			positiveAttackOnly = false
		};
		switch (effect.creatureFilter)
		{
			case ReviveEffect.CreatureFilter.Creature: spec.creatureFilter = EffectScript.EffectCreatureFilter.Creature; break;
			case ReviveEffect.CreatureFilter.Phenomenon: spec.creatureFilter = EffectScript.EffectCreatureFilter.Phenomenon; break;
			case ReviveEffect.CreatureFilter.Token: spec.creatureFilter = EffectScript.EffectCreatureFilter.Token; break;
			default: spec.creatureFilter = EffectScript.EffectCreatureFilter.Any; break;
		}
		switch (effect.rarityFilter)
		{
			case ReviveEffect.ReviveRarityFilter.Common: spec.rarityFilter = CardSelector.SelectorRarity.Common; break;
			case ReviveEffect.ReviveRarityFilter.Uncommon: spec.rarityFilter = CardSelector.SelectorRarity.Uncommon; break;
			case ReviveEffect.ReviveRarityFilter.Rare: spec.rarityFilter = CardSelector.SelectorRarity.Rare; break;
			default: spec.rarityFilter = CardSelector.SelectorRarity.Any; break;
		}
		switch (effect.sortBy)
		{
			case ReviveEffect.ReviveSortBy.MaxAttack: spec.sort = CardSelector.SelectorSort.MaxAttack; break;
			case ReviveEffect.ReviveSortBy.MaxExtraAttackTimes: spec.sort = CardSelector.SelectorSort.MaxExtraAttackTimes; break;
			default: spec.sort = CardSelector.SelectorSort.Random; break;
		}
		spec.typeIDFilter = effect.typeIDFilter ?? "";
		spec.enhancedOnly = effect.onlyEnhanced;
		if (HasAny(entries, ReviveTagEntries)) spec.tagFilter = CopyTags(effect.tagsToCheck);
		result.Spec = spec;
	}
}

/// <summary>Per-component migration report used by validation, apply, tests and editor logs.</summary>
public sealed class CardSelectorComponentReport
{
	public string PrefabPath;
	public string ComponentPath;
	public string EffectType;
	public bool IsSelectorFamily;
	public bool AlreadySelector;
	public bool IsMigratable;
	public readonly List<string> BoundMethods = new List<string>();
	public readonly List<string> SelectorEntries = new List<string>();
	public readonly List<string> Errors = new List<string>();
	public readonly List<string> Notes = new List<string>();
	public EffectScript Effect;
	public CardSelectorMigrationResult Analysis;

	public bool IsEligible
	{
		get { return IsSelectorFamily && !AlreadySelector && IsMigratable; }
	}
}

public sealed class CardSelectorPrefabReport
{
	public string PrefabPath;
	public string Error;
	public bool Applied;
	public bool Changed;
	public int MigratedComponents;
	public readonly List<CardSelectorComponentReport> Components = new List<CardSelectorComponentReport>();

	public int EligibleCount { get { return Components.Count(c => c.IsEligible); } }
	public int ConflictCount { get { return Components.Count(c => c.IsSelectorFamily && !c.AlreadySelector && c.Errors.Count > 0); } }
	public int AlreadySelectorCount { get { return Components.Count(c => c.AlreadySelector); } }
	public int SkippedCount
	{
		get
		{
			return Components.Count(c => c.IsSelectorFamily && !c.AlreadySelector && c.Errors.Count == 0 && c.SelectorEntries.Count == 0);
		}
	}
}

public sealed class CardSelectorBatchReport
{
	public string Root;
	public bool ApplyRequested;
	public string Error;
	public readonly List<CardSelectorPrefabReport> Prefabs = new List<CardSelectorPrefabReport>();
	public int Components { get { return Prefabs.Sum(p => p.Components.Count); } }
	public int EligibleCount { get { return Prefabs.Sum(p => p.EligibleCount); } }
	public int ConflictCount { get { return Prefabs.Sum(p => p.ConflictCount); } }
	public int AlreadySelectorCount { get { return Prefabs.Sum(p => p.AlreadySelectorCount); } }
	public int SkippedCount { get { return Prefabs.Sum(p => p.SkippedCount); } }
	public int MigratedComponentCount { get { return Prefabs.Sum(p => p.MigratedComponents); } }
}

/// <summary>Reads UnityEvent target bindings without instantiating or running the prefab.</summary>
public static class CardSelectorBindingScanner
{
	public static Dictionary<EffectScript, List<string>> CollectBoundMethods(GameObject root)
	{
		var result = new Dictionary<EffectScript, List<string>>();
		if (root == null) return result;
		foreach (var behaviour in root.GetComponentsInChildren<MonoBehaviour>(true))
		{
			if (behaviour == null) continue;
			var serialized = new SerializedObject(behaviour);
			var iterator = serialized.GetIterator();
			while (iterator.NextVisible(true))
			{
				if (iterator.propertyType != SerializedPropertyType.Generic || iterator.name != "m_PersistentCalls") continue;
				var calls = iterator.FindPropertyRelative("m_Calls");
				if (calls == null || !calls.isArray) continue;
				for (var i = 0; i < calls.arraySize; i++)
				{
					var call = calls.GetArrayElementAtIndex(i);
					var targetProperty = call.FindPropertyRelative("m_Target");
					var methodProperty = call.FindPropertyRelative("m_MethodName");
					if (targetProperty == null || methodProperty == null) continue;
					var target = targetProperty.objectReferenceValue;
					if (target == null) continue;
					var method = NormalizeMethodName(methodProperty.stringValue);
					if (method == null) continue;
					if (target is EffectScript effect)
					{
						Add(result, effect, method);
					}
					else if (target is GameObject targetObject)
					{
						foreach (var effectComponent in targetObject.GetComponents<EffectScript>())
							Add(result, effectComponent, method);
					}
				}
			}
		}
		foreach (var list in result.Values) list.Sort(StringComparer.Ordinal);
		return result;
	}

	private static void Add(Dictionary<EffectScript, List<string>> map, EffectScript effect, string method)
	{
		List<string> list;
		if (!map.TryGetValue(effect, out list))
		{
			list = new List<string>();
			map[effect] = list;
		}
		if (!list.Contains(method)) list.Add(method);
	}

	private static string NormalizeMethodName(string raw)
	{
		if (string.IsNullOrWhiteSpace(raw)) return null;
		var name = raw.Trim();
		var paren = name.IndexOf('(');
		if (paren > 0) name = name.Substring(0, paren).Trim();
		var dot = name.LastIndexOf('.');
		if (dot >= 0) name = name.Substring(dot + 1).Trim();
		return name.Length == 0 ? null : name;
	}
}

/// <summary>
/// Editor-only validation and migration entry points. Validate never writes assets; Apply only
/// flips components whose mapping is conflict-free, using LoadPrefabContents/SaveAsPrefabAsset.
/// </summary>
public static class CardSelectorMigrationTool
{
	public const string DefaultRoot = "Assets/Prefabs/Cards";
	private static readonly HashSet<string> ExcludedScopeFolders = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
	{
		"_DEPRECATED", "_DONT INCLUDE", "-1_Test", "_Recycle Bin", "_Test Cards"
	};

	public static bool IsInDefaultScope(string prefabPath)
	{
		if (string.IsNullOrEmpty(prefabPath)) return false;
		var segments = prefabPath.Replace('\\', '/').Split('/');
		for (var i = 0; i < segments.Length; i++)
		{
			if (ExcludedScopeFolders.Contains(segments[i])) return false;
		}
		return true;
	}

	[MenuItem("Tools/Card Selector/Validate Legacy Migration")]
	public static void ValidateAllMenu()
	{
		var report = Scan(DefaultRoot, false);
		LogReport(report);
	}

	[MenuItem("Tools/Card Selector/Migrate Eligible Prefabs")]
	public static void MigrateAllMenu()
	{
		var validation = Scan(DefaultRoot, false);
		LogReport(validation);
		if (validation.EligibleCount == 0)
		{
			Debug.Log("[CardSelectorMigration] No eligible legacy components to migrate.");
			return;
		}
		if (!EditorUtility.DisplayDialog("Migrate Legacy Target Selectors",
			"Migrate " + validation.EligibleCount + " eligible component(s) across " +
			validation.Prefabs.Count(p => p.EligibleCount > 0) + " prefab(s)? Conflicts are skipped and never written.",
			"Migrate", "Cancel"))
			return;
		var applied = Scan(DefaultRoot, true);
		LogReport(applied);
	}

	public static CardSelectorBatchReport Scan(string root, bool apply)
	{
		var report = new CardSelectorBatchReport { Root = root, ApplyRequested = apply };
		if (string.IsNullOrEmpty(root) || !AssetDatabase.IsValidFolder(root))
		{
			report.Error = "Invalid prefab root folder: " + root;
			return report;
		}
		var paths = AssetDatabase.FindAssets("t:Prefab", new[] { root })
			.Select(AssetDatabase.GUIDToAssetPath)
			.Where(p => !string.IsNullOrEmpty(p) && IsInDefaultScope(p))
			.Distinct()
			.OrderBy(p => p, StringComparer.Ordinal)
			.ToList();
		foreach (var path in paths) report.Prefabs.Add(AnalyzePrefab(path, apply));
		return report;
	}

	public static CardSelectorPrefabReport AnalyzePrefab(string prefabPath, bool apply)
	{
		if (!apply)
		{
			var asset = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
			if (asset == null)
			{
				var missing = new CardSelectorPrefabReport { PrefabPath = prefabPath, Error = "Prefab could not be loaded." };
				return missing;
			}
			return AnalyzeLoaded(asset, prefabPath);
		}

		var report = new CardSelectorPrefabReport { PrefabPath = prefabPath };
		GameObject root = null;
		try
		{
			root = PrefabUtility.LoadPrefabContents(prefabPath);
			if (root == null)
			{
				report.Error = "PrefabUtility.LoadPrefabContents returned null.";
				return report;
			}
			report = AnalyzeLoaded(root, prefabPath);
			var migrated = 0;
			foreach (var component in report.Components)
			{
				if (!component.IsEligible) continue;
				var spec = component.Analysis.Spec.Clone();
				if (component.Effect is BuryEffect bury)
				{
					bury.useTargetSelector = true;
					bury.targetSelector = spec;
				}
				else if (component.Effect is StageEffect stage)
				{
					stage.useTargetSelector = true;
					stage.targetSelector = spec;
				}
				else if (component.Effect is ExileEffect exile)
				{
					exile.useTargetSelector = true;
					exile.targetSelector = spec;
				}
				else if (component.Effect is ReviveEffect revive)
				{
					revive.useTargetSelector = true;
					revive.targetSelector = spec;
				}
				EditorUtility.SetDirty(component.Effect);
				migrated++;
			}
			if (migrated > 0)
			{
				PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
				report.Applied = true;
				report.Changed = true;
				report.MigratedComponents = migrated;
			}
		}
		finally
		{
			if (root != null) PrefabUtility.UnloadPrefabContents(root);
		}
		return report;
	}

	private static CardSelectorPrefabReport AnalyzeLoaded(GameObject root, string prefabPath)
	{
		var report = new CardSelectorPrefabReport { PrefabPath = prefabPath };
		var bindings = CardSelectorBindingScanner.CollectBoundMethods(root);
		foreach (var effect in root.GetComponentsInChildren<EffectScript>(true))
		{
			List<string> methods;
			if (!bindings.TryGetValue(effect, out methods)) methods = new List<string>();
			var analysis = CardSelectorMigration.Analyze(effect, methods);
			if (!analysis.IsSelectorFamily) continue;
			var component = new CardSelectorComponentReport
			{
				PrefabPath = prefabPath,
				ComponentPath = BuildTransformPath(effect.transform, root.transform),
				EffectType = effect.GetType().Name,
				IsSelectorFamily = analysis.IsSelectorFamily,
				AlreadySelector = analysis.AlreadySelector,
				IsMigratable = analysis.IsMigratable,
				Effect = effect,
				Analysis = analysis
			};
			component.BoundMethods.AddRange(analysis.BoundMethods);
			component.SelectorEntries.AddRange(analysis.SelectorEntries);
			component.Errors.AddRange(analysis.Errors);
			component.Notes.AddRange(analysis.Notes);
			report.Components.Add(component);
		}
		return report;
	}

	private static string BuildTransformPath(Transform target, Transform root)
	{
		var names = new List<string>();
		var current = target;
		while (current != null)
		{
			names.Add(current.name);
			if (current == root) break;
			current = current.parent;
		}
		names.Reverse();
		return string.Join("/", names);
	}

	private static void LogReport(CardSelectorBatchReport report)
	{
		if (!string.IsNullOrEmpty(report.Error))
		{
			Debug.LogError("[CardSelectorMigration] " + report.Error);
			return;
		}
		Debug.Log("[CardSelectorMigration] " + (report.ApplyRequested ? "APPLY" : "VALIDATE") +
			" root=" + report.Root + " prefabs=" + report.Prefabs.Count + " components=" + report.Components +
			" eligible=" + report.EligibleCount + " conflicts=" + report.ConflictCount +
			" alreadySelector=" + report.AlreadySelectorCount + " skipped=" + report.SkippedCount +
			" migrated=" + report.MigratedComponentCount);
		foreach (var prefab in report.Prefabs)
		{
			foreach (var component in prefab.Components)
			{
				if (component.Errors.Count > 0)
				{
					Debug.LogWarning("[CardSelectorMigration] CONFLICT " + prefab.PrefabPath + " :: " + component.ComponentPath +
						" [" + component.EffectType + "] methods=" + string.Join(",", component.BoundMethods) +
						" :: " + string.Join(" | ", component.Errors));
				}
			}
		}
	}
}
