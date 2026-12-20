/// <summary>
/// Stable logical SFX cues from the v6 temporary-SFX manifest.
/// Values are append-only: never reuse a removed value, and never renumber an existing one.
/// Names and canonical manifest IDs are matched to clip file names by <see cref="SfxCatalog"/>.
/// A cue is a listening responsibility, not a promise of one unique audio file.
/// </summary>
public enum SfxCue
{
	BHover = 0,       // B-Hover
	BPress = 1,       // B-Press
	BConfirm = 2,     // B-Confirm
	BDeny = 3,        // B-Deny
	MOpen = 4,        // M-Open: modal layer appears
	MClose = 5,       // M-Close: ordinary modal dismissal
	CHover = 6,       // C-Hover
	CTap = 7,         // C-Tap
	CFocus = 8,       // C-Focus
	CFlip = 9,        // C-Flip
	CMove = 10,       // C-Move
	CPlace = 11,      // C-Place
	CRemove = 12,     // C-Remove
	UI11 = 13,        // UI-11: animation-speed slider detent
	CShake = 14,      // C-Shake (optional)
	CA01_CA02 = 15,   // CA-01 + CA-02: attack wind-up
	CA04 = 16,        // attack hit
	CA08 = 17,        // attack return
	CA09 = 18,        // attack value up
	CA10 = 19,        // attack value down
	CA11 = 20,        // attack times up
	CA12 = 21,        // attack times down
	CA14 = 22,        // positive status projectile
	CA17 = 23,        // status projectile reverse absorption
	CA18 = 24,        // status applied / stacks increased
	CA19_CA20 = 25,   // status reduced / zeroed
	CA23 = 26,        // healing
	CA24 = 27,        // HP zero tail
	CA25 = 28,        // first low-HP warning (optional)
	SH06 = 29,        // buy completed
	SH12 = 30,        // sell completed
	SH23 = 31,        // new capacity slot appears
	MS01 = 32,        // XP fill
	MS02 = 33,        // level up
	MS03 = 34,        // XP fill complete
	MS04 = 35,        // pack options appear
	MS06 = 36,        // pack opening reveal
	RS01 = 37,        // combat result reveal
	PA06 = 38,        // confirm quit application
	PA09 = 39,        // confirm abandon run
	CP01 = 40,        // compendium open
	CP02 = 41,        // compendium close
	TR01 = 42,        // leave shop lift
	TR04 = 43,        // combat entry
	TR07 = 44,        // return-to-shop descent
	NT02 = 45        // registration failure
}
