import re

p = "docs/demo/PackOfferDemo.html"
data = open(p, "rb").read().decode("utf-8").replace("\r\n", "\n")

def rep(old, new, tag):
	global data
	assert old in data, "anchor not found: " + tag
	data = data.replace(old, new)

# 1. header: banner only (chips removed)
rep("""		<div class="stage-head">
			<div class="banner idle" id="banner">商店 · 循环空闲</div>
			<div class="chip">局数 <b id="chipG">G0</b></div>
			<div class="chip">本局 <b id="chipRun">-</b></div>
			<div class="chip">本局经验 <b id="chipXp">-</b></div>
			<div class="chip">收集 <b id="chipPool">32/113</b></div>
			<div class="chip">拾取累计 <b id="chipPicks">0</b></div>
		</div>
		<div class="xp-wrap">
			<div class="xp-label" id="xpLabel"></div>
			<div class="xpbar"><div class="xpfill" id="xpFill"></div></div>
			<div class="next-unlock" id="nextUnlock"></div>
		</div>""",
"""		<div class="stage-head">
			<div class="banner idle" id="banner">商店 · 循环空闲</div>
		</div>
		<div class="xp-wrap">
			<div class="xpbar"><div class="xpfill" id="xpFill"></div></div>
		</div>""", "head-html")

# 2. pick line: counter only, above the peeking tiles
rep("""	.pick-line { font-size: 13px; color: var(--chip-text); margin: 0 0 12px; display: none; text-align: center; }
	.pick-line b { color: var(--white); }""",
"""	.pick-line {
		font-size: 13px;
		color: var(--chip-text);
		margin: 0 0 14px;
		display: none;
		text-align: center;
		position: relative;
		z-index: 5; /* the cascade copies peek above the stacks and would cover the counter */
	}
	.pick-line b { color: var(--white); font-size: 15px; }""", "pickline-css")

# 3. renderHeader: banner only
rep("""	function renderHeader(run, xp, granted) {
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
		el("chipG").textContent = "G" + state.games;
		el("chipRun").textContent = run ? run.wins + " 胜 " + run.losses + " 负" : "-";
		el("chipXp").textContent = run ? "+" + xp + " XP" : "-";
		el("chipPool").textContent = collectionCount() + "/" + TOTAL_POOL;
		el("chipPicks").textContent = state.picksGrantedTotal;
		renderXpBar();
	}""",
"""	function renderHeader(run) {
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
	}""", "renderheader")

# renderHeader call site
rep("""		renderSettle();
	}
	function renderSettle() {
		hideAll();
		renderHeader(state.run, calcRunXp(state.run), state.granted);""",
"""		renderSettle();
	}
	function renderSettle() {
		hideAll();
		renderHeader(state.run);""", "renderheader-call")

# 4. renderXpBar: fill only
rep("""	function renderXpBar() {
		var n = state.picksGrantedTotal + 1;
		var last = cumT(n - 1), next = cumT(n);
		var into = state.careerXP - last;
		var frac = Math.max(0, Math.min(1, into / (next - last)));
		el("xpFill").style.width = (frac * 100).toFixed(1) + "%";
		el("xpLabel").textContent = "总经验 " + Math.round(state.careerXP * 100) / 100
			+ " · 下一包还差 " + Math.max(0, Math.ceil((next - state.careerXP) * 100) / 100) + " XP";
		renderNextUnlock();
	}
	// Fixed-unlock anticipation (ladder 6.1): a persistent "next rung" hint under the XP
	// bar. The crossing moment itself is the unlock tile's ceremony; the full ladder
	// table belongs to the 图鉴 progression view, not this page.
	function nextRung() {
		var next = null;
		for (var g in LADDER) { if (Number(g) > state.games && (next === null || Number(g) < next)) next = Number(g); }
		return next;
	}
	function renderNextUnlock() {
		var n = nextRung(), e = el("nextUnlock");
		if (!e) return;
		if (n === null) { e.innerHTML = "固定解锁阶梯已走完 · 卡组上限 14"; return; }
		e.innerHTML = "下一固定解锁 · 再 <b>" + (n - state.games) + "</b> 局 → <b>G" + n + "</b> " + LADDER[n];
	}""",
"""	function renderXpBar() {
		var n = state.picksGrantedTotal + 1;
		var last = cumT(n - 1), next = cumT(n);
		var into = state.careerXP - last;
		var frac = Math.max(0, Math.min(1, into / (next - last)));
		el("xpFill").style.width = (frac * 100).toFixed(1) + "%";
	}""", "xplabel")

# 5. renderIdle: chips + hint line gone
rep("""	function renderIdle() {
		hideAll();
		el("idleBox").style.display = "flex";
		el("banner").className = "banner idle";
		el("banner").textContent = "商店 · 循环空闲";
		el("chipG").textContent = "G" + state.games;
		el("chipRun").textContent = "-";
		el("chipXp").textContent = "-";
		el("chipPool").textContent = collectionCount() + "/" + TOTAL_POOL;
		el("chipPicks").textContent = state.picksGrantedTotal;
		renderXpBar();""",
"""	function renderIdle() {
		hideAll();
		el("idleBox").style.display = "flex";
		el("banner").className = "banner idle";
		el("banner").textContent = "商店 · 循环空闲";
		renderXpBar();""", "renderidle")

# 6. pick line: counter only
rep("""		el("pickLine").innerHTML = "拾取 <b>" + (state.pickIdx + 1) + " / " + state.granted + "</b>";""",
"""		el("pickLine").innerHTML = "<b>" + (state.pickIdx + 1) + " / " + state.granted + "</b>";""", "pickline")

open(p, "wb").write(data.replace("\n", "\r\n").encode("utf-8"))
print("declutter applied")
