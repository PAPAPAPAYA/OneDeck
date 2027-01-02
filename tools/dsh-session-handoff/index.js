// Status: active
// Evidence: tools/dsh-session-handoff/tests/handoff.test.js; AGENTS.md
// Note: start_work_session tool plus work-session pre-execute guard (no delegation; optional writable_paths scope).

import { randomUUID } from 'node:crypto'
import { existsSync, readdirSync } from 'node:fs'
import path from 'node:path'
import {
	buildHandoffPrompt,
	createWorkSessionResolver,
	evaluateWorkSessionToolCall,
	findMissingCompanionTests,
	findSuspiciousWritableEntry,
	findWritableOverlaps,
	normalizeWritablePathEntry,
} from './lib/handoff.js'

export const name = 'work-session-handoff'
export const inject = ['tools', 'sessionController', 'agents']

const DEFAULT_MIN_BRIEF_CHARS = 200
const MAX_TITLE_CHARS = 120

function renderResult(_args, value) {
	const head = typeof value?.message === 'string' && value.message.length > 0 ? value.message : JSON.stringify(value)
	return [{ type: 'text', text: `${head}\n\n${JSON.stringify(value, null, 2)}` }]
}

function nonBlank(value) {
	return typeof value === 'string' && value.trim().length > 0
}

function briefTitleOf(session) {
	try {
		if (typeof session?.title === 'string' && session.title.trim()) return session.title.trim().slice(0, 80)
		const events = typeof session?.snapshotEvents === 'function' ? session.snapshotEvents() : (Array.isArray(session?.events) ? session.events : [])
		const ev = events.find(e => e?.type === 'user/message' && typeof e.data?.content?.[0]?.text === 'string' && e.data.content[0].text.startsWith('[Work session handoff'))
		if (ev) {
			const line = ev.data.content[0].text.split(/\r?\n/).map(l => l.trim()).find(l => l && !l.startsWith('[Work session handoff') && !l.startsWith('Handoff-Writable-Paths:'))
			if (line) return line.slice(0, 80)
		}
	} catch {
		// Title extraction is best-effort only.
	}
	return ''
}

export function apply(ctx, rawConfig = {}) {
	const minBriefChars = Number.isInteger(rawConfig.minBriefChars) && rawConfig.minBriefChars > 0
		? rawConfig.minBriefChars
		: DEFAULT_MIN_BRIEF_CHARS
	const guardEnabled = rawConfig.guardEnabled !== false
	const resolveWorkSession = createWorkSessionResolver()

	const definition = {
		name: 'start_work_session',
		host: 'independent',
		description: [
			'Spawn a brand-new independent execution Session in the current workspace to carry out an already-decided plan, and deliver the construction brief to it immediately.',
			'Use after planning is done and the user wants execution separated from the planning context (or explicitly asks to start a new work session). Do NOT use for simple Q&A, read-only status checks, or tiny one-line edits.',
			'The new Session starts with a clean context (no planning chat history), so `brief` MUST be self-contained: goal, exact files/scope, constraints & non-goals, acceptance criteria, and verification steps.',
			'Execution Sessions are guarded: they cannot spawn subagents or further work sessions, and when `writable_paths` is provided their write/edit/apply_patch/script calls are restricted to those prefixes.',
			'Before calling, release any `claim_acquire` file/editor claims you hold so the execution Session does not block on your claims. Execution Sessions short-hold file claims only during editing and short-hold Unity editor slot claims (<=120s block, released immediately after the bounded Unity batch, never parking for locks). When `Scope` lists exact files, also pass them as `writable_paths` to constrain writes; start_work_session refuses writable_paths overlaps with running work sessions (pass allow_writable_overlap: true only with explicit user approval) and rejects truncated filename fragments.',
			'Returns immediately once the brief is accepted (non-blocking); the user can open the new Session in the sidebar. Optionally override `reasoning_effort` or `provider`/`model` for the execution Session only (never changes the global default).',
		].join(' '),
		parameters: {
			type: 'object',
			additionalProperties: false,
			properties: {
				title: {
					type: 'string',
					description: 'Short session title (1..120 characters), e.g. "Implement shop slot cap".',
				},
				brief: {
					type: 'string',
					description: `Self-contained Markdown construction brief (at least ${minBriefChars} non-whitespace chars): Goal / Scope (files) / Constraints & Non-goals / Acceptance criteria / Verification commands or Unity checks.`,
				},
				writable_paths: {
					type: 'array',
					items: { type: 'string' },
					description: 'Optional workspace-relative file or directory prefixes (relative to the target cwd) that write/edit/apply_patch/script tools may modify. Omit for normal writable execution (no-delegation guard still applies). Pass ["Assets/Scripts/Foo.cs"] to restrict edits to specific files, or [] for read-only work sessions. Must be full file paths or existing directory paths — truncated filename prefixes of existing siblings are rejected. Explicit .cs source entries also expect their existing companion *Tests.cs files in scope unless allow_missing_companion_tests: true; nonexistent extensionless filename prefixes of sibling files are rejected.',
				},
				allow_writable_overlap: {
					type: 'boolean',
					description: 'Default false: refuse to start when a running handoff work session in the same cwd has overlapping writable_paths prefixes (or permissive scope). Prefix overlap is path-boundary aware (Foo.cs and Foo.cs.meta do not overlap; docs and docs/PlanIndex.md do) and shared generated indexes (docs/PlanIndex.md, docs/ToolIndex.md, docs/RegressionChecklist.md) also count as overlapping. Pass true ONLY when the user explicitly approves parallel overlap.',
				},
				allow_missing_companion_tests: {
					type: 'boolean',
					description: 'Default false: when writable_paths lists explicit .cs source file(s) and omits their existing companion *Tests.cs/*Test.cs file(s) (sibling or under Assets/Scripts/Editor/Tests), start_work_session refuses BEFORE session creation and returns missing_companion_tests. Include those exact test paths in writable_paths and brief Scope when behavior/assertions may change (prevents mid-task handoff.writable-scope blocks). Pass true only when intentionally leaving tests untouched (e.g. read-only/comment-only change or a running peer work session owns the test files).',
				},
				cwd: {
					type: 'string',
					description: 'Working directory for the new Session. Defaults to the calling Session cwd.',
				},
				inherit_model: {
					type: 'boolean',
					description: 'Inherit the calling Session provider/model/effort when not explicitly overridden. Default true.',
				},
				provider: {
					type: 'string',
					description: 'Optional provider route override for the new Session (requires model unless inherited).',
				},
				model: {
					type: 'string',
					description: 'Optional model id override for the new Session.',
				},
				reasoning_effort: {
					type: 'string',
					description: 'Optional adapter reasoning effort id (e.g. low, medium, high, max) applied ONLY to the new Session.',
				},
				agent_preset: {
					type: 'string',
					description: 'Optional agent preset id for the new Session (defaults to deployment default).',
				},
			},
			required: ['title', 'brief'],
		},
		output: {
			schema: { type: 'object', additionalProperties: true },
			render: renderResult,
		},
		async execute(rawArgs, exec) {
			const args = rawArgs && typeof rawArgs === 'object' ? rawArgs : {}
			const caller = exec && exec.agent ? exec.agent : undefined
			if (!caller) {
				return { ok: false, message: 'start_work_session requires a calling agent session.' }
			}
			const header = caller.session && caller.session.header ? caller.session.header : {}
			if (header.origin === 'subagent') {
				return { ok: false, message: 'Subagents cannot spawn independent work sessions. Return your findings to the root session instead.' }
			}
			if (guardEnabled && caller.session) {
				const selfInfo = await resolveWorkSession(caller.session)
				if (selfInfo?.isWorkSession) {
					return { ok: false, message: 'This session is already a work session created via start_work_session. Execute the brief inline instead of spawning nested work sessions.' }
				}
			}

			const title = nonBlank(args.title) ? args.title.trim() : ''
			if (!title) {
				return { ok: false, message: 'title must be non-blank.' }
			}
			if (title.length > MAX_TITLE_CHARS) {
				return { ok: false, message: `title is ${title.length} chars; keep it within ${MAX_TITLE_CHARS} chars.` }
			}
			const brief = nonBlank(args.brief) ? args.brief.trim() : ''
			if (brief.length < minBriefChars) {
				return {
					ok: false,
					message: `brief is only ${brief.length} chars (minimum ${minBriefChars}). Write a self-contained brief with Goal, Scope (files), Constraints/Non-goals, Acceptance criteria, and Verification steps — the new Session does NOT inherit this chat.`,
				}
			}

			const cwd = nonBlank(args.cwd) ? args.cwd.trim() : header.cwd
			let writablePaths = null
			if (args.writable_paths !== undefined) {
				if (!Array.isArray(args.writable_paths)) {
					return { ok: false, message: 'writable_paths must be an array of workspace-relative file or directory prefixes (or omitted).' }
				}
				const normalized = []
				const baseCwd = cwd || process.cwd()
				for (const rawEntry of args.writable_paths) {
					const item = normalizeWritablePathEntry(rawEntry, baseCwd)
					if (item.error) {
						return { ok: false, message: `${item.error} Pass paths relative to cwd (or inside it), e.g. "Assets/Scripts/Foo.cs".` }
					}
					const suspicious = findSuspiciousWritableEntry(path.resolve(baseCwd, rawEntry), { existsSync, readdirSync })
					if (suspicious) {
						return {
							ok: false,
							suspicious_entry: item.value,
							sibling_matches: suspicious.matches,
							message: `writable_paths entry "${rawEntry}" looks like a truncated filename prefix: no exact file or directory named "${suspicious.base}" exists in "${suspicious.parent}", but matching sibling file(s) exist: ${suspicious.matches.join(', ')}${suspicious.total > suspicious.matches.length ? ` (and ${suspicious.total - suspicious.matches.length} more)` : ''}. Pass the full file path including its complete name and extension (e.g. ".../SettleMetaTileBackShadowTests.cs"), or pass an explicitly existing directory path.`,
						}
					}
					if (!normalized.includes(item.value)) normalized.push(item.value)
				}
				writablePaths = normalized
			}

			const missingCompanionTests = findMissingCompanionTests(writablePaths, cwd || header.cwd || process.cwd(), { existsSync, readdirSync })

			if (Array.isArray(writablePaths) && writablePaths.length > 0 && args.allow_writable_overlap !== true) {
				const cwdForOverlap = cwd || header.cwd || process.cwd()
				const foldCwd = p => {
					const r = path.resolve(p)
					return process.platform === 'win32' ? r.toLowerCase() : r
				}
				const targetCwdKey = foldCwd(cwdForOverlap)
				const agentsList = typeof ctx.agents?.list === 'function' ? ctx.agents.list() : []
				const overlapWith = []
				for (const other of Array.isArray(agentsList) ? agentsList : []) {
					if (!other || typeof other !== 'object' || !other.session) continue
					const otherId = other.id || other.session.header?.id
					if (!otherId || (caller.id && otherId === caller.id)) continue
					if (other.status !== 'running') continue
					const otherCwd = other.session.header?.cwd || other.header?.cwd
					if (!otherCwd || foldCwd(otherCwd) !== targetCwdKey) continue
					const otherInfo = await resolveWorkSession(other.session)
					if (!otherInfo?.isWorkSession) continue
					let overlaps
					if (otherInfo.writablePaths === null) {
						overlaps = writablePaths.map(p => ({ existing: '(unrestricted writable_paths)', requested: p }))
					} else if (Array.isArray(otherInfo.writablePaths) && otherInfo.writablePaths.length > 0) {
						overlaps = findWritableOverlaps(otherInfo.writablePaths, writablePaths).map(pair => ({ existing: pair.a, requested: pair.b }))
					} else {
						overlaps = []
					}
					if (overlaps.length > 0) {
						overlapWith.push({
							session_id: otherId,
							title: briefTitleOf(other.session) || other.title || otherId,
							overlaps,
						})
					}
				}
				if (overlapWith.length > 0) {
					return {
						ok: false,
						overlap_with: overlapWith,
						message: `Refusing to start work session "${title}" because its writable_paths overlap with running work session(s) in the same workspace: ${overlapWith.map(o => `${o.session_id} (${o.title})`).join('; ')}. This includes overlapping directory/file prefixes, permissive (unrestricted) work sessions, and shared generated indexes (docs/PlanIndex.md, docs/ToolIndex.md, docs/RegressionChecklist.md). Follow the Parallel handoff dependency rule: wait for that session to finish and commit to main before starting this one, or narrow writable_paths to disjoint files. Pass allow_writable_overlap: true ONLY if the user explicitly approved parallel overlap.`,
					}
				}
			}

			if (missingCompanionTests.length > 0 && args.allow_missing_companion_tests !== true) {
				return {
					ok: false,
					missing_companion_tests: missingCompanionTests,
					message: `Refusing to start work session "${title}" before session creation: writable_paths lists explicit .cs source file(s) whose existing companion test file(s) are not in scope: ${missingCompanionTests.join(', ')}. Add these exact test paths to BOTH the brief Scope and writable_paths when tests may need updates or runs; otherwise the worker will hit mid-task handoff.writable-scope denials and need a costly follow-up work session. If tests are deliberately left untouched (e.g. a read-only/comment-only change, or another running work session owns those test files), pass allow_missing_companion_tests: true and omit those test paths from writable_paths.`,
				}
			}

			const createReq = {
				...(cwd ? { cwd } : {}),
				...(nonBlank(args.agent_preset) ? { agentPreset: args.agent_preset.trim() } : {}),
			}

			let created
			try {
				created = await ctx.sessionController.create(createReq)
			} catch (err) {
				return { ok: false, message: `Failed to create work session: ${String(err?.message || err)}` }
			}
			const sessionId = created && created.sessionId
			if (!sessionId) {
				return { ok: false, message: 'sessionController.create returned no sessionId.' }
			}

			const resolved = await ctx.sessionController.resolveAgent(sessionId)
			if (!resolved || 'error' in resolved) {
				return {
					ok: false,
					session_id: sessionId,
					message: `Session ${sessionId} was created, but its Agent could not be resolved: ${resolved?.error?.message || 'unknown error'}. Open it from the sidebar or retry prompt delivery.`,
				}
			}
			const agent = resolved.agent

			// Session-local model selection only; never call sessionController.selectModel (writes global default).
			const inherit = args.inherit_model !== false
			const base = inherit && agent.model && typeof agent.model.current === 'function' ? agent.model.current() : undefined
			const provider = nonBlank(args.provider) ? args.provider.trim() : base?.provider
			const model = nonBlank(args.model) ? args.model.trim() : base?.model
			const requestedEffort = nonBlank(args.reasoning_effort) ? args.reasoning_effort.trim() : base?.reasoningEffort
			let appliedSelection
			let modelNote = ''
			if (provider && model && agent.model && typeof agent.model.select === 'function') {
				const selection = {
					provider,
					model,
					...(requestedEffort ? { reasoningEffort: requestedEffort } : {}),
				}
				try {
					agent.model.select(selection)
					appliedSelection = selection
				} catch (err) {
					const fallback = { provider, model }
					agent.model.select(fallback)
					appliedSelection = fallback
					modelNote = ` Reasoning effort "${requestedEffort}" was rejected (${String(err?.message || err)}); using model default effort.`
				}
			} else if (nonBlank(args.reasoning_effort)) {
				return {
					ok: false,
					session_id: sessionId,
					message: `Session ${sessionId} was created, but reasoning_effort could not be applied without a provider/model route (inherit_model=${inherit}, base resolved=${Boolean(base)}). Brief was NOT sent to avoid wrong-model execution.`,
				}
			}

			try {
				await ctx.sessionController.rename({ sessionId, title })
			} catch {
				// Title is cosmetic; never fail prompt delivery over a rename error.
			}

			const promptText = buildHandoffPrompt(caller.id, brief, writablePaths)

			try {
				await ctx.sessionController.prompt(
					{
						requestId: randomUUID(),
						sessionId,
						mode: 'queue',
						content: [{ type: 'text', text: promptText }],
					},
					exec.signal || new AbortController().signal,
				)
			} catch (err) {
				return {
					ok: false,
					session_id: sessionId,
					title,
					message: `Session "${title}" (${sessionId}) was created and configured, but prompt delivery failed: ${String(err?.message || err)}. Do NOT create another session blindly; open this session or send the brief with session_send_message.`,
				}
			}

			return {
				ok: true,
				session_id: sessionId,
				title,
				cwd: cwd || '',
				writable_paths: writablePaths,
				...(missingCompanionTests.length > 0 ? { missing_companion_tests: missingCompanionTests } : {}),
				model: appliedSelection || null,
				message: `Work session "${title}" started (id: ${sessionId}). Brief accepted and queued for execution; open it in the sidebar to watch or steer it.${modelNote} Remember to release any planning-session claims on the same files.`,
			}
		},
	}

	ctx.effect(() => {
		const dispose = ctx.tools.register(definition)
		return () => {
			dispose()
		}
	})

	if (guardEnabled) {
		ctx.effect(() => {
			const disposeGuard = ctx.on('tools/pre-execute', async (exec, next) => {
				try {
					if (!exec || typeof exec.name !== 'string' || !exec.agent?.session) return next()
					const info = await resolveWorkSession(exec.agent.session)
					if (!info || !info.isWorkSession) return next()
					const cwd = exec.agent.session.header?.cwd || process.cwd()
					const hit = evaluateWorkSessionToolCall(exec.name, exec.arguments, info, cwd)
					if (hit) {
						return { kind: 'deny', reason: `[work-session-handoff:${hit.ruleId}] ${hit.reason}` }
					}
					return next()
				} catch {
					// Fail open: guard bugs must never wedge tool execution.
					return next()
				}
			})
			return () => {
				disposeGuard()
			}
		})
	}
}
