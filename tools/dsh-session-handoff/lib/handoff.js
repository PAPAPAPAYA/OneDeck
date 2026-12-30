// Status: active
// Evidence: tools/dsh-session-handoff/tests/handoff.test.js
// Note: Pure prompt, handoff-identity, and writable-scope helpers for the work-session handoff plugin.

import path from 'node:path'

export const HANDOFF_PROMPT_PREFIX = '[Work session handoff — spawned by planning session '
export const WRITABLE_PATHS_LINE_PREFIX = 'Handoff-Writable-Paths: '
export const DELEGATION_TOOL_NAMES = new Set(['start_work_session', 'subagent', 'subagent_fork', 'glm_executor'])
const MAX_CACHE_ENTRIES = 512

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
			: `- Write/edit/apply_patch/script tools may only touch files under the Handoff-Writable-Paths prefixes (${writablePaths.join(', ')}). Do not write outside them, including via pwsh; if an unlisted file is truly required, report the exact path in your final reply instead.`)
	}
	lines.push(
		'- Execute this brief directly. Do not redo broad planning, spawn subagents/other work sessions, or re-scan the whole repo; read only the files needed for the listed scope.',
		'- You inherit no claims: before your first edit, make ONE claim_acquire (task <= 120 chars, wait: {mode: "block", timeoutSeconds: 600}) covering ALL Scope files (or narrow parent dirs) plus every Unity `editor` label you will need (e.g. execute_code, run_tests, refresh_unity). Do not split into separate claims or release-and-reacquire to extend scope (a session holding a claim cannot queue for more); hold the single claim until verification and brief-requested commits are done, then call claim_release once.',
		'- Follow the project AGENTS.md rules (CRLF + UTF-8 + Tab leading indent, verify paths/APIs before invoking, `SaveOpenScenes()` before `run_tests`, `refresh_unity` after `.cs` edits). For git commits/pushes, the Git rules in this brief take precedence: if the brief forbids git mutations or requires user Play eye-check first, obey that strictly and leave changes uncommitted; only when the brief leaves commit policy to default, commit only this task files and push to `main` after verification passes.',
		'- If a `mcp__unity__*` call fails with `unknown tool` right after compilation / `refresh_unity` / `AssetDatabase.Refresh` (a known multi-second domain-reload window), retry the exact same tool call on the next step instead of switching to `pwsh`, hand-rolled HTTP, or self-written scripts.',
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

export function parseHandoffFromEvents(events) {
	if (!Array.isArray(events)) return null
	for (const event of events) {
		const text = textOfUserMessage(event)
		if (!text.startsWith(HANDOFF_PROMPT_PREFIX)) continue
		let writablePaths = null
		for (const rawLine of text.split(/\r?\n/)) {
			if (!rawLine.startsWith(WRITABLE_PATHS_LINE_PREFIX)) continue
			try {
				const parsed = JSON.parse(rawLine.slice(WRITABLE_PATHS_LINE_PREFIX.length))
				if (Array.isArray(parsed) && parsed.every(p => typeof p === 'string')) {
					writablePaths = parsed.map(p => p.replace(/\\/g, '/').replace(/\/+$/, '') || '.')
				}
			} catch {
				// Malformed scope line keeps the permissive default rather than locking the session.
			}
			break
		}
		return { isWorkSession: true, writablePaths }
	}
	return null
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

	return async function resolveWorkSession(session) {
		if (!session || typeof session !== 'object') return null
		const key = session.header?.id || session.id || session
		const cached = cache.get(key)
		if (cached && cached.complete) return cached.result

		let events = []
		try {
			events = (await readEventsAsync(session)) || []
		} catch {
			return null
		}
		const result = parseHandoffFromEvents(events)
		// Only cache a negative verdict once a real user prompt has been committed,
		// because execution prompts are appended asynchronously during creation.
		const sawUserPrompt = Array.isArray(events) && events.some(e => e?.type === 'user/message' && (!e.data?.source?.kind || e.data.source.kind === 'user'))
		remember(key, { complete: Boolean(result) || sawUserPrompt, result })
		return result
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
	const baseCwd = cwd || process.cwd()
	for (const target of targets) {
		const abs = path.resolve(baseCwd, target)
		const rel = path.relative(path.resolve(baseCwd), abs).replace(/\\/g, '/')
		const outsideWorkspace = rel.startsWith('..') || path.isAbsolute(rel)
		if (info.writablePaths.length === 0 || outsideWorkspace || !isPathWithinAllowed(rel, info.writablePaths)) {
			const allowedText = info.writablePaths.length > 0 ? info.writablePaths.join(', ') : '(none — this work session is read-only)'
			return {
				ruleId: 'handoff.writable-scope',
				reason: `Write target "${target}" is outside this work session's declared writable_paths: ${allowedText}. Only modify files matching those prefixes. If the change truly needs another file, do NOT edit it — report the exact file and required change in your final summary so the user/planning session can approve a follow-up.`,
			}
		}
	}
	return null
}
