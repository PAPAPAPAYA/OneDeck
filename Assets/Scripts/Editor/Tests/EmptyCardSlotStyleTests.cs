using System.IO;
using System.Linq;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;

/// <summary>
/// EditMode guard for the unified recessed slot well (plan-shop-empty-slot-compendium-style-2027-01-01):
/// shop empty card slots render the compendium locked-slot look — a LockedShadow back plate plus a
/// SlotRecess well inset on the left/top edges — with no text, stars or colliders. Geometry and colors
/// must come from RecessedSlotWellStyle so the shop cannot drift from the compendium again.
/// </summary>
public class EmptyCardSlotStyleTests
{
	private const string BasePrefabPath = "Assets/Prefabs/UXPrototype/EmptyCardSpace.prefab";
	private const string ProductionPrefabPath = "Assets/Prefabs/UXPrototype/EmptyCardSpaceParent.prefab";
	private const string ScenePath = "Assets/Scenes/GameScene.unity";
	private const string RoundedCornerPath = "Assets/Resources/Sprites/RoundedCorner.png";
	private const string PaletteAssetPath = "Assets/Resources/GameColorPalette.asset";
	// ShopUXManager.SpawnEmptySlots rests the wrapper at physCardSize (0.8); pieces are authored at 0.5
	// so 0.5 * 0.8 reproduces the compendium piece scale 0.4 exactly.
	private const float WrapperScale = 0.8f;

	private static GameObject LoadPrefab(string path)
	{
		GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
		Assert.NotNull(prefab, "Prefab missing at " + path);
		return prefab;
	}

	private static void AssertColor(Color actual, Color expected, string message)
	{
		Assert.AreEqual(expected.r, actual.r, 1e-4f, message + " (r)");
		Assert.AreEqual(expected.g, actual.g, 1e-4f, message + " (g)");
		Assert.AreEqual(expected.b, actual.b, 1e-4f, message + " (b)");
		Assert.AreEqual(expected.a, actual.a, 1e-4f, message + " (a)");
	}

	private static void AssertVector2(Vector2 actual, Vector2 expected, string message)
	{
		Assert.AreEqual(expected.x, actual.x, 1e-4f, message + " (x)");
		Assert.AreEqual(expected.y, actual.y, 1e-4f, message + " (y)");
	}

	private static void AssertVector3(Vector3 actual, Vector3 expected, string message)
	{
		Assert.AreEqual(expected.x, actual.x, 1e-4f, message + " (x)");
		Assert.AreEqual(expected.y, actual.y, 1e-4f, message + " (y)");
		Assert.AreEqual(expected.z, actual.z, 1e-4f, message + " (z)");
	}

	private static void AssertRecessedPieces(Transform wellTr, Transform shadowTr, string label)
	{
		SpriteRenderer well = wellTr.GetComponent<SpriteRenderer>();
		SpriteRenderer shadow = shadowTr.GetComponent<SpriteRenderer>();
		Assert.NotNull(well, label + ": LockedWell must carry the SpriteRenderer");
		Assert.NotNull(shadow, label + ": LockedShadow must carry the SpriteRenderer");

		Sprite rounded = AssetDatabase.LoadAssetAtPath<Sprite>(RoundedCornerPath);
		Assert.NotNull(rounded, "RoundedCorner sprite missing at " + RoundedCornerPath);
		Assert.AreEqual("9-Sliced", shadow.sprite.name, label + ": shadow must use the 9-Sliced sub-sprite");
		Assert.AreEqual("9-Sliced", well.sprite.name, label + ": well must use the 9-Sliced sub-sprite");
		Assert.AreSame(rounded, shadow.sprite, label + ": shadow sprite must be the RoundedCorner asset");
		Assert.AreSame(rounded, well.sprite, label + ": well sprite must be the RoundedCorner asset");
		Assert.AreEqual(SpriteDrawMode.Sliced, shadow.drawMode, label + ": shadow must stay 9-sliced");
		Assert.AreEqual(SpriteDrawMode.Sliced, well.drawMode, label + ": well must stay 9-sliced");
		AssertVector2(shadow.size, RecessedSlotWellStyle.GetShadowWorldSize() / RecessedSlotWellStyle.PieceScale, label + ": shadow renderer size");
		AssertVector2(well.size, RecessedSlotWellStyle.GetWellWorldSize() / RecessedSlotWellStyle.PieceScale, label + ": well renderer size");
		Assert.AreEqual(0, shadow.sortingOrder, label + ": shadow sortingOrder");
		Assert.AreEqual(0, well.sortingOrder, label + ": well sortingOrder");
		Assert.AreEqual(0, shadowTr.gameObject.layer, label + ": shadow stays on the default shop layer");
		Assert.AreEqual(0, wellTr.gameObject.layer, label + ": well stays on the default shop layer");
		AssertVector3(shadowTr.localScale, new Vector3(0.5f, 0.5f, 1f), label + ": shadow local scale");
		AssertVector3(wellTr.localScale, new Vector3(0.5f, 0.5f, 1f), label + ": well local scale");
		// Authored container scale is 1; the wrapper's runtime 0.8 divides the world offsets.
		AssertVector3(shadowTr.localPosition, RecessedSlotWellStyle.GetShadowWorldOffset() / WrapperScale, label + ": shadow local position");
		AssertVector3(wellTr.localPosition, RecessedSlotWellStyle.GetWellWorldOffset() / WrapperScale, label + ": well local position");

		// PaletteTint drives the well; the shadow bakes GetShopShadowColor() because PaletteTint
		// cannot express the card-shadow Lerp/alpha derivation. Shop panels are opaque navy now,
		// so the shop shadow is identical to the compendium GetShadowColor() (alpha 0.62).
		AssertColor(shadow.color, RecessedSlotWellStyle.GetShopShadowColor(), label + ": baked shadow color must equal GetShopShadowColor()");
		Assert.IsEmpty(shadowTr.GetComponents<PaletteTint>(), label + ": shadow must not carry PaletteTint (no Lerp/alpha override possible)");
		PaletteTint tint = wellTr.GetComponent<PaletteTint>();
		Assert.NotNull(tint, label + ": well colour must be driven by PaletteTint");
		Assert.AreEqual(PaletteTint.Slot.SlotRecess, tint.slot, label + ": well must use the slotRecess token");
		AssertColor(well.color, GameColorPalette.SlotRecessColor, label + ": baked well colour must resolve the slotRecess token");
	}

	[Test]
	public void BasePrefab_IsRecessedShadowPlusWell_NoTextNoCollider()
	{
		GameObject root = LoadPrefab(BasePrefabPath);
		Assert.IsTrue(root.activeSelf, "Base prefab: root must be active");
		Assert.IsTrue(root.GetComponentsInChildren<Component>(true).All(c => c != null),
			"Base prefab: no missing/stale components may remain");

		Transform[] transforms = root.GetComponentsInChildren<Transform>(true);
		Assert.AreEqual(3, transforms.Length, "Base prefab: root + LockedWell + LockedShadow only");
		Transform wellTr = root.transform.Find("LockedWell");
		Transform shadowTr = root.transform.Find("LockedShadow");
		Assert.NotNull(wellTr, "Base prefab: LockedWell must exist");
		Assert.NotNull(shadowTr, "Base prefab: LockedShadow must exist");
		Assert.IsTrue(wellTr.gameObject.activeSelf, "Base prefab: well must be active");
		Assert.IsTrue(shadowTr.gameObject.activeSelf, "Base prefab: shadow must be active");

		Assert.IsEmpty(root.GetComponentsInChildren<TMP_Text>(true), "Base prefab: empty slots stay textless (no stars/TMP)");
		Assert.IsEmpty(root.GetComponentsInChildren<Collider>(true), "Base prefab: no 3D collider");
		Assert.IsEmpty(root.GetComponentsInChildren<Collider2D>(true), "Base prefab: no 2D collider");

		AssertRecessedPieces(wellTr, shadowTr, "Base prefab");
		Assert.AreEqual(0, root.layer, "Base prefab: root stays on the default shop layer");
		AssertVector3(root.transform.localScale, new Vector3(WrapperScale, WrapperScale, WrapperScale), "Base prefab rest scale matches PhysicalCardParent");

		// cardFace must be null so CardPhysObjScript.BuildFlipRoot early-returns and ApplyColor keeps
		// the baked palette colors (RC-20260724-row57).
		CardPhysObjScript cps = root.GetComponent<CardPhysObjScript>();
		Assert.NotNull(cps, "Base prefab: root keeps CardPhysObjScript for prefab structure expectations");
		Assert.IsNull(cps.cardFace, "Base prefab: cardFace must be null so flip machinery never builds");
		Assert.IsNull(cps.cardNamePrint, "Base prefab: no card name print");
		Assert.IsNull(cps.cardDescPrint, "Base prefab: no card desc print");
	}

	[Test]
	public void ProductionPrefab_KeepsWrapperAndMatchesCompendiumGeometryAtRuntimeScale()
	{
		GameObject root = LoadPrefab(ProductionPrefabPath);
		Assert.IsTrue(root.GetComponentsInChildren<Component>(true).All(c => c != null),
			"Production prefab: no missing/stale components may remain");
		Transform[] transforms = root.GetComponentsInChildren<Transform>(true);
		Assert.AreEqual(4, transforms.Length, "Production prefab: wrapper + nested EmptyCardSpace + LockedWell + LockedShadow only");
		Transform nested = root.transform.Find("EmptyCardSpace");
		Assert.NotNull(nested, "Production prefab: nested base instance must remain");
		AssertVector3(nested.localScale, Vector3.one, "Production prefab neutralises the base rest scale; ShopUXManager applies physCardSize once to the wrapper");
		AssertVector3(root.transform.localScale, Vector3.one, "Production prefab wrapper rest scale");

		Transform wellTr = nested.Find("LockedWell");
		Transform shadowTr = nested.Find("LockedShadow");
		Assert.NotNull(wellTr, "Production prefab: LockedWell must descend from the nested base instance");
		Assert.NotNull(shadowTr, "Production prefab: LockedShadow must descend from the nested base instance");
		AssertRecessedPieces(wellTr, shadowTr, "Production prefab");
		Assert.IsEmpty(root.GetComponentsInChildren<TMP_Text>(true), "Production prefab: empty slots stay textless");
		Assert.IsEmpty(root.GetComponentsInChildren<Collider>(true), "Production prefab: no 3D collider");
		Assert.IsEmpty(root.GetComponentsInChildren<Collider2D>(true), "Production prefab: no 2D collider");

		// Exactly one CardPhysObjScript on the wrapper root, placeholder-safe (null face/prints).
		CardPhysObjScript[] phys = root.GetComponentsInChildren<CardPhysObjScript>(true);
		Assert.AreEqual(1, phys.Length, "Production prefab: only the wrapper CardPhysObjScript must remain");
		Assert.AreSame(root, phys[0].gameObject, "Production prefab: the surviving CardPhysObjScript lives on the wrapper root");
		Assert.IsNull(phys[0].cardFace, "Production prefab: wrapper cardFace stays null so BuildFlipRoot early-returns");
		Assert.IsNull(phys[0].cardNamePrint, "Production prefab: wrapper cardNamePrint stays null");
		Assert.IsNull(phys[0].cardDescPrint, "Production prefab: wrapper cardDescPrint stays null");

		// GameScene must keep spawning this exact prefab; read the wiring from the scene file so the
		// test never opens or mutates the scene.
		string sceneText = File.ReadAllText(ScenePath);
		string expectedReference = "emptyCardSpacePrefab: {fileID: " + GlobalObjectId.GetGlobalObjectIdSlow(root.GetInstanceID()).targetObjectId +
			", guid: " + AssetDatabase.AssetPathToGUID(ProductionPrefabPath) + ", type: 3}";
		Assert.IsTrue(sceneText.Contains(expectedReference), "GameScene.emptyCardSpacePrefab must keep pointing at " + ProductionPrefabPath + " (looked for: " + expectedReference + ")");

		// Runtime footprint: wrapper at physCardSize (0.8) must reproduce the compendium locked-well
		// world dimensions and the 0.04 left/top inset with flush right/bottom edges. The instance
		// lives in the test runner's untitled scene; authored scenes are never opened or mutated.
		GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(root);
		Assert.NotNull(instance, "Instantiating the production prefab must succeed");
		try
		{
			instance.transform.localScale = new Vector3(WrapperScale, WrapperScale, WrapperScale);
			Bounds shadowBounds = instance.transform.Find("EmptyCardSpace/LockedShadow").GetComponent<SpriteRenderer>().bounds;
			Bounds wellBounds = instance.transform.Find("EmptyCardSpace/LockedWell").GetComponent<SpriteRenderer>().bounds;
			AssertVector2(shadowBounds.size, RecessedSlotWellStyle.GetShadowWorldSize(), "Shadow world size at wrapper 0.8");
			AssertVector2(wellBounds.size, RecessedSlotWellStyle.GetWellWorldSize(), "Well world size at wrapper 0.8");
			Assert.AreEqual(instance.transform.position.x, shadowBounds.center.x, 1e-3f, "Shadow centered on the slot (x)");
			Assert.AreEqual(instance.transform.position.y, shadowBounds.center.y, 1e-3f, "Shadow centered on the slot (y)");
			Assert.AreEqual(RecessedSlotWellStyle.LockedBorder, wellBounds.min.x - shadowBounds.min.x, 1e-3f, "Left rim: well inset by LockedBorder");
			Assert.AreEqual(RecessedSlotWellStyle.LockedBorder, shadowBounds.max.y - wellBounds.max.y, 1e-3f, "Top rim: well inset by LockedBorder");
			Assert.AreEqual(shadowBounds.max.x, wellBounds.max.x, 1e-3f, "Right edges flush");
			Assert.AreEqual(shadowBounds.min.y, wellBounds.min.y, 1e-3f, "Bottom edges flush");
			Assert.Less(wellBounds.center.z, shadowBounds.center.z, "Well renders in front of the shadow (smaller z)");
			Assert.AreEqual(RecessedSlotWellStyle.ShadowZOffset, shadowBounds.center.z, 1e-3f, "Shadow sits 0.02 behind the slot center");
			Assert.Less(shadowBounds.center.z, 0.5f, "Pieces render in front of the section panels (ShopSectionPanels.PanelZ = 0.5)");
		}
		finally
		{
			Object.DestroyImmediate(instance);
		}
	}

	[Test]
	public void Palette_KeepsRetiredTokensAndSharedDerivations()
	{
		GameColorPalette palette = AssetDatabase.LoadAssetAtPath<GameColorPalette>(PaletteAssetPath);
		Assert.NotNull(palette, "GameColorPalette missing at " + PaletteAssetPath);
		Assert.NotNull(palette.emptySlotWell, "Retired emptySlotWell token must stay wired (field kept, unused by empty slots)");
		Assert.AreEqual("Navy Faint", palette.emptySlotWell.name, "Retired token keeps its colour-word asset");
		Assert.NotNull(palette.slotRecess, "slotRecess token must stay wired");
		Assert.NotNull(palette.cardShadow, "cardShadow token must stay wired");
		Assert.AreEqual(19, (int)PaletteTint.Slot.EmptySlotWell, "PaletteTint slot values are serialized append-only integers (EmptySlotWell kept)");
		Assert.AreEqual(10, (int)PaletteTint.Slot.SlotRecess, "PaletteTint slot values are serialized append-only integers (SlotRecess)");

		AssertColor(GameColorPalette.EmptySlotWellColor, palette.emptySlotWell.value, "EmptySlotWellColor keeps resolving the retired token");
		AssertColor(RecessedSlotWellStyle.GetWellColor(), GameColorPalette.SlotRecessColor, "GetWellColor must resolve the shared slotRecess token");
		Color expectedShadow = Color.Lerp(GameColorPalette.CardShadowColor, Color.black, 0.55f);
		expectedShadow.a = 0.62f;
		AssertColor(RecessedSlotWellStyle.GetShadowColor(), expectedShadow, "GetShadowColor must derive from cardShadow (Lerp 0.55, alpha 0.62)");
		Color expectedShopShadow = Color.Lerp(GameColorPalette.CardShadowColor, Color.black, 0.55f);
		expectedShopShadow.a = RecessedSlotWellStyle.ShadowAlpha;
		AssertColor(RecessedSlotWellStyle.GetShopShadowColor(), expectedShopShadow, "GetShopShadowColor must derive from cardShadow (Lerp 0.55, alpha 0.62)");
		AssertColor(RecessedSlotWellStyle.GetShopShadowColor(), RecessedSlotWellStyle.GetShadowColor(), "Shop and compendium empty-slot shadows share GetShadowColor()");
	}
}
