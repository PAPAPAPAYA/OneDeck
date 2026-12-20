using System;
using System.Collections.Generic;
using DefaultNamespace.Managers;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Editor-only catalog for the Shop &amp; Save Bench: the 18 UTILITY_* shop passives plus the
/// outer-loop assets (shop pool, meta config, base rarity weights) the bench reads.
/// </summary>
public sealed class ShopBenchUtilityInfo
{
	public string CardTypeId;
	public string DisplayName;
	public string AssetPath;
	public string Description;
	public EnumStorage.UtilityKind Kind;
	public int Value;
	public int Value2;
	public EnumStorage.Rarity Rarity;
	public EnumStorage.Tag ReservedTag;
	public bool IsPassive;
	public float ShopRollWeightMultiplier;
	public List<CardScript.UtilityRarityWeightMult> RarityWeightMults = new List<CardScript.UtilityRarityWeightMult>();
	public GameObject Prefab;

	public string Label
	{
		get { return (string.IsNullOrEmpty(DisplayName) ? CardTypeId : DisplayName) + "  [" + CardTypeId + "]"; }
	}
}

public static class ShopBenchCatalog
{
	public const string CardsRoot = "Assets/Prefabs/Cards/4.0";
	public const string ShopPoolAssetPath = "Assets/SORefs/ShopRefs/ShopPoolRef.asset";
	public const string MetaConfigAssetPath = "Assets/SORefs/OuterLoop/MetaConfig.asset";
	public const string BaseRarityWeightsAssetPath = "Assets/SORefs/ShopRefs/ShopRarityWeightRefs/ShopRarityWeightRef_0.asset";

	private static List<ShopBenchUtilityInfo> _utilities = new List<ShopBenchUtilityInfo>();
	private static bool _loaded;

	public static List<ShopBenchUtilityInfo> Utilities
	{
		get
		{
			EnsureLoaded();
			return _utilities;
		}
	}

	public static string LastError { get; private set; } = "";

	/// <summary>Loads the catalog on first use so isolated tests and window reloads both work.</summary>
	public static void EnsureLoaded()
	{
		if (!_loaded) Refresh();
	}

	/// <summary>Scans the 4.0 prefab pool for shop utility passives (utilityKind != None).</summary>
	public static void Refresh()
	{
		var utilities = new List<ShopBenchUtilityInfo>();
		LastError = "";
		_loaded = true;
		try
		{
			foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { CardsRoot }))
			{
				string path = AssetDatabase.GUIDToAssetPath(guid).Replace('\\', '/');
				if (path.IndexOf("/-1_Test/", StringComparison.OrdinalIgnoreCase) >= 0) continue;
				GameObject go = AssetDatabase.LoadAssetAtPath<GameObject>(path);
				if (go == null) continue;
				CardScript script = go.GetComponent<CardScript>();
				if (script == null || script.utilityKind == EnumStorage.UtilityKind.None) continue;
				var info = new ShopBenchUtilityInfo
				{
					CardTypeId = script.cardTypeID,
					DisplayName = string.IsNullOrEmpty(script.displayName) ? script.GetDisplayName() : script.displayName,
					AssetPath = path,
					Description = script.cardDesc ?? "",
					Kind = script.utilityKind,
					Value = script.utilityValue,
					Value2 = script.utilityValue2,
					Rarity = script.rarity,
					ReservedTag = script.reservedTag,
					IsPassive = script.isPassive,
					ShopRollWeightMultiplier = script.shopRollWeightMultiplier,
					Prefab = go,
				};
				if (script.utilityRarityWeightMults != null)
				{
					foreach (CardScript.UtilityRarityWeightMult mult in script.utilityRarityWeightMults)
					{
						if (mult == null) continue;
						info.RarityWeightMults.Add(new CardScript.UtilityRarityWeightMult { rarity = mult.rarity, mult = mult.mult });
					}
				}
				utilities.Add(info);
			}
		}
		catch (Exception ex)
		{
			LastError = ex.GetType().Name + ": " + ex.Message;
		}
		utilities.Sort((a, b) => string.CompareOrdinal(a.CardTypeId, b.CardTypeId));
		_utilities = utilities;
	}

	public static ShopBenchUtilityInfo Find(string cardTypeId)
	{
		if (string.IsNullOrEmpty(cardTypeId)) return null;
		foreach (ShopBenchUtilityInfo info in Utilities)
			if (string.Equals(info.CardTypeId, cardTypeId, StringComparison.Ordinal)) return info;
		return null;
	}

	public static DeckSO LoadShopPool()
	{
		return AssetDatabase.LoadAssetAtPath<DeckSO>(ShopPoolAssetPath);
	}

	public static MetaConfigSO LoadMetaConfig()
	{
		return AssetDatabase.LoadAssetAtPath<MetaConfigSO>(MetaConfigAssetPath);
	}

	/// <summary>Base rarity table (Common 90 / Uncommon 9 / Rare 2); session overrides are out of bench scope.</summary>
	public static ShopRarityWeightSO LoadBaseRarityWeights()
	{
		return AssetDatabase.LoadAssetAtPath<ShopRarityWeightSO>(BaseRarityWeightsAssetPath);
	}

	/// <summary>Meta card refs for the same 113-card pool the game's settlement rolls from.</summary>
	public static List<MetaCardRef> BuildMetaPool()
	{
		DeckSO pool = LoadShopPool();
		return pool != null ? MetaPoolProvider.Build(pool) : new List<MetaCardRef>();
	}
}
