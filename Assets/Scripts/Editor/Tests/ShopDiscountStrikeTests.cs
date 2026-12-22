using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Regression guard for the utility-discount price label: the label must stay plain text and
/// the diagonal line must span only the original price. Marking the price with &lt;s&gt; for
/// PriceStrikeLine also made TMP draw its own horizontal strikethrough.
/// </summary>
public class ShopDiscountStrikeTests
{
	private const string PriceButtonPath = "Assets/Prefabs/ShopHud/PriceButton.prefab";

	[TestCase(4, 2, 2, "$4 $2", 2)]
	[TestCase(12, 7, 5, "$12 $7", 3)]
	[TestCase(10, 0, 10, "$10 $0", 3)]
	public void DiscountPriceText_IsPlain_AndReportsOnlyTheBasePrice(
		int basePrice, int displayPrice, int discountOff, string expectedText, int expectedStruckCharacters)
	{
		string text = ShopCardView.FormatPriceDisplay(basePrice, displayPrice, discountOff, out int struckCharacters);

		Assert.AreEqual(expectedText, text);
		Assert.AreEqual(expectedStruckCharacters, struckCharacters);
		Assert.IsFalse(text.Contains("<"), "discount markup would make TMP draw the unwanted horizontal line");
	}

	[TestCase(4, 4, "$4")]
	[TestCase(4, 2, "$2")]
	public void UndiscountedPriceText_IsPlain_WithNoStrikeRange(int basePrice, int displayPrice, string expectedText)
	{
		string text = ShopCardView.FormatPriceDisplay(basePrice, displayPrice, 0, out int struckCharacters);

		Assert.AreEqual(expectedText, text);
		Assert.AreEqual(0, struckCharacters);
		Assert.IsFalse(text.Contains("<"));
	}

	[Test]
	public void PriceButtonPrefab_PlainDiscount_HasNoTmpStrikethrough_AndRangeCoversOnlyBasePrice()
	{
		var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PriceButtonPath);
		Assert.IsNotNull(prefab, "missing prefab: " + PriceButtonPath);
		var instance = Object.Instantiate(prefab);
		try
		{
			var label = instance.GetComponentInChildren<TMP_Text>(true);
			var strikeLine = instance.GetComponentInChildren<PriceStrikeLine>(true);
			Assert.IsNotNull(label, "PriceButton prefab has no TMP label");
			Assert.IsNotNull(strikeLine, "PriceButton prefab has no baked PriceStrikeLine child");

			string text = ShopCardView.FormatPriceDisplay(4, 2, 2, out int struckCharacters);
			label.text = text;
			label.ForceMeshUpdate(false, false);
			TMP_TextInfo textInfo = label.textInfo;
			Assert.AreEqual(text.Length, textInfo.characterCount, "every displayed character must be measured");
			for (int i = 0; i < textInfo.characterCount; i++)
			{
				Assert.AreEqual(0, (int)(textInfo.characterInfo[i].style & FontStyles.Strikethrough),
					"plain discount text must not ask TMP to draw its horizontal line at index " + i);
			}

			Assert.IsTrue(PriceStrikeLine.TryGetStruckRegion(textInfo, 0, struckCharacters,
				out float minX, out float maxX, out float minY, out float maxY), "base price must produce a struck region");
			Assert.AreEqual(Mathf.Min(textInfo.characterInfo[0].topLeft.x, textInfo.characterInfo[1].topLeft.x), minX, 0.001f);
			Assert.AreEqual(Mathf.Max(textInfo.characterInfo[0].bottomRight.x, textInfo.characterInfo[1].bottomRight.x), maxX, 0.001f);
			Assert.Less(minY, maxY);
			Assert.Less(maxX, textInfo.characterInfo[3].topLeft.x, "the reduced price must stay outside the line span");

			Assert.IsTrue(PriceStrikeLine.TryGetStruckRegion(textInfo, 0, text.Length,
				out _, out float allMaxX, out _, out _));
			Assert.Greater(allMaxX, maxX, "the reduced price must still be measured to the right of the base price");
		}
		finally
		{
			Object.DestroyImmediate(instance);
		}
	}

	[Test]
	public void StruckRegion_RejectsEmptyOrOutOfRangeSelection()
	{
		var textInfo = new TMP_TextInfo();
		textInfo.characterCount = 0;
		Assert.IsFalse(PriceStrikeLine.TryGetStruckRegion(textInfo, 0, 2,
			out _, out _, out _, out _));
	}
}
