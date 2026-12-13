import re

p = "docs/demo/PackOfferDemo.html"
data = open(p, "rb").read().decode("utf-8").replace("\r\n", "\n")

def rep(old, new, tag):
	global data
	assert old in data, "anchor not found: " + tag
	data = data.replace(old, new)

# 1. pick line: counter only
rep("""		el("pickLine").innerHTML = "拾取 <b>" + (state.pickIdx + 1) + " / " + state.granted + "</b> — 从本行选择 1 份"
			+ "<span class='dots'>" + pickDots() + "</span>"
			+ (params.unlockTile && LADDER[state.games] && state.pickIdx === 0 && !state.tileShown ? " · <span class='tilehint'>本局跨过里程碑 → 首拾取带解锁牌</span>" : "");""",
"""		el("pickLine").innerHTML = "拾取 <b>" + (state.pickIdx + 1) + " / " + state.granted + "</b>";""", "pickline")

# pickDots now dead
rep("""	function pickDots() {
		var s = "";
		for (var i = 0; i < state.granted; i++) s += "<span class='" + (i < state.pickIdx ? "on" : "") + "'>●</span>";
		return s;
	}
""", "", "pickdots")

# 2. run chip: drop the parenthetical
rep("""		el("chipRun").textContent = run ? run.wins + " 胜 " + run.losses + " 负 (" + run.battles + " 战 · 目标 " + run.target + ")" : "-";""",
"""		el("chipRun").textContent = run ? run.wins + " 胜 " + run.losses + " 负" : "-";""", "chiprun")

# 3. xp label: drop the threshold numbers
rep("""		el("xpLabel").textContent = "总经验 " + Math.round(state.careerXP * 100) / 100
			+ " · 下一包还差 " + Math.max(0, Math.ceil((next - state.careerXP) * 100) / 100) + " XP"
			+ " · 门槛 " + last + " → " + next;""",
"""		el("xpLabel").textContent = "总经验 " + Math.round(state.careerXP * 100) / 100
			+ " · 下一包还差 " + Math.max(0, Math.ceil((next - state.careerXP) * 100) / 100) + " XP";""", "xplabel")

# 4. panel: fit-content + centered offers + centered pick line
rep("""	.settle-panel {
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

	.offer-row { display: flex; gap: 34px; align-items: flex-start; min-height: 300px; }""",
"""	.settle-panel {
		background: var(--panel);
		border-radius: 10px;
		padding: 14px 26px 22px;
		margin: 16px auto 0;
		width: fit-content;
		display: none;
	}
	.pick-line { font-size: 13px; color: var(--chip-text); margin: 0 0 12px; display: none; text-align: center; }
	.pick-line b { color: var(--white); }

	.offer-row { display: flex; gap: 34px; justify-content: center; align-items: flex-start; min-height: 300px; }""", "panelcss")

# 5. meta wrap: label spacer so 选择 aligns with 开启
rep("""			wrap.appendChild(mc);
			var btn = document.createElement("button");""",
"""			wrap.appendChild(mc);
			var lbl = document.createElement("div");
			lbl.className = "pack-label";
			lbl.innerHTML = "&nbsp;"; // aligns the 选择 button with the packs' 开启 row
			wrap.appendChild(lbl);
			var btn = document.createElement("button");""", "metalabel")

open(p, "wb").write(data.replace("\n", "\r\n").encode("utf-8"))
print("demo tweaks applied")
