using TMPro;
using UnityEngine;

/// <summary>
/// Binds settlement copy and art onto the physical-card layout. Geometry, typography and
/// colors are authored on MetaCardParent (variant of PhysicalCardParent); callers only
/// exchange the text and the square art sprite for each tile.
/// </summary>
public sealed class MetaCardFaceView : MonoBehaviour
{
	public const string ArtResourceRoot = "Sprites/MetaCardArt/";
	public const string UpgradeCaption = "升级";

	[SerializeField] private SpriteRenderer faceRenderer;
	[SerializeField] private SpriteRenderer artRenderer;
	[SerializeField] private TMP_Text captionLabel;
	[SerializeField] private TMP_Text effectLabel;
	[SerializeField] private TMP_Text nameLabel;

	public static Sprite LoadArt(string key)
	{
		if (string.IsNullOrEmpty(key)) return null;
		return Resources.Load<Sprite>(ArtResourceRoot + key);
	}

	/// <summary>World-space extents of the card face at the authored prefab scale.</summary>
	public Vector2 MeasureFaceWorldSize()
	{
		if (faceRenderer == null) return Vector2.zero;
		Vector3 size = faceRenderer.bounds.size;
		return new Vector2(size.x, size.y);
	}

	/// <summary>Sprite-local face size in renderer units (sr.size), excluding transform scale.</summary>
	public Vector2 MeasureFaceLocalSize()
	{
		return faceRenderer != null ? faceRenderer.size : Vector2.zero;
	}

	public bool Apply(string displayName, string caption, string effectText, Sprite artSprite)
	{
		if (artSprite == null || faceRenderer == null || artRenderer == null
			|| captionLabel == null || effectLabel == null || nameLabel == null)
			return false;
		nameLabel.text = displayName ?? string.Empty;
		captionLabel.text = string.IsNullOrEmpty(caption) ? UpgradeCaption : caption;
		effectLabel.text = "> " + (effectText ?? string.Empty);
		artRenderer.sprite = artSprite;
		return true;
	}
}
