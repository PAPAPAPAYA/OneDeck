import re

p = "docs/demo/PackOfferDemo.html"
data = open(p, "rb").read().decode("utf-8").replace("\r\n", "\n")

def rep(old, new, tag):
	global data
	assert old in data, "anchor not found: " + tag
	data = data.replace(old, new)

# 1. HTML: stage-head + xp-wrap gone
rep("""		<div class="stage-head">
			<div class="banner idle" id="banner">商店 · 循环空闲</div>
		</div>
		<div class="xp-wrap">
			<div class="xpbar"><div class="xpfill" id="xpFill"></div></div>
		</div>
		<div class="settle-panel" id="settlePanel">""",
"""		<div class="settle-panel" id="settlePanel">""", "head-html")

# 2. CSS: banner/xp styles out; counter spacing up
rep("""	.stage-head { display: flex; align-items: center; gap: 14px; }
	.banner { font-size: 22px; font-weight: 700; letter-spacing: 0.04em; }
	.banner.lost { color: var(--red); }
	.banner.win { color: var(--navy); }
	.banner.grad { color: var(--gold); }
	.banner.idle { color: var(--soft); font-size: 18px; }
	.chip {""",
"""	.chip {""", "banner-css")

rep("""	/* XP bar: recessed track (inner shading top-left, R0 inverted), light fill. */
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
	.next-unlock { font-size: 12px; color: var(--soft); margin-top: 6px; }
	.next-unlock b { color: var(--navy); font-weight: 700; }

	/* The offer area sits on a translucent navy panel (ShopSectionPanels convention). */
	.settle-panel {
		background: var(--panel);
		border-radius: 10px;
		padding: 14px 26px 22px;
		margin: 16px auto 0;
		width: fit-content;
		display: none;
	}
	.pick-line {
		font-size: 13px;
		color: var(--chip-text);
		margin: 0 0 14px;
		display: none;
		text-align: center;
		position: relative;
		z-index: 5; /* the cascade copies peek above the stacks and would cover the counter */
	}
	.pick-line b { color: var(--white); font-size: 15px; }""",
"""	/* The offer area sits on a translucent navy panel (ShopSectionPanels convention). */
	.settle-panel {
		background: var(--panel);
		border-radius: 10px;
		padding: 24px 26px 22px;
		margin: 40px auto 0;
		width: fit-content;
		display: none;
	}
	.pick-line {
		font-size: 13px;
		color: var(--chip-text);
		margin: 0 0 34px;
		display: none;
		text-align: center;
		position: relative;
		z-index: 5; /* the cascade copies peek above the stacks and would cover the counter */
	}
	.pick-line b { color: var(--white); font-size: 16px; letter-spacing: 2px; }""", "panel-css")

# 3. renderHeader + renderXpBar removed
rep("""	function renderHeader(run) {
		var b = el("banner");
		b.className = "banner";
		if (!run) { b.textContent = "商店 · 循环空闲"; b.classList.add("idle"); }
		else if (unownedCount() === 0) { b.textContent = "毕业 · 全收集纪念"; b.classList.add("grad"); }
		else {
			// settle-page grade line (6.3): below / on / overflow target
			var g = gradeOf(run);
			b.textContent = (g < 1 ? "未达目标 " : g > 1 ? "超额达成 " : "达标 ") + run.wins + " / " + run.target + " 胜";
			b.classList.add(g < 1 ? "lost" : "win");
		}
		renderXpBar();
	}
	function renderXpBar() {
		var n = state.picksGrantedTotal + 1;
		var last = cumT(n - 1), next = cumT(n);
		var into = state.careerXP - last;
		var frac = Math.max(0, Math.min(1, into / (next - last)));
		el("xpFill").style.width = (frac * 100).toFixed(1) + "%";
	}
	function renderIdle() {
		hideAll();
		el("idleBox").style.display = "flex";
		el("banner").className = "banner idle";
		el("banner").textContent = "商店 · 循环空闲";
		renderXpBar();""",
"""	function renderIdle() {
		hideAll();
		el("idleBox").style.display = "flex";""", "renderheader-xp")

# renderHeader call sites
rep("""		renderSettle();
	}
	function renderSettle() {
		hideAll();
		renderHeader(state.run);
		if (unownedCount() === 0) { renderGraduation(); return; }""",
"""		renderSettle();
	}
	function renderSettle() {
		hideAll();
		if (unownedCount() === 0) { renderGraduation(); return; }""", "renderheader-call")

# 4. grad title still colors itself; the grad banner branch lived in renderHeader - the
#    graduation panel carries its own title, nothing else needed.

open(p, "wb").write(data.replace("\n", "\r\n").encode("utf-8"))
print("strip applied")
