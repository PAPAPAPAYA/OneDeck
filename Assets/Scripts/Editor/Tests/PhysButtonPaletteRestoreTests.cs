using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>
/// EditMode guard for the structural PhysButton restore (VISUAL-FIX 2026-12-15): a
/// disable -> enable cycle on a palette-tinted prefab face re-resolves the live slot through
/// PaletteTint instead of restoring the never-captured Color.white default.
/// </summary>
public class PhysButtonPaletteRestoreTests
{
	private const string ExitButtonPath = "Assets/Prefabs/ShopHud/ExitButton.prefab";

	[Test]
	public void SettleForwardButton_DisabledThenEnabled_RestoresCanonicalButtonFace()
	{
		GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ExitButtonPath);
		Assert.IsNotNull(prefab, "missing prefab: " + ExitButtonPath);
		GameObject instance = Object.Instantiate(prefab);
		try
		{
			PhysButton button = instance.GetComponent<PhysButton>();
			Assert.IsNotNull(button, "ExitButton needs its PhysButton");
			Transform faceTransform = instance.transform.Find("Visual/Face");
			Assert.IsNotNull(faceTransform, "ExitButton needs Visual/Face");
			SpriteRenderer face = faceTransform.GetComponent<SpriteRenderer>();
			Assert.IsNotNull(face, "Visual/Face needs its SpriteRenderer");
			Assert.IsNotNull(face.GetComponent<PaletteTint>(), "the ExitButton face is palette-tinted (ButtonFace slot)");
			Assert.AreEqual(GameColorPalette.ButtonFaceColor, face.color, "authored rest face is the ButtonFace slot (GreyWhite)");

			button.SetDisabled(true);
			Assert.AreEqual(GameColorPalette.CardFaceDimColor, face.color, "disabled face dims to CardFaceDim");

			button.SetDisabled(false);
			Assert.AreEqual(GameColorPalette.ButtonFaceColor, face.color,
				"re-enable must re-resolve the live palette slot (ButtonFace = GreyWhite), not restore Color.white");
			Assert.AreNotEqual(Color.white, face.color, "pure white is not a palette colour");
		}
		finally
		{
			Object.DestroyImmediate(instance);
		}
	}

	[Test]
	public void RuntimeBuiltFace_WithoutPaletteTint_KeepsTheCapturedFallback()
	{
		var root = new GameObject("test-physbutton-no-tint");
		try
		{
			var faceGo = new GameObject("Face");
			faceGo.transform.SetParent(root.transform, false);
			SpriteRenderer face = faceGo.AddComponent<SpriteRenderer>();
			Color captured = new Color(0.5f, 0.5f, 0.5f, 1f);
			face.color = captured;
			PhysButton button = root.AddComponent<PhysButton>();
			button.SetWorldFace(face);

			button.SetDisabled(true);
			Assert.AreEqual(GameColorPalette.CardFaceDimColor, face.color);
			button.SetDisabled(false);
			Assert.AreEqual(captured, face.color, "a face with no PaletteTint falls back to the SetWorldFace capture");
		}
		finally
		{
			Object.DestroyImmediate(root);
		}
	}
}
