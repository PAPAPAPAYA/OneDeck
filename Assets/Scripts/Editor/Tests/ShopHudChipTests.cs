using NUnit.Framework;
using TMPro;
using UnityEngine;

/// <summary>
/// Shop chips v2 (plan-shop-chip-wins-total-2026-12-14): the wins chip shows the run's win
/// count alone and the TOTAL chip shows battles done / this run's battle count, both
/// zero-padded two digits. The format strings live in the ChipWinsV2 / ChipTotal prefabs.
/// </summary>
public class ShopHudChipTests
{
	private GameObject _go;
	private TMP_Text _text;
	private HudTextBinding _binding;

	[SetUp]
	public void SetUp()
	{
		_go = new GameObject("ShopHudChipTests");
		_text = _go.AddComponent<TextMeshProUGUI>();
		_binding = _go.AddComponent<HudTextBinding>();
		_binding.target = _text;
	}

	[TearDown]
	public void TearDown()
	{
		if (_go != null) Object.DestroyImmediate(_go);
	}

	[Test]
	public void Pad2_ZeroPadsToTwoDigits()
	{
		Assert.AreEqual("00", ShopHudBinder.Pad2(0));
		Assert.AreEqual("02", ShopHudBinder.Pad2(2));
		Assert.AreEqual("10", ShopHudBinder.Pad2(10));
	}

	[Test]
	public void WinsChip_Format_CrownOverCountOnly()
	{
		_binding.format = "\U0001F732\n{0}";
		_binding.Apply(ShopHudBinder.Pad2(2), string.Empty);
		Assert.AreEqual("\U0001F732\n02", _text.text);
		_binding.Apply(ShopHudBinder.Pad2(0), string.Empty);
		Assert.AreEqual("\U0001F732\n00", _text.text);
	}

	[Test]
	public void TotalChip_Format_DoneOverRunTotal()
	{
		_binding.format = "TOTAL\n{0}/{1}";
		_binding.Apply(ShopHudBinder.Pad2(0), ShopHudBinder.Pad2(4));
		Assert.AreEqual("TOTAL\n00/04", _text.text);
		_binding.Apply(ShopHudBinder.Pad2(2), ShopHudBinder.Pad2(7));
		Assert.AreEqual("TOTAL\n02/07", _text.text);
		_binding.Apply(ShopHudBinder.Pad2(10), ShopHudBinder.Pad2(10));
		Assert.AreEqual("TOTAL\n10/10", _text.text);
	}

	[Test]
	public void BindingKey_RunBattles_IsAppendedAfterTheReservedKeys()
	{
		Assert.AreEqual(11, (int)HudTextBinding.BindingKey.RunBattles);
		Assert.AreEqual(6, (int)HudTextBinding.BindingKey.Hearts, "the retired hearts key keeps its enum slot");
	}
}
