using UnityEngine;

/// <summary>
/// Stores a single color. All project colors should reference a ColorSO asset
/// so colors are defined once and editable in a single place.
/// </summary>
[CreateAssetMenu(fileName = "ColorSO", menuName = "SORefs/ColorSO")]
public class ColorSO : ScriptableObject
{
	public Color value;
	[TextArea]
	public string description;

	/// <summary>Rich-text hex with '#', e.g. "#87CEEBFF" (always 8 RGBA digits). Used for TMP &lt;color=...&gt; tags.</summary>
	public string Hex => "#" + ColorUtility.ToHtmlStringRGBA(value);

	/// <summary>Opening rich-text tag, e.g. "&lt;color=#87CEEBFF&gt;". Pair with "&lt;/color&gt;".</summary>
	public string OpenTag => "<color=" + Hex + ">";

#if UNITY_EDITOR
	/// <summary>
	/// Raised in the editor when this asset's serialized data changes (Inspector
	/// edit, undo/redo). HUD edit-mode previews subscribe to live-update.
	/// </summary>
	public static event System.Action<ColorSO> Changed;

	private void OnValidate()
	{
		if (Changed != null)
		{
			try
			{
				Changed(this);
			}
			catch (System.Exception e)
			{
				// A dead subscriber (stale delegate to a destroyed object) must
				// not break the live-preview chain for the remaining subscribers.
				Debug.LogError("[ColorSO] Color change broadcast failed: " + e);
			}
		}
	}
#endif
}
