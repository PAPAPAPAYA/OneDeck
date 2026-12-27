using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>
/// EditMode wiring guard for the GameColorPalette single-source mapping.
///
/// The palette is the single source for all game colors (components keep no
/// serialized color fields and read GameColorPalette statics), so exact
/// field-to-asset mappings are free to iterate. These tests therefore pin only
/// color-agnostic invariants:
///   1. every ColorSO field is wired to an asset in the canonical Colors folder;
///   2. the resolved GameColorPalette.<Name>Color statics return wired values;
///   3. fields that must stay visually distinguishable (player vs enemy, start
///      card vs faction cards) never resolve to the same color.
/// Color value tweaks and asset swaps never require touching this file.
/// Golden field->asset pinning removed 2026-08-19 — it broke on every color
/// iteration (overlay/text fields were unified onto Navy/GreyWhite and the
/// goldens went stale), so rewiring is now guarded structurally instead.
/// </summary>
public class GameColorPaletteWiringTests
{
	private const string PalettePath = "Assets/Resources/GameColorPalette.asset";
	private const string ColorsFolder = "Assets/SORefs/Colors/";

	private static GameColorPalette LoadPalette()
	{
		GameColorPalette palette = AssetDatabase.LoadAssetAtPath<GameColorPalette>(PalettePath);
		Assert.NotNull(palette, "GameColorPalette asset missing at " + PalettePath);
		return palette;
	}

	private static IEnumerable<FieldInfo> ColorFields()
	{
		foreach (FieldInfo field in typeof(GameColorPalette).GetFields(BindingFlags.Public | BindingFlags.Instance))
		{
			if (field.FieldType == typeof(ColorSO))
			{
				yield return field;
			}
		}
	}

	// Reflection-driven so newly added palette fields are covered automatically.
	[Test]
	public void AllColorFields_Wired()
	{
		GameColorPalette palette = LoadPalette();
		List<string> missing = new List<string>();
		foreach (FieldInfo field in ColorFields())
		{
			if (field.GetValue(palette) == null)
			{
				missing.Add(field.Name);
			}
		}
		Assert.IsEmpty(missing, "Unwired palette fields (wire them in " + PalettePath + "): " + string.Join(", ", missing));
	}

	[Test]
	public void WiredColors_LiveInCanonicalFolder()
	{
		GameColorPalette palette = LoadPalette();
		List<string> misplaced = new List<string>();
		foreach (FieldInfo field in ColorFields())
		{
			ColorSO so = (ColorSO)field.GetValue(palette);
			if (so != null)
			{
				string path = AssetDatabase.GetAssetPath(so);
				if (!path.StartsWith(ColorsFolder))
				{
					misplaced.Add(field.Name + " -> " + path);
				}
			}
		}
		Assert.IsEmpty(misplaced, "Palette fields must reference ColorSO assets under " + ColorsFolder + ": " + string.Join(", ", misplaced));
	}

	// HP numerics/bars may share assets with other groups by design (hpNormalEnemy
	// shares GreyWhite 2 with hpBarPlayer; hpLow shares Red 2 with hpBarEnemy after
	// the 2026-12-15 merge), so only the fields that must stay distinct are pinned.
	[Test]
	public void HpFields_DistinctAssets()
	{
		GameColorPalette palette = LoadPalette();
		var refs = new[] { palette.hpNormalPlayer, palette.hpNormalEnemy, palette.hpLow, palette.hpZeroGray };
		CollectionAssert.AllItemsAreUnique(refs, "Two HUD color fields share one ColorSO asset; rewire before it changes both HUD elements");
	}

	// Value-based on purpose: two distinct assets with an identical value are as
	// unreadable as one shared asset, so reference checks are not enough here.
	// Damage floaters are excluded: both floaterPlayer and floaterEnemy share Navy
	// by user decision (pinned in MergedSlots_ShareCanonicalAssets).
	[Test]
	public void PlayerEnemyPairs_Differ()
	{
		GameColorPalette palette = LoadPalette();
		Assert.AreNotEqual(palette.hpNormalPlayer.value, palette.hpNormalEnemy.value, "Player and enemy HP numeric colors must differ");
		Assert.AreNotEqual(palette.hpBarPlayer.value, palette.hpBarEnemy.value, "Player and enemy HP bar colors must differ");
		Assert.AreNotEqual(palette.ownerCardColor.value, palette.opponentCardColor.value, "Owner and opponent card colors must differ");
		Assert.AreNotEqual(palette.ownerTextColor.value, palette.opponentTextColor.value, "Owner and opponent card text colors must differ");
	}

	[Test]
	public void StartCard_DistinctFromFactionCards()
	{
		GameColorPalette palette = LoadPalette();
		Assert.AreNotEqual(palette.startCardColor.value, palette.ownerCardColor.value, "Start card must stand out from owner cards");
		Assert.AreNotEqual(palette.startCardColor.value, palette.opponentCardColor.value, "Start card must stand out from opponent cards");
	}

	// HP name plate (plan-hp-name-plate-2026-10-07): player/enemy plate faces
	// and name-band inks must stay distinguishable; the shadow slot must be wired.
	// (Name/ink fields deliberately SHARE assets with face fields by design, so only
	// the player-vs-enemy pairs are pinned here — not AllItemsAreUnique.)
	[Test]
	public void HpPlateFields_PlayerEnemyPairsDiffer()
	{
		GameColorPalette palette = LoadPalette();
		Assert.IsNotNull(palette.hpPlateShadow, "hpPlateShadow must be wired");
		Assert.AreNotEqual(palette.hpPlateFacePlayer.value, palette.hpPlateFaceEnemy.value, "Player and enemy plate faces must differ");
		Assert.AreNotEqual(palette.hpPlateNamePlayer.value, palette.hpPlateNameEnemy.value, "Player and enemy plate name inks must differ");
	}

	// Resolved statics follow the wired assets.
	[Test]
	public void ResolvedColors_MatchWiredAssets()
	{
		GameColorPalette palette = LoadPalette();
		Assert.AreEqual(palette.hpNormalPlayer.value, GameColorPalette.HpNormalPlayerColor);
		Assert.AreEqual(palette.hpNormalEnemy.value, GameColorPalette.HpNormalEnemyColor);
		Assert.AreEqual(palette.hpLow.value, GameColorPalette.HpLowColor);
		Assert.AreEqual(palette.hpZeroGray.value, GameColorPalette.HpZeroGrayColor);
		Assert.AreEqual(palette.hpBarPlayer.value, GameColorPalette.HpBarPlayerColor);
		Assert.AreEqual(palette.hpBarEnemy.value, GameColorPalette.HpBarEnemyColor);
		Assert.AreEqual(palette.floaterPlayer.value, GameColorPalette.FloaterPlayerColor);
		Assert.AreEqual(palette.floaterEnemy.value, GameColorPalette.FloaterEnemyColor);
		Assert.AreEqual(palette.floaterShadow.value, GameColorPalette.FloaterShadowColor);
		Assert.AreEqual(palette.tooltipBg.value, GameColorPalette.TooltipBgColor);
		Assert.AreEqual(palette.tooltipText.value, GameColorPalette.TooltipTextColor);
		Assert.AreEqual(palette.resultPanelBg.value, GameColorPalette.ResultPanelBgColor);
		Assert.AreEqual(palette.resultPanelText.value, GameColorPalette.ResultPanelTextColor);
		Assert.AreEqual(palette.ownerCardColor.value, GameColorPalette.OwnerCardColor);
		Assert.AreEqual(palette.opponentCardColor.value, GameColorPalette.OpponentCardColor);
		Assert.AreEqual(palette.ownerTextColor.value, GameColorPalette.OwnerTextColor);
		Assert.AreEqual(palette.opponentTextColor.value, GameColorPalette.OpponentTextColor);
		Assert.AreEqual(palette.startCardColor.value, GameColorPalette.StartCardColor);
		Assert.AreEqual(palette.startCardTextColor.value, GameColorPalette.StartCardTextColor);
		Assert.AreEqual(palette.infectedTint.value, GameColorPalette.InfectedTintColor);
		Assert.AreEqual(palette.powerTint.value, GameColorPalette.PowerTintColor);
		Assert.AreEqual(palette.hpPlateFacePlayer.value, GameColorPalette.HpPlateFacePlayerColor);
		Assert.AreEqual(palette.hpPlateFaceEnemy.value, GameColorPalette.HpPlateFaceEnemyColor);
		Assert.AreEqual(palette.hpPlateInkEnemy.value, GameColorPalette.HpPlateInkEnemyColor);
		Assert.AreEqual(palette.hpPlateNamePlayer.value, GameColorPalette.HpPlateNamePlayerColor);
		Assert.AreEqual(palette.hpPlateNameEnemy.value, GameColorPalette.HpPlateNameEnemyColor);
		Assert.AreEqual(palette.hpPlateShadow.value, GameColorPalette.HpPlateShadowColor);
		Assert.AreEqual(palette.resultChartFace.value, GameColorPalette.ResultChartFaceColor);
		Assert.AreEqual(palette.resultChartInk.value, GameColorPalette.ResultChartInkColor);
		Assert.AreEqual(palette.resultChartMuted.value, GameColorPalette.ResultChartMutedColor);
		Assert.AreEqual(palette.resultChartDrawNeutral.value, GameColorPalette.ResultChartDrawNeutralColor);
	}

	// One RGBA value = one ColorSO asset (user audit 2026-12-15): the palette slots keep the
	// semantic names, the asset keeps the colour name. Two assets with the same value would
	// silently reintroduce the ButtonFace/GreyWhite and CardFaceDim/GreyWhite 2 drift.
	[Test]
	public void ColorAssets_OneAssetPerDistinctValue()
	{
		var byValue = new Dictionary<string, List<string>>();
		foreach (string guid in AssetDatabase.FindAssets("t:ColorSO", new[] { ColorsFolder.TrimEnd('/') }))
		{
			ColorSO so = AssetDatabase.LoadAssetAtPath<ColorSO>(AssetDatabase.GUIDToAssetPath(guid));
			if (so == null) continue;
			string key = ColorUtility.ToHtmlStringRGBA(so.value);
			if (!byValue.TryGetValue(key, out List<string> names)) { names = new List<string>(); byValue[key] = names; }
			names.Add(so.name);
		}
		foreach (KeyValuePair<string, List<string>> pair in byValue)
		{
			Assert.AreEqual(1, pair.Value.Count,
				"ColorSO assets share the value #" + pair.Key + ": " + string.Join(", ", pair.Value));
		}
	}

	// The palette is the only owner of colour assets: every asset under Colors/ must be reached
	// by a palette field (or the resultChartLines array). Orphans get deleted, not kept around.
	[Test]
	public void EveryColorAsset_IsWiredByThePalette()
	{
		GameColorPalette palette = LoadPalette();
		var wired = new HashSet<ColorSO>();
		foreach (FieldInfo field in typeof(GameColorPalette).GetFields(BindingFlags.Public | BindingFlags.Instance))
		{
			object value = field.GetValue(palette);
			ColorSO so = value as ColorSO;
			if (so != null) wired.Add(so);
			ColorSO[] list = value as ColorSO[];
			if (list != null) foreach (ColorSO item in list) if (item != null) wired.Add(item);
		}
		List<string> dead = new List<string>();
		foreach (string guid in AssetDatabase.FindAssets("t:ColorSO", new[] { ColorsFolder.TrimEnd('/') }))
		{
			ColorSO so = AssetDatabase.LoadAssetAtPath<ColorSO>(AssetDatabase.GUIDToAssetPath(guid));
			if (so != null && !wired.Contains(so)) dead.Add(so.name);
		}
		Assert.IsEmpty(dead, "ColorSO assets no palette slot references: " + string.Join(", ", dead));
	}

	// Merged slots must stay merged (user audit 2026-12-15) so a colour edit reaches every user.
	[Test]
	public void MergedSlots_ShareCanonicalAssets()
	{
		GameColorPalette palette = LoadPalette();
		Assert.AreSame(palette.ownerCardColor, palette.resultChartFace, "chart card face = canonical light face (GreyWhite)");
		Assert.AreSame(palette.ownerTextColor, palette.resultChartInk, "chart ink = canonical dark ink (Navy)");
		Assert.AreSame(palette.cardTextSoft, palette.resultChartMuted, "chart muted text = canonical soft ink (SlateGrey)");
		Assert.AreSame(palette.hpBarEnemy, palette.hpLow, "low-HP pulse = hpBarEnemy red (Red 2)");
		Assert.AreSame(palette.hpNormalEnemy, palette.cardFaceDim, "disabled face = darker warm grey (GreyWhite 2)");
		Assert.AreSame(palette.floaterPlayer, palette.floaterEnemy, "damage floaters share one colour on both sides (Navy, user decision 2026-12-27)");
	}
}
