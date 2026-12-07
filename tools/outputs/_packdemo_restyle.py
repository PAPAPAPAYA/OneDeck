import io

p = "docs/demo/PackOfferDemo.html"
data = open(p, "rb").read().decode("utf-8").replace("\r\n", "\n")

new_css = """
	:root {
		/* Global physics params (UIUX_Guidelines 2.1 - engine values come from the shared
		   PhysButton/tween constants). */
		--rs: 4px;            /* rest shadow offset (down-right, R0) */
		--hl: 4px;            /* hover lift toward top-left */
		--hover-dur: 120ms;
		--press-dur: 60ms;
		--ease: cubic-bezier(0.34, 1.7, 0.64, 1); /* overshoot ~ OutBack 1.7 */
		/* GameColorPalette stand-ins (ColorSO values dumped 2026-12-06; demo hex is never
		   ported - production reads the palette per UIUX_Guidelines 1.1). */
		--navy: #1a3037;               /* Navy = ownerTextColor / ink */
		--navy-a: rgba(26, 48, 55, 0.7);   /* Navy Alpha = cardShadow (hard shadow, world buttons) */
		--panel: rgba(26, 48, 55, 0.5);    /* ChipBg / ShopPanelBg = translucent panels + chips */
		--face: #d1cdc8;               /* GreyWhite = ButtonFace / OwnerCardColor (faces + card backs) */
		--dim: #bfbcb5;                /* CardFaceDim */
		--chip-text: #bfbcb5;          /* ChipText */
		--white: #ffffff;              /* TooltipText / emphasized chip numbers */
		--art: #0a0e19;                /* Black = cardArtBg */
		--soft: #5a6669;               /* CardTextSoft */
		--recess: #24353c;             /* SlotRecess */
		--gold: #e49c00;               /* StartCardColor = the special-card language (meta card, unlock tile) */
		--gold-ink: #0a0d18;           /* StartCardTextColor */
		--red: #801424;                /* Red 2 = hpBarEnemy (lose banner) */
		--tip-bg: rgba(26, 48, 55, 0.92);  /* TooltipBg @0.85, raised over the dim overlay */
		/* Card / pack geometry (port targets for SettlePackStack.prefab). */
		--card-w: 150px;
		--card-h: 210px;
		--card-radius: 10px;
		--stack-dx: -7px;     /* per-copy cascade offset (upper-left, shop duplicateStackOffset scaled) */
		--stack-dy: -7px;
		--enlarge: 1.2;       /* spread enlargement factor (slider-tunable) */
		--spread-gap: 108px;  /* spread slot pitch (slider-tunable, auto-clamped to fit) */
	}

	body {
		margin: 0;
		padding: 40px 24px 64px;
		background: #e9e9e5;
		color: #1a1a1a;
		font-family: "Segoe UI", Arial, "Microsoft YaHei", sans-serif;
		display: flex;
		flex-direction: column;
		align-items: center;
		gap: 36px;
	}

	h1 { font-size: 18px; font-weight: 600; margin: 0; color: var(--navy); }
	h2 { font-size: 14px; font-weight: 600; margin: 0 0 12px; color: var(--soft); text-transform: uppercase; letter-spacing: 0.06em; }
	section { width: 1060px; box-sizing: border-box; }
	.note { font-size: 12px; color: var(--soft); margin: 6px 0 0; line-height: 1.7; }
	.badge {
		display: inline-block;
		font-size: 11px;
		color: #8a5b00;
		background: #fff3cf;
		border: 1px solid #e3cf5e;
		border-radius: 5px;
		padding: 1px 6px;
		margin-left: 6px;
		vertical-align: 1px;
	}

	/* ------------------------------------------------------------ stage */

	/* The world page: gray topographic ground (the shop-page language), content sits
	   on dark translucent panels (ShopSectionPanels convention). */
	.stage {
		position: relative;
		box-sizing: border-box;
		width: 1060px;
		min-height: 660px;
		background-color: #ecece8;
		background-image:
			repeating-radial-gradient(circle at 88% 12%, transparent 0 30px, rgba(26, 48, 55, 0.045) 30px 32px),
			repeating-radial-gradient(circle at 12% 88%, transparent 0 40px, rgba(26, 48, 55, 0.035) 40px 42px),
			repeating-radial-gradient(circle at 55% 55%, transparent 0 52px, rgba(26, 48, 55, 0.03) 52px 54px);
		border: 1px solid #d9d9d4;
		border-radius: 14px;
		padding: 22px 26px 26px;
		overflow: hidden;
	}

	.stage-head { display: flex; align-items: center; gap: 14px; }
	.banner { font-size: 22px; font-weight: 700; letter-spacing: 0.04em; }
	.banner.lost { color: var(--red); }
	.banner.win { color: var(--navy); }
	.banner.grad { color: var(--gold); }
	.banner.idle { color: var(--soft); font-size: 18px; }
	.chip {
		font-size: 12px;
		color: var(--chip-text);
		background: var(--panel);
		border: none;
		border-radius: 6px;
		padding: 5px 10px;
		/* read-only flat (R2 converse): no shadow, no lift */
	}
	.chip b { color: var(--white); font-weight: 600; }

	/* XP bar: recessed track (inner shading top-left, R0 inverted), light fill. */
	.xp-wrap { margin: 14px 0 4px; }
	.xp-label { font-size: 12px; color: var(--soft); margin-bottom: 5px; }
	.xpbar {
		position: relative;
		width: 100%;
		height: 14px;
		background: var(--recess);
		border: none;
		border-radius: 7px;
		box-shadow: inset 3px 3px 4px rgba(10, 14, 25, 0.35);
		overflow: hidden;
	}
	.xpfill { height: 100%; width: 0%; background: var(--face); transition: width 300ms var(--ease); }

	/* The offer area sits on a translucent navy panel (ShopSectionPanels convention). */
	.settle-panel {
		background: var(--panel);
		border-radius: 10px;
		padding: 14px 20px 22px;
		margin-top: 16px;
		display: none;
	}
	.pick-line { font-size: 13px; color: var(--chip-text); margin: 0 0 12px; display: none; }
	.pick-line b { color: var(--white); }
	.pick-line .dots { margin-left: 10px; letter-spacing: 3px; color: rgba(191, 203, 208, 0.45); }
	.pick-line .dots .on { color: var(--white); font-weight: 700; }
	.pick-line .tilehint { color: var(--gold); }

	.offer-row { display: flex; gap: 34px; align-items: flex-start; min-height: 300px; }

	/* ------------------------------------------------- pack = card-back stack */

	/* The game's card back is the face sprite tinted OwnerCardColor with zero information
	   (CardPhysObjScript.CreateBackVisual) - a plain GreyWhite card; packs cascade exactly
	   like the shop's duplicate stacks. */
	.stackwrap { display: flex; flex-direction: column; align-items: center; gap: 10px; width: calc(var(--card-w) + 16px); }
	.stack { position: relative; width: var(--card-w); height: var(--card-h); }
	.back-card {
		position: absolute;
		inset: 0;
		border-radius: var(--card-radius);
		background: var(--face);
		box-shadow: var(--rs) var(--rs) 0 var(--navy-a);
		transition: transform var(--hover-dur) var(--ease), box-shadow var(--hover-dur) var(--ease);
	}
	/* cascade copies: peek out toward the upper-left BEHIND the front card */
	.back-card.c1 { transform: translate(calc(var(--stack-dx) * 1), calc(var(--stack-dy) * 1)); z-index: 1; }
	.back-card.c2 { transform: translate(calc(var(--stack-dx) * 2), calc(var(--stack-dy) * 2)); z-index: 0; }
	.back-card.front { z-index: 3; }

	/* milestone unlock tile: distinct back in the gold special-card language */
	.peek-tile {
		position: absolute;
		inset: 0;
		border-radius: var(--card-radius);
		background: var(--gold);
		box-shadow: var(--rs) var(--rs) 0 var(--navy-a);
		transform: translate(calc(var(--stack-dx) * 2.4), calc(var(--stack-dy) * 2.4));
		z-index: 0;
	}

	.pack-label {
		min-height: 22px;
		font-size: 15px;
		font-weight: 700;
		color: var(--face);
		text-align: center;
		white-space: nowrap;
	}
	.pack-label .stars { letter-spacing: 2px; }
	.pack-label.unmarked { color: transparent; }

	/* the one standard light world button under the stack (shop price-button shape:
	   ButtonFace / OwnerText / CardShadow) */
	.open-btn {
		font-size: 14px;
		font-weight: 700;
		padding: 8px 26px;
		border-radius: 8px;
		border: none;
		background: var(--face);
		color: var(--navy);
		box-shadow: 3px 3px 0 var(--navy-a);
		cursor: pointer;
		user-select: none;
		transition: transform var(--hover-dur) var(--ease), box-shadow var(--hover-dur) var(--ease);
	}
	.open-btn:hover { transform: translate(-3px, -3px); box-shadow: 6px 6px 0 var(--navy-a); }
	.open-btn:active { transform: translate(3px, 3px); box-shadow: 0 0 0 var(--navy-a); transition-duration: var(--press-dur); }
	.open-btn:disabled { cursor: not-allowed; filter: saturate(0.15) opacity(0.55); box-shadow: none; }
	.open-btn:disabled:hover { transform: none; animation: deny 0.68s var(--ease); }

	/* ------------------------------------------------------- meta card */

	/* ONE face-up card in an offer slot, in the gold start-card language - no stack,
	   no flip (2026-12-05 ruling). */
	.metacard {
		position: relative;
		width: var(--card-w);
		height: var(--card-h);
		border-radius: var(--card-radius);
		background: var(--gold);
		box-shadow: var(--rs) var(--rs) 0 var(--navy-a);
		cursor: pointer;
		user-select: none;
		transition: transform var(--hover-dur) var(--ease), box-shadow var(--hover-dur) var(--ease);
		display: flex;
		flex-direction: column;
		overflow: hidden;
	}
	.metacard:hover { transform: translate(calc(var(--hl) * -1), calc(var(--hl) * -1)); box-shadow: calc(var(--rs) + var(--hl)) calc(var(--rs) + var(--hl)) 0 var(--navy-a); }
	.metacard:active { transform: translate(var(--rs), var(--rs)); box-shadow: 0 0 0 var(--navy-a); transition-duration: var(--press-dur); }
	.metacard .mc-head {
		height: 42%;
		background: rgba(10, 13, 24, 0.85);
		display: flex;
		align-items: center;
		justify-content: center;
		font-size: 30px;
		color: var(--gold);
	}
	.metacard .mc-name { padding: 10px 12px 0; font-size: 16px; font-weight: 700; text-align: center; color: var(--gold-ink); }
	.metacard .mc-desc { padding: 8px 12px; font-size: 12px; color: rgba(10, 13, 24, 0.75); line-height: 1.6; text-align: center; }
	.metacard .mc-tag { position: absolute; bottom: 8px; left: 0; right: 0; text-align: center; font-size: 11px; color: rgba(10, 13, 24, 0.6); }
	.metacard.disabled { cursor: not-allowed; filter: saturate(0.15) opacity(0.55); box-shadow: none; }
	.metacard.disabled:hover { transform: none; animation: deny 0.68s var(--ease); }

	@keyframes deny {
		0% { transform: translateX(-6px); }
		14% { transform: translateX(2.4px); }
		36% { transform: translateX(-1px); }
		58% { transform: translateX(0.4px); }
		78% { transform: translateX(-6px); }
		100% { transform: translateX(0); }
	}

	/* ------------------------------------------------------ idle / exits */

	.idle-box { display: none; flex-direction: column; align-items: center; gap: 12px; margin-top: 90px; }
	.idle-box .hint { font-size: 13px; color: var(--soft); }
	.sim-btn {
		font-size: 15px;
		font-weight: 700;
		padding: 10px 34px;
		border-radius: 8px;
		border: none;
		background: var(--face);
		color: var(--navy);
		box-shadow: var(--rs) var(--rs) 0 var(--navy-a);
		cursor: pointer;
		transition: transform var(--hover-dur) var(--ease), box-shadow var(--hover-dur) var(--ease);
	}
	.sim-btn:hover:not(:disabled) { transform: translate(calc(var(--hl) * -1), calc(var(--hl) * -1)); box-shadow: calc(var(--rs) + var(--hl)) calc(var(--rs) + var(--hl)) 0 var(--navy-a); }
	.sim-btn:active:not(:disabled) { transform: translate(var(--rs), var(--rs)); box-shadow: 0 0 0 var(--navy-a); transition-duration: var(--press-dur); }

	.choice-row { display: none; justify-content: center; gap: 18px; margin-top: 40px; }
	.confirm-solo-row { display: none; justify-content: center; margin-top: 40px; }

	.exit-note {
		position: absolute;
		left: 0;
		right: 0;
		top: 44%;
		text-align: center;
		font-size: 15px;
		color: var(--white);
		background: var(--tip-bg);
		border: none;
		border-radius: 10px;
		margin: 0 200px;
		padding: 16px;
		display: none;
		z-index: 30;
	}
	.exit-note .sub { font-size: 12px; color: var(--chip-text); }

	/* graduation memorial screen (all pools exhausted): zero offers, one exit */
	.grad-panel { display: none; flex-direction: column; align-items: center; gap: 14px; margin-top: 60px; }
	.grad-panel .grad-title { font-size: 20px; font-weight: 700; color: var(--gold); letter-spacing: 0.1em; }
	.grad-panel .grad-chips { display: flex; gap: 12px; flex-wrap: wrap; justify-content: center; }
	.grad-panel .note { color: var(--chip-text); }

	/* ------------------------------------------- options button */

	.opt-btn {
		position: absolute;
		right: 18px;
		bottom: 14px;
		width: 46px;
		height: 38px;
		font-size: 15px;
		color: var(--navy);
		background: var(--face);
		border: none;
		border-radius: 8px;
		box-shadow: 3px 3px 0 var(--navy-a);
		cursor: pointer;
		user-select: none;
		z-index: 5;
		transition: transform var(--hover-dur) var(--ease), box-shadow var(--hover-dur) var(--ease);
	}
	.opt-btn:hover { transform: translate(-3px, -3px); box-shadow: 6px 6px 0 var(--navy-a); }
	.opt-btn:active { transform: translate(3px, 3px); box-shadow: 0 0 0 var(--navy-a); transition-duration: var(--press-dur); }

	/* ------------------------------------------------- reveal overlay */

	.reveal {
		position: absolute;
		inset: 0;
		background: rgba(10, 14, 25, 0.55);
		display: none;
		z-index: 20;
	}
	.reveal.show { display: block; }

	.spread-card {
		position: absolute;
		width: var(--card-w);
		height: var(--card-h);
		transition: left 420ms var(--ease), top 420ms var(--ease), transform var(--hover-dur) var(--ease), box-shadow var(--hover-dur) var(--ease), opacity 300ms linear;
		cursor: pointer;
		user-select: none;
		z-index: 2;
	}
	.spread-card:hover { transform: translate(calc(var(--hl) * -1), calc(var(--hl) * -1)); }
	.spread-card .flipper { position: absolute; inset: 0; }
	.spread-card .back-card { box-shadow: 5px 5px 0 rgba(10, 14, 25, 0.6); }

	/* card face template v1.1 (UIUX_Guidelines 3.2): art 56% / rarity right-aligned under
	   the art's bottom-right / "> "-prefixed desc hugging the divider / divider /
	   bottom row name left + attack right on a shared baseline. Face = GreyWhite,
	   ink = Navy, art = Black. */
	.cface {
		position: absolute;
		inset: 0;
		border-radius: var(--card-radius);
		background: var(--face);
		box-shadow: 5px 5px 0 rgba(10, 14, 25, 0.6);
		display: flex;
		flex-direction: column;
		overflow: hidden;
	}
	.cface .cf-art {
		height: 56%;
		background: var(--art);
		display: flex;
		align-items: center;
		justify-content: center;
		color: rgba(209, 205, 200, 0.3);
		font-size: 44px;
		position: relative;
	}
	.cface .cf-rar {
		position: absolute;
		right: 8px;
		top: calc(56% + 3px);
		font-size: 12px;
		color: var(--navy);
		letter-spacing: 1px;
	}
	.cface .cf-desc {
		flex: 1;
		display: flex;
		flex-direction: column;
		justify-content: flex-end; /* desc hugs the divider, extra lines grow upward */
		padding: 4px 10px 7px;
		font-size: 11.5px;
		line-height: 1.55;
		color: var(--navy);
		white-space: pre-wrap;
	}
	.cface .cf-desc::before { content: "> "; white-space: pre; }
	.cface .cf-div { height: 1px; background: rgba(26, 48, 55, 0.25); margin: 0 8px; }
	.cface .cf-bottom { display: flex; align-items: baseline; justify-content: space-between; padding: 5px 10px 7px; }
	.cface .cf-name { font-size: 13px; font-weight: 700; color: var(--navy); }
	.cface .cf-atk { font-size: 19px; font-weight: 700; color: var(--navy); }

	/* milestone unlock tile face: announcement text in the gold language */
	.tileface {
		position: absolute;
		inset: 0;
		border-radius: var(--card-radius);
		background: var(--gold);
		box-shadow: 5px 5px 0 rgba(10, 14, 25, 0.6);
		display: flex;
		flex-direction: column;
		align-items: center;
		justify-content: center;
		gap: 10px;
		padding: 14px;
		text-align: center;
	}
	.tileface .tf-head { font-size: 12px; color: rgba(10, 13, 24, 0.6); letter-spacing: 0.15em; }
	.tileface .tf-body { font-size: 15px; font-weight: 700; color: var(--gold-ink); line-height: 1.6; }

	.confirm-btn {
		position: absolute;
		left: 50%;
		top: 472px; /* fallback; openReveal sets it from the live enlarge value */
		transform: translateX(-50%);
		font-size: 15px;
		font-weight: 700;
		letter-spacing: 0.3em;
		padding: 10px 40px 10px 44px;
		border-radius: 8px;
		border: none;
		background: var(--face);
		color: var(--navy);
		box-shadow: var(--rs) var(--rs) 0 var(--navy-a);
		cursor: pointer;
		user-select: none;
		z-index: 3;
		transition: transform var(--hover-dur) var(--ease), box-shadow var(--hover-dur) var(--ease);
	}
	.confirm-btn:hover { transform: translateX(-50%) translate(-3px, -3px); box-shadow: calc(var(--rs) + 3px) calc(var(--rs) + 3px) 0 var(--navy-a); }
	.confirm-btn:active { transform: translateX(-50%) translate(3px, 3px); box-shadow: 0 0 0 var(--navy-a); transition-duration: var(--press-dur); }
	.confirm-btn.dim {
		filter: saturate(0.15) opacity(0.55);
		box-shadow: none;
		cursor: not-allowed;
	}
	.confirm-btn.dim:hover { transform: translateX(-50%); animation: deny 0.68s var(--ease); }

	/* CardTagTooltip: flat Navy panel, TooltipText white (R2 converse - no shadow,
	   never intercepts the pointer); engine placement = host's right side. */
	.tip {
		position: absolute;
		width: 250px;
		box-sizing: border-box;
		background: var(--tip-bg);
		border: none;
		border-radius: 8px;
		padding: 10px 12px;
		font-size: 12px;
		color: var(--white);
		display: none;
		z-index: 40;
		line-height: 1.6;
	}
	.tip .tt-name { font-size: 14px; font-weight: 700; margin-bottom: 2px; }
	.tip .tt-type { color: var(--chip-text); margin-bottom: 6px; }
	.tip .tt-block { border-top: 1px solid rgba(191, 203, 208, 0.2); padding-top: 5px; margin-top: 5px; }
	.tip .tt-tagname { font-weight: 700; }

	/* --------------------------------------------------------- controls */

	.controls { display: grid; grid-template-columns: repeat(3, 1fr); gap: 10px 26px; font-size: 13px; }
	.controls label { display: flex; flex-direction: column; gap: 4px; }
	.controls .val { color: #067429; font-weight: 600; }
	.controls input[type="range"] { width: 100%; }
	.controls .checks { display: flex; gap: 14px; flex-wrap: wrap; align-items: center; }
	.btn-row { display: flex; gap: 12px; margin-top: 16px; flex-wrap: wrap; }
	.ctl-btn {
		font-size: 13px;
		padding: 7px 18px;
		border-radius: 8px;
		border: none;
		background: var(--face);
		color: var(--navy);
		box-shadow: 3px 3px 0 var(--navy-a);
		cursor: pointer;
		transition: transform var(--hover-dur) var(--ease), box-shadow var(--hover-dur) var(--ease);
	}
	.ctl-btn:hover { transform: translate(-3px, -3px); box-shadow: 6px 6px 0 var(--navy-a); }
	.ctl-btn:active { transform: translate(3px, 3px); box-shadow: 0 0 0 var(--navy-a); transition-duration: var(--press-dur); }
	#specOut {
		width: 100%;
		height: 150px;
		box-sizing: border-box;
		font-family: Consolas, monospace;
		font-size: 12px;
		white-space: pre;
	}
"""

start = data.index("<style>")
end = data.index("</style>") + len("</style>")
data = data[:start] + "<style>" + new_css + "</style>" + data[end:]

# HTML structure: wrap pick-line + offer-row in the translucent settle panel
old_html = """		<div class="pick-line" id="pickLine"></div>
		<div class="offer-row" id="offerRow"></div>"""
new_html = """		<div class="settle-panel" id="settlePanel">
			<div class="pick-line" id="pickLine"></div>
			<div class="offer-row" id="offerRow"></div>
		</div>"""
assert old_html in data, "html wrap anchor not found"
data = data.replace(old_html, new_html)

# exit note sub-line styling hook
data = data.replace(
    "<span style='font-size:12px;color:#667'>[确认] = 离页",
    "<span class='sub'>[确认] = 离页")
data = data.replace(
    "pickDots() + \"</span>\"\n\t\t\t+ (params.unlockTile && LADDER[state.games] && state.pickIdx === 0 && !state.tileShown ? \" · <span style='color:#96700e'>本局跨过里程碑 → 首拾取带解锁牌</span>\" : \"\");",
    "pickDots() + \"</span>\"\n\t\t\t+ (params.unlockTile && LADDER[state.games] && state.pickIdx === 0 && !state.tileShown ? \" · <span class='tilehint'>本局跨过里程碑 → 首拾取带解锁牌</span>\" : \"\");")

# JS markup: plain GreyWhite backs (no emblem), gold tile back, gold meta overlay face
old_stack = """	function stackHtml(depth, withTile) {
		// depth = pack size (2 or 3) -> that many card backs; tile peeks BEHIND the stack.
		var s = "";
		if (withTile) s += "<div class='peek-tile'><div class='emblem'>解</div></div>";
		for (var i = depth - 1; i >= 1; i--) s += "<div class='back-card c" + Math.min(i, 2) + "'><div class='emblem'>✦</div></div>";
		s += "<div class='back-card front'><div class='emblem'>✦</div></div>";
		return s;
	}"""
new_stack = """	function stackHtml(depth, withTile) {
		// depth = pack size (2 or 3) -> that many card backs; tile peeks BEHIND the stack.
		// Backs are PLAIN (the game back carries no information, only the ownership tint).
		var s = "";
		if (withTile) s += "<div class='peek-tile'></div>";
		for (var i = depth - 1; i >= 1; i--) s += "<div class='back-card c" + Math.min(i, 2) + "'></div>";
		s += "<div class='back-card front'></div>";
		return s;
	}"""
assert old_stack in data, "stackHtml anchor not found"
data = data.replace(old_stack, new_stack)

old_reveal = """			var inner = isTile
				? "<div class='flipper'><div class='back-card' style='background:#efe6cf;border-color:#b89a4a'><div class='emblem' style='border-color:rgba(150,110,30,0.4);color:rgba(150,110,30,0.75);font-size:30px;font-weight:700'>解</div></div>"
					+ "<div class='tileface' style='visibility:hidden'><div class='tf-head'>里程碑解锁</div><div class='tf-body'>" + rung + "</div></div></div>"
				: "<div class='flipper'><div class='back-card'><div class='emblem'>✦</div></div>"
					+ faceHtml(picked[i], true) + "</div>";"""
new_reveal = """			var inner = isTile
				? "<div class='flipper'><div class='back-card' style='background:var(--gold)'></div>"
					+ "<div class='tileface' style='visibility:hidden'><div class='tf-head'>里程碑解锁</div><div class='tf-body'>" + rung + "</div></div></div>"
				: "<div class='flipper'><div class='back-card'></div>"
					+ faceHtml(picked[i], true) + "</div>";"""
assert old_reveal in data, "reveal anchor not found"
data = data.replace(old_reveal, new_reveal)

old_metaface = """		c.innerHTML = "<div class='flipper'><div class='cface' style='background:#fdf8e8;border-color:#d9c26a'>"
			+ "<div class='cf-art' style='background:#e8d48a;color:#7a5d00'>升</div>"
			+ "<div class='cf-desc' style='font-size:13px;text-align:center;padding-top:34px'><b>" + offer.effect.name + "</b><br>" + offer.effect.desc + "</div>"
			+ "<div class='cf-div'></div><div class='cf-bottom'><span class='cf-name'>升级卡</span></div></div></div>";"""
new_metaface = """		c.innerHTML = "<div class='flipper'><div class='cface' style='background:var(--gold);box-shadow:5px 5px 0 rgba(10,14,25,0.6)'>"
			+ "<div class='cf-art' style='background:rgba(10,13,24,0.85);color:var(--gold)'>升</div>"
			+ "<div class='cf-desc' style='font-size:13px;text-align:center;color:var(--gold-ink);padding-top:30px'><b>" + offer.effect.name + "</b><br>" + offer.effect.desc + "</div>"
			+ "<div class='cf-div' style='background:rgba(10,13,24,0.25)'></div><div class='cf-bottom'><span class='cf-name' style='color:var(--gold-ink)'>升级卡</span></div></div></div>";"""
assert old_metaface in data, "meta face anchor not found"
data = data.replace(old_metaface, new_metaface)

# panel show/hide in the settle flow
old_hide = """	function hideAll() {
		el("idleBox").style.display = "none";"""
new_hide = """	function hideAll() {
		el("settlePanel").style.display = "none";
		el("idleBox").style.display = "none";"""
assert old_hide in data, "hideAll anchor not found"
data = data.replace(old_hide, new_hide)

old_serve = """	function serveRow() {
		state.row = rollRow();"""
new_serve = """	function serveRow() {
		el("settlePanel").style.display = "block";
		state.row = rollRow();"""
assert old_serve in data, "serveRow anchor not found"
data = data.replace(old_serve, new_serve)

# header comment: note the restyle
data = data.replace(
    "     come from GameColorPalette / ColorSO assets. Port numbers into SettlePackStack.prefab +",
    "     come from GameColorPalette / ColorSO assets (2026-12-06 restyle: all surfaces now use the\n     real palette stand-ins - Navy panels/chips, GreyWhite faces+backs, Black art, gold\n     special-card language, card face template v1.1 zones, flat navy tooltips). Port numbers into SettlePackStack.prefab +")

open(p, "wb").write(data.replace("\n", "\r\n").encode("utf-8"))
print("restyle applied, bytes:", len(data))
