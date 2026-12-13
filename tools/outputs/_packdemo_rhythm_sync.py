import re

p = "docs/demo/PackOfferDemo.html"
data = open(p, "rb").read().decode("utf-8").replace("\r\n", "\n")

def rep(old, new, tag):
	global data
	assert old in data, "anchor not found: " + tag
	data = data.replace(old, new)

# ---- params: settled slope 0.5, escalation knob, endless knobs removed
rep("""	var params = {
		q: 0.13, pBase: 0.75, lossXp: 0.25, slope: 0.25, endlessMult: 1.5,
		K: 3, metaChance: 10, winrate: 0.6,
		flyDur: 420, stagger: 70, confirmStagger: 60, spreadGap: 108, enlarge: 1.2,
		goldName: true, unlockTile: true, savedDeck: false, endless: false
	};""",
"""	var params = {
		q: 0.13, pBase: 0.75, lossXp: 0.25, slope: 0.5,
		esc: 10, K: 3, metaChance: 10, winrate: 0.65,
		flyDur: 420, stagger: 70, confirmStagger: 60, spreadGap: 108, enlarge: 1.2,
		goldName: true, unlockTile: true, savedDeck: false
	};""", "params")

# ---- constants: run-shape ladder replaces winCon/hearts
rep("""	var WIN_CON = 6, HEARTS = 3, TOTAL_POOL = 113, DEFAULT_OPEN = 32;""",
"""	var TOTAL_POOL = 113, DEFAULT_OPEN = 32;

	// Run shape (economy doc 6.3, 12-08 rhythm pass): a FIXED battle count, no hearts,
	// no early stop. The tier rides the G4/G8 slot milestones. Target = graded-XP
	// boundary + escalation start; it does not set run length or pass/fail the run.
	function runShape(g) {
		if (g <= 3) return { battles: 4, target: 2 };
		if (g <= 7) return { battles: 7, target: 4 };
		return { battles: 10, target: 6 };
	}""", "runshape")

# ---- xp calc: graded performance XP, upgrade multiplies WIN xp only (economy demo parity)
rep("""	function xpMult() { return 1 + 0.10 * state.metaXpTier; }
	function calcRunXp(run) {
		var wins = Math.min(run.wins, WIN_CON);
		var endlessWins = Math.max(0, run.wins - WIN_CON);
		return (wins + endlessWins * params.endlessMult + run.losses * params.lossXp) * xpMult();
	}""",
"""	function xpMult() { return 1 + 0.5 * state.metaXpBought; }
	function gradeOf(run) {
		return run.wins >= run.target + 2 ? 2 : (run.wins >= run.target ? 1 : 0.5);
	}
	function calcRunXp(run) {
		// upgrade multiplies WIN xp only; the performance grade multiplies the run total
		return (run.wins * xpMult() + run.losses * params.lossXp) * gradeOf(run);
	}""", "xpcalc")

# ---- run sim: fixed battle count + escalation; endless helpers removed
rep("""	// -------------------------------------------------------- run sim
	function simRun() {
		var wins = 0, losses = 0;
		while (wins < WIN_CON && losses < HEARTS) {
			if (Math.random() < params.winrate) wins++; else losses++;
		}
		return { wins: wins, losses: losses, victory: wins >= WIN_CON, endless: false };
	}
	function endlessExtend(run) {
		// Declared direction (economy doc 6.3): stronger opponents past the 6th win.
		// Demo shorthand: one press plays the extension to 3 hearts at a decaying winrate
		// (-6 points per endless combat, floor 20%); the real design stops voluntarily
		// after every combat ([结束并开包]) - phasing is open (16.11).
		var wins = run.wins, losses = run.losses, wr = params.winrate - 0.06;
		while (losses < HEARTS) {
			if (Math.random() < Math.max(0.2, wr)) { wins++; wr -= 0.06; } else losses++;
		}
		return { wins: wins, losses: losses, victory: false, endless: true };
	}""",
"""	// -------------------------------------------------------- run sim
	// Fixed battle ladder (6.3): play all `battles`; once the target win lands, the
	// opponent ramps -esc points/battle (floor 20%) for the remainder. Economy-demo
	// parity: the first battle at/after the target does not degrade, degradation
	// starts with the one after it.
	function simRun(games) {
		var sh = runShape(games);
		var wins = 0, losses = 0, cur = params.winrate, tail = 0;
		for (var c = 0; c < sh.battles; c++) {
			if (Math.random() < cur) wins++; else losses++;
			if (wins >= sh.target) { tail++; if (tail > 1) cur = Math.max(0.2, cur - params.esc / 100); }
		}
		return { wins: wins, losses: losses, target: sh.target, battles: sh.battles };
	}""", "simrun")

# ---- freshState: xp upgrade accounting
rep("""			metaDirected: 0,   // global +0.125 purchases
			metaXpTier: 0,""",
"""			metaDirected: 0,   // global +0.125 purchases
			metaXpBought: 0,   // XP upgrade: two milestone purchases (runs 10/16), +50% each
			xpOffered: {},     // milestone -> true (each purchase offered once)""", "freshstate")

# ---- meta effects: cadence slots offer the directed upgrade only; XP gain is milestone-driven
rep("""	function rollMetaEffect() {
		return Math.random() < 0.5
			? { id: "dir", name: "定向增强", desc: "全部 offer 的定向概率 +0.125 (上限 1.0)" }
			: { id: "xp", name: "经验增益", desc: "每局获得的经验 +10% (可叠)" };
	}""",
"""	function rollMetaEffect() {
		// random-cadence slot: the directed upgrade only (cadence still an open knob);
		// the XP gain upgrade is a MILESTONE purchase (runs 10/16, 6.2 SETTLED)
		return { id: "dir", name: "定向增强", desc: "全部 offer 的定向概率 +0.125 (上限 1.0)" };
	}
	function xpUpgradeEffect() {
		return { id: "xp", name: "经验增益", desc: "每局胜场经验 +50% (1 → 1.5 → 2)" };
	}""", "metaeffect")

rep("""	function applyMeta(effect) {
		if (effect.id === "dir") state.metaDirected++;
		else state.metaXpTier++;
	}""",
"""	function applyMeta(effect) {
		if (effect.id === "dir") state.metaDirected++;
		else state.metaXpBought++;
	}""", "applymeta")

# ---- settle flow: drop the endless choice branch
rep("""	function simulateRunClick() {
		if (state.run || state.busy) return;
		var run = simRun();
		if (params.endless && run.victory) {
			// Endless choice first: the run has NOT concluded until 结束并开包.
			state.pendingRun = run;
			hideAll();
			el("banner").className = "banner win";
			el("banner").textContent = "达成 " + WIN_CON + " 胜";
			el("chipRun").textContent = run.wins + " 胜 " + run.losses + " 负";
			el("choiceRow").style.display = "flex";
			renderXpBar();
			return;
		}
		settleRun(run);
	}
	function onContinueClick() {
		var run = endlessExtend(state.pendingRun);
		state.pendingRun = null;
		settleRun(run);
	}
	function onStopClick() {
		var run = state.pendingRun;
		state.pendingRun = null;
		settleRun(run);
	}""",
"""	function simulateRunClick() {
		if (state.run || state.busy) return;
		settleRun(simRun(state.games));
	}""", "simclick")

# ---- header: grade line replaces victory/defeat banners
rep("""	function renderHeader(run, xp, granted) {
		var b = el("banner");
		b.className = "banner";
		if (!run) { b.textContent = "商店 · 循环空闲"; b.classList.add("idle"); }
		else if (unownedCount() === 0) { b.textContent = "毕业 · 全收集纪念"; b.classList.add("grad"); }
		else if (run.victory) { b.textContent = "达成 " + WIN_CON + " 胜"; b.classList.add("win"); }
		else { b.textContent = run.endless ? "心数归零 (无尽 " + run.wins + " 胜)" : "心数归零"; b.classList.add("lost"); }
		el("chipG").textContent = "G" + state.games;
		el("chipRun").textContent = run ? run.wins + " 胜 " + run.losses + " 负" : "-";
		el("chipXp").textContent = run ? "+" + xp + " XP" : "-";""",
"""	function renderHeader(run, xp, granted) {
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
		el("chipRun").textContent = run ? run.wins + " 胜 " + run.losses + " 负 (" + run.battles + " 战 · 目标 " + run.target + ")" : "-";
		el("chipXp").textContent = run ? "+" + xp + " XP" : "-";""", "renderheader")

# ---- renderHeader call site passes grade info (calcRunXp already graded)
# ---- idle hint: run shape of the next run
rep("""		var nextG = state.games + 1;
		var hints = [];
		hints.push("下一局 (G" + nextG + "): 定向包 p=" + directedP().toFixed(3) + (goldLive() ? " · 金包 q=" + params.q : (state.games < 2 ? " · 金包 G2 上线" : "")));
		if (LADDER[nextG]) hints.push("跨过里程碑 → 首拾取带解锁牌");
		el("simHint").textContent = hints.join(" · ");""",
"""		var nextG = state.games + 1;
		var sh = runShape(nextG);
		var hints = [];
		hints.push("下一局 (G" + nextG + "): " + sh.battles + " 战 · 目标 " + sh.target + " 胜");
		hints.push("定向包 p=" + directedP().toFixed(3) + (goldLive() ? " · 金包 q=" + params.q : (state.games < 2 ? " · 金包 G2 上线" : "")));
		if (state.games < 10 && state.games + 1 <= 10) hints.push("经验增益购: G10/G16 里程碑");
		if (LADDER[nextG]) hints.push("跨过里程碑 → 首拾取带解锁牌");
		el("simHint").textContent = hints.join(" · ");""", "idlehint")

# ---- offer row: force-spawn the XP-upgrade purchase at its milestone settles
rep("""	function serveRow() {
		el("settlePanel").style.display = "block";
		state.row = rollRow();""",
"""	function serveRow() {
		el("settlePanel").style.display = "block";
		state.row = rollRow();
		// XP-upgrade milestone purchase (6.2 SETTLED): offered once at the run-10 and
		// run-16 settles; taking it costs the pick (no cards) and +50% win XP forever.
		var m = state.games;
		if ((m === 10 || m === 16) && !state.xpOffered[m] && state.metaXpBought < (m === 10 ? 1 : 2)) {
			state.xpOffered[m] = true;
			state.row.unshift({ t: "meta", effect: xpUpgradeEffect() });
		}""", "servrow")

# ---- graduation chips: rename tier label
rep("\"定向升级 <b>\" + state.metaDirected + \"</b> / 经验升级 <b>\" + state.metaXpTier + \"</b>\"",
"\"定向升级 <b>\" + state.metaDirected + \"</b> / 经验增益购 <b>\" + state.metaXpBought + \"/2</b>\"", "gradchips")

# ---- fast-forward: simRun signature
rep("""		while (state.games < targetG && unownedCount() > 0 && guard++ < 80) {
			var run = simRun();""",
"""		while (state.games < targetG && unownedCount() > 0 && guard++ < 80) {
			var run = simRun(state.games);""", "ff")

# ---- event bindings: endless buttons gone
rep("""	el("simBtn").addEventListener("click", simulateRunClick);
	el("btnContinue").addEventListener("click", onContinueClick);
	el("btnStop").addEventListener("click", onStopClick);""",
"""	el("simBtn").addEventListener("click", simulateRunClick);""", "events")

# ---- ladder tile texts: battle tiers ride G4/G8
rep('		4: "第 3 卡组卡位 + 卡组上限 11",', '		4: "第 3 卡组卡位 + 卡组上限 11 · 每局 7 战",', "tile4")
rep('		8: "第 4 卡组卡位 + 敌方卡组卡包上线",', '		8: "第 4 卡组卡位 + 敌方卡组卡包上线 · 每局 10 战",', "tile8")

# ---- ladderText
rep("""	var t = "里程碑 (6.1): G1 定向包上线 · G2 金包上线(待拍板) · G4 第3卡组位+上限11 · G6 上限12 · G8 第4卡组位+敌方卡组包";
		t += params.savedDeck ? " (已开: 示例卡组 " + state.savedDeckIds.length + " 张)" : "";
		t += " · G10 上限13 · G20 上限14 · ~G28 毕业";
		return t;""",
"""	var t = "里程碑 (6.1): G1 定向包上线 · G2 金包上线(待拍板) · G4 第3卡组位+上限11+每局7战 · G6 上限12 · G8 第4卡组位+敌方卡组包+每局10战";
		t += params.savedDeck ? " (已开: 示例卡组 " + state.savedDeckIds.length + " 张)" : "";
		t += " · G10 上限13 · G20 上限14";
		return t;""", "laddertext")

# ---- spec export: xp/shape lines
rep("""			"xp: win=1 loss=" + params.lossXp.toFixed(2) + " slope=" + params.slope.toFixed(2) + " endless x" + params.endlessMult
			+ " need(n)=1+floor(slope·(n-1)) picks=all thresholds crossed (no cap, no carry)\\n" +""",
"""			"run: FIXED battles 4/7/10 target 2/4/6 (rides G4/G8); escalation -" + params.esc + "pt/battle after target (floor 20%)\\n" +
			"xp: win=1(xpMult) loss=" + params.lossXp.toFixed(2) + " slope=" + params.slope.toFixed(2)
			+ " GRADED overflow>=t+2 x2 / on-target x1 / below x0.5; xpup=2 purchases (G10/G16, +50% each, costs the pick)\\n" +
			"need(n)=1+floor(slope·(n-1)) picks=all thresholds crossed (no cap, no carry)\\n" +""", "specxp")

# ---- boot: canonical first run under the new shape (3胜1负 of 4战/目标2 = on-target, 2 picks)
rep("""	// Open directly ON a settled first run-end so the reviewer sees the pack offers
	// immediately (canonical 6-win run = 5 picks). The idle shop view is one
	// 重置账号 click away.
	settleRun({ wins: 6, losses: 2, victory: true, endless: false });""",
"""	// Open directly ON a settled first run-end so the reviewer sees the pack offers
	// immediately. Canonical first run under the 12-08 shape: 3胜1负 of 4战 (target 2)
	// = on-target x1 -> 3.25 XP -> 2 picks (doc: first-run picks 2.1). The idle shop
	// view is one 重置账号 click away.
	settleRun({ wins: 3, losses: 1, target: 2, battles: 4 });""", "boot")

# ---- HTML: choice row removed; endless toggle removed; slider defaults/badges
rep("""		<div class="choice-row" id="choiceRow">
			<button class="sim-btn" id="btnContinue">继续本轮 (无尽)</button>
			<button class="sim-btn" id="btnStop">结束并开包</button>
		</div>
""", "", "choicerow-html")

rep("""		<label>loss_xp 每败经验<span class="badge">待拍板</span><span class="val" id="vLx"></span><input type="range" id="pLx" min="0" max="100" value="25"></label>
		<label>slope 门槛斜率 need(n)=1+floor(slope·(n-1))<span class="badge">待拍板</span><span class="val" id="vSl"></span><input type="range" id="pSl" min="0" max="50" value="25"></label>""",
"""		<label>loss_xp 每败经验 (SETTLED 12-08)<span class="val" id="vLx"></span><input type="range" id="pLx" min="0" max="100" value="25"></label>
		<label>slope 门槛斜率 (SETTLED 0.5) need(n)=1+floor(slope·(n-1))<span class="val" id="vSl"></span><input type="range" id="pSl" min="10" max="80" value="50"></label>""", "sliders-xp")

rep("""		<label>战斗胜率 (局模拟)<span class="val" id="vWr"></span><input type="range" id="pWr" min="30" max="90" value="60"></label>""",
"""		<label>战斗胜率 (局模拟; 基准 65%)<span class="val" id="vWr"></span><input type="range" id="pWr" min="30" max="90" value="65"></label>
		<label>esc 达标后对手增强 pt/场 (下限 20%)<span class="val" id="vEsc"></span><input type="range" id="pEsc" min="5" max="20" value="10"></label>""", "slider-wr-esc")

rep("""		<label class="checks">里程碑解锁牌<span class="badge">待拍板</span><input type="checkbox" id="cTile" checked></label>""",
"""		<label class="checks">里程碑解锁牌 (12-06 确认, 含 G1)<input type="checkbox" id="cTile" checked></label>""", "tile-badge")

rep("""		<label class="checks">无尽模式 (声明方向, phasing open)<span class="badge">待拍板</span><input type="checkbox" id="cEndless"></label>
""", "", "endless-html")

rep("""	el("cEndless").addEventListener("change", function () { params.endless = el("cEndless").checked; });
""", "", "endless-js")

rep("""		["pSl", "vSl", function (v) { params.slope = v / 100; return params.slope.toFixed(2); }],""",
"""		["pSl", "vSl", function (v) { params.slope = v / 100; return params.slope.toFixed(2); }],
		["pEsc", "vEsc", function (v) { params.esc = v; return "-" + v + "pt"; }],""", "slider-bind")

# ---- slider binding: pSl slider array already bound; check the K/meta/wr lines remain
# ---- metaChance label wording (cadence now = directed-upgrade card only)
rep("""		<label>metaChance 升级卡占位概率<span class="badge">待拍板</span><span class="val" id="vMc"></span><input type="range" id="pMc" min="0" max="33" value="10"></label>""",
"""		<label>metaChance 定向增强卡占位概率<span class="badge">待拍板</span><span class="val" id="vMc"></span><input type="range" id="pMc" min="0" max="33" value="10"></label>""", "metabadge")

# ---- header comment: revision note
rep("""     face-up card, the reveal is spread-and-flip (no squash ritual, no tray), there is no
     standing pack / lane picker / tier strips / [开始下一局] - the LAST [确认] is the exit
     (push down 2 pages, ResetRun at travel start). Card data embedded from""",
"""     face-up card, the reveal is spread-and-flip (no squash ritual, no tray), there is no
     standing pack / lane picker / tier strips / [开始下一局] - the LAST [确认] is the exit
     (push down 2 pages, ResetRun at travel start). SYNCED 2026-12-08 to the rhythm pass
     (economy doc 6.2/6.3 SETTLED): the run is a FIXED battle count (4/7/10 battles, win
     targets 2/4/6, no hearts, no early stop), escalation -10pt/battle after the target,
     XP graded by performance (overflow >= target+2 x2 / on-target x1 / below x0.5),
     XP curve slope 0.5, XP upgrade = two milestone purchases (G10/G16, +50% each, costs
     the pick); the endless [继续] phasing is retired with 6.3's supersession.
     Card data embedded from""", "hdrnote")

# ---- bottom static note paragraph
rep("""	<p class="note">卡池: 113 张全库, 32 Common 全默认开, 拉取池 81 (56U+25R), 卡包永不含 Common。定向 10 种 = 4 家族(复活苏醒23/信徒放逐14/诅咒19/埋葬18) + 5 机制(遗言7/强化8/强化反应4/多次攻击5/被动17) + 升级件11; 纯混合杂余 3 张。包规则(§4): 1 定向位 + (容量-1) 全局混合位, 包内与同局末各拾取间不重复(开包时对当时未持有集合投点)。里程碑: G1 定向包上线 / G2 金包上线(待拍板) / G4 第3卡组位+上限11 / G6 上限12 / G8 第4卡组位+敌方卡组包 / G10 上限13 / G20 上限14 / ~G28 毕业。</p>""",
"""	<p class="note">局形状 (6.3, 12-08 SETTLED): 固定战数阶梯 4/7/10 战 · 胜目标 2/4/6 (随 G4/G8 档位抬升), 无心数无早停; 达标后对手每场 -10pt (下限 20%) = 无尽拉前, XP 不再 ×1.5。表现分档 (6.2): 溢出(≥目标+2) ×2 / 达标 ×1 / 未达 ×0.5。XP 曲线 (SETTLED): slope 0.5, 门槛 1/2/4/6/9/12/16/20/25..., 31 领取槽 = 29 包 + 2 次经验增益购 (G10/G16 里程碑, 各 +50%, 各占 1 拾取)。定档数字: 55/65/75% 战斗胜率毕业 31/24/19 局 (65%: p10 21-p90 27), 首局 2.1 包, 19% 局终无包。卡池: 113 张全库, 32 Common 全默认开, 拉取池 81 (56U+25R), 卡包永不含 Common。定向 10 种 = 4 家族(复活苏醒23/信徒放逐14/诅咒19/埋葬18) + 5 机制(遗言7/强化8/强化反应4/多次攻击5/被动17) + 升级件11; 纯混合杂余 3 张。包规则(§4): 1 定向位 + (容量-1) 全局混合位, 包内与同局末各拾取间不重复(开包时对当时未持有集合投点)。里程碑: G1 定向包上线 / G2 金包上线(待拍板) / G4 第3卡组位+上限11+每局7战 / G6 上限12 / G8 第4卡组位+敌方卡组包+每局10战 / G10 上限13 / G20 上限14。</p>""", "staticnote")

open(p, "wb").write(data.replace("\n", "\r\n").encode("utf-8"))
print("rhythm sync applied, bytes:", len(data))
