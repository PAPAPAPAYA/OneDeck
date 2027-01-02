using UnityEngine;

[CreateAssetMenu(fileName = "GameColorPalette", menuName = "SORefs/GameColorPalette")]
public class GameColorPalette : ScriptableObject
{
	private static GameColorPalette _me;

	public static GameColorPalette Me
	{
		get
		{
			if (_me == null)
			{
				_me = Resources.Load<GameColorPalette>("GameColorPalette");
				if (_me == null)
				{
					Debug.LogError("[GameColorPalette] No GameColorPalette asset found in Resources. Expected at Assets/Resources/GameColorPalette.asset");
				}
			}
			return _me;
		}
	}

	[Header("Rich Text")]
	public ColorSO damage;
	public ColorSO shield;

	[Header("Physical Card")]
	public ColorSO ownerCardColor;
	public ColorSO opponentCardColor;
	public ColorSO ownerTextColor;
	public ColorSO opponentTextColor;
	public ColorSO startCardColor;
	public ColorSO startCardTextColor;
	public ColorSO infectedTint;
	public ColorSO powerTint;

	[Header("HP Bar / Numeric")]
	public ColorSO hpBarPlayer;
	public ColorSO hpBarEnemy;
	public ColorSO hpNormalPlayer;
	public ColorSO hpNormalEnemy;
	public ColorSO hpLow;
	public ColorSO hpZeroGray;

	[Header("Damage Floater")]
	public ColorSO floaterPlayer;
	public ColorSO floaterEnemy;
	public ColorSO floaterShadow;

	[Header("Overlay Panels")]
	public ColorSO tooltipBg;
	public ColorSO tooltipText;
	public ColorSO resultPanelBg;
	public ColorSO resultPanelText;
	public ColorSO shopPanelBg;	// opaque navy section panel — UIKitDemo 08 shop page

	[Header("UI Kit / Physical UI")]
	public ColorSO cardShadow;	// translucent hard shadow under lifted physical card faces — --shadow-c
	[Tooltip("UI button/tab hard shadow — translucent Midnight Alpha, composites darker than the opaque Navy panel behind it")]
	public ColorSO buttonShadow;
	[Tooltip("Opaque Navy shadow for top-bar HUD chrome (leave-shop button, HP name plate)")]
	public ColorSO hudShadow;
	public ColorSO settleDim;	// settle reveal full-viewport dim — shares Navy Alpha
	public ColorSO cardFaceDim;	// disabled face — --face-dim
	public ColorSO cardTextSoft;	// secondary card text — --ink-soft
	public ColorSO metaCardArt;	// recessed meta upgrade art window — --card-art
	public ColorSO slotRecess;	// registration input-field recess — --recess
	public ColorSO emptySlotWell;	// empty deck / upgrade slot well — flat rounded recess

	[Header("Shop Top Bar Widgets")]
	public ColorSO chipBg;
	public ColorSO chipText;
	public ColorSO buttonFace;	// shared by the top-bar, reroll and price buttons

	[Header("HP Name Plate")]
	public ColorSO hpPlateFacePlayer;
	public ColorSO hpPlateFaceEnemy;
	public ColorSO hpPlateInkEnemy;
	public ColorSO hpPlateNamePlayer;
	public ColorSO hpPlateNameEnemy;
	public ColorSO hpPlateShadow;

	[Header("Result Chart (plan-result-stats-port §3)")]
	[Tooltip("Result stats page line-chart hues, assigned per column by contributor order (demo HUES 12)")]
	public ColorSO[] resultChartLines;
	public ColorSO resultChartFace;			// chart card face — shares the GreyWhite light face
	public ColorSO resultChartInk;			// text on the light face — shares Navy
	public ColorSO resultChartMuted;		// footnotes / soft totals — shares SlateGrey
	public ColorSO resultChartDrawNeutral;	// DRAW outcome glyph (win/lose reuse the card colors)

	// Resolved HUD colors — the single source the HUD components (HPNumericDisplay,
	// HPNumericDisplayHorizontal, HpStripPresenter) read from; they keep no
	// serialized color fields. White fallback keeps a miswired palette visible.
	public static Color HpNormalPlayerColor => Me != null && Me.hpNormalPlayer != null ? Me.hpNormalPlayer.value : Color.white;
	public static Color HpNormalEnemyColor => Me != null && Me.hpNormalEnemy != null ? Me.hpNormalEnemy.value : Color.white;
	public static Color HpLowColor => Me != null && Me.hpLow != null ? Me.hpLow.value : Color.white;
	public static Color HpZeroGrayColor => Me != null && Me.hpZeroGray != null ? Me.hpZeroGray.value : Color.white;
	public static Color HpBarPlayerColor => Me != null && Me.hpBarPlayer != null ? Me.hpBarPlayer.value : Color.white;
	public static Color HpBarEnemyColor => Me != null && Me.hpBarEnemy != null ? Me.hpBarEnemy.value : Color.white;

	// Damage floater colors ("Damage Floater" group). floaterShadow is shared by
	// both sides by design — no per-side shadow slots.
	public static Color FloaterPlayerColor => Me != null && Me.floaterPlayer != null ? Me.floaterPlayer.value : Color.white;
	public static Color FloaterEnemyColor => Me != null && Me.floaterEnemy != null ? Me.floaterEnemy.value : Color.white;
	public static Color FloaterShadowColor => Me != null && Me.floaterShadow != null ? Me.floaterShadow.value : Color.white;

	public static Color TooltipBgColor => Me != null && Me.tooltipBg != null ? Me.tooltipBg.value : Color.white;
	public static Color TooltipTextColor => Me != null && Me.tooltipText != null ? Me.tooltipText.value : Color.white;
	public static Color ResultPanelBgColor => Me != null && Me.resultPanelBg != null ? Me.resultPanelBg.value : Color.white;
	public static Color ResultPanelTextColor => Me != null && Me.resultPanelText != null ? Me.resultPanelText.value : Color.white;
	public static Color ShopPanelBgColor => Me != null && Me.shopPanelBg != null ? Me.shopPanelBg.value : new Color(0f, 0f, 0f, 0.85f);

	// Physical card colors — the single source CardPhysObjScript reads from (it keeps
	// no serialized color fields). White fallback keeps a miswired palette visible.
	public static Color OwnerCardColor => Me != null && Me.ownerCardColor != null ? Me.ownerCardColor.value : Color.white;
	public static Color OpponentCardColor => Me != null && Me.opponentCardColor != null ? Me.opponentCardColor.value : Color.white;
	public static Color OwnerTextColor => Me != null && Me.ownerTextColor != null ? Me.ownerTextColor.value : Color.white;
	public static Color OpponentTextColor => Me != null && Me.opponentTextColor != null ? Me.opponentTextColor.value : Color.white;
	public static Color StartCardColor => Me != null && Me.startCardColor != null ? Me.startCardColor.value : Color.white;
	public static Color StartCardTextColor => Me != null && Me.startCardTextColor != null ? Me.startCardTextColor.value : Color.white;
	public static Color InfectedTintColor => Me != null && Me.infectedTint != null ? Me.infectedTint.value : Color.white;
	public static Color PowerTintColor => Me != null && Me.powerTint != null ? Me.powerTint.value : Color.white;

	// UI kit / physical UI colors ("UI Kit / Physical UI" group) — card template
	// v2 zones and the physical interaction tokens from docs/demo/UIKitDemo.html.
	public static Color CardShadowColor => Me != null && Me.cardShadow != null ? Me.cardShadow.value : Color.white;
	public static Color ButtonShadowColor => Me != null && Me.buttonShadow != null ? Me.buttonShadow.value : CardShadowColor;
	// Top-bar HUD chrome (leave-shop button, HP name plate) needs an OPAQUE shadow so it
	// reads as a solid Navy block; ButtonShadow stays translucent for panel buttons.
	public static Color HudShadowColor => Me != null && Me.hudShadow != null ? Me.hudShadow.value : (Me != null && Me.shopPanelBg != null ? Me.shopPanelBg.value : Color.white);
	public static Color SettleDimColor => Me != null && Me.settleDim != null ? Me.settleDim.value : Color.white;
	public static Color CardFaceDimColor => Me != null && Me.cardFaceDim != null ? Me.cardFaceDim.value : Color.white;
	public static Color CardTextSoftColor => Me != null && Me.cardTextSoft != null ? Me.cardTextSoft.value : Color.white;
	public static Color MetaCardArtColor => Me != null && Me.metaCardArt != null ? Me.metaCardArt.value : Color.white;
	public static Color SlotRecessColor => Me != null && Me.slotRecess != null ? Me.slotRecess.value : Color.white;
	public static Color EmptySlotWellColor => Me != null && Me.emptySlotWell != null ? Me.emptySlotWell.value : Color.white;

	// Shop top bar widget colors ("Shop Top Bar Widgets" group) — chips and button
	// faces decoupled from the tooltip/card slots
	// (plan-palette-chip-button-color-decoupling-2026-09-25).
	public static Color ChipBgColor => Me != null && Me.chipBg != null ? Me.chipBg.value : Color.white;
	public static Color ChipTextColor => Me != null && Me.chipText != null ? Me.chipText.value : Color.white;
	public static Color ButtonFaceColor => Me != null && Me.buttonFace != null ? Me.buttonFace.value : Color.white;

	// HP name plate colors ("HP Name Plate" group) — the merged combat HUD plate
	// (plan-hp-name-plate-2026-10-07). Same palette-authoritative pattern as the HP
	// group; the shop mirror plate resolves the player slots via PaletteTint.
	public static Color HpPlateFacePlayerColor => Me != null && Me.hpPlateFacePlayer != null ? Me.hpPlateFacePlayer.value : Color.white;
	public static Color HpPlateFaceEnemyColor => Me != null && Me.hpPlateFaceEnemy != null ? Me.hpPlateFaceEnemy.value : Color.white;
	public static Color HpPlateInkEnemyColor => Me != null && Me.hpPlateInkEnemy != null ? Me.hpPlateInkEnemy.value : Color.white;
	public static Color HpPlateNamePlayerColor => Me != null && Me.hpPlateNamePlayer != null ? Me.hpPlateNamePlayer.value : Color.white;
	public static Color HpPlateNameEnemyColor => Me != null && Me.hpPlateNameEnemy != null ? Me.hpPlateNameEnemy.value : Color.white;
	public static Color HpPlateShadowColor => Me != null && Me.hpPlateShadow != null ? Me.hpPlateShadow.value : Color.white;

	// Result chart colors ("Result Chart" group) — the Result stats page's line hues and
	// chart-card surface tokens (plan-result-stats-port-2026-12-08 §3). Lines are indexed
	// by contributor order per column; out-of-range indexes wrap through LineCount.
	public static int ResultChartLineCount => Me != null && Me.resultChartLines != null ? Me.resultChartLines.Length : 0;
	public static Color ResultChartLineColor(int index)
	{
		if (Me == null || Me.resultChartLines == null || Me.resultChartLines.Length == 0) return Color.white;
		var so = Me.resultChartLines[((index % Me.resultChartLines.Length) + Me.resultChartLines.Length) % Me.resultChartLines.Length];
		return so != null ? so.value : Color.white;
	}
	public static Color ResultChartFaceColor => Me != null && Me.resultChartFace != null ? Me.resultChartFace.value : Color.white;
	public static Color ResultChartInkColor => Me != null && Me.resultChartInk != null ? Me.resultChartInk.value : Color.white;
	public static Color ResultChartMutedColor => Me != null && Me.resultChartMuted != null ? Me.resultChartMuted.value : Color.white;
	public static Color ResultChartDrawNeutralColor => Me != null && Me.resultChartDrawNeutral != null ? Me.resultChartDrawNeutral.value : Color.white;

#if UNITY_EDITOR
	/// <summary>
	/// Raised in the editor when this asset's serialized data changes (field
	/// rewiring, undo/redo). HUD edit-mode previews subscribe to live-update.
	/// </summary>
	public static event System.Action Changed;

	private void OnValidate()
	{
		if (Changed != null)
		{
			try
			{
				Changed();
			}
			catch (System.Exception e)
			{
				// A dead subscriber (stale delegate to a destroyed object) must
				// not break the live-preview chain for the remaining subscribers.
				Debug.LogError("[GameColorPalette] Palette change broadcast failed: " + e);
			}
		}
	}
#endif
}
