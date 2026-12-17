using System.Linq;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;

/// <summary>
/// EditMode guard for the refreshed empty card slot (plan-empty-card-slot-refresh-2026-12-17):
/// one textless rounded dark well, the same footprint as a real card face, tinted by the
/// dedicated palette token, with no collider or hover surface.
/// </summary>
public class EmptyCardSlotStyleTests
{
	private const string BasePrefabPath = "Assets/Prefabs/UXPrototype/EmptyCardSpace.prefab";
	private const string ProductionPrefabPath = "Assets/Prefabs/UXPrototype/EmptyCardSpaceParent.prefab";
	private const string CardTemplatePath = "Assets/Prefabs/UXPrototype/PhysicalCardParent.prefab";
	private const string RoundedCornerPath = "Assets/Resources/Sprites/RoundedCorner.png";
	private const string PaletteAssetPath = "Assets/Resources/GameColorPalette.asset";

	private static GameObject LoadPrefab(string path)
	{
		GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
		Assert.NotNull(prefab, "Prefab missing at " + path);
		return prefab;
	}

	private static Transform FindFace(GameObject root)
	{
		return root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "PhysicalCardFace");
	}

	private static void AssertScale(Vector3 actual, float expected, string message)
	{
		Assert.AreEqual(expected, actual.x, 1e-4f, message + " (x)");
		Assert.AreEqual(expected, actual.y, 1e-4f, message + " (y)");
		Assert.AreEqual(expected, actual.z, 1e-4f, message + " (z)");
	}

	private static void AssertColor(Color actual, Color expected, string message)
	{
		Assert.AreEqual(expected.r, actual.r, 1e-4f, message + " (r)");
		Assert.AreEqual(expected.g, actual.g, 1e-4f, message + " (g)");
		Assert.AreEqual(expected.b, actual.b, 1e-4f, message + " (b)");
		Assert.AreEqual(expected.a, actual.a, 1e-4f, message + " (a)");
	}

	private static void AssertWellVisual(GameObject root, Transform face, string label)
	{
		Assert.NotNull(face, label + ": PhysicalCardFace is missing");
		Assert.IsTrue(root.GetComponentsInChildren<Component>(true).All(c => c != null),
			label + ": prefab contains a missing/stale component; variant overrides must not outlive removed base children");

		Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
		Assert.AreEqual(1, renderers.Length, label + ": only the single well renderer may remain");
		SpriteRenderer sr = renderers[0] as SpriteRenderer;
		Assert.NotNull(sr, label + ": the single renderer must be the SpriteRenderer on PhysicalCardFace");
		Assert.AreSame(face, sr.transform, label + ": the visible well must live on PhysicalCardFace");

		Assert.IsEmpty(root.GetComponentsInChildren<TMP_Text>(true), label + ": the well must be textless");
		Assert.IsEmpty(root.GetComponentsInChildren<Collider2D>(true), label + ": the well must not accept pointer input");
		Assert.IsEmpty(root.GetComponentsInChildren<Collider>(true), label + ": the well must not accept 3D pointer input");

		Sprite rounded = AssetDatabase.LoadAssetAtPath<Sprite>(RoundedCornerPath);
		Assert.NotNull(rounded, "RoundedCorner sprite missing at " + RoundedCornerPath);
		Assert.AreSame(rounded, sr.sprite, label + ": the well must use the same RoundedCorner sprite as real cards");
		Assert.AreEqual(SpriteDrawMode.Sliced, sr.drawMode, label + ": the rounded corners must stay 9-sliced at card aspect");
		Assert.AreEqual(new Vector2(6.4f, 9.2f), sr.size, label + ": 6.4 x 9.2 at face scale 0.5 is the 3.2 x 4.6 card-face footprint");
		Assert.AreEqual(new Vector4(64f, 64f, 64f, 64f), sr.sprite.border, label + ": RoundedCorner border must remain 64 px for the card corner radius");

		Assert.AreEqual(0.5f, face.localScale.x, 1e-4f, label + ": face x scale");
		Assert.AreEqual(0.5f, face.localScale.y, 1e-4f, label + ": face y scale");
		Assert.AreEqual(2f, face.localScale.z, 1e-4f, label + ": face z scale mirrors PhysicalCardParent");

		PaletteTint tint = face.GetComponent<PaletteTint>();
		Assert.NotNull(tint, label + ": the well colour must be driven by PaletteTint");
		Assert.AreEqual(PaletteTint.Slot.EmptySlotWell, tint.slot, label + ": the well must not borrow the old slotRecess / text tokens");
		AssertColor(sr.color, GameColorPalette.EmptySlotWellColor, label + ": the baked colour must resolve to the dedicated emptySlotWell token");
	}

	[Test]
	public void BasePrefab_IsSingleTextlessRoundedWell()
	{
		GameObject root = LoadPrefab(BasePrefabPath);

		Transform[] transforms = root.GetComponentsInChildren<Transform>(true);
		Assert.AreEqual(2, transforms.Length, "Base prefab: root + PhysicalCardFace only (old edge, inset strips and both TMP labels removed)");
		Transform face = root.transform.Find("PhysicalCardFace");
		Assert.NotNull(face, "Base prefab: PhysicalCardFace must remain the only child");
		Assert.IsTrue(face.gameObject.activeSelf, "Base prefab: the well must be active");
		Assert.IsTrue(root.activeSelf, "Base prefab: root must be active");
		AssertWellVisual(root, face, "Base prefab");
		AssertScale(root.transform.localScale, 0.8f, "Base prefab root scale matches PhysicalCardParent's rest scale");

		CardPhysObjScript cps = root.GetComponent<CardPhysObjScript>();
		Assert.NotNull(cps, "Base prefab: root keeps CardPhysObjScript for ShopUXManager prefab expectations");
		Assert.AreSame(face.GetComponent<SpriteRenderer>(), cps.cardFace, "Base prefab: cardFace keeps pointing at the surviving remapped well renderer");
		Assert.IsNull(cps.cardNamePrint, "Base prefab: removed CardName reference must be cleared");
		Assert.IsNull(cps.cardDescPrint, "Base prefab: removed CardDesc reference must be cleared");
	}

	[Test]
	public void ProductionVariant_IsSingleTextlessRoundedWell_AtRuntimeCardFootprint()
	{
		GameObject root = LoadPrefab(ProductionPrefabPath);

		Transform[] transforms = root.GetComponentsInChildren<Transform>(true);
		Assert.AreEqual(3, transforms.Length, "Production variant: wrapper + nested EmptyCardSpace + PhysicalCardFace only");
		Transform nested = root.transform.Find("EmptyCardSpace");
		Assert.NotNull(nested, "Production variant: nested base instance must remain");
		AssertScale(nested.localScale, 1f, "Production variant neutralises the base rest scale; ShopUXManager applies physCardSize once to the wrapper");
		AssertScale(root.transform.localScale, 1f, "Production variant wrapper rest scale");

		Transform face = FindFace(root);
		AssertWellVisual(root, face, "Production variant");

		CardPhysObjScript[] phys = root.GetComponentsInChildren<CardPhysObjScript>(true);
		Assert.AreEqual(1, phys.Length, "Production variant: only the wrapper CardPhysObjScript must remain (base-root copy removed)");
		Assert.AreSame(root, phys[0].gameObject, "Production variant: the surviving CardPhysObjScript lives on the wrapper root");
		Assert.IsNull(phys[0].cardFace, "Production variant: wrapper cardFace stays null so CardPhysObjScript keeps its placeholder tint fast path");
		Assert.IsNull(phys[0].cardNamePrint, "Production variant: removed CardName reference must be cleared");
		Assert.IsNull(phys[0].cardDescPrint, "Production variant: removed CardDesc reference must be cleared");

		// ShopUXManager.SpawnEmptySlots sets the wrapper root to physCardSize (0.8) at rest.
		SpriteRenderer emptySr = face.GetComponent<SpriteRenderer>();
		Vector3 emptyAtRuntime = emptySr.bounds.size * 0.8f;
		GameObject realCard = LoadPrefab(CardTemplatePath);
		Transform realFace = FindFace(realCard);
		Assert.NotNull(realFace, "Real card template must expose PhysicalCardFace");
		Vector3 realFaceSize = realFace.GetComponent<SpriteRenderer>().bounds.size;
		Assert.AreEqual(realFaceSize.x, emptyAtRuntime.x, 1e-3f, "Well width must equal a real card face at the shop rest scale; filling a slot must not jump the outline");
		Assert.AreEqual(realFaceSize.y, emptyAtRuntime.y, 1e-3f, "Well height must equal a real card face at the shop rest scale");
		Assert.AreEqual(2.56f, realFaceSize.x, 1e-3f, "Guard premise: real card face width at 0.8");
		Assert.AreEqual(3.68f, realFaceSize.y, 1e-3f, "Guard premise: real card face height at 0.8");
	}

	[Test]
	public void PaletteToken_IsDedicatedTranslucentNavy_ForStackingOverPanels()
	{
		GameColorPalette palette = AssetDatabase.LoadAssetAtPath<GameColorPalette>(PaletteAssetPath);
		Assert.NotNull(palette, "GameColorPalette missing at " + PaletteAssetPath);
		ColorSO well = palette.emptySlotWell;
		Assert.NotNull(well, "GameColorPalette.emptySlotWell must be wired");
		Assert.AreNotSame(palette.slotRecess, well, "The empty-slot well must not share the username input recess token");
		Assert.AreEqual("Navy Faint", well.name, "ColorSO assets keep colour-word names");
		Assert.AreEqual(19, (int)PaletteTint.Slot.EmptySlotWell, "PaletteTint slot values are serialized append-only integers");
		AssertColor(GameColorPalette.EmptySlotWellColor, well.value, "GameColorPalette.EmptySlotWellColor must resolve the new token");
		AssertColor(PaletteTint.Resolve(PaletteTint.Slot.EmptySlotWell), well.value, "PaletteTint.EmptySlotWell must resolve the new token");

		Color color = well.value;
		Color panel = palette.shopPanelBg.value;
		Assert.AreEqual(0.42f, color.a, 1e-4f, "Approved well tint: Navy at 42% alpha over the translucent section panel");
		Assert.AreEqual(panel.r, color.r, 1e-4f, "Well RGB must be the same navy hue as the section panel");
		Assert.AreEqual(panel.g, color.g, 1e-4f, "Well RGB must be the same navy hue as the section panel");
		Assert.AreEqual(panel.b, color.b, 1e-4f, "Well RGB must be the same navy hue as the section panel");
	}
}