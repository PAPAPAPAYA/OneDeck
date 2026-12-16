using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Parity pins for HeadlessCombatTestFixture's serialized wiring and reveal primitives.
/// All ValueTracker/GameEventStorage reference fields must stay non-null, and GameScene must
/// wire the same serialized fields to imported assets. The fixture historically mirrored
/// production by hand and drifted: PutRevealedCardToBottom inserted at index 0 while
/// production (and HeadlessCombatRig, fixed 2026-09-20) routes through
/// CombatManager.ResolveGravePlacement, where a life-bearing card bounces to
/// startCardIndex + 1 and consumes one life. These tests fail if the mirror is reintroduced.
/// </summary>
public class HeadlessCombatTestFixtureParityTests : HeadlessCombatTestFixture
{
	[Test]
	public void Fixture_AllSerializedSingletonReferences_AreInitialized()
	{
		AssertReferenceFieldsInitialized(ValueTrackerManager, "ValueTrackerManager");
		AssertReferenceFieldsInitialized(GameEventStorage, "GameEventStorage");
		Assert.AreSame(GameEventStorage.curseCardTypeID, ValueTrackerManager.curseCardTypeId,
			"the fixture mirrors GameScene's shared curse-type asset");
	}

	[Test]
	public void GameScene_ValueTrackerAndEventStorage_AllSerializedReferencesAreWired()
	{
		string trackerBlock = ReadGameSceneComponentBlock(
			"Assets/Scripts/Managers/ValueTrackerManager.cs");
		string storageBlock = ReadGameSceneComponentBlock(
			"Assets/Scripts/Managers/GameEventStorage.cs");
		AssertSceneComponentReferencesWired(typeof(global::ValueTrackerManager), trackerBlock);
		AssertSceneComponentReferencesWired(typeof(global::GameEventStorage), storageBlock);

		string juOnGuid = AssetDatabase.AssetPathToGUID(
			"Assets/Prefabs/Cards/3.0 no cost (current)/_DONT INCLUDE/Token/JU_ON.prefab");
		Assert.IsNotEmpty(juOnGuid, "JU_ON prefab asset must have an imported GUID");
		Assert.IsTrue(Regex.IsMatch(storageBlock,
				@"^  curseCardPrefab: \{fileID: [1-9]\d*, guid: " + juOnGuid + @", type: 3\}\r?$",
				RegexOptions.Multiline),
			"GameEventStorage.curseCardPrefab must point at the real JU_ON prefab");
	}

	private static void AssertReferenceFieldsInitialized(object component, string label)
	{
		var missing = new List<string>();
		foreach (FieldInfo field in component.GetType().GetFields(BindingFlags.Public | BindingFlags.Instance))
		{
			if (!typeof(ScriptableObject).IsAssignableFrom(field.FieldType)
			    && field.FieldType != typeof(GameObject)) continue;
			if (field.GetValue(component) == null) missing.Add(label + "." + field.Name);
		}
		Assert.IsEmpty(missing,
			"serialized references left null by the headless fixture would silently no-op:\n"
			+ string.Join("\n", missing));
	}

	private static string ReadGameSceneComponentBlock(string scriptPath)
	{
		const string scenePath = "Assets/Scenes/GameScene.unity";
		string guid = AssetDatabase.AssetPathToGUID(scriptPath);
		Assert.IsNotEmpty(guid, "missing imported GUID for " + scriptPath);
		string scene = File.ReadAllText(scenePath);
		string marker = "m_Script: {fileID: 11500000, guid: " + guid + ",";
		int scriptIndex = scene.IndexOf(marker, StringComparison.Ordinal);
		Assert.GreaterOrEqual(scriptIndex, 0,
			"GameScene has no component for " + scriptPath + " (guid " + guid + ")");
		int blockStart = scene.LastIndexOf("--- !u!", scriptIndex, StringComparison.Ordinal);
		int blockEnd = scene.IndexOf("\n--- !u!", scriptIndex, StringComparison.Ordinal);
		if (blockEnd < 0) blockEnd = scene.Length;
		return scene.Substring(blockStart, blockEnd - blockStart);
	}

	private static void AssertSceneComponentReferencesWired(Type componentType, string componentBlock)
	{
		var missing = new List<string>();
		foreach (FieldInfo field in componentType.GetFields(BindingFlags.Public | BindingFlags.Instance))
		{
			if (!typeof(ScriptableObject).IsAssignableFrom(field.FieldType)
			    && field.FieldType != typeof(GameObject)) continue;
			var match = Regex.Match(componentBlock,
				@"^  " + Regex.Escape(field.Name)
				+ @": \{fileID: [1-9]\d*, guid: ([0-9a-f]{32}), type: \d+\}\r?$",
				RegexOptions.Multiline);
			if (!match.Success || string.IsNullOrEmpty(AssetDatabase.GUIDToAssetPath(match.Groups[1].Value)))
			{
				missing.Add(componentType.Name + "." + field.Name);
			}
		}
		Assert.IsEmpty(missing,
			"GameScene serialized references must be non-null and resolve to imported assets:\n"
			+ string.Join("\n", missing));
	}

	[Test]
	public void PutToBottom_LifeCard_BouncesAboveStartCard_AndConsumesOneLife()
	{
		var startCard = CreateStartCard();
		var filler = CreateCard(true, "Filler");
		var lifeCard = CreateCard(true, "LifeCard");
		var lifeScript = lifeCard.GetComponent<CardScript>();
		lifeScript.lifeMax = 2;
		lifeScript.currentLife = 2;

		CombatManager.combinedDeckZone.Add(startCard);
		CombatManager.combinedDeckZone.Add(filler);
		CombatManager.combinedDeckZone.Add(lifeCard);

		Assert.AreSame(lifeCard.GetComponent<CardScript>(), RevealTopCard(),
			"the top card is the one revealed");
		PutRevealedCardToBottom();

		Assert.AreEqual(0, CombatManager.combinedDeckZone.IndexOf(startCard), "the Start Card stays at the bottom");
		Assert.AreEqual(1, CombatManager.combinedDeckZone.IndexOf(lifeCard),
			"R2: a card with life left bounces to startCardIndex + 1, not the grave");
		Assert.AreEqual(2, CombatManager.combinedDeckZone.IndexOf(filler));
		Assert.AreEqual(1, lifeScript.currentLife, "the bounce consumes 1 life");
	}

	[Test]
	public void PutToBottom_LifelessCard_GoesToIndex0()
	{
		var startCard = CreateStartCard();
		var filler = CreateCard(true, "Filler");
		var plain = CreateCard(true, "PlainCard");

		CombatManager.combinedDeckZone.Add(startCard);
		CombatManager.combinedDeckZone.Add(filler);
		CombatManager.combinedDeckZone.Add(plain);

		RevealTopCard();
		PutRevealedCardToBottom();

		Assert.AreEqual(0, CombatManager.combinedDeckZone.IndexOf(plain),
			"a card without life goes to the grave (index 0), below the Start Card");
		Assert.AreEqual(0, plain.GetComponent<CardScript>().currentLife);
	}

	[Test]
	public void PutToBottom_ExhaustedLife_GoesToIndex0()
	{
		var startCard = CreateStartCard();
		var lifeCard = CreateCard(true, "LifeCard");
		var lifeScript = lifeCard.GetComponent<CardScript>();
		lifeScript.lifeMax = 1;
		lifeScript.currentLife = 1;
		CombatManager.combinedDeckZone.Add(startCard);
		CombatManager.combinedDeckZone.Add(lifeCard);

		RevealTopCard();
		PutRevealedCardToBottom();
		Assert.AreEqual(1, CombatManager.combinedDeckZone.IndexOf(lifeCard),
			"the first bounce consumes the last life");
		Assert.AreEqual(0, lifeScript.currentLife);

		RevealTopCard();
		PutRevealedCardToBottom();
		Assert.AreEqual(0, CombatManager.combinedDeckZone.IndexOf(lifeCard),
			"once currentLife hits 0 the card stops bouncing and goes to the grave");
	}

	[Test]
	public void PutToBottom_NoStartCard_GoesToIndex0_WithoutConsumingLife()
	{
		var filler = CreateCard(true, "Filler");
		var lifeCard = CreateCard(true, "LifeCard");
		var lifeScript = lifeCard.GetComponent<CardScript>();
		lifeScript.lifeMax = 2;
		lifeScript.currentLife = 2;

		CombatManager.combinedDeckZone.Add(filler);
		CombatManager.combinedDeckZone.Add(lifeCard);

		RevealTopCard();
		PutRevealedCardToBottom();

		Assert.AreEqual(0, CombatManager.combinedDeckZone.IndexOf(lifeCard),
			"R13: with the Start Card unlocatable the card goes to the grave");
		Assert.AreEqual(2, lifeScript.currentLife,
			"production decrements life only when the bounce actually happens");
	}
}
