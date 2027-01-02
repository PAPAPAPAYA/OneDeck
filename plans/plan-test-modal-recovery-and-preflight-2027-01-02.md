# Plan: Scene Modal Recovery and Preflight Guard Fixes

> Status: implemented
> Evidence: node --test tools/dsh-preflight-guard/tests/preflight.test.js 27/27 pass; close_unity_save_modal.py --selftest and --dry-run exit 0; plan/tool index --check exit 0 (2027-01-02)
> Note: Merged 2027-01-02 into preflight rules/tests/docs, tools/scripts/close_unity_save_modal.py, and AGENTS.md named-scene test guidance; sections 1-5 retain the original diagnosis and review record.

## 1. 背景、审计结论与 CUA 判断

### 1.1 先分清两个独立机制

- **preflight guard（`tools/dsh-preflight-guard`）**：DSH 进程内的工具前置守卫，入口 `index.js:33` 通过 `ctx.tools.guard(...)` 拦截工具调用，返回字符串即拦截、返回 `undefined` 即放行。规则实现集中在 `lib/rules.js`，与 Unity 编辑器主线程通信无关。
- **claim broker（`tools/dsh-claim-broker`）**：负责文件与 Unity Editor 槽位认领（`claim_acquire` 等）以及配套守卫。两者不是同一个东西，本方案**不改 claim broker**。

### 1.2 审计结论：预防有效，缺口在「绕过路径 + 弹窗后的错误恢复顺序」

- `unity.save-scenes-before-tests` 于提交 `2f8a2b06`（2026-12-29 08:29，`feat(tools): add session-handoff bundle with guards and expand preflight rules`）首次引入。
- 规则安装前（2026-10-17 至 10-22）曾发生 **9 起**明确的场景保存弹窗卡死：每起在 `get_test_job` 上空转等待 **7～56 轮**（每次超时约 8 分钟），累计 **> 2.9 小时**纯空转和约 **1.2M** 未缓存输入及大量缓存重付。
- 规则覆盖后的 23 个真实跑过 EditMode `run_tests` 的会话中，20 个顺利完成、**0 起场景弹窗卡死**。（例外：2026-12-31 的 `session-154f999f...` 出现 20 次 `run_tests` 尝试与 4 次 `clear_stuck: true`；2027-01-01 的 `session-21e22118...` 出现 4 次 480 秒 `get_test_job` 等待。另：11 月 2 日卡循环属于无限循环而非场景弹窗，不在本方案范围。）
- **结论：常规跑测试不需要打开 CUA（`cua_run_code` / 截图点鼠标）**。理由：
	1. 前置规则已把「主动忘存场景导致弹窗」的概率压到接近 0；
	2. 一旦弹窗真的打开，Unity **主线程被原生模态消息循环阻塞**，MCP 的 `execute_code`、`SaveOpenScenes()`、`run_tests`、甚至 `clear_stuck: true`（走 Test Runner / 编辑器主线程调度）全都排在主线程队列里执行不到；
	3. CUA 模拟点击会抢鼠标、改前台焦点，且面对 `Save / Don't Save / Cancel` 有误点 `Don't Save` 丢场景修改的风险；
	4. 原生模态对话框虽然阻塞 Unity 主更新循环，但它自己仍在跑 **Win32 模态消息泵**，因此用外部 Python `ctypes` 跨进程发 `BM_CLICK` 点 `Cancel` **立刻就能被对话框处理**——不需要 CUA、不抢鼠标、不切焦点、可写 `--selftest` 和 `--dry-run` 做确定性验证。

### 1.3 仍需小修的 4 个具体缺陷（行号均已在当前 HEAD 核对）

1. **`clear_stuck: true` 被场景保存规则自锁，且提示文案自相矛盾**
	- `lib/rules.js:662-687` `checkUnityTestPreconditions` 没有豁免 `args.clear_stuck === true`：只要 `savedScenes === false`（例如每次普通 `run_tests` 之后）或 `dirtyCs === true`，`clear_stuck: true` 本身就会被 `unity.save-scenes-before-tests` / `unity.refresh-before-tests` 拦下。
	- 但 `lib/rules.js:680` 的 `reason` 却写着 `unrecoverable except clear_stuck: true` —— 告诉 Agent 用它唯一被禁掉的办法去救。
	- 更深一层：`clear_stuck` 无法关闭已经打开的弹窗，它只能在**弹窗关闭之后**清理孤儿 job 记录。原文案完全没提「先关弹窗」。
2. **状态更新发生在执行前（pre-execution），会把「没执行成功的保存」记成已保存**
	- `index.js:33` 使用 `ctx.tools.guard`，在工具真正执行前运行；`lib/rules.js:715-725` `evaluateCall` 在 `!hit`（未被拦截）时立即调用 `applySuccess`（`lib/rules.js:641-658`），看不到工具实际返回值。
	- 因此 `lib/rules.js:644` 的 `manage_scene({action:"save"})` 和 `lib/rules.js:646` 的 `execute_code` 只要代码字符串含 `SaveOpenScenes(` / `SaveScene(`，就会立刻置 `st.savedScenes = true` —— 即便保存本身弹出 Untitled Save-As 框卡死或抛异常，下一次 `run_tests` 仍会被放行去撞弹窗。
	- `lib/rules.js:650-653` 还会在任何放行的 `run_tests` 上置 `st.savedScenes = false`（包括 `clear_stuck: true`），使 `clear_stuck` 带有不应有的状态副作用。
3. **`SaveOpenScenes()` / `manage_scene({action:"save"})` 遇到 Untitled 场景会弹「另存为(Save As)」文件框**
	- 对 `scene.path == ""` 的未命名场景，保存必然弹文件路径选择框；点 Cancel 取消后场景仍然是 Untitled + dirty，再调 `SaveOpenScenes()` 会**反复弹窗**形成死循环。
	- 测试运行本身也常弄脏 `GameScene.unity`（`docs/CommitPolicy.md` 明确规定 `GameScene.unity` drift 永不入库）。
4. **恢复顺序在 4 处文档/提示里写错或写漏**
	- `tools/dsh-preflight-guard/lib/rules.js:672`（`dirtyCs` 提示里的 Step 0）与 `:680-683`：直接推 `manage_scene action=save` / `SaveOpenScenes()`，未提 Untitled 风险，且 `:680` 错误声称 `unrecoverable except clear_stuck: true`。
	- `AGENTS.md:22` 与 `AGENTS.md:257`：两处重复要求 `SaveOpenScenes()`，257 行还写 `(modal blocks tests; hung job → clear_stuck: true, never click modal)`。
	- `docs/Testing_Realism_Guide.md:74-76`：只写 `use clear_stuck: true if a job is orphaned`，没有区分「主线程空闲的孤儿 job」与「主线程被弹窗卡死」。
	- `tools/dsh-preflight-guard/docs/DETAIL.md:31`：未写 `clear_stuck` 豁免/状态中性规则、未写 Untitled Save-As 陷阱与正确恢复顺序。

---

## 2. 目标、非目标与并发边界

### 2.1 目标

形成闭环：
**预防 Untitled/脏场景弹窗 → 万一弹窗后用非 CUA、非破坏性的 Win32 脚本点 `Cancel` 关窗 → 用豁免且状态中性的 `clear_stuck: true` 清孤儿 job → 用安全 C# 片段保存有路径的场景 → 正常 `run_tests`**。

### 2.2 非目标（明确不做）

- **不开 CUA**：不启用 `cua_run_code`，不调用截图/OCR/模拟鼠标移动，不调用 `SetForegroundWindow` 或 `SetCursorPos`。
- 不修改 `tools/dsh-claim-broker/**`（claim broker 保持不变）。
- 不修改 `Packages/` 或 Unity `Library/PackageCache` 下的 MCPForUnity / Test Framework 源码，不写 Unity C# 改动（**无需 `refresh_unity`、无需跑 Unity `run_tests`**；本方案全部是 Node.js 守卫与 Python/文档改动，跑 EditMode 测试不是验收要求，反而是在给仓库增加弹窗暴露面）。
- 不改 `sessionId` 缺失时的 fail-open 契约（`rules.js:663` 及现有测试 `preflight.test.js:392-393` 固定）。
- 不改 `unity.refresh-before-tests` 的 `dirtyCs` 判定和文件监听逻辑，不改 `ctx.tools.guard` 的 pre-execution 架构（保留现有轻量结构，只把 `applySuccess` 的文档说明写清楚，并修掉 `clear_stuck` 的状态副作用）。
- 永不点击 `Don't Save` / `不保存`，永不用 `taskkill` / `Stop-Process` 杀 Unity 来处理弹窗。
- 绝不把 `GameScene.unity`、`.agent_workspace/`、`CombatLogs/` 或他人 WIP 混入提交。

### 2.3 施工切分建议（供主会话合并参考）

本方案涉及 **7 个手写文件 + 2 个自动生成索引文件**，彼此之间是同一个小闭环（守卫规则里的 `reason` 字符串直接引用新 Python 脚本路径，测试断言也引用该脚本名），**强烈建议作为一个独立 work session 一次性施工**，不要按文件拆成多个并行会话（否则测试断言 `reason` 含 `close_unity_save_modal.py` 会与脚本落地产生无意义的先后依赖）。

推荐传给 `start_work_session` 的 `writable_paths`：

- `plans/plan-test-modal-recovery-and-preflight-2027-01-02.md`（施工后把 `> Status:` 改为 `implemented` 并补 `> Evidence:`）
- `tools/scripts/close_unity_save_modal.py`（新建）
- `tools/dsh-preflight-guard/lib/rules.js`
- `tools/dsh-preflight-guard/tests/preflight.test.js`
- `tools/dsh-preflight-guard/docs/DETAIL.md`
- `docs/Testing_Realism_Guide.md`
- `AGENTS.md`
- `docs/PlanIndex.md`（只由脚本生成；若共享工作区有他人未提交索引行，按 `CommitPolicy` 只 stage 自己 hunk）
- `docs/ToolIndex.md`（同上）

施工前主会话/施工会话先 `claim_acquire`（精确文件列表，`task` ≤ 120 字符）。本计划落盘时已核实上述文件在 git 工作区全部干净（`git status --porcelain` 为空）。

---

## 3. 详细改动规格（代码与字符串均已实测）

### 3.1 新建 `tools/scripts/close_unity_save_modal.py`

硬性约束（由 `tools/scripts/build_tool_index.py` 强制，下方参考实现已全部通过其 `parse_header` 与 `_check_python_source` 校验）：

- UTF-8 **无 BOM**、**CRLF** 换行；Python 缩进**全部使用 Tab**（`tokenize.INDENT` 不允许空格）；头部注释字段值纯 ASCII。
- 第 1～2 行固定为（`Evidence` 指向本计划文件，因此本计划路径不能改名）：
	```text
	# Status: active
	# Evidence: plans/plan-test-modal-recovery-and-preflight-2027-01-02.md
	```
- 脚本正文（含注释）**禁止出现**以下字符串字面量：`dated` 紧接 `_output` 的那个单词、`alias_copy(`、`Dated-artifact convention`。
- 代码注释英文、只写 why、不写日期（遵循 `docs/CommentPolicy.md` 与 `build_tool_index.py` 规范）。
- 行为安全契约：
	- 只处理进程镜像名为 `Unity.exe`、可见、标题精确匹配（大小写不敏感、去首尾空格）的窗口；排除带 `WS_THICKFRAME` 的非 `#32770` 主窗口。默认标题只有 `Scene(s) Have Been Modified`，额外标题必须显式传 `--title`。
	- 默认 `--button cancel`：只点文本规范化后属于 `cancel` / `取消` 的按钮，或文本为空且控件 ID 为 `IDCANCEL(2)` 的标准取消按钮。`Don't Save` / `不保存` / `don’t save` 进黑名单永不点击（即使其控件 ID 是 2）。
	- `--button save`：只点规范化文本为 `save` / `保存` 的按钮（兼容 `保存(&S)` 快捷键写法），同样永不点 `Don't Save`。
	- 点击用 `SendMessageW(btnHwnd, BM_CLICK, 0, 0)`：不移动鼠标、不抢前台焦点，且直接投递到模态对话框自己的消息泵。若 5 秒（`--timeout-sec` 可调）内对话框未消失，如实报 `closed: false`，不乱点其它坐标。
	- 正常执行（包括没找到任何弹窗 `matched == 0`）恒返回退出码 `0`，避免 Agent 把「本来就没弹窗」当成失败去重试；只有参数错误退出码 `2`、`--selftest` 断言失败退出码非 0。

**下方完整参考实现已在临时目录实测通过**：`--selftest` 退出码 0、`--dry-run` 在真实桌面退出码 0（输出 `{"matched": 0, "closed": 0, ...}`）、`build_tool_index.py` 的 `parse_header` 与 `_check_python_source` 错误列表均为 `[]`。施工会话可原样落盘（注意保留 CRLF 与 Tab 缩进，用 `write` 写入后再用 `edit` 微调或检查行尾）：

```python
# Status: active
# Evidence: plans/plan-test-modal-recovery-and-preflight-2027-01-02.md
"""Close Unity scene-save modal dialogs without mouse simulation or focus stealing."""

import argparse
import ctypes
import json
import os
import re
import sys
import time
from ctypes import wintypes

BM_CLICK = 0x00F5
GW_OWNER = 4
IDCANCEL = 2
IDOK = 1
PROCESS_QUERY_LIMITED_INFORMATION = 0x1000
WS_THICKFRAME = 0x00040000

DEFAULT_TITLES = ("Scene(s) Have Been Modified",)
SAVE_BUTTON_LABELS = frozenset({"save", "保存"})
CANCEL_BUTTON_LABELS = frozenset({"cancel", "取消"})
DESTRUCTIVE_BUTTON_LABELS = frozenset({"don't save", "dont save", "don’t save", "不保存"})


def normalize_label(text):
	normalized = (text or "").replace("…", "...").strip().lower()
	normalized = re.sub(r"\s*[（(]&?[a-z][）)]\s*$", "", normalized)
	normalized = normalized.replace("&", "").strip()
	if normalized.endswith("..."):
		normalized = normalized[:-3].rstrip()
	return normalized


def choose_button(buttons, action):
	if action not in ("cancel", "save"):
		return None
	for btn in buttons:
		label = normalize_label(btn.get("text", ""))
		if label in DESTRUCTIVE_BUTTON_LABELS:
			continue
		if action == "cancel":
			if label in CANCEL_BUTTON_LABELS:
				return btn
			if btn.get("ctrl_id") == IDCANCEL and not label:
				return btn
		else:
			if label in SAVE_BUTTON_LABELS:
				return btn
			if btn.get("ctrl_id") == IDOK and not label:
				return btn
	return None


def is_target_dialog(win, titles):
	title = (win.get("title") or "").strip().lower()
	if title not in {t.strip().lower() for t in titles}:
		return False
	if not win.get("visible", False):
		return False
	proc = (win.get("process_name") or "").lower()
	if proc != "unity.exe":
		return False
	if (win.get("style", 0) & WS_THICKFRAME) and (win.get("class_name") or "") != "#32770":
		return False
	return True


def run_selftest():
	normalize_label("&Save") == "save"
	assert normalize_label("&Don't Save") == "don't save"
	assert normalize_label("Save...") == "save"
	assert normalize_label("取消") == "取消"

	buttons_en = [
		{"hwnd": 11, "ctrl_id": IDOK, "text": "&Save"},
		{"hwnd": 12, "ctrl_id": 1001, "text": "Don't Save"},
		{"hwnd": 13, "ctrl_id": IDCANCEL, "text": "Cancel"},
	]
	assert choose_button(buttons_en, "cancel")["hwnd"] == 13
	assert choose_button(buttons_en, "save")["hwnd"] == 11

	buttons_zh = [
		{"hwnd": 21, "ctrl_id": IDOK, "text": "保存(&S)"},
		{"hwnd": 22, "ctrl_id": 1001, "text": "不保存(&N)"},
		{"hwnd": 23, "ctrl_id": IDCANCEL, "text": "取消"},
	]
	assert choose_button(buttons_zh, "cancel")["hwnd"] == 23
	assert choose_button(buttons_zh, "save")["hwnd"] == 21
	no_save_zh = buttons_zh[1:]
	assert choose_button(no_save_zh, "save") is None
	assert choose_button(no_save_zh, "cancel")["hwnd"] == 23

	tricky = [
		{"hwnd": 31, "ctrl_id": IDCANCEL, "text": "Don't Save"},
		{"hwnd": 32, "ctrl_id": 1002, "text": "No"},
	]
	assert choose_button(tricky, "cancel") is None
	assert choose_button(tricky, "save") is None

	wins = [
		{"hwnd": 1, "title": "Scene(s) Have Been Modified", "class_name": "#32770", "visible": True, "style": 0x00C00000, "process_name": "Unity.exe"},
		{"hwnd": 2, "title": "Untitled - OneDeck - Scene", "class_name": "UnityContainerWndClass", "visible": True, "style": WS_THICKFRAME, "process_name": "Unity.exe"},
		{"hwnd": 3, "title": "Scene(s) Have Been Modified", "class_name": "#32770", "visible": True, "style": 0, "process_name": "notepad.exe"},
		{"hwnd": 4, "title": "Scene(s) Have Been Modified", "class_name": "#32770", "visible": False, "style": 0, "process_name": "Unity.exe"},
		{"hwnd": 5, "title": "scene(s) have been modified ", "class_name": "#32770", "visible": True, "style": 0, "process_name": "Unity.exe"},
	]
	matched = [w["hwnd"] for w in wins if is_target_dialog(w, DEFAULT_TITLES)]
	assert matched == [1, 5], matched
	state = {"open": True, "clicked": []}
	fake = {
		"list_windows": lambda: wins[:1],
		"list_children": lambda hwnd: buttons_en,
	}
	def click_fake(hwnd):
		state["clicked"].append(hwnd)
		state["open"] = False
	fake["click_button"] = click_fake
	fake["is_window"] = lambda hwnd: state["open"]

	dry = run_close(argparse.Namespace(title=[], button="cancel", dry_run=True, timeout_sec=0.1), fake)
	assert dry["matched"] == 1 and dry["closed"] == 0 and state["clicked"] == []
	live = run_close(argparse.Namespace(title=[], button="cancel", dry_run=False, timeout_sec=0.1), fake)
	assert live["closed"] == 1 and state["clicked"] == [13]
	return 0


def create_win32_api():
	user32 = ctypes.windll.user32
	kernel32 = ctypes.windll.kernel32
	EnumWindowsProc = ctypes.WINFUNCTYPE(ctypes.c_bool, wintypes.HWND, wintypes.LPARAM)

	user32.GetWindowTextLengthW.argtypes = [wintypes.HWND]
	user32.GetWindowTextLengthW.restype = ctypes.c_int
	user32.GetWindowTextW.argtypes = [wintypes.HWND, wintypes.LPWSTR, ctypes.c_int]
	user32.GetWindowTextW.restype = ctypes.c_int
	user32.GetClassNameW.argtypes = [wintypes.HWND, wintypes.LPWSTR, ctypes.c_int]
	user32.GetClassNameW.restype = ctypes.c_int
	user32.GetWindowThreadProcessId.argtypes = [wintypes.HWND, ctypes.POINTER(wintypes.DWORD)]
	user32.GetWindowThreadProcessId.restype = wintypes.DWORD
	user32.IsWindowVisible.argtypes = [wintypes.HWND]
	user32.IsWindowVisible.restype = wintypes.BOOL
	user32.IsWindow.argtypes = [wintypes.HWND]
	user32.IsWindow.restype = wintypes.BOOL
	user32.GetWindowLongW.argtypes = [wintypes.HWND, ctypes.c_int]
	user32.GetWindowLongW.restype = ctypes.c_long
	user32.GetWindow.argtypes = [wintypes.HWND, wintypes.UINT]
	user32.GetWindow.restype = wintypes.HWND
	user32.GetDlgCtrlID.argtypes = [wintypes.HWND]
	user32.GetDlgCtrlID.restype = ctypes.c_int
	user32.SendMessageW.argtypes = [wintypes.HWND, wintypes.UINT, wintypes.WPARAM, wintypes.LPARAM]
	user32.SendMessageW.restype = ctypes.c_ssize_t
	user32.EnumChildWindows.argtypes = [wintypes.HWND, EnumWindowsProc, wintypes.LPARAM]
	user32.EnumChildWindows.restype = wintypes.BOOL
	user32.EnumWindows.argtypes = [EnumWindowsProc, wintypes.LPARAM]
	user32.EnumWindows.restype = wintypes.BOOL
	kernel32.OpenProcess.argtypes = [wintypes.DWORD, wintypes.BOOL, wintypes.DWORD]
	kernel32.OpenProcess.restype = wintypes.HANDLE
	kernel32.CloseHandle.argtypes = [wintypes.HANDLE]
	kernel32.CloseHandle.restype = wintypes.BOOL
	kernel32.QueryFullProcessImageNameW.argtypes = [wintypes.HANDLE, wintypes.DWORD, wintypes.LPWSTR, ctypes.POINTER(wintypes.DWORD)]
	kernel32.QueryFullProcessImageNameW.restype = wintypes.BOOL

	def text_of(hwnd):
		length = user32.GetWindowTextLengthW(hwnd)
		buf = ctypes.create_unicode_buffer(max(512, length + 2))
		user32.GetWindowTextW(hwnd, buf, len(buf))
		return buf.value

	def class_of(hwnd):
		buf = ctypes.create_unicode_buffer(256)
		user32.GetClassNameW(hwnd, buf, len(buf))
		return buf.value

	def process_name_of(hwnd):
		pid = wintypes.DWORD(0)
		user32.GetWindowThreadProcessId(hwnd, ctypes.byref(pid))
		handle = kernel32.OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, False, pid.value)
		if not handle:
			return ""
		try:
			buf = ctypes.create_unicode_buffer(1024)
			size = wintypes.DWORD(len(buf))
			if kernel32.QueryFullProcessImageNameW(handle, 0, buf, ctypes.byref(size)):
				return os.path.basename(buf.value)
			return ""
		finally:
			kernel32.CloseHandle(handle)

	def list_children(hwnd):
		children = []

		def cb(child_hwnd, lparam):
			if class_of(child_hwnd) == "Button":
				children.append({
					"hwnd": int(child_hwnd),
					"ctrl_id": int(user32.GetDlgCtrlID(child_hwnd)),
					"text": text_of(child_hwnd),
				})
			return True

		enum_cb = EnumWindowsProc(cb)
		user32.EnumChildWindows(hwnd, enum_cb, 0)
		return children

	def list_windows():
		result = []

		def cb(hwnd, lparam):
			result.append({
				"hwnd": int(hwnd),
				"title": text_of(hwnd),
				"class_name": class_of(hwnd),
				"visible": bool(user32.IsWindowVisible(hwnd)),
				"style": int(user32.GetWindowLongW(hwnd, -16)),
				"process_name": process_name_of(hwnd),
			})
			return True

		enum_cb = EnumWindowsProc(cb)
		user32.EnumWindows(enum_cb, 0)
		return result

	return {
		"list_windows": list_windows,
		"list_children": list_children,
		"click_button": lambda hwnd: user32.SendMessageW(hwnd, BM_CLICK, 0, 0),
		"is_window": lambda hwnd: bool(user32.IsWindow(hwnd)),
	}


def run_close(args, api):
	titles = list(DEFAULT_TITLES) + list(args.title or [])
	matched_wins = [w for w in api["list_windows"]() if is_target_dialog(w, titles)]
	report = []
	closed_count = 0
	for win in matched_wins:
		buttons = api["list_children"](win["hwnd"])
		picked = choose_button(buttons, args.button)
		entry = {
			"hwnd": win["hwnd"],
			"title": win["title"],
			"class_name": win["class_name"],
			"buttons": [b["text"] for b in buttons],
			"targetButton": picked["text"] if picked else None,
			"clicked": False,
			"closed": False,
		}
		if picked and not args.dry_run:
			entry["clicked"] = True
			api["click_button"](picked["hwnd"])
			deadline = time.monotonic() + max(0.0, float(args.timeout_sec))
			while api["is_window"](win["hwnd"]) and time.monotonic() < deadline:
				time.sleep(0.1)
			entry["closed"] = not api["is_window"](win["hwnd"])
			if entry["closed"]:
				closed_count += 1
		elif picked and args.dry_run:
			entry["closed"] = False
		report.append(entry)
	return {
		"matched": len(matched_wins),
		"closed": closed_count,
		"dryRun": bool(args.dry_run),
		"action": args.button,
		"dialogs": report,
	}


def main(argv=None):
	parser = argparse.ArgumentParser(description="Dismiss Unity scene-save modals safely via Win32 BM_CLICK.")
	parser.add_argument("--dry-run", action="store_true", help="Only list matching dialogs and buttons without clicking.")
	parser.add_argument("--button", choices=["cancel", "save"], default="cancel", help="Button action to click (default: cancel, non-destructive).")
	parser.add_argument("--timeout-sec", type=float, default=5.0, help="Seconds to wait for dialog close after BM_CLICK (default: 5).")
	parser.add_argument("--title", action="append", default=[], help="Extra exact dialog title to match (repeatable).")
	parser.add_argument("--selftest", action="store_true", help="Run offline unit tests and exit.")
	args = parser.parse_args(argv)
	if args.selftest:
		return run_selftest()
	if sys.platform != "win32":
		print(json.dumps({"matched": 0, "closed": 0, "dryRun": bool(args.dry_run), "skipped": "non-windows"}))
		return 0
	api = create_win32_api()
	result = run_close(args, api)
	print(json.dumps(result, ensure_ascii=False))
	return 0


if __name__ == "__main__":
	sys.exit(main())
```

---

### 3.2 修改 `tools/dsh-preflight-guard/lib/rules.js`

保持 Tab 缩进、单引号、无分号的现有风格。只改两处（`AGENTS.md` 其它守卫不动）：

#### (a) `applySuccess` 中 `run_tests` 的状态更新（当前 `lib/rules.js:650-653`）

旧文本：

```js
			if (toolName === 'mcp__unity__run_tests') {
				// Tests commonly create/modify scene objects; require a fresh save before the next run.
				st.savedScenes = false
			}
```

新文本（让 `clear_stuck: true` 不重置 `savedScenes`，也不碰 `dirtyCs`）：

```js
			if (toolName === 'mcp__unity__run_tests' && !(args && args.clear_stuck === true)) {
				// Tests commonly create/modify scene objects; require a fresh save before the next run.
				st.savedScenes = false
			}
```

#### (b) 整体替换 `checkUnityTestPreconditions` 函数（当前 `lib/rules.js:662-687`）

旧文本：

```js
function checkUnityTestPreconditions(args, st, sessionId) {
	if (!sessionId) return null
	const state = st || { savedScenes: false, dirtyCs: false }
	if (state.dirtyCs) {
		const saveHint = state.savedScenes
			? ''
			: ' Also save open scenes (Step 0 below) because this session has no scene save on record since the last run_tests.'
		return {
			ruleId: 'unity.refresh-before-tests',
			reason: `run_tests on a dirty/stale C# assembly is forbidden (AGENTS.md stale-assembly trap: Test Runner can execute old DLL code).${saveHint} Fix before calling run_tests:\n` +
				(state.savedScenes ? '' : '  0) mcp__unity__manage_scene({ action: "save" })  (or EditorSceneManager.SaveOpenScenes() via execute_code — pre-approved)\n') +
				'  1) mcp__unity__refresh_unity({ compile: "request", mode: "force", scope: "all" })\n' +
				'Then verify EditorApplication.isCompiling == false and Assembly-CSharp.dll mtime > source mtime (if unfocused, use execute_code with AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport)). Only then call run_tests with non-zero test count filters.',
		}
	}
	if (!state.savedScenes) {
		return {
			ruleId: 'unity.save-scenes-before-tests',
			reason: 'Call SaveOpenScenes before run_tests (AGENTS.md): a "Scene(s) Have Been Modified" modal cannot be intercepted and hangs the Test Runner job (unrecoverable except clear_stuck: true). Pre-approved fix — call either:\n' +
				'  - mcp__unity__manage_scene({ action: "save" })\n' +
				'  - or mcp__unity__execute_code({ action: "execute", code: "UnityEditor.SceneManagement.EditorSceneManager.SaveOpenScenes(); return \\"saved\\";" })\n' +
				'immediately before this run_tests call (and again before each subsequent run_tests, since tests can dirty scenes).',
		}
	}
	return null
}
```

新文本（在 `if (!sessionId) return null` 之后立即豁免 `clear_stuck: true`，并改正 `reason` 文案）：

```js
function checkUnityTestPreconditions(args, st, sessionId) {
	if (!sessionId) return null
	if (args && args.clear_stuck === true) return null
	const state = st || { savedScenes: false, dirtyCs: false }
	const modalRecovery = ' If a modal dialog is ALREADY open, Unity main thread is blocked so neither saving nor clear_stuck can run until you close the dialog: click Cancel via human or run `python -X utf8 tools/scripts/close_unity_save_modal.py` (use `--dry-run` first to inspect), then `run_tests({ clear_stuck: true })` (exempt and state-neutral) to clear orphaned job state, then save named scenes and call run_tests again.'
	const saveHint = state.savedScenes
		? ''
		: ' Also save named open scenes (Step 0 below) because this session has no scene save on record since the last run_tests.'
	if (state.dirtyCs) {
		return {
			ruleId: 'unity.refresh-before-tests',
			reason: `run_tests on a dirty/stale C# assembly is forbidden (AGENTS.md stale-assembly trap: Test Runner can execute old DLL code).${saveHint} Fix before calling run_tests:\n` +
				(state.savedScenes ? '' : '  0) Save named scenes (never leave dirty untitled scenes — SaveOpenScenes/manage_scene save pop a Save-As dialog on untitled scenes): execute_code EditorSceneManager.SaveScene(s) for scenes with non-empty s.path, or mcp__unity__manage_scene({ action: "save" }) if no untitled scenes exist (pre-approved)\n') +
				'  1) mcp__unity__refresh_unity({ compile: "request", mode: "force", scope: "all" })\n' +
				'Then verify EditorApplication.isCompiling == false and Assembly-CSharp.dll mtime > source mtime (if unfocused, use execute_code with AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport)). Only then call run_tests with non-zero test count filters.' +
				modalRecovery,
		}
	}
	if (!state.savedScenes) {
		return {
			ruleId: 'unity.save-scenes-before-tests',
			reason: 'Save named open scenes before run_tests (AGENTS.md): a dirty-scene or untitled Save-As modal cannot be intercepted and blocks Unity main thread (clear_stuck and SaveOpenScenes also run on main thread, so they cannot close a modal). Pre-approved save — never leave an untitled scene open (SaveOpenScenes and manage_scene action=save pop a Save-As file dialog on untitled scenes). Prefer execute_code saving only scenes with non-empty scene.path via UnityEditor.SceneManagement.EditorSceneManager.SaveScene(s) (or mcp__unity__manage_scene({ action: "save" }) when no untitled scene is open), immediately before this run_tests call and again before each subsequent run_tests since tests can dirty scenes.' + modalRecovery,
		}
	}
	return null
}
```

设计说明：
- 只豁免 `args.clear_stuck === true`（严格布尔值 `true`），`clear_stuck: false` 或不传仍按原规则检查。
- 为什么 `clear_stuck` 同时豁免 `dirtyCs`：它只是清 Test Runner 的孤儿 job 记录，不执行任何测试代码，不存在跑到旧 DLL 的风险；且主线程卡死时本来也无法先 `refresh_unity`。
- 为什么不在 `applySuccess` 里把 `clear_stuck` 设成 `savedScenes = false`：保持 `clear_stuck` 状态完全中性（纯 no-op），恢复流程里的「重新保存场景」由正确顺序的下一步显式完成，语义清晰、测试好写。

---

### 3.3 修改 `tools/dsh-preflight-guard/tests/preflight.test.js`

在现有 `test('unityTestGuards requires scene save before run_tests and re-save after each run', ...)` 结束处（当前 `tests/preflight.test.js:394` 的 `})`）之后，紧接着插入下面这个测试块（缩进用 Tab，风格与文件一致）：

```js
test('unityTestGuards exempts clear_stuck from preconditions and leaves state unchanged', () => {
	const { root, evaluate } = makeEvaluator()
	const sid = 's-tests-clear-stuck'
	const call = (toolName, args = {}) => evaluate({ toolName, args, cwd: root, sessionId: sid })
	const csPath = path.join(root, 'Assets', 'Scripts', 'Effects', 'HPAlterEffect.cs')

	assert.equal(call('mcp__unity__run_tests', { mode: 'EditMode' })?.ruleId, 'unity.save-scenes-before-tests')
	assert.equal(call('mcp__unity__run_tests', { mode: 'EditMode', clear_stuck: true }), null)
	assert.equal(call('mcp__unity__run_tests', { mode: 'EditMode' })?.ruleId, 'unity.save-scenes-before-tests')

	call('mcp__unity__manage_scene', { action: 'save' })
	assert.equal(call('edit', { file_path: csPath, old_string: 'class Y', new_string: 'class Z' }), null)
	assert.equal(call('mcp__unity__run_tests', { mode: 'EditMode', clear_stuck: true }), null)
	assert.equal(call('mcp__unity__run_tests', { mode: 'EditMode' })?.ruleId, 'unity.refresh-before-tests')

	call('mcp__unity__refresh_unity', { compile: 'request', scope: 'all' })
	assert.equal(call('mcp__unity__run_tests', { mode: 'EditMode' }), null)
	assert.equal(call('mcp__unity__run_tests', { mode: 'EditMode', clear_stuck: true }), null)
	assert.equal(call('mcp__unity__run_tests', { mode: 'EditMode' })?.ruleId, 'unity.save-scenes-before-tests')

	const blocked = call('mcp__unity__run_tests', { mode: 'EditMode' })
	assert.ok(!blocked.reason.includes('unrecoverable except clear_stuck'))
	assert.ok(blocked.reason.includes('close_unity_save_modal.py'))
})
```

验证要点覆盖：
1. 未保存场景时 `clear_stuck: true` 放行，普通 `run_tests` 仍被 `unity.save-scenes-before-tests` 拦截；
2. `clear_stuck: true` 不改变 `savedScenes`；
3. `dirtyCs === true` 时 `clear_stuck: true` 同样放行，且不清除 `dirtyCs`（下一次普通 `run_tests` 仍报 `unity.refresh-before-tests`）；
4. 正常保存 + 刷新后 `run_tests` 会把 `savedScenes` 置回 `false`，而随后的 `clear_stuck: true` 不会再额外改状态；新的 `reason` 不再包含 `unrecoverable except clear_stuck`，并包含 `close_unity_save_modal.py`。

注：本测试已在临时沙盒连同全部原有测试一起跑过 `node --test tests/*.test.js`，结果 **25 pass / 0 fail**（24 个原有测试全绿 + 1 个新增测试全绿）。

---

### 3.4 修改 `tools/dsh-preflight-guard/docs/DETAIL.md` 第 31 行表格行

用 `edit` 把当前第 31 行整行替换为下面这一行（注意表格行内不得出现未转义的 `|`）：

旧行（完整原文，以 `| \`unity.save-scenes-before-tests\`` 开头）位于 `DETAIL.md:31`；新行：

```markdown
| `unity.save-scenes-before-tests`, `unity.refresh-before-tests` | `mcp__unity__run_tests` | Per-session in-memory state (`sessionId` required, missing fails open): blocks `run_tests` when no scene save (`manage_scene action=save` or `SaveScene(`/`SaveOpenScenes(` in `execute_code` code text) was recorded for this session, and after each non-`clear_stuck` `run_tests` (tests can dirty scenes); blocks `run_tests` when an `Assets/**.cs` edit (`edit`, `write`, `apply_patch`, `create_script`, `script_apply_edits`, `apply_text_edits`, `delete_script`, `manage_script` create/delete) passed the guard and was not followed by `refresh_unity` (`scope !== 'assets'`) or `AssetDatabase.Refresh(` in `execute_code`. **Exemption**: `run_tests` with `clear_stuck: true` bypasses both preconditions and is state-neutral (`applySuccess` leaves `savedScenes` and `dirtyCs` untouched), because it only clears orphaned job records, runs zero tests, and must remain callable when scenes cannot be saved or assemblies refreshed. State updates run pre-execution for calls that pass all guards (blocked calls never set flags): a textual `SaveScene(`/`SaveOpenScenes(` match sets `savedScenes=true` even if the editor call later fails or hangs on an untitled Save-As dialog. Never use `SaveOpenScenes()` or `manage_scene action=save` with an untitled (`scene.path == ""`) scene open (pops a Save-As file dialog); close untitled scenes via `EditorSceneManager.CloseScene(s, true)` (open `Assets/Scenes/GameScene.unity` with `OpenSceneMode.Additive` first if it is the only scene) and save dirty named scenes via `EditorSceneManager.SaveScene(s)`. Modal recovery order when a modal is ALREADY open: close dialog first (`python -X utf8 tools/scripts/close_unity_save_modal.py` or human Cancel) because `clear_stuck` also runs on Unity main thread, then `run_tests({ clear_stuck: true })`, then save named scenes, then `run_tests`. Bounded FIFO map of 256 sessions (evicted in insertion order; `get` does not refresh recency); resets on plugin hot-reload (safe direction: `savedScenes=false`). |
```

同时更新本文件第 31 行之后如有提到 `unityTestGuards` 的其它位置（当前 grep 确认只有第 31 行这一处，无需改别处）。

---

### 3.5 修改 `docs/Testing_Realism_Guide.md` 第 74–76 行（item 7 内）

当前文件为 CRLF、无 BOM。用 `edit` 做局部替换（`old_string` 用下列精确旧文本，文件里这三行确实是 3 个空格 + 5 个空格的 legacy 续行缩进，以此原文精确匹配即可）：

旧文本：

```markdown
   - Before every `run_tests` call, save open scenes (`EditorSceneManager.SaveOpenScenes()`,
     pre-approved) so the dirty-scene modal cannot block the main thread. Use
     `init_timeout` ~180000 for full-suite runs; use `clear_stuck: true` if a job is orphaned.
```

新文本（`.editorconfig` 规定 `.md` 新行 `indent_style = tab`，因此下面用 Tab 缩进，代码块整体用 Tab 缩进）：

````markdown
	- Before every `run_tests` call, save scenes so neither a dirty-scene modal nor an untitled
	  Save-As dialog can block Unity's main thread. Never call `SaveOpenScenes()` or
	  `manage_scene({ action: "save" })` while an untitled (`scene.path == ""`) scene is open: both
	  pop a Save-As file dialog for untitled scenes. Run `execute_code` (pre-approved; requires an
	  `editor` claim) to close untitled scenes without prompting and save dirty named scenes:
		```csharp
			for (int i = UnityEngine.SceneManagement.SceneManager.sceneCount - 1; i >= 0; i--) {
				var s = UnityEngine.SceneManagement.SceneManager.GetSceneAt(i);
				if (s.isLoaded && string.IsNullOrEmpty(s.path)) {
					if (UnityEngine.SceneManagement.SceneManager.sceneCount == 1) {
						UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/Scenes/GameScene.unity", UnityEditor.SceneManagement.OpenSceneMode.Additive);
					}
					UnityEditor.SceneManagement.EditorSceneManager.CloseScene(s, true);
				}
			}
			int savedCount = 0;
			for (int i = 0; i < UnityEngine.SceneManagement.SceneManager.sceneCount; i++) {
				var s = UnityEngine.SceneManagement.SceneManager.GetSceneAt(i);
				if (s.isLoaded && !string.IsNullOrEmpty(s.path) && s.isDirty && UnityEditor.SceneManagement.EditorSceneManager.SaveScene(s)) savedCount++;
			}
			return "namedSaved=" + savedCount;
		```
	  This snippet matches `rules.js` `SaveScene(` so the guard records a scene save. Use
	  `init_timeout` ~180000 for full-suite runs.
	- Distinguish an orphaned Test Runner job from a modal hang before using `clear_stuck: true`:
	  - Orphaned job only (main thread responds to `execute_code` returning `1+1` promptly):
	    `run_tests({ clear_stuck: true })` clears the stale job record. Since this small fix,
	    `clear_stuck: true` is exempt from `unity.save-scenes-before-tests` /
	    `unity.refresh-before-tests` and does not change `savedScenes`/`dirtyCs`.
	  - Save / Save-As modal open (main thread blocked — `execute_code` and `clear_stuck` both queue
	    behind the modal and cannot close it): first close the dialog outside Unity via human click
	    (Cancel) or `python -X utf8 tools/scripts/close_unity_save_modal.py --dry-run` followed by
	    `python -X utf8 tools/scripts/close_unity_save_modal.py` (default clicks Cancel, never
	    Don't Save, never moves mouse or steals focus); THEN call
	    `run_tests({ clear_stuck: true })` to clear any orphaned job state; THEN run the scene-save
	    snippet above and call `run_tests` normally. Never click Don't Save and never `taskkill`
	    Unity for a modal.
````

---

### 3.6 修改 `AGENTS.md`（第 22 行与第 257 行，消除重复并控制体积）

当前 `AGENTS.md` 为 **28,711 字节**（CRLF、UTF-8 无 BOM），上限 32,768 字节，`AGENTS.md:14` 要求保留 ≥ 4 KB（4,096 字节）headroom。

做以下**精确字符串替换**（两处 `old_string` 均已核实 `count == 1`）：

1. 第 22 行整行替换：
	- old：
		```text
		- **SaveScene is pre-approved** (2026-09-19): `EditorSceneManager.SaveScene`/`SaveOpenScenes` need no asking (other rules apply); call `SaveOpenScenes()` right before `run_tests` to avoid the modal block.
		```
	- new：
		```text
		- **SaveScene is pre-approved** (2026-09-19): `EditorSceneManager.SaveScene`/`SaveOpenScenes` need no asking (other rules apply).
		```

2. 第 257 行中的子串替换（只换开头 `call ...` 这一段，后面 `After every \`.cs\` edit run \`refresh_unity\` ...` 保持不动）：
	- old：
		```text
		call `EditorSceneManager.SaveOpenScenes()` (pre-approved) right before every `run_tests` (modal blocks tests; hung job → `clear_stuck: true`, never click modal).
		```
	- new：
		```text
		save named scenes before tests (never untitled; see `docs/Testing_Realism_Guide.md` §7). If a save modal opens, close it via `tools/scripts/close_unity_save_modal.py`, then `clear_stuck:true`.
		```

替换后预期字节数已通过 Python 实测核算：**28,666 字节，剩余 headroom = 4,102 字节（≥ 4,096）**。施工后必须再次用 Python 或 PowerShell 检查 `AGENTS.md` 字节数 ≤ 28,672 且仍是 CRLF、无 BOM。

---

### 3.7 更新本计划的 Status 与生成索引

1. 施工完成后把本文件顶部改为：
	- `> Status: implemented`
	- `> Evidence: <实际验证证据，例如 node --test 25/25 通过、close_unity_save_modal.py --selftest 通过、git commit 短哈希>`（`Evidence` 值按 `build_plan_index.py` 规则填写；ASCII/路径引用均可，不要用 `> Regression:`，那是脚本生成字段）。
2. 依次运行索引生成器（绝不手改 `docs/PlanIndex.md` / `docs/ToolIndex.md`）：
	- **先** `git add -- tools/scripts/close_unity_save_modal.py`（`build_tool_index.py` 只索引 `git ls-files --cached` 已跟踪文件，新脚本不先 stage 就进不了索引，`--check` 会报 stale）；
	- `python tools/scripts/build_plan_index.py`
	- `python tools/scripts/build_plan_index.py --check`（期望退出码 0）
	- `python tools/scripts/build_tool_index.py`
	- `python tools/scripts/build_tool_index.py --check`（期望退出码 0；注意 `preflight.test.js` 和 `rules.js` 也是已跟踪脚本，它们的内容哈希/元数据变化也要靠这一步刷新 `ToolIndex`）
	- 提醒：`build_plan_index.py` 与 `build_tool_index.py` 会写回 CRLF 并规整 Markdown 行首空格，运行后再检查 `AGENTS.md` 与新建 `.py` 的格式没有被意外改动。

---

## 4. 验收标准与验证步骤（纯 Node / Python，不跑 Unity 测试、不开 CUA）

施工会话按以下顺序验收：

1. **Preflight 单元测试全绿**
	- 在仓库根目录运行：`node --test tools/dsh-preflight-guard/tests/preflight.test.js`（或在 `tools/dsh-preflight-guard` 目录运行 `npm test` 跑 `tests/*.test.js` 全部测试）。
	- 期望：退出码 0，`fail 0`，`pass 25`（若主会话在合并时另加了其它测试用例，则以总数为准且 `fail 0`），且包含 `unityTestGuards exempts clear_stuck from preconditions and leaves state unchanged` 测试名通过。
2. **弹窗解锁脚本自检与只读实机冒烟**
	- `python -X utf8 tools/scripts/close_unity_save_modal.py --selftest` → 退出码 0、无异常堆栈。
	- `python -X utf8 tools/scripts/close_unity_save_modal.py --dry-run` → 退出码 0，stdout 是合法 JSON 且含 `"dryRun": true`（无弹窗时 `"matched": 0`；若恰好有弹窗也只列出按钮不点击）。加 `--dry-run` 绝不改动当前编辑器状态。
	- 负向安全确认：脚本源码中不存在 `SetCursorPos`、`SetForegroundWindow`、`mouse_event`、`taskkill`、`TerminateProcess`；`choose_button` 对含 `Don't Save` / `不保存` 的按钮永不选中。
	- **不需要**为了验收去故意制造一次真实弹窗卡死编辑器（那会违背节约原则；若用户或主会话之后想手动做一次实机注入验收，可在有人在场时打开一个 Untitled 新场景并弄脏后调 `run_tests`，确认 `--dry-run` 能列出对话框、正式运行点 Cancel 关窗后 `clear_stuck:true` 能通）。把这个可选实机注入测试列为**可选人工验收项**，不作为阻塞提交的默认步骤。
3. **索引与格式门禁**
	- `python tools/scripts/build_plan_index.py --check` → 退出码 0。
	- `python tools/scripts/build_tool_index.py --check` → 退出码 0。
	- 字节与编码检查：`AGENTS.md` 字节数 ≤ 28,672（实测预期 28,666）且无 BOM、CRLF；`tools/scripts/close_unity_save_modal.py` 为 CRLF 无 BOM 且 `build_tool_index` 缩进检查通过；`rules.js` / `preflight.test.js` 保持 CRLF / Tab。
4. **真实生效步骤（插件部署方式已核实）**
	- 已核实 `C:\Users\Papaya\.dsh\profiles\desktop\package.json:18` 中配置为 `"onedeck-dsh-preflight-guard": "link:D:/Unity Projects/OneDeck/tools/dsh-preflight-guard"`（软链接直连本仓库目录，无需重新 `pnpm install` 或重新安装 bundle）。
	- `lib/rules.js` 的代码改动在 **DSH Host 重载插件 / 重启会话所在 Host** 后对新调用生效（插件热重载会把内存里的 `sessionStates` 清空，`savedScenes` 回到 `false`，只会触发一次正常的场景保存要求，属安全方向）。
	- `AGENTS.md` 改动对之后新开的会话立即生效。施工会话应在最终报告里明确写明「`rules.js` 已在磁盘和单测生效，需 Host 重载后对运行中的旧会话生效」。
5. **Git 提交与推送（按 `docs/CommitPolicy.md`）**
	- 仅在用户授权改动（本计划经主会话合并并由用户开施工会话即构成授权）且上述 1～3 全绿后，由 root/lead 直接提交到 `main` 并推送。
	- 只 stage 本任务自己的文件/索引 hunk：先 `git status` 和 `git diff --cached --name-only` 检查是否混入他人已 stage 的文件、部分暂存（partial staging）或脏文件。
	- **严禁** `git add -A` / `git add .`；严禁 stage `GameScene.unity`、`PlayerDeckRef.asset`、`ServerConfig` 等；若 `docs/PlanIndex.md` / `docs/ToolIndex.md` 含他人未提交行，按 `CommitPolicy.md §3` 只暂存自己的 hunk 并用**不带路径的** `git commit -m ...` 提交。
	- 提交信息用英文 Conventional Commits，例如：`fix(tools): exempt clear_stuck and add safe Unity scene modal closer`，正文写明 why（preflight 自锁 clear_stuck、Untitled Save-As 死循环、错误的恢复顺序）、引用的 plan 路径、验证结果（`node --test` 25/25、`--selftest` 通过、索引 `--check` 通过）。
	- 推送前 `git fetch origin` 并检查 `git rev-list --left-right --count HEAD...origin/main`；若 `behind > 0` 且工作树有未提交改动，按政策停下汇报，绝不 `stash` / `rebase` / `pull --autostash` / `reset --hard` / `--force`。

---

## 5. 主会话合并检查清单（给用户主会话看）

1. 本文件目前是 `> Status: proposed`，本次提交只新增计划文档和 `docs/PlanIndex.md` 对应行，**没有任何代码改动**。主会话可以直接把 §2.3 的文件列表与 §3～§4 拼进 `start_work_session` 的 `brief`（或让施工会话先读本文件）。
2. 若主会话还要合并**其它**小修（例如 token/交棒类小修）到同一个施工会话，请检查 `AGENTS.md`、`docs/PlanIndex.md`、`docs/ToolIndex.md` 是否与其他并行 work session 共享：若其它会话也改 `AGENTS.md` 或 `tools/dsh-preflight-guard/**`，请**串行**执行，不要并行开工。
3. 本方案刻意保留了 preflight 的 fail-open 和 pre-execution 架构，改动面只有 1 个新 Python 脚本、2 处 `rules.js` 小改、1 个新单测和 3 处文档同步，预期施工+测试在 10～20 分钟内完成。
