using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>
/// The shared card shadow is the physical-card hard shadow token. Physical card renderers and
/// world-space shop buttons must read it through PaletteTint, including minion shadows whose
/// colour lives in the URP material rather than SpriteRenderer.color.
/// </summary>
public class CardShadowPaletteTests
{
	private const string PalettePath = "Assets/Resources/GameColorPalette.asset";
	private const string ColorsFolder = "Assets/SORefs/Colors/";

	[Test]
	public void CardShadow_IsDedicatedTranslucentToken_NotTheNavyWash()
	{
		GameColorPalette palette = AssetDatabase.LoadAssetAtPath<GameColorPalette>(PalettePath);
		Assert.IsNotNull(palette);
		Assert.AreNotSame(palette.tooltipBg, palette.cardShadow,
			"The card shadow is physical ink, not the shared navy wash used by tooltips and panels.");
		Assert.AreEqual(palette.cardShadow.value, GameColorPalette.CardShadowColor);
		Assert.AreEqual(GameColorPalette.CardShadowColor, PaletteTint.Resolve(PaletteTint.Slot.CardShadow));
		Assert.Greater(palette.cardShadow.value.a, 0f);
		Assert.Less(palette.cardShadow.value.a, 1f, "The shadow must composite softly over both paper and navy.");
		StringAssert.StartsWith(ColorsFolder, AssetDatabase.GetAssetPath(palette.cardShadow));
	}

	[Test]
	public void ActivePhysicalCardShadows_ArePaletteDriven()
	{
		string[] paths =
		{
			"Assets/Prefabs/UXPrototype/PhysicalCardParent.prefab",
			"Assets/Prefabs/UXPrototype/StartCardParent.prefab"
		};
		int[] expectedShadowCounts = { 2, 2 };
		for (int i = 0; i < paths.Length; i++)
		{
			GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(paths[i]);
			Assert.IsNotNull(prefab, paths[i]);
			SpriteRenderer[] shadows = prefab.GetComponentsInChildren<SpriteRenderer>(true)
				.Where(sr => IsActiveUnder(sr.transform, prefab.transform)
					&& sr.name.IndexOf("Shadow", System.StringComparison.OrdinalIgnoreCase) >= 0)
				.ToArray();
			Assert.AreEqual(expectedShadowCounts[i], shadows.Length, paths[i] + " active hard-shadow renderer count changed");
			foreach (SpriteRenderer shadow in shadows)
			{
				PaletteTint tint = shadow.GetComponent<PaletteTint>();
				Assert.IsNotNull(tint, paths[i] + " / " + shadow.name + " must use PaletteTint");
				Assert.AreEqual(PaletteTint.Slot.CardShadow, tint.slot, paths[i] + " / " + shadow.name);
				Assert.IsFalse(tint.tintMaterialColor, "SpriteRenderer.color already drives this shadow.");
				tint.Apply();
				Assert.AreEqual((Color32)GameColorPalette.CardShadowColor, (Color32)shadow.color,
					paths[i] + " / " + shadow.name);
			}
		}
	}

	[Test]
	public void MinionMaterialShadow_TakesPaletteColorThroughMaterialPropertyBlock()
	{
		GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/UXPrototype/MinionPhysicalCardParent.prefab");
		Assert.IsNotNull(prefab);
		GameObject instance = Object.Instantiate(prefab);
		try
		{
			SpriteRenderer shadow = instance.GetComponentsInChildren<SpriteRenderer>(true)
				.Single(sr => sr.gameObject.activeSelf && sr.name == "PhysicalCardShadow");
			PaletteTint tint = shadow.GetComponent<PaletteTint>();
			Assert.IsNotNull(tint, "The nested PhysicalCard shadow must be palette-driven.");
			Assert.AreEqual(PaletteTint.Slot.CardShadow, tint.slot);
			Assert.IsTrue(tint.tintMaterialColor, "Mat_CardShadow renders the colour through its material, not SpriteRenderer.color.");
			Assert.IsTrue(shadow.sharedMaterial.HasProperty("_BaseColor"));
			Assert.IsTrue(shadow.sharedMaterial.HasProperty("_Color"));
			Assert.AreEqual(Color.white, shadow.color, "SpriteRenderer.color stays neutral; the material block carries the palette ink.");
			tint.Apply();
			var block = new MaterialPropertyBlock();
			shadow.GetPropertyBlock(block);
			Assert.AreEqual((Color32)GameColorPalette.CardShadowColor, (Color32)block.GetColor("_BaseColor"));
			Assert.AreEqual((Color32)GameColorPalette.CardShadowColor, (Color32)block.GetColor("_Color"));
			Assert.AreEqual(Color.white, shadow.color);
		}
		finally
		{
			Object.DestroyImmediate(instance);
		}
	}

	[Test]
	public void ShopWorldButton_Shadow_UsesTheSharedCardShadowSlot()
	{
		GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/ShopHud/Tpl_WorldButton.prefab");
		Assert.IsNotNull(prefab);
		Transform shadowTransform = prefab.transform.Find("Shadow");
		Assert.IsNotNull(shadowTransform, "The shop world button prefab keeps its authored hard-shadow child.");
		SpriteRenderer shadow = shadowTransform.GetComponent<SpriteRenderer>();
		PaletteTint tint = shadow.GetComponent<PaletteTint>();
		Assert.IsNotNull(tint);
		Assert.AreEqual(PaletteTint.Slot.CardShadow, tint.slot);
		Assert.IsFalse(tint.tintMaterialColor);
		tint.Apply();
		Assert.AreEqual(GameColorPalette.CardShadowColor, shadow.color,
			"Shop panel buttons must receive the same unified shadow token as the compendium buttons.");
	}

	private static bool IsActiveUnder(Transform target, Transform root)
	{
		for (Transform current = target; current != null && current != root; current = current.parent)
		{
			if (!current.gameObject.activeSelf)
			{
				return false;
			}
		}
		return target.gameObject.activeSelf;
	}
}
