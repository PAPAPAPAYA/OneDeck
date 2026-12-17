using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using DefaultNamespace;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// EditMode tests for the ReviveEffect selector path: entry-shape goldens and real-prefab
/// behavior (ELITE_REVIVER gates, FINAL_ESCORT MaxAttack ordering).
/// Deck layout: indices below the Start Card = grave.
/// </summary>
public class ReviveEffectSelectorTests : HeadlessCombatTestFixture
{
	private readonly List<GameObject> _instantiated = new List<GameObject>();
	private Scene _prefabScene;

	[OneTimeSetUp]
	public void CreatePrefabScene()
	{
		_prefabScene = UnityEditor.SceneManagement.EditorSceneManager.NewPreviewScene();
	}

	[OneTimeTearDown]
	public void DestroyPrefabScene()
	{
		foreach (var go in _instantiated)
		{
			if (go != null) Object.DestroyImmediate(go);
		}
		_instantiated.Clear();
		if (_prefabScene.IsValid()) UnityEditor.SceneManagement.EditorSceneManager.ClosePreviewScene(_prefabScene);
	}

	private ReviveEffect CreateReviverOn(GameObject sourceCard)
	{
		var effect = CreateEffect<ReviveEffect>(sourceCard);
		return effect;
	}

	/// <summary>
	/// Instantiate a real card prefab into the preview scene and wire the protected EffectScript
	/// fields (Edit Mode never runs OnEnable).
	/// </summary>
	private ReviveEffect InstantiatePrefabReviver(string path, out GameObject cardGO)
	{
		var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(path);
		Assert.IsNotNull(prefab, "prefab missing: " + path);
		var clone = Object.Instantiate(prefab);
		SceneManager.MoveGameObjectToScene(clone, _prefabScene);
		_instantiated.Add(clone);
		cardGO = clone;

		var cardScript = clone.GetComponent<CardScript>();
		Assert.IsNotNull(cardScript, "root CardScript missing on " + path);
		// CardFactory assigns these at spawn time; the asset serializes them empty.
		cardScript.myStatusRef = OwnerStatus;
		cardScript.theirStatusRef = EnemyStatus;
		if (cardScript.myStatusEffects == null) cardScript.myStatusEffects = new List<EnumStorage.StatusEffect>();
		if (cardScript.myTags == null) cardScript.myTags = new List<EnumStorage.Tag>();

		var effect = clone.GetComponentInChildren<ReviveEffect>(true);
		Assert.IsNotNull(effect, "ReviveEffect not found on " + path);
		effect.SelectorTypeIDOverride = null;
		typeof(EffectScript).GetField("myCard", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(effect, clone);
		typeof(EffectScript).GetField("myCardScript", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(effect, cardScript);
		typeof(EffectScript).GetField("combatManager", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(effect, CombatManager);
		return effect;
	}

	private GameObject CreatureCard(string name, int attack, int growth, EnumStorage.CardType type = EnumStorage.CardType.Creature, bool wildcard = false)
	{
		var card = CreateCard(true, name);
		var cs = card.GetComponent<CardScript>();
		cs.cardType = type;
		cs.printedAttack = attack;
		cs.attackGrowth = growth;
		cs.wildcardTypeFilter = wildcard;
		return card;
	}


	[Test]
	public void SelectorPath_ReviveMyCards_GraveSideFactionParity()
	{
		var graveF = CreatureCard("GraveF", 1, 0);
		var graveE = CreateCard(false, "GraveE");
		var start = CreateStartCard();
		var live = CreatureCard("Live", 1, 0);
		CombatManager.combinedDeckZone.AddRange(new List<GameObject> { graveF, graveE, start, live });
		var source = CreateCard(true, "Source");
		var effect = CreateReviverOn(source);

		effect.ReviveMyCards(1);

		Assert.AreSame(graveF, CombatManager.combinedDeckZone[CombatManager.combinedDeckZone.Count - 1],
			"selector path must revive only the friendly grave card");
	}

	[Test]
	public void SelectorPath_TagEntries_PassSerializedFilter_NonTagEntriesStripIt()
	{
		var tagged = CreatureCard("Tagged", 1, 0);
		tagged.GetComponent<CardScript>().myTags.Add(EnumStorage.Tag.DeathRattle);
		var start = CreateStartCard();
		CombatManager.combinedDeckZone.AddRange(new List<GameObject> { tagged, start });
		var source = CreateCard(true, "Source");
		var effect = CreateReviverOn(source);
		effect.targetSelector.tagFilter = new List<EnumStorage.Tag> { EnumStorage.Tag.DeathRattle };

		effect.ReviveMyCardsWithTag(1);
		Assert.AreSame(tagged, CombatManager.combinedDeckZone[CombatManager.combinedDeckZone.Count - 1],
			"*WithTag entries pass the serialized tagFilter through");

		CombatManager.combinedDeckZone = new List<GameObject> { tagged, start };
		effect.ReviveMyCards(1);
		Assert.AreSame(tagged, CombatManager.combinedDeckZone[CombatManager.combinedDeckZone.Count - 1],
			"non-tag entries must ignore the serialized tagFilter");

		// An untagged grave card is invisible to the *WithTag entry.
		var untagged = CreatureCard("Untagged", 1, 0);
		CombatManager.combinedDeckZone = new List<GameObject> { untagged, start };
		effect.ReviveMyCardsWithTag(1);
		Assert.AreSame(untagged, CombatManager.combinedDeckZone[0], "tag filter must exclude the untagged card");
		Assert.AreEqual(2, CombatManager.combinedDeckZone.Count, "*WithTag entry must fizzle when nothing matches");
	}

	[Test]
	public void SelectorPath_SortComesFromSerializedTargetSelector()
	{
		var weak = CreatureCard("Weak", 1, 0);
		var strong = CreatureCard("Strong", 3, 0);
		var start = CreateStartCard();
		CombatManager.combinedDeckZone.AddRange(new List<GameObject> { weak, strong, start });
		var source = CreateCard(true, "Source");
		var effect = CreateReviverOn(source);
		effect.targetSelector.sort = CardSelector.SelectorSort.MaxAttack;

		effect.ReviveMyCards(1);

		Assert.AreSame(strong, CombatManager.combinedDeckZone[CombatManager.combinedDeckZone.Count - 1],
			"selector mode sorts by targetSelector.sort, not the legacy sortBy field");
	}

	[Test]
	public void SelectorPath_CreatureAndEnhancedPredicatesFromSerialized()
	{
		var curseEnhanced = CreatureCard("CurseEnhanced", 2, 2, EnumStorage.CardType.None);
		var plainCreature = CreatureCard("PlainCreature", 1, 0);
		var enhancedCreature = CreatureCard("EnhancedCreature", 1, 2);
		var start = CreateStartCard();
		CombatManager.combinedDeckZone.AddRange(new List<GameObject> { curseEnhanced, plainCreature, enhancedCreature, start });
		var source = CreateCard(true, "Source");
		var effect = CreateReviverOn(source);
		effect.targetSelector.creatureFilter = EffectScript.EffectCreatureFilter.Creature;
		effect.targetSelector.enhancedOnly = true;

		effect.ReviveMyCards(1);

		Assert.AreSame(enhancedCreature, CombatManager.combinedDeckZone[CombatManager.combinedDeckZone.Count - 1],
			"creature + enhanced gates compose: curse-enhanced is blocked by the type line, plain creature by growth");
	}

	[Test]
	public void SelectorPath_NoStartCard_FizzlesLikeLegacy()
	{
		var a = CreatureCard("A", 1, 0);
		var b = CreatureCard("B", 1, 0);
		CombatManager.combinedDeckZone.AddRange(new List<GameObject> { a, b });
		var source = CreateCard(true, "Source");
		var effect = CreateReviverOn(source);

		Assert.DoesNotThrow(() => effect.ReviveMyCards(1), "empty grave (no Start Card) must fizzle");
		Assert.AreEqual(2, CombatManager.combinedDeckZone.Count);
		Assert.AreSame(a, CombatManager.combinedDeckZone[0], "no card moved");
	}

	[Test]
	public void SelectorPath_OncePerRoundGateStillApplies()
	{
		var g1 = CreatureCard("G1", 1, 0);
		var g2 = CreatureCard("G2", 1, 0);
		var start = CreateStartCard();
		CombatManager.combinedDeckZone.AddRange(new List<GameObject> { g1, g2, start });
		var source = CreateCard(true, "Source");
		var effect = CreateReviverOn(source);
		effect.oncePerRound = 1;

		effect.ReviveMyCards(1);
		var orderAfterFirst = CombatManager.combinedDeckZone.Select(c => c.name).ToList();
		effect.ReviveMyCards(1);

		CollectionAssert.AreEqual(orderAfterFirst, CombatManager.combinedDeckZone.Select(c => c.name).ToList(),
			"oncePerRound is execution-side: selector mode must not bypass the gate (second revive fizzles)");
	}

	[Test]
	public void SelectorPath_WildcardTypeBypass()
	{
		var wild = CreatureCard("Wild", 1, 0, EnumStorage.CardType.None, wildcard: true);
		var start = CreateStartCard();
		CombatManager.combinedDeckZone.AddRange(new List<GameObject> { wild, start });
		var source = CreateCard(true, "Source");
		var effect = CreateReviverOn(source);
		effect.targetSelector.creatureFilter = EffectScript.EffectCreatureFilter.Creature;

		effect.ReviveMyCards(1);

		Assert.AreSame(wild, CombatManager.combinedDeckZone[CombatManager.combinedDeckZone.Count - 1],
			"wildcardTypeFilter bypasses the type line in selector mode too");
	}

	[Test]
	public void SelectorPath_ExcludeSelfInsideGrave()
	{
		var source = CreatureCard("Source", 1, 0);
		var start = CreateStartCard();
		var live = CreatureCard("Live", 1, 0);
		CombatManager.combinedDeckZone.AddRange(new List<GameObject> { source, start, live });
		// The source sits in the grave itself; excludeSelf leaves an empty pool → fizzle.
		var effect = CreateReviverOn(source);

		effect.ReviveMyCards(1);
		Assert.AreEqual(3, CombatManager.combinedDeckZone.Count);
		Assert.AreSame(source, CombatManager.combinedDeckZone[0], "self must not be revived while excludeSelf is on");

		CombatManager.combinedDeckZone = new List<GameObject> { source, start, live };
		effect.targetSelector.excludeSelf = false;
		effect.ReviveMyCards(1);
		Assert.AreSame(source, CombatManager.combinedDeckZone[CombatManager.combinedDeckZone.Count - 1],
			"excludeSelf=false (serialized on targetSelector) revives the source from the grave");
	}

	[Test]
	public void Prefab_ELITE_REVIVER_RevivesOnlyEnhancedCreature()
	{
		GameObject cardGO;
		var effect = InstantiatePrefabReviver("Assets/Prefabs/Cards/4.0/0_Common/ELITE_REVIVER.prefab", out cardGO);
		Assert.AreEqual(EffectScript.EffectCreatureFilter.Creature, effect.targetSelector.creatureFilter, "prefab config");
		Assert.IsTrue(effect.targetSelector.enhancedOnly, "prefab config");
		var weak = CreatureCard("Weak", 1, 0);
		var strong = CreatureCard("Strong", 1, 2);
		var start = CreateStartCard();

		CombatManager.combinedDeckZone = new List<GameObject> { weak, strong, start };
		effect.ReviveMyCards(1);
		Assert.AreSame(strong, CombatManager.combinedDeckZone[CombatManager.combinedDeckZone.Count - 1],
			"only the enhanced creature is revivable");
	}

	[Test]
	public void Prefab_ELITE_REVIVER_ExcludesCurseAndPlainCreature()
	{
		GameObject cardGO;
		var effect = InstantiatePrefabReviver("Assets/Prefabs/Cards/4.0/0_Common/ELITE_REVIVER.prefab", out cardGO);
		var curseEnhanced = CreatureCard("CurseEnhanced", 2, 2, EnumStorage.CardType.None);
		var plain = CreatureCard("Plain", 1, 0);
		var enhanced = CreatureCard("Enhanced", 1, 2);
		var start = CreateStartCard();
		CombatManager.combinedDeckZone.AddRange(new List<GameObject> { curseEnhanced, plain, enhanced, start });

		effect.ReviveMyCards(1);
		Assert.AreSame(enhanced, CombatManager.combinedDeckZone[CombatManager.combinedDeckZone.Count - 1],
			"creature+enhanced leaves exactly the enhanced creature");
	}

	[Test]
	public void Prefab_FINAL_ESCORT_MaxAttackOrdering()
	{
		GameObject cardGO;
		var effect = InstantiatePrefabReviver("Assets/Prefabs/Cards/4.0/1_Uncommon/FINAL_ESCORT.prefab", out cardGO);
		Assert.AreEqual(CardSelector.SelectorSort.MaxAttack, effect.targetSelector.sort, "FINAL_ESCORT prefab config");
		var a = CreatureCard("A", 1, 0);
		var b = CreatureCard("B", 3, 0);
		var c = CreatureCard("C", 2, 0);
		var start = CreateStartCard();
		CombatManager.combinedDeckZone.AddRange(new List<GameObject> { a, b, c, start });

		int sci;
		var solverPool = CardSelectorSolver.Select(CombatManager.combinedDeckZone, cardGO.GetComponent<CardScript>(),
			effect.targetSelector.Clone(), out sci);
		CollectionAssert.AreEqual(new[] { "B", "C", "A" }, solverPool.Select(x => x.name).ToList(),
			"MaxAttack ordering is stable descending by attack");

		effect.ReviveMyCards(1);
		Assert.AreSame(b, CombatManager.combinedDeckZone[CombatManager.combinedDeckZone.Count - 1],
			"the production revive entry uses the selector's MaxAttack order");
	}
}
