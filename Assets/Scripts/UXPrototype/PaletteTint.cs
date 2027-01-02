using TMPro;
using UnityEngine;

/// <summary>
/// Palette-driven tint for prefab HUD widgets (2026-09-24, plan-shop-hud-prefab-widgets
/// §3.2): resolves one named GameColorPalette slot and paints it onto the SpriteRenderer
/// and/or TMP_Text on the SAME GameObject. ExecuteAlways so prefab-stage editing shows
/// real colors (the palette statics are editor-available — existing HUD preview
/// precedent); variants recolor by overriding the slot field, no code. Re-applies on
/// palette asset edits via the editor-only GameColorPalette.Changed broadcast.
/// </summary>
[ExecuteAlways]
public class PaletteTint : MonoBehaviour
{
	public enum Slot
	{
		// Values are serialized by int: keep them stable and append new slots with the next
		// unused number. 8 was IconNameLabel (dead palette field removed 2026-12-15); do not reuse.
		ShopPanelBg = 0,
		TooltipBg = 1,
		TooltipText = 2,
		OwnerCard = 3,
		OwnerText = 4,
		CardShadow = 5,
		CardFaceDim = 6,
		CardTextSoft = 7,
		HpNormalPlayer = 9,
		SlotRecess = 10,
		ChipBg = 11,
		ChipText = 12,
		ButtonFace = 13,
		// HP name plate (plan-hp-name-plate-2026-10-07): the shop mirror plate widgets.
		// The mirror is always the player's plate, so these resolve the player slots.
		HpPlateFace = 14,
		HpPlateName = 15,
		// Enemy plates (plan-opponent-select-panel-prefab-2026-10-08): the select-page
		// candidate plates resolve these. Colors are EXISTING assets (user ruling 2026-10-09,
		// no new ColorSO): the palette asset already wires hpPlate*Enemy to Red 2 / GreyWhite 2.
		HpPlateFaceEnemy = 16,
		HpPlateInkEnemy = 17,
		HpPlateNameEnemy = 18,
		// Empty card-slot well (plan-empty-card-slot-refresh-2026-12-17).
		EmptySlotWell = 19,
		// UI button/tab hard shadow — translucent Midnight Alpha, stays visible on opaque Navy panels.
		ButtonShadow = 20,
		// Opaque Navy shadow for top-bar HUD chrome (leave-shop button, HP name plate) —
		// user ruling 2027-01-02: these must read as solid Navy, not translucent Midnight Alpha.
		HudShadow = 21,
	}

	[Tooltip("Which GameColorPalette slot paints this GameObject's SpriteRenderer / TMP_Text.")]
	public Slot slot = Slot.TooltipBg;
	[Tooltip("Also tint a material-rendered sprite through MaterialPropertyBlock (_BaseColor/_Color); used by the soft minion physical-card shadow.")]
	public bool tintMaterialColor;

	private void OnEnable()
	{
#if UNITY_EDITOR
		GameColorPalette.Changed += Apply;
		ColorSO.Changed += OnColorSoChanged;
#endif
		Apply();
	}

	private void OnDisable()
	{
#if UNITY_EDITOR
		GameColorPalette.Changed -= Apply;
		ColorSO.Changed -= OnColorSoChanged;
#endif
	}

#if UNITY_EDITOR
	// ColorSO.value Inspector edits broadcast the per-asset event (same channel the HUD
	// previews use) — without this, widget tint only refreshed on palette REWIRING, not
	// on value tuning of the ColorSO asset itself.
	private void OnColorSoChanged(ColorSO changed) { Apply(); }
#endif

	private void OnValidate()
	{
		Apply();
	}

	public void Apply()
	{
		Color c = Resolve(slot);
		SpriteRenderer sr = GetComponent<SpriteRenderer>();
		if (sr != null)
		{
			if (tintMaterialColor && sr.sharedMaterial != null)
			{
				var block = new MaterialPropertyBlock();
				sr.GetPropertyBlock(block);
				block.SetColor("_BaseColor", c);
				block.SetColor("_Color", c);
				sr.SetPropertyBlock(block);
			}
			else
			{
				sr.color = c;
			}
		}
		TMP_Text tmp = GetComponent<TMP_Text>();
		if (tmp != null) tmp.color = c;
	}

	/// <summary>Slot → GameColorPalette static. Append rows here when the palette grows.</summary>
	public static Color Resolve(Slot slot)
	{
		switch (slot)
		{
			case Slot.ShopPanelBg: return GameColorPalette.ShopPanelBgColor;
			case Slot.TooltipBg: return GameColorPalette.TooltipBgColor;
			case Slot.TooltipText: return GameColorPalette.TooltipTextColor;
			case Slot.OwnerCard: return GameColorPalette.OwnerCardColor;
			case Slot.OwnerText: return GameColorPalette.OwnerTextColor;
			case Slot.CardShadow: return GameColorPalette.CardShadowColor;
			case Slot.CardFaceDim: return GameColorPalette.CardFaceDimColor;
			case Slot.CardTextSoft: return GameColorPalette.CardTextSoftColor;
			case Slot.HpNormalPlayer: return GameColorPalette.HpNormalPlayerColor;
			case Slot.SlotRecess: return GameColorPalette.SlotRecessColor;
			case Slot.ChipBg: return GameColorPalette.ChipBgColor;
			case Slot.ChipText: return GameColorPalette.ChipTextColor;
			case Slot.ButtonFace: return GameColorPalette.ButtonFaceColor;
			case Slot.HpPlateFace: return GameColorPalette.HpPlateFacePlayerColor;
			case Slot.HpPlateName: return GameColorPalette.HpPlateNamePlayerColor;
			case Slot.HpPlateFaceEnemy: return GameColorPalette.HpPlateFaceEnemyColor;
			case Slot.HpPlateInkEnemy: return GameColorPalette.HpPlateInkEnemyColor;
			case Slot.HpPlateNameEnemy: return GameColorPalette.HpPlateNameEnemyColor;
			case Slot.EmptySlotWell: return GameColorPalette.EmptySlotWellColor;
			case Slot.ButtonShadow: return GameColorPalette.ButtonShadowColor;
			case Slot.HudShadow: return GameColorPalette.HudShadowColor;
			default: return Color.white;
		}
	}
}
