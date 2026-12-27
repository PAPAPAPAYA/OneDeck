using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

/// <summary>Per-component post-migration selector validation report.</summary>
public sealed class CardSelectorComponentReport
{
	public string PrefabPath;
	public string ComponentPath;
	public string EffectType;
	public EffectScript Effect;
	public readonly List<string> Errors = new List<string>();
}

public sealed class CardSelectorPrefabReport
{
	public string PrefabPath;
	public string Error;
	public readonly List<CardSelectorComponentReport> Components = new List<CardSelectorComponentReport>();
}

public sealed class CardSelectorBatchReport
{
	public string Root;
	public string Error;
	public readonly List<CardSelectorPrefabReport> Prefabs = new List<CardSelectorPrefabReport>();
	public int Components { get { return Prefabs.Sum(p => p.Components.Count); } }
	public int ErrorCount { get { return Prefabs.Sum(p => p.Components.Sum(c => c.Errors.Count)) + Prefabs.Count(p => !string.IsNullOrEmpty(p.Error)); } }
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
/// Read-only audit for the completed selector migration. Legacy targeting fields and switches
/// are gone; every selector-family component must own a non-null targetSelector.
/// </summary>
public static class CardSelectorMigrationTool
{
	public const string DefaultRoot = "Assets/Prefabs/Cards";
	private static readonly string[] ReviveLegacyFields =
	{
		"reviveTargetSide", "creatureFilter", "typeIDFilter", "sortBy", "rarityFilter",
		"onlyEnhanced", "tagsToCheck", "excludeSelf", "useTargetSelector"
	};
	// lastSuccessfulBuryCount is a live BuryEffect output counter read by MassSacrificeEffect,
	// not a legacy targeting field: Unity serializes it on every prefab save.
	private static readonly Dictionary<string, HashSet<string>> LegacySerializedFields =
		new Dictionary<string, HashSet<string>>
		{
			{ "BuryEffect", new HashSet<string> { "tagsToCheck", "excludeSelf", "creatureFilter", "targetFriendly", "useTargetSelector" } },
			{ "StageEffect", new HashSet<string> { "tagToCheck", "targetFriendly", "excludeSelf", "creatureOnly", "creatureFilter", "useTargetSelector" } },
			{ "ExileEffect", new HashSet<string> { "tagToCheck", "cardTypeIDSO", "useTargetSelector" } },
			{ "ReviveEffect", new HashSet<string>(ReviveLegacyFields) },
			{ "RiftOverrideAwareReviveEffect", new HashSet<string>(ReviveLegacyFields) }
		};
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

	[MenuItem("Tools/Validation/Card Selector/Validate Targeting")]
	public static void ValidateAllMenu()
	{
		LogReport(Scan(DefaultRoot));
	}

	public static CardSelectorBatchReport Scan(string root)
	{
		var report = new CardSelectorBatchReport { Root = root };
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
		foreach (var path in paths) report.Prefabs.Add(AnalyzePrefab(path));
		return report;
	}

	/// <summary>
	/// Finds orphaned legacy fields still present in serialized prefab YAML. Only top-level fields
	/// of the four migrated effect scripts (and their revive subclass) count; nested selector
	/// fields such as targetSelector.excludeSelf are valid.
	/// </summary>
	public static List<string> FindLegacySerializedFields(string prefabPath)
	{
		var found = new List<string>();
		if (string.IsNullOrEmpty(prefabPath) || !File.Exists(prefabPath)) return found;
		var fieldsByGuid = new Dictionary<string, HashSet<string>>();
		foreach (var pair in LegacySerializedFields)
		{
			var guid = AssetDatabase.AssetPathToGUID("Assets/Scripts/Effects/" + pair.Key + ".cs");
			if (!string.IsNullOrEmpty(guid)) fieldsByGuid[guid] = pair.Value;
		}
		HashSet<string> fields = null;
		string scriptName = null;
		foreach (var line in File.ReadAllLines(prefabPath))
		{
			if (line.StartsWith("---")) { fields = null; scriptName = null; continue; }
			if (line.StartsWith("  m_Script: "))
			{
				var match = Regex.Match(line, @"guid: ([0-9a-f]{32})");
				fields = null;
				scriptName = null;
				if (match.Success)
				foreach (var pair in fieldsByGuid)
				{
					if (pair.Key != match.Groups[1].Value) continue;
					fields = pair.Value;
					scriptName = LegacySerializedFields.First(p => p.Value == pair.Value).Key;
					break;
				}
				continue;
			}
			if (fields == null || line.Length <= 2 || line[0] != ' ' || line[1] != ' ' || line[2] == ' ' || line[2] == '\t') continue;
			var colon = line.IndexOf(':', 2);
			if (colon <= 2) continue;
			var name = line.Substring(2, colon - 2);
			if (!fields.Contains(name)) continue;
			var entry = scriptName + "." + name;
			if (!found.Contains(entry)) found.Add(entry);
		}
		return found;
	}

	public static CardSelectorPrefabReport AnalyzePrefab(string prefabPath)
	{
		var report = new CardSelectorPrefabReport { PrefabPath = prefabPath };
		var asset = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
		if (asset == null)
		{
			report.Error = "Prefab could not be loaded.";
			return report;
		}
		foreach (var effect in asset.GetComponentsInChildren<EffectScript>(true))
		{
			if (!IsSelectorFamily(effect)) continue;
			var component = new CardSelectorComponentReport
			{
				PrefabPath = prefabPath,
				ComponentPath = BuildTransformPath(effect.transform, asset.transform),
				EffectType = effect.GetType().Name,
				Effect = effect
			};
			if (GetTargetSelector(effect) == null)
				component.Errors.Add(effect.GetType().Name + " has a null targetSelector.");
			report.Components.Add(component);
		}
		var legacyFields = FindLegacySerializedFields(prefabPath);
		if (legacyFields.Count > 0)
			report.Error = "Legacy serialized targeting fields remain: " + string.Join(", ", legacyFields);
		return report;
	}

	public static bool IsSelectorFamily(EffectScript effect)
	{
		return effect is BuryEffect || effect is StageEffect || effect is ExileEffect || effect is ReviveEffect;
	}

	public static CardSelector GetTargetSelector(EffectScript effect)
	{
		if (effect is BuryEffect bury) return bury.targetSelector;
		if (effect is StageEffect stage) return stage.targetSelector;
		if (effect is ExileEffect exile) return exile.targetSelector;
		if (effect is ReviveEffect revive) return revive.targetSelector;
		return null;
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
			Debug.LogError("[CardSelectorAudit] " + report.Error);
			return;
		}
		Debug.Log("[CardSelectorAudit] root=" + report.Root + " prefabs=" + report.Prefabs.Count +
			" components=" + report.Components + " errors=" + report.ErrorCount);
		foreach (var prefab in report.Prefabs)
		{
			if (!string.IsNullOrEmpty(prefab.Error))
				Debug.LogError("[CardSelectorAudit] " + prefab.PrefabPath + " :: " + prefab.Error);
			foreach (var component in prefab.Components)
			{
				if (component.Errors.Count > 0)
					Debug.LogError("[CardSelectorAudit] " + prefab.PrefabPath + " :: " + component.ComponentPath +
						" [" + component.EffectType + "] :: " + string.Join(" | ", component.Errors));
			}
		}
	}
}
