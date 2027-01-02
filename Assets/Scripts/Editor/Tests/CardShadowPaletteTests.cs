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
	public void ShopWorldButton_Shadow_UsesMidnightAlphaButtonShadowSlot()
	{
		GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/ShopHud/Tpl_WorldButton.prefab");
		Assert.IsNotNull(prefab);
		Transform shadowTransform = prefab.transform.Find("Shadow");
		Assert.IsNotNull(shadowTransform, "The shop world button prefab keeps its authored hard-shadow child.");
		SpriteRenderer shadow = shadowTransform.GetComponent<SpriteRenderer>();
		PaletteTint tint = shadow.GetComponent<PaletteTint>();
		Assert.IsNotNull(tint);
		Assert.AreEqual(PaletteTint.Slot.ButtonShadow, tint.slot);
		Assert.IsFalse(tint.tintMaterialColor);
		tint.Apply();
		Assert.AreEqual(GameColorPalette.ButtonShadowColor, shadow.color,
			"Shop panel buttons must receive the translucent Midnight Alpha button shadow token.");
		Assert.Less(GameColorPalette.ButtonShadowColor.a, 1f,
			"The button shadow composites softly over the opaque Navy panel.");
		GameColorPalette palette = AssetDatabase.LoadAssetAtPath<GameColorPalette>(PalettePath);
		Assert.IsNotNull(palette);
		Assert.IsNotNull(palette.buttonShadow, "The palette wires buttonShadow to a ColorSO asset.");
		Assert.AreEqual("Assets/SORefs/Colors/Midnight Alpha.asset", AssetDatabase.GetAssetPath(palette.buttonShadow),
			"buttonShadow points at the translucent Midnight Alpha asset (Navy Alpha shares Navy's RGB and vanishes on pure Navy).");
		Assert.AreEqual(0.5019608f, palette.buttonShadow.value.a, 0.001f,
			"The Midnight Alpha shadow keeps its baked ~0.502 alpha.");
		float shadowRgbSum = palette.buttonShadow.value.r + palette.buttonShadow.value.g + palette.buttonShadow.value.b;
		float panelRgbSum = palette.shopPanelBg.value.r + palette.shopPanelBg.value.g + palette.shopPanelBg.value.b;
		Assert.Less(shadowRgbSum, panelRgbSum,
			"ButtonShadowColor RGB must be darker than ShopPanelBgColor so the shadow reads on the Navy panel.");

		GameObject rerollPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/ShopHud/RerollButton.prefab");
		Assert.IsNotNull(rerollPrefab);
		Transform rerollShadow = rerollPrefab.transform.Find("Shadow");
		Assert.IsNotNull(rerollShadow, "The reroll button prefab keeps its authored hard-shadow child.");
		PaletteTint rerollTint = rerollShadow.GetComponent<PaletteTint>();
		Assert.IsNotNull(rerollTint);
		Assert.AreEqual(PaletteTint.Slot.ButtonShadow, rerollTint.slot,
			"The reroll button inherits the base ButtonShadow slot — its shadow stays Midnight Alpha on the Navy panel.");
	}

	[Test]
	public void TopBarHudChrome_Shadows_UseOpaqueHudShadowSlot()
	{
		// User ruling 2027-01-02: the leave-shop button, the HP name plate, and the
		// pause/options button (top-right pause glyph) sit on the shop BACKGROUND
		// (not the Navy panel), so their shadows must read as solid opaque Navy
		// blocks via the dedicated hudShadow slot — never the translucent
		// Midnight Alpha ButtonShadow used by panel buttons.
		GameColorPalette palette = AssetDatabase.LoadAssetAtPath<GameColorPalette>(PalettePath);
		Assert.IsNotNull(palette);
		Assert.IsNotNull(palette.hudShadow, "The palette wires hudShadow to a ColorSO asset.");
		Assert.AreEqual("Assets/SORefs/Colors/Navy.asset", AssetDatabase.GetAssetPath(palette.hudShadow),
			"hudShadow points at the opaque Navy asset.");
		Assert.AreEqual(1f, GameColorPalette.HudShadowColor.a, "The HUD chrome shadow token stays opaque.");
		Assert.AreEqual(GameColorPalette.HudShadowColor, PaletteTint.Resolve(PaletteTint.Slot.HudShadow));

		string[] paths =
		{
			"Assets/Prefabs/ShopHud/ExitButton.prefab",
			"Assets/Prefabs/ShopHud/Tpl_HpNamePlate.prefab",
			"Assets/Prefabs/ShopHud/OptionsButton.prefab"
		};
		foreach (string path in paths)
		{
			GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
			Assert.IsNotNull(prefab, path);
			Transform shadowTransform = prefab.transform.Find("Shadow");
			Assert.IsNotNull(shadowTransform, path + " keeps its authored hard-shadow child.");
			SpriteRenderer shadow = shadowTransform.GetComponent<SpriteRenderer>();
			PaletteTint tint = shadow.GetComponent<PaletteTint>();
			Assert.IsNotNull(tint, path + " / Shadow must use PaletteTint");
			Assert.AreEqual(PaletteTint.Slot.HudShadow, tint.slot, path + " / Shadow overrides the slot to HudShadow.");
			Assert.IsFalse(tint.tintMaterialColor);
			tint.Apply();
			Assert.AreEqual(GameColorPalette.HudShadowColor, shadow.color, path + " / Shadow bakes the opaque Navy HUD shadow.");
			Assert.AreEqual(1f, shadow.color.a, path + " / Shadow alpha stays opaque.");
		}
	}

	[Test]
	public void OpaqueNavyUiTokens_AreOpaque_SettleAndCardShadowStayTranslucent()
	{
		Assert.AreEqual(1f, GameColorPalette.ShopPanelBgColor.a);
		Assert.AreEqual(1f, GameColorPalette.ChipBgColor.a);
		Assert.AreEqual(1f, GameColorPalette.TooltipBgColor.a);
		Assert.AreEqual(1f, GameColorPalette.HpPlateShadowColor.a);
		Assert.AreEqual(1f, GameColorPalette.HudShadowColor.a, "hudShadow stays the opaque Navy top-bar chrome token.");
		Assert.Less(GameColorPalette.ButtonShadowColor.a, 1f, "buttonShadow stays the translucent Midnight Alpha token.");
		Assert.Less(GameColorPalette.CardShadowColor.a, 1f, "cardShadow stays the translucent Midnight Alpha token.");
		Assert.Less(GameColorPalette.SettleDimColor.a, 1f, "settleDim stays the translucent Navy Alpha token.");
		Assert.AreEqual(RecessedSlotWellStyle.ShadowAlpha, RecessedSlotWellStyle.GetShadowColor().a, 1e-4f);
		Assert.AreEqual(GameColorPalette.ButtonShadowColor, PaletteTint.Resolve(PaletteTint.Slot.ButtonShadow));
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
