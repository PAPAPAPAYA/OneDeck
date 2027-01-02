# Status: active
# Evidence: plans/plan-test-modal-recovery-and-preflight-2027-01-02.md
"""Close Unity scene-save modal dialogs safely without mouse simulation or focus stealing."""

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

DEFAULT_TITLES = ("Scene(s) Have Been Modified", "The open scene(s) have been modified externally")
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
			if btn.get("ctrl_id") == IDCANCEL and (not label or label == "ignore"):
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
	if (win.get("class_name") or "") != "#32770":
		return False
	if win.get("style", 0) & WS_THICKFRAME:
		return False
	return True


def run_selftest():
	assert normalize_label("&Save") == "save"
	assert normalize_label("&Cancel") == "cancel"
	assert normalize_label("&Don't Save") == "don't save"
	assert normalize_label("Save...") == "save"
	assert normalize_label("取消") == "取消"

	buttons_en = [
		{"hwnd": 11, "ctrl_id": IDOK, "text": "&Save"},
		{"hwnd": 12, "ctrl_id": 1001, "text": "Don't Save"},
		{"hwnd": 13, "ctrl_id": IDCANCEL, "text": "&Cancel"},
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
	assert choose_button(buttons_en, "discard") is None

	buttons_external = [
		{"hwnd": 51, "ctrl_id": IDOK, "text": "Reload"},
		{"hwnd": 52, "ctrl_id": IDCANCEL, "text": "Ignore"},
	]
	assert choose_button(buttons_external, "cancel")["hwnd"] == 52
	assert choose_button(buttons_external, "save") is None
	assert choose_button([buttons_external[1]], "cancel")["ctrl_id"] == IDCANCEL

	wins = [
		{"hwnd": 1, "title": "Scene(s) Have Been Modified", "class_name": "#32770", "visible": True, "style": 0x00C00000, "process_name": "Unity.exe"},
		{"hwnd": 2, "title": "Untitled - OneDeck - Scene", "class_name": "UnityContainerWndClass", "visible": True, "style": WS_THICKFRAME, "process_name": "Unity.exe"},
		{"hwnd": 3, "title": "Scene(s) Have Been Modified", "class_name": "#32770", "visible": True, "style": 0, "process_name": "notepad.exe"},
		{"hwnd": 4, "title": "Scene(s) Have Been Modified", "class_name": "#32770", "visible": False, "style": 0, "process_name": "Unity.exe"},
		{"hwnd": 5, "title": "scene(s) have been modified ", "class_name": "#32770", "visible": True, "style": 0, "process_name": "Unity.exe"},
		{"hwnd": 6, "title": "Scene(s) Have Been Modified", "class_name": "#32770", "visible": True, "style": WS_THICKFRAME, "process_name": "Unity.exe"},
		{"hwnd": 7, "title": "Scene(s) Have Been Modified", "class_name": "UnityModalWndClass", "visible": True, "style": 0, "process_name": "Unity.exe"},
		{"hwnd": 8, "title": "The open scene(s) have been modified externally", "class_name": "#32770", "visible": True, "style": 0, "process_name": "Unity.exe"},
	]
	matched = [w["hwnd"] for w in wins if is_target_dialog(w, DEFAULT_TITLES)]
	assert matched == [1, 5, 8], matched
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
	estate = {"open": True, "clicked": []}
	efake = {
		"list_windows": lambda: wins[7:8],
		"list_children": lambda hwnd: buttons_external,
	}
	def eclick_fake(hwnd):
		estate["clicked"].append(hwnd)
		estate["open"] = False
	efake["click_button"] = eclick_fake
	efake["is_window"] = lambda hwnd: estate["open"]
	elive = run_close(argparse.Namespace(title=[], button="cancel", dry_run=False, timeout_sec=0.1), efake)
	assert elive["closed"] == 1 and estate["clicked"] == [52] and elive["dialogs"][0]["targetButton"] == "Ignore", elive

	danger_fake = dict(fake)
	danger_fake["list_children"] = lambda hwnd: [{"hwnd": 41, "ctrl_id": IDOK, "text": "Don't Save"}]
	state["open"] = True
	state["clicked"] = []
	danger = run_close(argparse.Namespace(title=[], button="cancel", dry_run=False, timeout_sec=0.05), danger_fake)
	assert danger["matched"] == 1 and danger["closed"] == 0 and state["clicked"] == []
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
		rc = run_selftest()
		if rc == 0:
			print("SELFTEST PASS: close_unity_save_modal offline assertions all passed")
		return rc
	if sys.platform != "win32":
		print(json.dumps({"matched": 0, "closed": 0, "dryRun": bool(args.dry_run), "skipped": "non-windows"}))
		return 0
	api = create_win32_api()
	result = run_close(args, api)
	print(json.dumps(result, ensure_ascii=False))
	return 0


if __name__ == "__main__":
	sys.exit(main())
