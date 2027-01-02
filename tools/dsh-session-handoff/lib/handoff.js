// Status: active
// Evidence: tools/dsh-session-handoff/tests/handoff.test.js
// Note: Pure prompt, handoff-identity, and writable-scope helpers for the work-session handoff plugin.

import fs from 'node:fs'
import os from 'node:os'
import path from 'node:path'

export const HANDOFF_PROMPT_PREFIX = '[Work session handoff — spawned by planning session '
export const WRITABLE_PATHS_LINE_PREFIX = 'Handoff-Writable-Paths: '
export const DELEGATION_TOOL_NAMES = new Set(['start_work_session', 'subagent', 'subagent_fork', 'glm_executor'])
const MAX_CACHE_ENTRIES = 512
const COMPANION_TEST_ROOT = 'Assets/Scripts/Editor/Tests'
const COMPANION_TEST_MAX_DEPTH = 5
const COMPANION_TEST_MAX_VISITED = 5000

export function normalizeWorkspaceRoot(cwd) {
	const root = path.resolve(cwd || process.cwd())
	return process.platform === 'win32' ? root.toLowerCase() : root
}

export function normalizeWritablePathEntry(rawEntry, cwd) {
	if (typeof rawEntry !== 'string' || rawEntry.trim().length === 0) {
		return { error: 'each writable_paths entry must be a non-blank string' }
	}
	const cleaned = rawEntry.trim().replace(/\\/g, '/')
	if (cleaned === '.' || cleaned === './') return { value: '.' }
	const abs = path.resolve(cwd || process.cwd(), rawEntry)
	const rel = path.relative(path.resolve(cwd || process.cwd()), abs).replace(/\\/g, '/')
	if (!rel || rel === '.') return { value: '.' }
	if (rel.startsWith('..') || path.isAbsolute(rel) || /^[A-Za-z]:/.test(rel)) {
		return { error: `writable_paths entry "${rawEntry}" resolves outside the session working directory (${cwd})` }
	}
	return { value: rel }
}

export function isPathWithinAllowed(relPath, allowedPaths) {
	const normRel = relPath.replace(/\\/g, '/').toLowerCase()
	for (const entry of allowedPaths) {
		const normEntry = entry.replace(/\\/g, '/').toLowerCase()
		if (normEntry === '.' || normEntry === '') return true
		if (normRel === normEntry || normRel.startsWith(normEntry + '/')) return true
	}
	return false
}

function normalizeComparablePath(p, caseInsensitive = process.platform === 'win32') {
	if (typeof p !== 'string') return null
	let n = p.trim().replace(/\\/g, '/')
	while (n.length > 1 && n.endsWith('/')) n = n.slice(0, -1)
	if (!n) n = '.'
	return caseInsensitive ? n.toLowerCase() : n
}

export function pathsOverlap(a, b, caseInsensitive = process.platform === 'win32') {
	const na = normalizeComparablePath(a, caseInsensitive)
	const nb = normalizeComparablePath(b, caseInsensitive)
	if (!na || !nb) return false
	if (na === '.' || nb === '.') return true
	return na === nb || na.startsWith(nb + '/') || nb.startsWith(na + '/')
}

export function findWritableOverlaps(aList, bList, caseInsensitive = process.platform === 'win32') {
	const out = []
	if (!Array.isArray(aList) || !Array.isArray(bList)) return out
	for (const a of aList) {
		for (const b of bList) {
			if (pathsOverlap(a, b, caseInsensitive)) out.push({ a, b })
		}
	}
	return out
}

export function findSuspiciousWritableEntry(absPath, deps = {}) {
	if (typeof absPath !== 'string' || !absPath.trim()) return null
	const existsSync = typeof deps.existsSync === 'function' ? deps.existsSync : fs.existsSync
	const readdirSync = typeof deps.readdirSync === 'function' ? deps.readdirSync : fs.readdirSync
	const abs = path.resolve(absPath)
	if (existsSync(abs)) return null
	const parent = path.dirname(abs)
	const base = path.basename(abs)
	if (!base || base === '.' || path.extname(base) !== '') return null
	let entries
	try {
		entries = readdirSync(parent)
	} catch {
		return null
	}
	if (!Array.isArray(entries)) return null
	const fold = s => process.platform === 'win32' ? s.toLowerCase() : s
	const foldBase = fold(base)
	const names = entries.map(e => typeof e === 'string' ? e : String(e?.name ?? ''))
	if (names.some(n => fold(n) === foldBase)) return null
	const matches = names.filter(s => s !== base
		&& fold(s).startsWith(foldBase)
		&& path.extname(s) !== '')
	if (matches.length === 0) return null
	return { base, parent, matches: matches.slice(0, 5), total: matches.length }
}

export function findMissingCompanionTests(writablePaths, cwd, deps = {}) {
	if (!Array.isArray(writablePaths) || writablePaths.length === 0) return []
	const existsSync = typeof deps.existsSync === 'function' ? deps.existsSync : fs.existsSync
	const readdirSync = typeof deps.readdirSync === 'function' ? deps.readdirSync : fs.readdirSync
	try {
		const baseCwd = path.resolve(cwd || process.cwd())
		const candidates = []
		for (const rawEntry of writablePaths) {
			const normalized = normalizeWritablePathEntry(rawEntry, baseCwd)
			if (normalized.error || !normalized.value || normalized.value === '.') continue
			const rel = normalized.value
			if (!/\.cs$/i.test(rel)) continue
			if (/(Tests?)\.cs$/i.test(rel)) continue
			const stem = path.posix.basename(rel).slice(0, -3)
			if (!stem) continue
			candidates.push({ rel, stem })
		}
		if (candidates.length === 0) return []
		const targetNames = new Set()
		for (const candidate of candidates) {
			targetNames.add(`${candidate.stem}Tests.cs`.toLowerCase())
			targetNames.add(`${candidate.stem}Test.cs`.toLowerCase())
		}
		const found = new Set()
		const toWorkspaceRel = abs => {
			const rel = path.relative(baseCwd, abs).replace(/\\/g, '/')
			if (!rel || rel === '.' || rel.startsWith('..') || path.isAbsolute(rel) || /^[A-Za-z]:/.test(rel)) return null
			return rel
		}
		for (const candidate of candidates) {
			const dirRel = path.posix.dirname(candidate.rel)
			for (const name of [`${candidate.stem}Tests.cs`, `${candidate.stem}Test.cs`]) {
				const abs = path.resolve(baseCwd, dirRel, name)
				if (!existsSync(abs)) continue
				const rel = toWorkspaceRel(abs)
				if (rel) found.add(rel)
			}
		}
		const testRoot = path.resolve(baseCwd, COMPANION_TEST_ROOT)
		let visited = 0
		const walk = (dir, depth) => {
			if (depth > COMPANION_TEST_MAX_DEPTH || visited >= COMPANION_TEST_MAX_VISITED) return
			let entries
			try {
				entries = readdirSync(dir, { withFileTypes: true })
			} catch {
				return
			}
			if (!Array.isArray(entries)) return
			for (const entry of entries) {
				if (visited >= COMPANION_TEST_MAX_VISITED) return
				visited++
				const name = typeof entry === 'string' ? entry : String(entry?.name ?? '')
				if (!name) continue
				const abs = path.join(dir, name)
				let isDir = true
				let isFile = true
				if (entry && typeof entry === 'object' && typeof entry.isDirectory === 'function') {
					isDir = Boolean(entry.isDirectory())
					isFile = typeof entry.isFile === 'function' ? Boolean(entry.isFile()) : !isDir
				}
				if (isFile && !isDir && targetNames.has(name.toLowerCase())) {
					const rel = toWorkspaceRel(abs)
					if (rel) found.add(rel)
				}
				if (isDir && depth < COMPANION_TEST_MAX_DEPTH) walk(abs, depth + 1)
			}
		}
		walk(testRoot, 0)
		const allowedEntries = writablePaths.filter(entry => typeof entry === 'string')
		const missing = []
		for (const testRel of found) {
			if (!isPathWithinAllowed(testRel, allowedEntries)) missing.push(testRel)
		}
		return missing.sort()
	} catch {
		return []
	}
}

export function buildHandoffPrompt(callerId, titleBrief, writablePaths) {
	const lines = [
		`${HANDOFF_PROMPT_PREFIX}${callerId}]`,
	]
	if (Array.isArray(writablePaths)) {
		lines.push(`${WRITABLE_PATHS_LINE_PREFIX}${JSON.stringify(writablePaths)}`)
	}
	lines.push('', titleBrief, '', '---', 'Execution-session rules:')
	if (Array.isArray(writablePaths)) {
		lines.push(writablePaths.length === 0
			? '- Writable scope is read-only: write/edit/apply_patch/script edits are blocked by a session guard. Report findings in your final reply.'
			: `- Write/edit/apply_patch/script tools may only touch files under the Handoff-Writable-Paths prefixes (${writablePaths.join(', ')}). Do not write outside them, including via pwsh; if an unlisted file is truly required, report the exact path in your final reply instead. When writable_paths is non-empty, non-source scratch files under .agent_workspace/ (not .cs/.meta) and files under the system temp directory (os.tmpdir()) are also allowed for temporary drafts only — never use them to bypass scope on real edits.`)
	}
	lines.push(
		'- Execute this brief directly. Do not redo broad planning, spawn subagents/other work sessions, or re-scan the whole repo; read only the files needed for the listed scope.',
		'- File claims: acquire `claim_acquire({ files: [exact files...], task: "<=120 chars>" })` only on the exact files you are about to edit, and `claim_release` promptly after the edit phase (before long non-editing work or before acquiring an editor claim; only one active claim per session — on `HOLDING_CLAIM`, release first, then acquire the new set).',
		'- Unity editor slot claims: acquire `claim_acquire({ editor: [needed labels such as "refresh_unity","run_tests"], task: "..." })` only immediately before a bounded Unity batch (compile refresh, `run_tests`, Play, or Unity-mutating `execute_code`) with `wait: { mode: "block", timeoutSeconds: 120 }` (never 600s), do only that bounded batch, then `claim_release` immediately. Never hold an editor claim while editing files, reading, running shell commands, or thinking. Never use `park` to wait for claims. If a claim conflicts or times out, do non-Unity work first, retry cleanly within short bounds, or report the blocker — never bypass via `pwsh`/`python` or shell scripts.',
		'- Follow the project AGENTS.md rules (CRLF + UTF-8 + Tab leading indent, verify paths/APIs before invoking, save dirty named scenes only before `run_tests` via `EditorSceneManager.SaveScene` on scenes with non-empty `path`, and follow preflight `run_tests` preconditions, `refresh_unity` after `.cs` edits). For git commits/pushes, the Git rules in this brief take precedence: if the brief forbids git mutations or requires user Play eye-check first, obey that strictly and leave changes uncommitted; only when the brief leaves commit policy to default, commit only this task files and push to `main` after verification passes.',
		'- Unity MCP on-demand loading: Unity MCP tools use on-demand loading — before your first `mcp__unity__*` tool call, call `mcp__unity__load_tools({ tools: ["refresh_unity", "run_tests", "get_test_job", "read_console", "manage_scene", "execute_code"] })` (pass raw tool names without the `mcp__unity__` prefix, as listed in `### On-demand tools from MCP server unity`); loaded tools appear on the next step. Ignore `manage_tools list_groups` reporting `enabled: false` (that only reflects per-session group tags; `load_tools` loads directly from the server catalog). Never call `manage_tools` `activate` just because `list_groups` says `false`.',
		'- If a `mcp__unity__*` call fails with `unknown tool` right after compilation / `refresh_unity` / `AssetDatabase.Refresh` (a known multi-second domain-reload window), retry the exact same tool call on the next step instead of switching to `pwsh`, hand-rolled HTTP, or self-written scripts.',
		'- Do not call `timeline_tree` or `timeline_tasks` to mutate the planning session\'s task tree — report progress and final evidence in your final reply (include the `Timeline:` reference from the brief as plain text only).',
		'- Reply with a concise final report: files changed, verification results, commit hash (or concrete blockers).',
	)
	return lines.join('\n')
}

function textOfUserMessage(event) {
	if (!event || event.type !== 'user/message') return ''
	const data = event.data || {}
	const sourceKind = data.source && typeof data.source.kind === 'string' ? data.source.kind : ''
	if (sourceKind && sourceKind !== 'user') return ''
	const content = Array.isArray(data.content) ? data.content : []
	const firstText = content.find(b => b && b.type === 'text' && typeof b.text === 'string')
	return firstText ? firstText.text : ''
}

function parseWritableLine(line) {
	if (typeof line !== 'string' || !line.startsWith(WRITABLE_PATHS_LINE_PREFIX)) return { matched: false }
	try {
		const parsed = JSON.parse(line.slice(WRITABLE_PATHS_LINE_PREFIX.length).trim())
		if (Array.isArray(parsed) && parsed.every(p => typeof p === 'string' && p.trim().length > 0)) {
			return { matched: true, valid: true, value: parsed.map(p => p.trim().replace(/\\/g, '/').replace(/\/+$/, '') || '.') }
		}
	} catch {
		// Malformed JSON is ignored.
	}
	return { matched: true, valid: false }
}

function parseWritablePathsFromMessage(text, fallback) {
	let value = fallback
	for (const rawLine of text.split(/\r?\n/)) {
		const r = parseWritableLine(rawLine)
		if (!r.matched) continue
		if (r.valid) value = r.value
		break
	}
	return value
}

export function parseHandoffFromEvents(events) {
	if (!Array.isArray(events)) return null
	let isWork = false
	let writablePaths = null
	for (const event of events) {
		const text = textOfUserMessage(event)
		if (!text) continue
		if (!isWork) {
			if (!text.startsWith(HANDOFF_PROMPT_PREFIX)) continue
			isWork = true
			writablePaths = parseWritablePathsFromMessage(text, null)
			continue
		}
		// Subsequent genuine user messages (source.kind '' or 'user', never assistant/agent) can extend scope.
		for (const rawLine of text.split(/\r?\n/)) {
			const r = parseWritableLine(rawLine)
			if (r.matched && r.valid) writablePaths = r.value
		}
	}
	return isWork ? { isWorkSession: true, writablePaths } : null
}

function readEventsSync(session) {
	try {
		if (session && typeof session.snapshotEvents === 'function') {
			const out = session.snapshotEvents()
			if (Array.isArray(out)) return out
		}
	} catch {
		// Fall through to data/slice fallbacks.
	}
	try {
		if (Array.isArray(session?.events)) return session.events
		if (session?.data && Array.isArray(session.data.events)) return session.data.events
	} catch {
		// Ignore non-array shapes.
	}
	return null
}

export function createWorkSessionResolver() {
	const cache = new Map()

	function remember(key, value) {
		if (!key) return
		if (cache.has(key)) cache.delete(key)
		cache.set(key, value)
		if (cache.size > MAX_CACHE_ENTRIES) {
			cache.delete(cache.keys().next().value)
		}
	}

	async function readEventsAsync(session) {
		const syncEvents = readEventsSync(session)
		if (syncEvents) return syncEvents
		if (session && typeof session.readEvents === 'function') {
			return await session.readEvents(0)
		}
		if (session?.data && typeof session.data.readEvents === 'function') {
			return await session.data.readEvents(0)
		}
		return []
	}

	function resolveFromEvents(key, events) {
		const cached = cache.get(key)
		if (cached && cached.complete && cached.eventCount === events.length) return cached.result
		const result = parseHandoffFromEvents(events)
		// Only cache a negative verdict once a real user prompt has been committed,
		// because execution prompts are appended asynchronously during creation.
		const sawUserPrompt = Array.isArray(events) && events.some(e => e?.type === 'user/message' && (!e.data?.source?.kind || e.data.source.kind === 'user'))
		remember(key, { complete: Boolean(result) || sawUserPrompt, eventCount: events.length, result })
		return result
	}

	return async function resolveWorkSession(session) {
		if (!session || typeof session !== 'object') return null
		const key = session.header?.id || session.id || session
		const syncEvents = readEventsSync(session)
		if (syncEvents) return resolveFromEvents(key, syncEvents)

		const cached = cache.get(key)
		let events = []
		try {
			events = (await readEventsAsync(session)) || []
		} catch {
			return cached && cached.complete ? cached.result : null
		}
		return resolveFromEvents(key, events)
	}
}

function collectPatchTargets(input) {
	const targets = []
	if (typeof input !== 'string') return targets
	const re = /^\*\*\* (?:Update|Add|Delete) File: (.+)$/gm
	let m
	while ((m = re.exec(input)) !== null) targets.push(m[1].trim())
	const moveRe = /^\*\*\* Move to: (.+)$/gm
	while ((m = moveRe.exec(input)) !== null) targets.push(m[1].trim())
	return targets
}

export function extractWriteTargets(toolName, args) {
	const a = args && typeof args === 'object' ? args : {}
	if (toolName === 'write' || toolName === 'edit') {
		return typeof a.file_path === 'string' && a.file_path.trim() ? [a.file_path] : []
	}
	if (toolName === 'create_script' || toolName === 'delete_script') {
		const p = a.path || a.uri
		if (typeof p !== 'string' || !p.trim()) return []
		const cleaned = p.replace(/^mcpforunity:\/\/path\//i, '').replace(/^file:\/\//i, '')
		return [cleaned]
	}
	if (toolName === 'apply_patch') {
		return collectPatchTargets(a.input)
	}
	return []
}

function isTempDraftAllowed(abs, rel, insideWorkspace) {
	if (insideWorkspace && rel.toLowerCase().startsWith('.agent_workspace/')
		&& !rel.toLowerCase().endsWith('.cs')
		&& !rel.toLowerCase().endsWith('.meta')) {
		return true
	}
	const fold = p => process.platform === 'win32' ? p.toLowerCase() : p
	const tmpRoot = fold(path.resolve(os.tmpdir()))
	const targetAbs = fold(path.resolve(abs))
	return targetAbs === tmpRoot || targetAbs.startsWith(tmpRoot + path.sep)
}

export function evaluateWorkSessionToolCall(toolName, args, info, cwd) {
	if (!info || !info.isWorkSession) return null
	if (DELEGATION_TOOL_NAMES.has(toolName)) {
		return {
			ruleId: 'handoff.no-delegation',
			reason: `This session is a dedicated work session created via start_work_session: it must execute the brief directly and cannot call ${toolName}. Do the work inline with your own tools (read/grep/edit/pwsh/run_tests), stay within the brief Scope, and if you hit a blocker report it in your final reply instead of delegating.`,
		}
	}
	if (!Array.isArray(info.writablePaths)) return null
	const targets = extractWriteTargets(toolName, args)
	if (targets.length === 0) return null
	const baseCwd = path.resolve(cwd || process.cwd())
	for (const target of targets) {
		const abs = path.resolve(baseCwd, target)
		const rel = path.relative(baseCwd, abs).replace(/\\/g, '/')
		const outsideWorkspace = rel === '..' || rel.startsWith('../') || rel.startsWith('..\\') || path.isAbsolute(rel)
		if (info.writablePaths.length > 0 && isTempDraftAllowed(abs, rel, !outsideWorkspace)) {
			continue
		}
		if (info.writablePaths.length === 0 || outsideWorkspace || !isPathWithinAllowed(rel, info.writablePaths)) {
			const allowedText = info.writablePaths.length > 0 ? info.writablePaths.join(', ') : '(none — this work session is read-only)'
			const exampleNext = [...info.writablePaths]
			if (info.writablePaths.length > 0 && rel && !info.writablePaths.includes(rel) && exampleNext.length < 40) exampleNext.push(rel)
			return {
				ruleId: 'handoff.writable-scope',
				reason: `Write target "${target}" is outside this work session's declared writable_paths: ${allowedText}. Only modify files matching those prefixes. If the change truly needs another file, do NOT edit it — report the exact file and required change in your final summary so the user/planning session can approve a follow-up.\nIf the user approves expanding this work session's writable scope, the user can reply directly in THIS work session with a line starting with "Handoff-Writable-Paths: " followed by a JSON array of the existing paths plus the newly allowed paths (e.g. ${WRITABLE_PATHS_LINE_PREFIX}${JSON.stringify(exampleNext.length > 0 ? exampleNext : [rel || 'docs/NewFile.md'])}); a later genuine user message with a valid Handoff-Writable-Paths array overrides the earlier scope without spawning a new session. Never use pwsh/python or shell scripts to bypass this guard.`,
			}
		}
	}
	return null
}
