# Button label Geometry E alignment, P=0.12 hit areas, and unified pill corner circles

> Status: active
> Title: Button label Geometry E alignment, static P=0.12 non-overlapping hit areas, and unified 0.20-world pill corner circles
> Plan: none
> Category: ui
> EditMode: pass
> Play: pass
> PlayTier: T1
> VerifyMode: manual
> Fixed: 2027-01-01
> Legacy: none
> Tests: ButtonUnificationGuardTests; ButtonMotionAndScrollbarTests; UIElementStyleGuardTests; PauseMenuTests; ResultAdvanceButtonTests; ShopSettleModeTests; PhysButtonPaletteRestoreTests; SettleFlyTargetTests; CompendiumTests
> LastVerified: 2027-01-01

## Scenario

All shop, HUD, compendium, result, pause and registration pill buttons share one label alignment, hit-area rule and corner-circle rule (RoundedCorner.png 9-sliced sprite with a pixelsPerUnitMultiplier corner lock), while face size and font size stay unchanged.

- TMP label alignment is Geometry E (`TextAlignmentOptions.Midline` = Horizontal Center + Vertical Geometry, H=2 / V=4096) and the label rect centre matches the Face rest centre XY (localPosition.z and sizeDelta preserved).
- World PhysButton hit areas expand the rest face by P = 0.12 world units on all four sides, stay fixed while the Visual/Face hovers or presses, and retreat symmetrically to midpoint tangency against overlapping neighbours without shrinking inside the rest face. `PriceButton.authoredFaceSize` still guards face/shadow resizing only.
- `CompendiumWorldButton.Contains` returns false whenever the button is inactive, so hidden filter buttons never block card hover or route clicks; `PointerUp` and `Click` also ignore inactive buttons.
- `ResultPillButton` adds a transparent raycastable `Hit` child rect sized by the uGUI pixel-equivalent pad (about 10.69 ref px at 1080p scale 1, about 6.01 ref px at scale 1.778), retreated against sibling pills without shrinking below Face. `UsernameRegistrationPanel` uses three `ResultPillButton` capsules of 200x100, 220x100 and 200x100 at (-250,-250), (0,-250) and (250,-250) with 24 ref font size.
- `ResultPillButton` Face and Shadow Images lock `pixelsPerUnitMultiplier` to one 0.20 world-unit corner circle on screen (about 17.82 screen px at 1080p; 17.82 ref at canvas scale 1, 10.02 ref at the pause canvas scale 1.778), so thin pills are never squeezed into half-round/ellipse corners by GetAdjustedBorders; pause panel background plates keep their existing 25 ref corners and world button corners are unchanged.
- `HudViewportPin` references its pinned reference footprint so shrinking the Options collider does not pull the button toward the screen corner.
- The user confirmed in Play on 2027-01-01 that label alignment and the 0.20 world-unit pill corner circles both look correct; the pause panel background corners are unchanged.
- `PhysButton.hoverText` restores the pre-hover baseline text on unhover, disable, input suppression or gameplay pause, and yields to caller per-frame label rewrites.

## Systems

- PhysButton.cs
- ButtonHitArea.cs
- ShopWorldWidgets.cs
- CompendiumWorldButton.cs
- ResultChartTabs.cs
- HudViewportPin.cs
- UsernameRegistrationPanel.cs
- UIElementStyleRegistry.cs
- Tpl_WorldButton.prefab
- RerollButton.prefab
- PriceButton.prefab
- ExitButton.prefab
- OptionsButton.prefab
- SelectButton.prefab
- ShopHudPage.prefab
- OpponentSelectPanel v2.prefab

## Verify

Press Play and visually check label vertical centring and click feel on:
1. Opponent select panel victory button (v2 Select) and top-right HUD leave-shop (`ExitButton`) and pause icon (`OptionsButton` — its screen position at top-right and bottom-right must not move relative to before).
2. Shop reroll and price buttons; settle-phase borrowed Exit (`下一卡包`) and PackLabel pack labels (click only on the PackLabel button, never on the pack artwork itself).
3. Compendium back/card/scope buttons and tag filter row (adjacent filter hit rects meet at their midpoint without overlap); switch to the scope without tag buttons and verify card hover and clicks over the vacated filter row are not intercepted by hidden buttons.
4. Self-pick hover on the select button: label changes to hover text on hover and restores on pointer exit.
5. Pause menu pills (including speed pills with tight gaps), result 5 chart tabs plus `刻度切换` and bottom `继续` button, and the nickname registration dialog (3 capsule buttons).
6. Pill corner circles: pause `静音`/speed/`图鉴` pills, result tabs + `刻度切换`, and the 3 registration capsules all show the same small circular corner as the world buttons, while the pause panel background plate keeps its original larger corner radius.

## Play Evidence

<!-- regression-baseline: play=pending last= -->
- 2027-01-01 | session=user | kind=manual | tier=T1 | result=pass | user Play eye-check confirmed: Geometry E label centering and 0.20 world pill corner circles verified visually; panel background corners unchanged
