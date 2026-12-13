using UnityEngine;

/// <summary>
/// v1.1 world topo background (demo PhaseTransitionDemo.html buildTopo; docs/PhaseTransition.md
/// "World model"): ONE world-space quad spans every page plus the config PAD
/// (PhaseTransitionConfigSO.pagePadDemoPx — overshoot headroom), so the OutBack overshoot past
/// a page edge reveals more background instead of a void (2026-10-03 user report: the compare
/// bar's enemy half detached from the screen top at the overshoot peak). The contour pattern
/// is sampled in WORLD space (Custom/ContourLinesBackgroundWorld) and is therefore
/// world-locked — the camera travel carries it like page content and the shop wheel scroll
/// gains the demo's parallax.
/// Since 2026-12-13 (plan-hp-strip-2026-12-13) the sheet IS the cross-page HP bar: enemy (red)
/// at or above ONE world Y, player below it, contour lines composited on both. Palette-bound:
/// player region = GameColorPalette.HpBarPlayerColor, enemy region = HpBarEnemyColor; enemy
/// lines a fixed 0.55 multiply of it — deliberately darker than the demo's per-channel
/// ~0.78/0.69/0.76 dark red (#7d1826 on #a02332), and overwritten from the palette at runtime
/// anyway. Player lines stay the shader default (teal, pre-blended from the retired
/// BackGroundMotion3D material). HpStripPresenter owns the split; this binder only builds the
/// sheet, publishes the page geometry and writes the split through.
/// Static geometry: built once at AfterSceneLoad (the same timing and rig basis as
/// PhaseTransitionDriver.Awake's page capture — before any wheel scroll), never moves, zero
/// per-frame work. Bypass (headless/seed): combat plays on the shop page and the presenter
/// snaps the split there. Replaces the screen-fixed BackGroundMotion3D RawImage under the
/// Global Canvas (disabled in the scene 2026-10-03; the camera clear color stays as the final
/// fallback behind everything).
/// </summary>
// VISUAL-FIX(2026-10-03): Shop→Combat OutBack overshoot peak revealed plain camera background
//   above the HP compare bar's enemy half (user report + screenshot) — the bar is world-pinned
//   page content while the old backdrop was a screen-fixed RawImage, and nothing world-side
//   existed above the combat page edge; the demo covers this with its red PAD (buildTopo: the
//   red rect starts at the world-sheet top, PAD included).
//   Cause:    a screen-fixed backdrop cannot provide world-locked parallax or a world-Y region
//             split, and Shader Graph assets are not script-editable — hence the hand-written
//             world-basis shader + this runtime sheet.
//   Affects:  WorldTopoBackground, Custom/ContourLinesBackgroundWorld, GameScene `background`
//             (disabled). Companion ruling: HudViewportPin row 144 (not this file).
//   Regress:  离开商店 (Overshoot) — at the peak the area above the bar is band-red, no void;
//             Result→shop descent — below the shop page is gray topo; combat cards / reveal
//             zone / HUD all draw OVER the sheet (RegressionChecklist row 143).
// VISUAL-FIX(2026-12-13): the combat HP compare bar never moved — every hit left it at 50/50
//   (user report: playerFill "had no effect"; Editor.log showed the fill tweens landing at 1).
//   Cause:    the data was right and never shown. The sheet is a Transparent / ZWrite Off
//             MeshRenderer with alpha-1 output, built at sortingOrder 0 on the Default layer;
//             the bar lived on the Global Canvas at -1. Same sorting layer: order decides, so
//             the sheet drew after the canvas and covered it (since 0c956867, 2026-10-03). It
//             passed as a bar only because its own static split mimicked a full-HP compare bar.
//   Affects:  WorldTopoBackground (sortingOrder -2 + strip binder API), the shader region
//             comment, HpStripPresenter (new owner of the split), GameScene HPBarRoot /
//             HPBarPresenter (disabled - Stage 1 of the plan).
//   Regress:  离开商店 — red enters from the top and the selection page is all red; 选择 —
//             gray rises from the bottom edge to the opening share; combat — the boundary
//             follows HP, contour lines visible on both sides; Result keeps the final ratio;
//             Result→shop — no red on the way down, then an all-gray shop.
//   Related:  plan-hp-strip-2026-12-13.md, docs/RenderLayering.md ladder, RegressionChecklist
//             rows 177 and 143 (combat content still draws over the sheet: order 0 > -2).
public class WorldTopoBackground : MonoBehaviour
{
	public static WorldTopoBackground Me { get; private set; }

	private Material _material;
	private float _pageHeight;
	private float _shopOriginY;
	private float _combatOriginY;
	// Last values written for the combat overlays, so a held ghost band or an idle flash never
	// dirties the material.
	private float _ghostPlayerY0;
	private float _ghostPlayerY1;
	private float _ghostPlayerAlpha;
	private float _ghostEnemyY0;
	private float _ghostEnemyY1;
	private float _ghostEnemyAlpha;
	private float _flashPlayerAlpha;
	private float _flashEnemyAlpha;

	/// <summary>True once the sheet and its material instance exist.</summary>
	public bool Ready => _material != null;

	/// <summary>World height of one page: the camera's full vertical view.</summary>
	public float PageHeight => _pageHeight;

	/// <summary>Rest split: the shop page's top edge.</summary>
	public float ShopTopY => HpStripMath.PageTopY(_shopOriginY, _pageHeight);

	/// <summary>Origin of the page combat plays on when the phase driver travels.</summary>
	public float CombatOriginY => _combatOriginY;

	/// <summary>Current split: player region below it, enemy region at or above it.</summary>
	public float SplitWorldY { get; private set; }

	[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
	private static void AutoCreate()
	{
		if (Me != null) return;
		GameObject go = new GameObject(nameof(WorldTopoBackground));
		go.AddComponent<WorldTopoBackground>();
	}

	private void Awake()
	{
		if (Me != null && Me != this)
		{
			Destroy(gameObject);
			return;
		}
		Me = this;
		Camera cam = Camera.main;
		if (cam == null)
		{
			Debug.LogError("[WorldTopoBackground] No Main Camera at scene load; background not built.");
			enabled = false;
			return;
		}
		float pageH = PhaseFlightPlanner.PageHeightWorld(cam.orthographicSize);
		float rigY = cam.transform.parent != null ? cam.transform.parent.position.y : cam.transform.position.y;
		// Selection page (plan-opponent-select-page-2026-10-06 4.4): the sheet grows one page
		// and combat sits two pages above the shop instead of one.
		float pages = SelectionPages();
		BuildSheet(cam, pageH, rigY, pages);
		if (_material == null) return;
		_pageHeight = pageH;
		_shopOriginY = rigY;
		_combatOriginY = rigY + (pages - 1f) * pageH;
		BindStrip();
		BindColors();
	}

	// Sheet spans shop page bottom - PAD -> combat page top + PAD (demo WORLD_H = 2 pages
	// + 2 PADs). Width covers any practical aspect with margin. Z sits two units BEHIND the
	// deck plane on the +z side: the project convention is "smaller z = closer to camera"
	// (CombatUXManager deck z = basePos.z - zOffset * index, scene zOffset 0.5; camera rig at
	// z -100, deck anchor z 0, reveal zone z -5), the deck's back plane is the anchor z and
	// transient new-card spawns reach anchor z + 1, so anchor z + 2 keeps every card in front.
	// The sheet is Transparent / ZWrite Off: what it covers is decided by sorting order
	// (HpStripMath.SheetSortingOrder below), not by depth — z only matters against opaque
	// geometry, which is depth-tested before the transparent pass. (The first draft's
	// deckZ - 2f landed BETWEEN the reveal zone and the deck — in front of every card — and
	// the alpha-1 sheet covered combat content. F1, Review Focus 1.)
	private float SelectionPages()
	{
		var cfg = PhaseTransitionConfigSO.Me;
		return cfg != null && cfg.selectionPageEnabled ? 3f : 2f;
	}

	private void BuildSheet(Camera cam, float pageH, float rigY, float pages)
	{
		var cfg = PhaseTransitionConfigSO.Me;
		float padPx = cfg != null ? cfg.pagePadDemoPx : 200f;
		float pad = PhaseFlightPlanner.PxToWorld(padPx, pageH);
		GameObject quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
		Object.Destroy(quad.GetComponent<Collider>());
		quad.name = "TopoSheet";
		Transform t = quad.transform;
		t.SetParent(transform, false);
		float deckZ = 0f;
		var ux = CombatUXManager.me;
		if (ux != null && ux.physicalCardDeckPos != null) deckZ = ux.physicalCardDeckPos.position.z;
		t.position = new Vector3(cam.transform.position.x, rigY + (pages - 1f) * pageH * 0.5f, deckZ + 2f);
		t.localScale = new Vector3(pageH * Mathf.Max(2.5f, cam.aspect + 1f), pages * pageH + 2f * pad, 1f);
		// Build inclusion (load-bearing, F2): the shader is referenced ONLY by this
		// Resources-loaded material — a bare Shader.Find target would be stripped from player
		// builds and the sheet would silently vanish outside the editor. Instantiate before
		// mutating (SetFloat/SetColor below) so the shared Resources asset stays pristine.
		Material loaded = Resources.Load<Material>("Materials/WorldTopoBackground");
		if (loaded == null)
		{
			Debug.LogError("[WorldTopoBackground] Resources material 'Materials/WorldTopoBackground' not found; background not built.");
			Destroy(quad);
			enabled = false;
			return;
		}
		_material = new Material(loaded);
		MeshRenderer renderer = quad.GetComponent<MeshRenderer>();
		renderer.sharedMaterial = _material;
		// Below every canvas (the Global Canvas is -1): same sorting layer, so order decides.
		renderer.sortingOrder = HpStripMath.SheetSortingOrder;
	}

	// World pattern density normalizes the screen-basis noise scale by the page height so the
	// look matches the retired screen-fixed backdrop at the default ortho (Levels/NoiseScale/
	// Speed/Intensity defaults mirror Mat_BackGroundMotion3D's serialized values — Review
	// Focus 3, F5). The split starts at rest on the shop top edge: the shop viewport is all
	// player, and leg1's camera travel is what reveals the enemy page above it.
	private void BindStrip()
	{
		_material.SetFloat("_WorldScale", _material.GetFloat("_NoiseScale") / _pageHeight);
		SetSplitWorldY(ShopTopY);
	}

	// Set-once at Awake — the same runtime convention as the HP presenters (strip colors
	// bind when created); a palette retune applies on the next play session (Review Focus 6).
	private void BindColors()
	{
		Color red = GameColorPalette.HpBarEnemyColor;
		_material.SetColor("_RedColor", red);
		_material.SetColor("_LineColorRed", red * 0.55f);
		_material.SetColor("_BgColor", GameColorPalette.HpBarPlayerColor);
	}

	/// <summary>
	/// Moves the split. A repeated same-frame value is skipped so an idle strip never dirties
	/// the material.
	/// </summary>
	public void SetSplitWorldY(float y)
	{
		if (!Ready || Mathf.Approximately(y, SplitWorldY))
		{
			return;
		}
		SplitWorldY = y;
		_material.SetFloat("_SplitWorldY", y);
	}

	/// <summary>
	/// Writes one side's ghost band (the white chunk a hit removed or a heal regained).
	/// HpStripPresenter owns y0/y1/alpha; a repeat frame is skipped.
	/// </summary>
	public void SetGhostBand(bool playerSide, float y0, float y1, float alpha)
	{
		if (!Ready)
		{
			return;
		}
		if (playerSide)
		{
			if (Mathf.Approximately(y0, _ghostPlayerY0) && Mathf.Approximately(y1, _ghostPlayerY1)
				&& Mathf.Approximately(alpha, _ghostPlayerAlpha))
			{
				return;
			}
			_ghostPlayerY0 = y0;
			_ghostPlayerY1 = y1;
			_ghostPlayerAlpha = alpha;
			_material.SetFloat("_GhostPlayerY0", y0);
			_material.SetFloat("_GhostPlayerY1", y1);
			_material.SetFloat("_GhostPlayerAlpha", alpha);
			return;
		}
		if (Mathf.Approximately(y0, _ghostEnemyY0) && Mathf.Approximately(y1, _ghostEnemyY1)
			&& Mathf.Approximately(alpha, _ghostEnemyAlpha))
		{
			return;
		}
		_ghostEnemyY0 = y0;
		_ghostEnemyY1 = y1;
		_ghostEnemyAlpha = alpha;
		_material.SetFloat("_GhostEnemyY0", y0);
		_material.SetFloat("_GhostEnemyY1", y1);
		_material.SetFloat("_GhostEnemyAlpha", alpha);
	}

	/// <summary>Writes one side's flash alpha; the whole region flashes white.</summary>
	public void SetFlashAlpha(bool enemySide, float alpha)
	{
		if (!Ready)
		{
			return;
		}
		if (enemySide)
		{
			if (Mathf.Approximately(alpha, _flashEnemyAlpha))
			{
				return;
			}
			_flashEnemyAlpha = alpha;
			_material.SetFloat("_FlashEnemyAlpha", alpha);
			return;
		}
		if (Mathf.Approximately(alpha, _flashPlayerAlpha))
		{
			return;
		}
		_flashPlayerAlpha = alpha;
		_material.SetFloat("_FlashPlayerAlpha", alpha);
	}
}
