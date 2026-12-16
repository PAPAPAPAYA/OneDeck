using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Shop chips v2 (plan-shop-chip-wins-total-2026-12-14): the wins chip shows the run's win
/// count alone and the TOTAL chip shows battles done / this run's battle count, both
/// zero-padded two digits. The format strings live in the ChipWinsV2 / ChipTotal prefabs, so
/// these tests load those real assets rather than supplying a format the game may not use.
/// </summary>
public class ShopHudChipTests
{
	private const string ChipWinsV2Path = "Assets/Prefabs/ShopHud/ChipWinsV2.prefab";
	private const string ChipTotalPath = "Assets/Prefabs/ShopHud/ChipTotal.prefab";
	private const string ShopHudPagePath = "Assets/Prefabs/ShopHud/ShopHudPage.prefab";

	private static GameObject InstantiatePrefab(string path)
	{
		var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
		Assert.IsNotNull(prefab, "missing prefab: " + path);
		var instance = Object.Instantiate(prefab);
		Assert.IsNotNull(instance, "failed to instantiate " + path);
		return instance;
	}

	[Test]
	public void Pad2_ZeroPadsToTwoDigits()
	{
		Assert.AreEqual("00", ShopHudBinder.Pad2(0));
		Assert.AreEqual("02", ShopHudBinder.Pad2(2));
		Assert.AreEqual("10", ShopHudBinder.Pad2(10));
	}

	[Test]
	public void WinsChip_PrefabFormat_CrownOverCountOnly()
	{
		var instance = InstantiatePrefab(ChipWinsV2Path);
		try
		{
			var binding = instance.GetComponentInChildren<HudTextBinding>(true);
			Assert.IsNotNull(binding, "ChipWinsV2 has no HudTextBinding");
			Assert.IsNotNull(binding.target, "ChipWinsV2 binding has no TMP target");
			Assert.AreEqual(HudTextBinding.BindingKey.Wins, binding.key, "ChipWinsV2 binding key");
			Assert.AreEqual("\U0001F732\n{0}", binding.format, "ChipWinsV2 prefab format");

			binding.Apply(ShopHudBinder.Pad2(2), string.Empty);
			Assert.AreEqual("\U0001F732\n02", binding.target.text);
			binding.Apply(ShopHudBinder.Pad2(0), string.Empty);
			Assert.AreEqual("\U0001F732\n00", binding.target.text);
		}
		finally
		{
			Object.DestroyImmediate(instance);
		}
	}

	[Test]
	public void TotalChip_PrefabFormat_DoneOverRunTotal()
	{
		var instance = InstantiatePrefab(ChipTotalPath);
		try
		{
			var binding = instance.GetComponentInChildren<HudTextBinding>(true);
			Assert.IsNotNull(binding, "ChipTotal has no HudTextBinding");
			Assert.IsNotNull(binding.target, "ChipTotal binding has no TMP target");
			Assert.AreEqual(HudTextBinding.BindingKey.RunBattles, binding.key, "ChipTotal binding key");
			Assert.AreEqual("TOTAL\n{0}/{1}", binding.format, "ChipTotal prefab format");

			binding.Apply(ShopHudBinder.Pad2(0), ShopHudBinder.Pad2(4));
			Assert.AreEqual("TOTAL\n00/04", binding.target.text);
			binding.Apply(ShopHudBinder.Pad2(2), ShopHudBinder.Pad2(7));
			Assert.AreEqual("TOTAL\n02/07", binding.target.text);
			binding.Apply(ShopHudBinder.Pad2(10), ShopHudBinder.Pad2(10));
			Assert.AreEqual("TOTAL\n10/10", binding.target.text);
		}
		finally
		{
			Object.DestroyImmediate(instance);
		}
	}

	[Test]
	public void LiveShopHudPage_UsesWinsAndTotalBindings()
	{
		var page = AssetDatabase.LoadAssetAtPath<GameObject>(ShopHudPagePath);
		Assert.IsNotNull(page, "missing prefab: " + ShopHudPagePath);
		var bindings = page.GetComponentsInChildren<HudTextBinding>(true);

		var wins = bindings.SingleOrDefault(b => b.key == HudTextBinding.BindingKey.Wins);
		var total = bindings.SingleOrDefault(b => b.key == HudTextBinding.BindingKey.RunBattles);
		Assert.IsNotNull(wins, "the live ShopHudPage has no Wins binding");
		Assert.IsNotNull(total, "the live ShopHudPage has no RunBattles binding");
		Assert.AreEqual("\U0001F732\n{0}", wins.format, "live wins chip format");
		Assert.AreEqual("TOTAL\n{0}/{1}", total.format, "live TOTAL chip format");
		Assert.IsNotNull(wins.target, "live wins chip has no TMP target");
		Assert.IsNotNull(total.target, "live TOTAL chip has no TMP target");
	}

	[Test]
	public void BindingKey_RunBattles_IsAppendedAfterTheReservedKeys()
	{
		Assert.AreEqual(11, (int)HudTextBinding.BindingKey.RunBattles);
		Assert.AreEqual(6, (int)HudTextBinding.BindingKey.Hearts, "the retired hearts key keeps its enum slot");
	}
}
