using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor;

public class CardSelectorMigrationTests
{
	[Test]
	public void ProductionCards_AreFullySelectorBacked()
	{
		var report = CardSelectorMigrationTool.Scan(CardSelectorMigrationTool.DefaultRoot);
		Assert.IsNull(report.Error, report.Error);
		Assert.AreEqual(0, report.ErrorCount, "A production selector-family component has no targetSelector.");
		Assert.GreaterOrEqual(report.Components, 100, "The production card scan did not cover the known selector-family population.");
		foreach (var component in report.Prefabs.SelectMany(p => p.Components))
			Assert.IsNotNull(CardSelectorMigrationTool.GetTargetSelector(component.Effect), component.PrefabPath + " :: " + component.ComponentPath);
	}

	[Test]
	public void InvalidRoot_IsReported()
	{
		Assert.IsNotNull(CardSelectorMigrationTool.Scan("Assets/DoesNotExistForSelectorAudit").Error);
		Assert.IsNotNull(CardSelectorMigrationTool.Scan(null).Error);
	}

	[Test]
	public void ProductionCards_HaveNoLegacySerializedTargetingFields()
	{
		var report = CardSelectorMigrationTool.Scan(CardSelectorMigrationTool.DefaultRoot);
		var offenders = report.Prefabs.Where(p => !string.IsNullOrEmpty(p.Error))
			.Select(p => p.PrefabPath + " :: " + p.Error).ToArray();
		Assert.IsEmpty(offenders, string.Join("\n", offenders));
	}

	[Test]
	public void LegacySerializedFieldScanner_OnlyFindsTopLevelFieldsOnMigratedScripts()
	{
		var path = Path.Combine(Path.GetTempPath(), "selector-legacy-scan-" + Guid.NewGuid().ToString("N") + ".prefab");
		var buryGuid = AssetDatabase.AssetPathToGUID("Assets/Scripts/Effects/BuryEffect.cs");
		try
		{
			File.WriteAllText(path,
				"--- !u!114 &1\nMonoBehaviour:\n  m_Script: {fileID: 11500000, guid: " + buryGuid + ", type: 3}\n" +
				"  targetFriendly: 1\n  targetSelector:\n    excludeSelf: 1\n    typeIDFilter: RIFT\n");
			CollectionAssert.AreEqual(new[] { "BuryEffect.targetFriendly" }, CardSelectorMigrationTool.FindLegacySerializedFields(path));
		}
		finally
		{
			if (File.Exists(path)) File.Delete(path);
		}
	}

	[Test]
	public void DefaultScope_ExcludesLegacyAndTestFolders()
	{
		Assert.IsTrue(CardSelectorMigrationTool.IsInDefaultScope("Assets/Prefabs/Cards/3.0/Bury/Bury2.prefab"));
		Assert.IsTrue(CardSelectorMigrationTool.IsInDefaultScope("Assets/Prefabs/Cards/4.0/Creatures/GRAVE_ROBBER.prefab"));
		Assert.IsFalse(CardSelectorMigrationTool.IsInDefaultScope("Assets/Prefabs/Cards/_DEPRECATED/Old.prefab"));
		Assert.IsFalse(CardSelectorMigrationTool.IsInDefaultScope("Assets/Prefabs/Cards/_DONT INCLUDE/Old.prefab"));
		Assert.IsFalse(CardSelectorMigrationTool.IsInDefaultScope("Assets/Prefabs/Cards/-1_Test/Old.prefab"));
		Assert.IsFalse(CardSelectorMigrationTool.IsInDefaultScope("Assets/Prefabs/Cards/_Recycle Bin/Old.prefab"));
		Assert.IsFalse(CardSelectorMigrationTool.IsInDefaultScope("Assets/Prefabs/Cards/_Test Cards/Old.prefab"));
		Assert.IsFalse(CardSelectorMigrationTool.IsInDefaultScope(""));
	}

	[Test]
	public void LegacyTargetingFields_AreRemoved()
	{
		AssertNoPublicField(typeof(BuryEffect), "useTargetSelector", "targetFriendly", "typeIDFilter", "tagToCheck", "creatureOnly", "creatureFilter");
		AssertNoPublicField(typeof(StageEffect), "useTargetSelector", "targetFriendly", "excludeSelf", "creatureOnly", "creatureFilter", "tagToCheck");
		AssertNoPublicField(typeof(ExileEffect), "useTargetSelector", "tagToCheck", "cardTypeIDSO");
		AssertNoPublicField(typeof(ReviveEffect), "useTargetSelector", "reviveTargetSide", "creatureFilter", "typeIDFilter", "sortBy", "rarityFilter", "onlyEnhanced", "tagsToCheck", "excludeSelf", "useTags");
	}

	private static void AssertNoPublicField(Type type, params string[] names)
	{
		var fields = type.GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance).Select(f => f.Name).ToArray();
		foreach (var name in names)
			CollectionAssert.DoesNotContain(fields, name, type.Name + " still exposes legacy targeting field " + name);
	}
}
