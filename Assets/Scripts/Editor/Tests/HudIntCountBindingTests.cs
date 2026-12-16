using System.Collections.Generic;
using System.Reflection;
using DefaultNamespace.Managers;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;

/// <summary>
/// HudIntCountBinding (the shop's shared top-bar counter, plan 2026-12-13 unified shop
/// timing): first push snaps, a changed push restarts the count from the last shown value
/// across the shared HudCountUp.Seconds window (OutQuad, the HP pill's curve), a mid-count
/// push retargets from the current shown value, an OnDisable-interrupted count resumes on the
/// next push, and ShopHudBinder routes the keyed values (money / income / rarity) into the
/// matching counters while gating the instant HudTextBinding path for the same key.
/// </summary>
public class HudIntCountBindingTests
{
	private readonly List<Object> _spawned = new List<Object>();
	private ShopManager _shop;

	[SetUp]
	public void SetUp()
	{
		MetaProgressStore.ResetForTests();
		MetaBonuses.ResetForTests();
	}

	[TearDown]
	public void TearDown()
	{
		if (_shop != null && ShopManager.me == _shop) ShopManager.me = null;
		CardIDRetriever.Me = null;
		foreach (Object obj in _spawned)
		{
			if (obj != null) Object.DestroyImmediate(obj);
		}
		_spawned.Clear();
		_shop = null;
		MetaProgressStore.ResetForTests();
		MetaBonuses.ResetForTests();
	}

	private HudIntCountBinding CreateBinding(string format, out TMP_Text text)
	{
		GameObject go = new GameObject("MoneyBinding");
		_spawned.Add(go);
		TMP_Text tmp = go.AddComponent<TextMeshProUGUI>();
		HudIntCountBinding binding = go.AddComponent<HudIntCountBinding>();
		binding.format = format;
		binding.target = tmp;
		text = tmp;
		return binding;
	}

	private TravelHoldBinding CreateTravelBinding(string format, out TMP_Text text)
	{
		GameObject go = new GameObject("TravelMoneyBinding");
		_spawned.Add(go);
		TMP_Text tmp = go.AddComponent<TextMeshProUGUI>();
		TravelHoldBinding binding = go.AddComponent<TravelHoldBinding>();
		binding.format = format;
		binding.target = tmp;
		text = tmp;
		return binding;
	}

	private TMP_Text AddCountedChip(Transform parent, HudTextBinding.BindingKey key, string format)
	{
		GameObject chip = new GameObject(key + "Chip");
		chip.transform.SetParent(parent, false);
		_spawned.Add(chip);
		TMP_Text text = chip.AddComponent<TextMeshProUGUI>();
		HudTextBinding binding = chip.AddComponent<HudTextBinding>();
		binding.key = key;
		binding.format = format;
		binding.target = text;
		HudIntCountBinding counter = chip.AddComponent<HudIntCountBinding>();
		counter.key = key;
		return text;
	}

	private ShopManager CreateShop(int purseValue, int payCheckValue)
	{
		GameObject shopGo = new GameObject("HudIntCountBindingTests_Shop");
		_spawned.Add(shopGo);
		_shop = shopGo.AddComponent<ShopManager>();
		IntSO purse = ScriptableObject.CreateInstance<IntSO>();
		_spawned.Add(purse);
		purse.value = purseValue;
		_shop.purse = purse;
		IntSO payCheck = ScriptableObject.CreateInstance<IntSO>();
		_spawned.Add(payCheck);
		payCheck.value = payCheckValue;
		_shop.payCheck = payCheck;
		ShopManager.me = _shop; // Awake does not run on Edit Mode AddComponent — wire the singleton by hand
		return _shop;
	}

	private GameObject MakeCard(EnumStorage.Rarity rarity, string id)
	{
		GameObject go = new GameObject(id);
		_spawned.Add(go);
		CardScript script = go.AddComponent<CardScript>();
		script.cardTypeID = id;
		script.rarity = rarity;
		return go;
	}

	private void EnsureCardIdRetriever()
	{
		GameObject go = new GameObject("CardIDRetriever");
		_spawned.Add(go);
		CardIDRetriever retriever = go.AddComponent<CardIDRetriever>();
		CardIDRetriever.Me = retriever;
	}

	[Test]
	public void FirstPush_SnapsWithoutCounting()
	{
		HudIntCountBinding binding = CreateBinding("${0}", out TMP_Text text);
		binding.SetTarget(42);
		Assert.AreEqual("$42", text.text);
	}

	[Test]
	public void PushSameValueWhileSettled_DoesNotRestartOrRewrite()
	{
		HudIntCountBinding binding = CreateBinding("${0}", out TMP_Text text);
		binding.SetTarget(42);
		text.text = "SENTINEL"; // a settled same-value push must not rewrite the TMP
		binding.SetTarget(42);
		Assert.AreEqual("SENTINEL", text.text);
	}

	[Test]
	public void ChangedPush_RestartsFromShownValue()
	{
		HudIntCountBinding binding = CreateBinding("${0}", out TMP_Text text);
		binding.SetTarget(0);
		binding.SetTarget(100);
		// No same-frame jump: the count is anchored on the shown value, like the HP pill tween.
		Assert.AreEqual("$0", text.text);
	}

	[Test]
	public void HalfWindow_ShowsOutQuadMidpoint()
	{
		HudIntCountBinding binding = CreateBinding("${0}", out TMP_Text text);
		binding.SetTarget(0);
		binding.SetTarget(100);
		// OutQuad(0.5) = 0.75 -> 0 + 100 * 0.75.
		binding.Tick(HudCountUp.Seconds * 0.5f);
		Assert.AreEqual("$75", text.text);
	}

	[Test]
	public void FullWindow_SettlesExactlyOnTarget()
	{
		HudIntCountBinding binding = CreateBinding("${0}", out TMP_Text text);
		binding.SetTarget(0);
		binding.SetTarget(100);
		for (int i = 0; i < 10; i++) binding.Tick(HudCountUp.Seconds / 10f);
		Assert.AreEqual("$100", text.text);
	}

	[Test]
	public void Decrease_CountsDown()
	{
		HudIntCountBinding binding = CreateBinding("${0}", out TMP_Text text);
		binding.SetTarget(50);
		binding.SetTarget(20);
		Assert.AreEqual("$50", text.text);
		// OutQuad(0.5) = 0.75 -> 50 + (20 - 50) * 0.75 = 27.5 -> 28.
		binding.Tick(HudCountUp.Seconds * 0.5f);
		Assert.AreEqual("$28", text.text);
		for (int i = 0; i < 10; i++) binding.Tick(HudCountUp.Seconds / 10f);
		Assert.AreEqual("$20", text.text);
	}

	[Test]
	public void RetargetMidCount_RestartsFromShown()
	{
		HudIntCountBinding binding = CreateBinding("${0}", out TMP_Text text);
		binding.SetTarget(0);
		binding.SetTarget(100); // counting, shown 0
		binding.Tick(HudCountUp.Seconds * 0.5f); // shown 75
		binding.SetTarget(30);  // mid-count retarget restarts from the shown value
		Assert.AreEqual("$75", text.text);
		// OutQuad(0.5) = 0.75 -> 75 + (30 - 75) * 0.75 = 41.25 -> 41.
		binding.Tick(HudCountUp.Seconds * 0.5f);
		Assert.AreEqual("$41", text.text);
		for (int i = 0; i < 10; i++) binding.Tick(HudCountUp.Seconds / 10f);
		Assert.AreEqual("$30", text.text);
	}

	[Test]
	public void DisableMidCount_ResumesOnNextPush()
	{
		HudIntCountBinding binding = CreateBinding("${0}", out TMP_Text text);
		binding.SetTarget(0);
		binding.SetTarget(100);
		binding.Tick(HudCountUp.Seconds * 0.5f); // shown 75, counting
		// OnDisable does not fire on SetActive in Edit Mode, so replicate its effect
		// (stop stepping, keep _shown) by clearing the flag the same way OnDisable does.
		typeof(HudIntCountBinding).GetField("_counting", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(binding, false);
		binding.SetTarget(100); // same purse again — must resume from 75, not sit stuck
		Assert.AreEqual("$75", text.text);
		// OutQuad(0.5) = 0.75 -> 75 + (100 - 75) * 0.75 = 93.75 -> 94.
		binding.Tick(HudCountUp.Seconds * 0.5f);
		Assert.AreEqual("$94", text.text);
		for (int i = 0; i < 10; i++) binding.Tick(HudCountUp.Seconds / 10f);
		Assert.AreEqual("$100", text.text);
	}

	[Test]
	public void TravelHold_TickConsumesNothing_FullWindowPlaysAfterRelease()
	{
		TravelHoldBinding binding = CreateTravelBinding("${0}", out TMP_Text text);
		binding.SetTarget(0);
		binding.SetTarget(100); // the travel-start push — counting from 0
		binding.hold = true;
		for (int i = 0; i < 10; i++) binding.Tick(HudCountUp.Seconds / 10f);
		Assert.AreEqual("$0", text.text); // the descent consumes no roll time
		binding.hold = false; // landing
		binding.Tick(HudCountUp.Seconds * 0.5f);
		Assert.AreEqual("$75", text.text); // the full window is still ahead: OutQuad(0.5) = 0.75
		for (int i = 0; i < 10; i++) binding.Tick(HudCountUp.Seconds / 10f);
		Assert.AreEqual("$100", text.text);
	}

	[Test]
	public void ProductionTravelHold_DefaultsOpenWithoutDriver()
	{
		// No PhaseTransitionDriver exists in Edit Mode (runtime-built) — the production
		// IsTravelHold must read open, so in-shop ticks and the legacy hard cut roll as before.
		Assert.IsFalse(PhaseTransitionDriver.IsTransitioning);
		HudIntCountBinding binding = CreateBinding("${0}", out TMP_Text text);
		binding.SetTarget(0);
		binding.SetTarget(100);
		binding.Tick(HudCountUp.Seconds * 0.5f);
		Assert.AreEqual("$75", text.text);
	}

	[Test]
	public void SiblingTextBinding_SuppliesFormatAndTarget()
	{
		GameObject chip = new GameObject("InheritedChip");
		_spawned.Add(chip);
		TMP_Text text = chip.AddComponent<TextMeshProUGUI>();
		HudTextBinding binding = chip.AddComponent<HudTextBinding>();
		binding.key = HudTextBinding.BindingKey.Income;
		binding.format = "+${0}/ROUND";
		binding.target = text;
		HudIntCountBinding counter = chip.AddComponent<HudIntCountBinding>();
		counter.key = HudTextBinding.BindingKey.Income;
		counter.SetTarget(12);
		Assert.AreEqual("+$12/ROUND", text.text);
	}

	[Test]
	public void Binder_PresenceOfCountBinding_GatesInstantMoneyText()
	{
		CreateShop(42, 0);

		GameObject pageGo = new GameObject("Page");
		_spawned.Add(pageGo);
		ShopHudBinder binder = pageGo.AddComponent<ShopHudBinder>();

		GameObject instantGo = new GameObject("InstantMoney");
		instantGo.transform.SetParent(pageGo.transform, false);
		_spawned.Add(instantGo);
		TMP_Text instantText = instantGo.AddComponent<TextMeshProUGUI>();
		HudTextBinding instant = instantGo.AddComponent<HudTextBinding>();
		instant.key = HudTextBinding.BindingKey.Money;
		instant.target = instantText;

		GameObject countGo = new GameObject("RollMoney");
		countGo.transform.SetParent(pageGo.transform, false);
		_spawned.Add(countGo);
		TMP_Text countText = countGo.AddComponent<TextMeshProUGUI>();
		HudIntCountBinding count = countGo.AddComponent<HudIntCountBinding>();
		count.format = "${0}";
		count.target = countText;

		binder.Collect();
		binder.Refresh();
		Assert.AreEqual("$42", countText.text);           // count binding snapped the purse
		// TMP default m_text is null, so "never written" is null-or-empty, not "".
		Assert.IsTrue(string.IsNullOrEmpty(instantText.text), "instant Money path must stay gated while a count binding is present");
		// Fallback: no count binding → the instant path writes again.
		Object.DestroyImmediate(countGo);
		binder.Collect();
		binder.Refresh();
		Assert.AreEqual("42", instantText.text);
	}

	[Test]
	public void Binder_RoutesIncomeKeyToCounter_AndGatesInstantIncome()
	{
		ShopManager shop = CreateShop(42, 12);

		GameObject pageGo = new GameObject("Page");
		_spawned.Add(pageGo);
		ShopHudBinder binder = pageGo.AddComponent<ShopHudBinder>();

		GameObject instantGo = new GameObject("InstantIncome");
		instantGo.transform.SetParent(pageGo.transform, false);
		_spawned.Add(instantGo);
		TMP_Text instantText = instantGo.AddComponent<TextMeshProUGUI>();
		HudTextBinding instant = instantGo.AddComponent<HudTextBinding>();
		instant.key = HudTextBinding.BindingKey.Income;
		instant.format = "+${0}/ROUND";
		instant.target = instantText;

		TMP_Text countText = AddCountedChip(pageGo.transform, HudTextBinding.BindingKey.Income, "+${0}/ROUND");

		binder.Collect();
		binder.Refresh();
		Assert.AreEqual("+$12/ROUND", countText.text); // first push snaps to the payday
		Assert.IsTrue(string.IsNullOrEmpty(instantText.text), "instant Income path must stay gated while a counter is present");

		shop.payCheck.value = 16;
		binder.Refresh();
		Assert.AreEqual("+$12/ROUND", countText.text); // changed value counts from the shown value, no same-frame jump
		HudIntCountBinding counter = countText.GetComponent<HudIntCountBinding>();
		counter.Tick(HudCountUp.Seconds * 0.5f);
		Assert.AreEqual("+$15/ROUND", countText.text); // 12 + (16 - 12) * OutQuad(0.5)
		counter.Tick(HudCountUp.Seconds);
		Assert.AreEqual("+$16/ROUND", countText.text);
	}

	[Test]
	public void Binder_RoutesRarityKeysToCounters_WithOwnedWeightMults()
	{
		EnsureCardIdRetriever();
		ShopManager shop = CreateShop(0, 0);

		DeckSO pool = ScriptableObject.CreateInstance<DeckSO>();
		_spawned.Add(pool);
		pool.deck = new List<GameObject>
		{
			MakeCard(EnumStorage.Rarity.Common, "C1"),
			MakeCard(EnumStorage.Rarity.Common, "C2"),
			MakeCard(EnumStorage.Rarity.Uncommon, "U1"),
			MakeCard(EnumStorage.Rarity.Rare, "R1"),
		};
		shop.shopPoolRef = pool;
		shop.useUnlockedPool = false;

		// Owned RarityWeight utility: double the Rare weight. Effective odds become 2/1/2.
		UtilityShopBonus.Bonus bonus = new UtilityShopBonus.Bonus();
		bonus.rarityWeightMults[EnumStorage.Rarity.Rare] = 2f;
		typeof(ShopManager).GetField("_utilityBonus", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(shop, bonus);

		GameObject pageGo = new GameObject("Page");
		_spawned.Add(pageGo);
		ShopHudBinder binder = pageGo.AddComponent<ShopHudBinder>();
		TMP_Text commonText = AddCountedChip(pageGo.transform, HudTextBinding.BindingKey.RarityCommon, "\u2726 {0}%");
		TMP_Text uncommonText = AddCountedChip(pageGo.transform, HudTextBinding.BindingKey.RarityUncommon, "\u2726\u2726 {0}%");
		TMP_Text rareText = AddCountedChip(pageGo.transform, HudTextBinding.BindingKey.RarityRare, "\u2726\u2726\u2726 {0}%");

		binder.Collect();
		binder.Refresh();
		Assert.AreEqual("\u2726 40%", commonText.text);
		Assert.AreEqual("\u2726\u2726 20%", uncommonText.text);
		Assert.AreEqual("\u2726\u2726\u2726 40%", rareText.text);
	}

	[Test]
	public void LiveShopHudPage_CountedChips_HaveMatchingBindings()
	{
		var page = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/ShopHud/ShopHudPage.prefab");
		Assert.IsNotNull(page, "missing live ShopHudPage prefab");
		var counters = page.GetComponentsInChildren<HudIntCountBinding>(true);
		var expected = new[]
		{
			HudTextBinding.BindingKey.Money,
			HudTextBinding.BindingKey.Income,
			HudTextBinding.BindingKey.RarityCommon,
			HudTextBinding.BindingKey.RarityUncommon,
			HudTextBinding.BindingKey.RarityRare
		};

		foreach (var key in expected)
		{
			HudIntCountBinding counter = null;
			foreach (var candidate in counters)
			{
				if (candidate.key == key) { counter = candidate; break; }
			}
			Assert.IsNotNull(counter, "live ShopHudPage has no counted chip for " + key);
			var textBinding = counter.GetComponent<HudTextBinding>();
			Assert.IsNotNull(textBinding, key + " counted chip has no sibling HudTextBinding");
			Assert.AreEqual(key, textBinding.key, key + " counter/text binding keys must match");
			Assert.IsNotNull(textBinding.target, key + " counted chip has no TMP target");
		}
	}
}

/// <summary>
/// Test double: overrides IsTravelHold with a settable flag so EditMode tests can fake a
/// phase travel without a PhaseTransitionDriver instance (the real driver is runtime-built
/// and does not exist in Edit Mode).
/// </summary>
internal class TravelHoldBinding : HudIntCountBinding
{
	/// <summary>Set true to fake an in-flight phase travel.</summary>
	public bool hold;

	protected override bool IsTravelHold() => hold;
}
