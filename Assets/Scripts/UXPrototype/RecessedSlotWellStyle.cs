using UnityEngine;

// Shared visual spec for the recessed "locked slot" well (back shadow plate + inset well) so the
// compendium locked entries and the shop empty card slots render from one source and cannot drift
// apart again.
// VISUAL-FIX(2027-01-01): shop empty slots rendered a flat Navy Faint face while compendium locked
//   entries rendered the recessed well.
//   Cause:    the two surfaces hardcoded their own colors and geometry.
//   Affects:  CompendiumCardView (BuildLockedPresentation), EmptyCardSpace prefab bake.
//   Regress:  locked/empty wells show a 2.56x3.68 shadow plate at world z +0.02 with a 2.52x3.64
//             SlotRecess well inset 0.04 on left/top, right/bottom flush with the shadow.
//   Related:  CompendiumPage, ShopUXManager, PaletteTint
public static class RecessedSlotWellStyle
{
	// Full locked-card footprint in world units; matches the compendium locked presentation.
	public const float CardWidth = 2.56f;
	public const float CardHeight = 3.68f;
	// Depth of the darker rim exposed on the left/top edges (world units).
	public const float LockedBorder = 0.04f;
	// World-space sprite scale of each piece. renderer.size is authored as worldSize / PieceScale,
	// so containers rescale freely: compendium pieces run localScale 0.4 at container scale 1,
	// shop pieces run localScale 0.5 inside the 0.8 wrapper (0.5 * 0.8 = 0.4).
	public const float PieceScale = 0.4f;
	// Shadow sits this far behind the well along +z (smaller z renders in front).
	public const float ShadowZOffset = 0.02f;
	public const float ShadowDarken = 0.55f;
	public const float ShadowAlpha = 0.62f;
	// Shop section panels are Navy Alpha over the light topo sheet, so a 0.62-alpha shadow
	// composites lighter than the SlotRecess well there and the exposed rim stops reading as
	// recessed. The shop surface carries heavier ink; the compendium sits on dark navy and
	// keeps ShadowAlpha (CompendiumTests pins it).
	public const float ShopShadowAlpha = 0.9f;

	private static Sprite _roundedSprite;

	// Shadow derives from the shared card shadow so palette edits propagate to both surfaces.
	// PaletteTint cannot express a Lerp/alpha override, so prefabs bake this exact value and
	// tests assert the baked color equals GetShadowColor().
	public static Color GetShadowColor()
	{
		Color shadowColor = Color.Lerp(GameColorPalette.CardShadowColor, Color.black, ShadowDarken);
		shadowColor.a = ShadowAlpha;
		return shadowColor;
	}

	// Shop-baked shadow: same card-shadow derivation, heavier alpha so the exposed rim stays
	// darker than the well over the translucent light panel backdrop.
	public static Color GetShopShadowColor()
	{
		Color shadowColor = Color.Lerp(GameColorPalette.CardShadowColor, Color.black, ShadowDarken);
		shadowColor.a = ShopShadowAlpha;
		return shadowColor;
	}

	public static Color GetWellColor()
	{
		return GameColorPalette.SlotRecessColor;
	}

	public static Vector2 GetShadowWorldSize()
	{
		return new Vector2(CardWidth, CardHeight);
	}

	public static Vector2 GetWellWorldSize()
	{
		return new Vector2(CardWidth - LockedBorder, CardHeight - LockedBorder);
	}

	// Offsets are world units for a container at world scale 1. Callers author
	// localPosition = offset / containerWorldScale (compendium container is 1; the shop wrapper
	// runs at 0.8, so its authored local values are offset / 0.8).
	public static Vector3 GetShadowWorldOffset()
	{
		return new Vector3(0f, 0f, ShadowZOffset);
	}

	public static Vector3 GetWellWorldOffset()
	{
		return new Vector3(LockedBorder * 0.5f, -LockedBorder * 0.5f, 0f);
	}

	public static Sprite FindRoundedSprite()
	{
		if (_roundedSprite != null) return _roundedSprite;
		Sprite[] sprites = Resources.LoadAll<Sprite>("Sprites/RoundedCorner");
		for (int i = 0; i < sprites.Length; i++)
		{
			if (sprites[i].name == "9-Sliced")
			{
				_roundedSprite = sprites[i];
				return _roundedSprite;
			}
		}
		if (sprites.Length > 0) _roundedSprite = sprites[0];
		return _roundedSprite;
	}

	// Builds one sliced piece under parent with localScale = localPieceScale and
	// localPosition = worldOffset / containerWorldScale. renderer.size uses worldSize / PieceScale
	// (constant across contexts) and sortingOrder 0, matching the compendium pieces. The piece
	// stays on the default layer; callers re-layer recursively where their camera requires it.
	public static SpriteRenderer CreatePiece(GameObject parent, string pieceName, Vector3 worldOffset, Vector2 worldSize, Color color, float localPieceScale, float containerWorldScale)
	{
		var go = new GameObject(pieceName, typeof(SpriteRenderer));
		go.transform.SetParent(parent.transform, false);
		go.transform.localPosition = new Vector3(worldOffset.x / containerWorldScale, worldOffset.y / containerWorldScale, worldOffset.z / containerWorldScale);
		go.transform.localRotation = Quaternion.identity;
		go.transform.localScale = new Vector3(localPieceScale, localPieceScale, 1f);
		var renderer = go.GetComponent<SpriteRenderer>();
		renderer.sprite = FindRoundedSprite();
		renderer.drawMode = SpriteDrawMode.Sliced;
		renderer.size = new Vector2(worldSize.x / PieceScale, worldSize.y / PieceScale);
		renderer.color = color;
		renderer.sortingOrder = 0;
		return renderer;
	}
}
