using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using TMPro;
using UnityEngine;

/// <summary>
/// HudMoneyBinding (shop money chip roll, plan 2026-12-13): first push snaps, pushes
/// step via the HPNumericCounter tick math (the same statics the combat HP numeric uses
/// — their goldens already live in HPNumericCounterTests, not re-tested here), retarget
/// mid-count settles on the new target, an OnDisable-interrupted count resumes on the
/// next push, and ShopHudBinder gates the instant Money text path while a roll binding
/// is present (the instant write would clobber the mid-roll text every refresh tick).
/// </summary>
public class HudMoneyBindingTests
{
	private readonly List<Object> _spawned = new List<Object>();
	private ShopManager _shop;

	[TearDown]
	public void TearDown()
	{
		if (_shop != null && ShopManager.me == _shop) ShopManager.me = null;
		foreach (Object obj in _spawned)
		{
			if (obj != null) Object.DestroyImmediate(obj);
		}
		_spawned.Clear();
		_shop = null;
	}

	private HudMoneyBinding CreateBinding(string format, out TMP_Text text)
	{
		GameObject go = new GameObject("MoneyBinding");
		_spawned.Add(go);
		TMP_Text tmp = go.AddComponent<TextMeshProUGUI>();
		HudMoneyBinding binding = go.AddComponent<HudMoneyBinding>();
		binding.format = format;
		binding.target = tmp;
		text = tmp;
		return binding;
	}

	[Test]
	public void FirstPush_SnapsWithoutRolling()
	{
		HudMoneyBinding binding = CreateBinding("${0}", out TMP_Text text);
		binding.SetTarget(42);
		Assert.AreEqual("$42", text.text);
	}

	[Test]
	public void PushSameValueWhileSettled_DoesNotRestartOrRewrite()
	{
		HudMoneyBinding binding = CreateBinding("${0}", out TMP_Text text);
		binding.SetTarget(42);
		text.text = "SENTINEL"; // a settled same-value push must not rewrite the TMP
		binding.SetTarget(42);
		Assert.AreEqual("SENTINEL", text.text);
	}

	[Test]
	public void ChangedPush_StepsSameFrame()
	{
		HudMoneyBinding binding = CreateBinding("${0}", out TMP_Text text);
		binding.SetTarget(0);
		binding.SetTarget(100);
		// Sync first step: StepSizeFor(100, stepMs=50, targetCountMs=500) = ceil(100/10) = 10.
		Assert.AreEqual("$10", text.text);
	}

	[Test]
	public void TickSettlesExactlyOnTarget()
	{
		HudMoneyBinding binding = CreateBinding("${0}", out TMP_Text text);
		binding.SetTarget(0);
		binding.SetTarget(100);
		for (int i = 0; i < 40; i++)
		{
			binding.Tick(0.5f); // 500ms per call — far above any step delay
		}
		Assert.AreEqual("$100", text.text);
	}

	[Test]
	public void DecreaseRollsDown()
	{
		HudMoneyBinding binding = CreateBinding("${0}", out TMP_Text text);
		binding.SetTarget(50);
		binding.SetTarget(20);
		// Sync first step downward: StepSizeFor(30) = ceil(30/10) = 3 → 50-3 = 47.
		Assert.AreEqual("$47", text.text);
		for (int i = 0; i < 40; i++) binding.Tick(0.5f);
		Assert.AreEqual("$20", text.text);
	}

	[Test]
	public void RetargetMidCount_SettlesOnNewTarget()
	{
		HudMoneyBinding binding = CreateBinding("${0}", out TMP_Text text);
		binding.SetTarget(0);
		binding.SetTarget(100); // starts counting, shown=10
		binding.SetTarget(30);  // mid-count retarget: HP semantics — no same-frame step, next tick applies it
		Assert.AreEqual("$10", text.text);
		for (int i = 0; i < 40; i++) binding.Tick(0.5f);
		Assert.AreEqual("$30", text.text);
	}

	[Test]
	public void DisableMidCount_ResumesOnNextPush()
	{
		HudMoneyBinding binding = CreateBinding("${0}", out TMP_Text text);
		binding.SetTarget(0);
		binding.SetTarget(100); // shown=10, counting
		// OnDisable does not fire on SetActive in Edit Mode, so replicate its effect
		// (stop stepping, keep _shown) by clearing the flag the same way OnDisable does.
		typeof(HudMoneyBinding).GetField("_counting", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(binding, false);
		binding.SetTarget(100); // same purse again — must resume, not sit stuck at $10
		// StepSizeFor(90) = ceil(90/10) = 9, applied synchronously in the push.
		Assert.AreEqual("$19", text.text);
		for (int i = 0; i < 40; i++) binding.Tick(0.5f);
		Assert.AreEqual("$100", text.text);
	}

	[Test]
	public void Binder_PresenceOfRollBinding_GatesInstantMoneyText()
	{
		GameObject shopGo = new GameObject("HudMoneyBindingTests_Shop");
		_spawned.Add(shopGo);
		_shop = shopGo.AddComponent<ShopManager>();
		IntSO purse = ScriptableObject.CreateInstance<IntSO>();
		_spawned.Add(purse);
		purse.value = 42;
		_shop.purse = purse;
		IntSO payCheck = ScriptableObject.CreateInstance<IntSO>();
		_spawned.Add(payCheck);
		payCheck.value = 0;
		_shop.payCheck = payCheck;
		ShopManager.me = _shop; // Awake does not run on Edit Mode AddComponent — wire the singleton by hand

		GameObject pageGo = new GameObject("Page");
		_spawned.Add(pageGo);
		ShopHudBinder binder = pageGo.AddComponent<ShopHudBinder>();

		GameObject instantGo = new GameObject("InstantMoney");
		instantGo.transform.SetParent(pageGo.transform, false);
		TMP_Text instantText = instantGo.AddComponent<TextMeshProUGUI>();
		HudTextBinding instant = instantGo.AddComponent<HudTextBinding>();
		instant.key = HudTextBinding.BindingKey.Money;
		instant.target = instantText;

		GameObject rollGo = new GameObject("RollMoney");
		rollGo.transform.SetParent(pageGo.transform, false);
		TMP_Text rollText = rollGo.AddComponent<TextMeshProUGUI>();
		HudMoneyBinding roll = rollGo.AddComponent<HudMoneyBinding>();
		roll.target = rollText;

		binder.Collect();
		binder.Refresh();
		Assert.AreEqual("$42", rollText.text);           // roll binding snapped the purse
		// TMP default m_text is null, so "never written" is null-or-empty, not "".
		Assert.IsTrue(string.IsNullOrEmpty(instantText.text), "instant Money path must stay gated while a roll binding is present"); // instant Money path gated

		// Fallback: no roll binding → the instant path writes again.
		Object.DestroyImmediate(rollGo);
		binder.Collect();
		binder.Refresh();
		Assert.AreEqual("42", instantText.text);
	}
}
