// Status: active
// Evidence: docs/ClaimBroker.md; tools/dsh-claim-broker/package.json
// Note: Core claim state machine, path overlap normalization, FIFO queueing and park/offer logic.

import fs from 'node:fs'
import path from 'node:path'
import { randomUUID } from 'node:crypto'

export const GUARD_MODES = Object.freeze(['off', 'audit', 'conflict', 'strict'])
export const CLAIM_TOOL_NAMES = Object.freeze([
	'claim_acquire',
	'claim_release',
	'claim_wait_cancel',
	'claim_list',
	'claim_accept',
	'unity_play_lock',
])

// These names are Unity MCP / DSH MCP tool names observed in this workspace. A deployment can replace the list with config.editorTools.
// Read-only tools (read_console, manage_camera, unity_reflect, unity_docs) are deliberately absent so Play Mode can be inspected safely.
export const DEFAULT_EDITOR_TOOLS = Object.freeze([
	'execute_code',
	'run_tests',
	'refresh_unity',
	'manage_editor',
	'create_script',
	'delete_script',
	'script_apply_edits',
	'apply_text_edits',
	'manage_scene',
	'manage_asset',
	'manage_gameobject',
	'manage_prefab',
	'manage_prefabs',
	'manage_script',
	'manage_shader',
	'manage_animation',
	'manage_components',
	'manage_scriptable_object',
	'manage_texture',
	'manage_package',
])

const MCP_UNITY_PREFIX = 'mcp__unity__'
const PLAY_HEARTBEAT_MAX_AGE_MS = 60000
const DEFAULT_PLAY_OWNER_INTENT_WINDOW_MS = 60000
const PLAY_LOCK_MANAGE_ACTIONS = new Set(['stop', 'play', 'pause', 'deploy_package', 'restore_package'])
const PLAY_LOCK_SCRIPT_TOOLS = new Set(['create_script', 'delete_script', 'script_apply_edits', 'apply_text_edits'])
const PLAY_LOCK_SOURCE_EXT_RE = /\.(?:cs|asmdef|asmref)$/i
const ENTER_PLAY_CODE_RE = /EditorApplication\s*\.\s*(isPlaying\s*=\s*true|EnterPlaymode)\b/
const DISRUPT_PLAY_CODE_RES = Object.freeze([
	/EditorApplication\s*\.\s*isPlaying\s*=/,
	/EditorApplication\s*\.\s*(EnterPlaymode|ExitPlaymode|Stop)\b/,
	/AssetDatabase\s*\.\s*Refresh\s*\(/,
	/EditorSceneManager\s*\.\s*(OpenScene|LoadSceneInPlayMode)\b/,
])

function baseToolName(toolName) {
	if (typeof toolName !== 'string') return toolName
	return toolName.startsWith(MCP_UNITY_PREFIX) ? toolName.slice(MCP_UNITY_PREFIX.length) : toolName
}

export class ClaimError extends Error {
	constructor(code, message) {
		super(`[${code}] ${message}`)
		this.name = 'ClaimError'
		this.code = code
	}
}

function invalid(code, message) {
	return new ClaimError(code, message)
}

function iso(ms) {
	return new Date(ms).toISOString()
}

function sortedUnique(values) {
	return [...new Set(values)].sort((a, b) => a.localeCompare(b))
}

function isProcessAlive(pid) {
	try {
		process.kill(pid, 0)
		return true
	} catch (err) {
		return err && err.code === 'EPERM'
	}
}

export function pathCovers(claimPath, targetPath) {
	const claim = claimPath.toLowerCase()
	const target = targetPath.toLowerCase()
	return claim === '.' || claim === target || target.startsWith(`${claim}/`)
}

export function filesOverlap(left, right) {
	return left.some(a => right.some(b => pathCovers(a, b) || pathCovers(b, a)))
}

export function resourcesOverlap(left, right) {
	const leftEditor = (left.editor ?? []).length > 0
	const rightEditor = (right.editor ?? []).length > 0
	return (leftEditor && rightEditor) || filesOverlap(left.files ?? [], right.files ?? [])
}

export function normalizeTask(value) {
	if (typeof value !== 'string') {
		throw invalid('CLAIM_INVALID_ARGUMENT', 'task must be a non-empty single-line string.')
	}
	const task = value.trim().replace(/\s+/g, ' ')
	if (task.length === 0 || task.length > 120) {
		throw invalid('CLAIM_INVALID_ARGUMENT', 'task must be 1..120 characters on one line.')
	}
	return task
}

export function normalizeEditor(value) {
	if (value === undefined || value === null) return []
	if (!Array.isArray(value)) {
		throw invalid('CLAIM_INVALID_ARGUMENT', 'editor must be an array of non-empty labels.')
	}
	if (value.length > 16) {
		throw invalid('CLAIM_INVALID_ARGUMENT', 'editor accepts at most 16 labels.')
	}
	const labels = []
	for (const raw of value) {
		if (typeof raw !== 'string') {
			throw invalid('CLAIM_INVALID_ARGUMENT', 'editor labels must be strings.')
		}
		const label = raw.trim()
		if (label.length === 0 || label.length > 40) {
			throw invalid('CLAIM_INVALID_ARGUMENT', 'editor labels must be 1..40 characters.')
		}
		labels.push(label)
	}
	return sortedUnique(labels)
}

export function normalizeWait(value) {
	if (value === undefined || value === null) return undefined
	if (typeof value !== 'object' || Array.isArray(value)) {
		throw invalid('CLAIM_INVALID_ARGUMENT', 'wait must be {mode:"block"} or {mode:"park"}.')
	}
	if (value.mode === 'block') {
		const timeoutSeconds = value.timeoutSeconds === undefined ? 120 : value.timeoutSeconds
		if (!Number.isInteger(timeoutSeconds) || timeoutSeconds < 1 || timeoutSeconds > 600) {
			throw invalid('CLAIM_INVALID_ARGUMENT', 'wait.timeoutSeconds must be an integer from 1 to 600.')
		}
		if (value.expiresInSeconds !== undefined) {
			throw invalid('CLAIM_INVALID_ARGUMENT', 'expiresInSeconds is only valid for wait.mode "park".')
		}
		return { mode: 'block', timeoutSeconds }
	}
	if (value.mode === 'park') {
		const expiresInSeconds = value.expiresInSeconds === undefined ? 1800 : value.expiresInSeconds
		if (!Number.isInteger(expiresInSeconds) || expiresInSeconds < 60 || expiresInSeconds > 14400) {
			throw invalid('CLAIM_INVALID_ARGUMENT', 'wait.expiresInSeconds must be an integer from 60 to 14400.')
		}
		if (value.timeoutSeconds !== undefined) {
			throw invalid('CLAIM_INVALID_ARGUMENT', 'timeoutSeconds is only valid for wait.mode "block".')
		}
		return { mode: 'park', expiresInSeconds }
	}
	throw invalid('CLAIM_INVALID_ARGUMENT', 'wait.mode must be "block" or "park".')
}

export function readLegacyClaims(registryDir) {
	const legacy = []
	let names
	try {
		names = fs.readdirSync(registryDir).filter(name => name.endsWith('.md')).sort()
	} catch {
		return legacy
	}
	for (const name of names) {
		let text
		try {
			text = fs.readFileSync(path.join(registryDir, name), 'utf8')
		} catch {
			continue
		}
		if (!text.startsWith('# Claim')) continue
		let task = ''
		let editorRaw = 'no'
		const files = []
		let inFiles = false
		for (const line of text.split(/\r?\n/)) {
			const taskMatch = /^- task:\s*(.*)$/.exec(line)
			if (taskMatch) {
				task = taskMatch[1].trim()
				inFiles = false
				continue
			}
			if (/^- files:\s*$/.test(line)) {
				inFiles = true
				continue
			}
			if (/^- editor:\s*(.*)$/.test(line)) {
				editorRaw = line.replace(/^- editor:\s*/, '').trim() || 'no'
				inFiles = false
				continue
			}
			if (inFiles) {
				const fileMatch = /^\s*[-*]\s+(.+?)\s*$/.exec(line)
				if (fileMatch) files.push(fileMatch[1].replace(/^`|`$/g, ''))
			}
		}
		if (files.length === 0 && editorRaw === 'no') continue
		legacy.push({
			file: name,
			task,
			files,
			editor: editorRaw === 'no' ? [] : editorRaw.split(/\s*[,/]\s*/).filter(Boolean),
		})
	}
	return legacy
}

export class ClaimBroker {
	constructor(options = {}) {
		if (typeof options.root !== 'string' || options.root.length === 0) {
			throw new Error('ClaimBroker requires a workspace root.')
		}
		this.root = path.resolve(options.root)
		this.registryDir = options.registryDir ? path.resolve(options.registryDir) : path.join(this.root, '.agent_registry')
		this.dataDir = options.dataDir ? path.resolve(options.dataDir) : path.join(this.registryDir, 'broker')
		this.statePath = path.join(this.dataDir, 'state.json')
		this.auditPath = path.join(this.dataDir, 'audit.jsonl')
		this.lockPath = path.join(this.dataDir, 'host.lock')
		this.persist = options.persist !== false
		this.lockEnabled = options.lock !== false
		this.now = options.now ?? (() => Date.now())
		this.setTimer = options.setTimer ?? ((fn, ms) => {
			const handle = setTimeout(fn, ms)
			if (handle && typeof handle.unref === 'function') handle.unref()
			return handle
		})
		this.clearTimer = options.clearTimer ?? ((handle) => clearTimeout(handle))
		this.wake = options.wake ?? (async () => ({ ok: false, error: 'wake_not_configured' }))
		this.guardMode = options.guardMode ?? 'conflict'
		if (!GUARD_MODES.includes(this.guardMode)) {
			throw new Error(`ClaimBroker guardMode must be one of: ${GUARD_MODES.join(', ')}.`)
		}
		this.editorTools = new Set(Array.from(options.editorTools ?? DEFAULT_EDITOR_TOOLS, baseToolName))
		this.playOwnerSessionId = null
		this.playLockReleasedForCurrentRun = false
		this.playOwnerIntentSessionId = null
		this.playOwnerIntentAt = null
		this.playOwnerIntentWindowMs = (
			Number.isFinite(options.playOwnerIntentWindowMs) && options.playOwnerIntentWindowMs > 0
				? options.playOwnerIntentWindowMs
				: DEFAULT_PLAY_OWNER_INTENT_WINDOW_MS
		)
		this.playLockStatePath = path.join(this.root, 'Library', 'onedeck-play-state.json')
		this._playObservedPlaying = false
		this.offerTtlMs = options.offerTtlMs ?? 120000
		this.instanceId = options.instanceId ?? randomUUID()
		this.pid = options.pid ?? process.pid
		this.epoch = randomUUID()
		this.active = true
		this.hasLock = false
		this.inactiveReason = null
		this.ioError = null
		this.claims = new Map()
		this.waiters = new Map()
		this.nextSeq = 1
		this._disposed = false
		this._initialize()
	}

	_initialize() {
		if (!this.persist) return
		try {
			fs.mkdirSync(this.dataDir, { recursive: true })
		} catch (err) {
			this._recordIoError(err)
			return
		}
		if (this.lockEnabled) {
			try {
				if (!this._acquireLock()) {
					this.active = false
					return
				}
			} catch (err) {
				this._recordIoError(err)
			}
		}
		this._audit('broker_started', { epoch: this.epoch, pid: this.pid })
		this._persist()
	}

	_acquireLock() {
		for (let attempt = 0; attempt < 2; attempt += 1) {
			try {
				fs.writeFileSync(
					this.lockPath,
					`${JSON.stringify({ pid: this.pid, instanceId: this.instanceId, startedAt: iso(this.now()) })}\n`,
					{ flag: 'wx' },
				)
				this.hasLock = true
				return true
			} catch (err) {
				if (err.code !== 'EEXIST') throw err
				let info = null
				try {
					info = JSON.parse(fs.readFileSync(this.lockPath, 'utf8'))
				} catch {
					info = null
				}
				if (info && Number.isInteger(info.pid) && info.pid !== this.pid && isProcessAlive(info.pid)) {
					this.inactiveReason = `[claim-broker] Another DSH host (pid ${info.pid}) owns ${this.lockPath}. This host will not coordinate claims for this workspace.`
					return false
				}
				try {
					fs.unlinkSync(this.lockPath)
				} catch (unlinkErr) {
					if (unlinkErr.code === 'ENOENT') continue
					throw unlinkErr
				}
			}
		}
		return false
	}

	_releaseLock() {
		try {
			const info = JSON.parse(fs.readFileSync(this.lockPath, 'utf8'))
			if (info && info.instanceId === this.instanceId) fs.unlinkSync(this.lockPath)
		} catch {
			// A missing or replaced lock already belongs to someone else; never remove it.
		}
		this.hasLock = false
	}

	_recordIoError(err) {
		this.ioError = err instanceof Error ? err.message : String(err)
	}

	_audit(type, data = {}) {
		if (!this.persist) return
		try {
			fs.mkdirSync(this.dataDir, { recursive: true })
			fs.appendFileSync(
				this.auditPath,
				`${JSON.stringify({ at: iso(this.now()), type, ...data })}\n`,
			)
		} catch (err) {
			this._recordIoError(err)
		}
	}

	_snapshot() {
		const claims = [...this.claims.values()]
			.sort((a, b) => a.createdAt - b.createdAt || a.claimId.localeCompare(b.claimId))
			.map(claim => ({
				claimId: claim.claimId,
				ownerSessionId: claim.ownerSessionId,
				task: claim.task,
				files: [...claim.files],
				editor: [...claim.editor],
				createdAt: iso(claim.createdAt),
			}))
		const waiters = [...this.waiters.values()]
			.sort((a, b) => a.seq - b.seq)
			.map(waiter => ({
				waiterId: waiter.waiterId,
				ownerSessionId: waiter.ownerSessionId,
				task: waiter.task,
				files: [...waiter.files],
				editor: [...waiter.editor],
				mode: waiter.mode,
				state: waiter.state,
				seq: waiter.seq,
				createdAt: iso(waiter.createdAt),
				expiresAt: waiter.expiresAt === null || waiter.expiresAt === undefined ? null : iso(waiter.expiresAt),
				offerExpiresAt: waiter.offerExpiresAt === null || waiter.offerExpiresAt === undefined ? null : iso(waiter.offerExpiresAt),
			}))
		return {
			version: 1,
			epoch: this.epoch,
			workspaceRoot: this.root,
			updatedAt: iso(this.now()),
			claims,
			waiters,
		}
	}

	_persist() {
		if (!this.persist || !this.active) return
		try {
			fs.mkdirSync(this.dataDir, { recursive: true })
			const tempPath = `${this.statePath}.${process.pid}.tmp`
			fs.writeFileSync(tempPath, `${JSON.stringify(this._snapshot(), null, 2)}\n`)
			fs.renameSync(tempPath, this.statePath)
		} catch (err) {
			this._recordIoError(err)
		}
	}

	_normalizeFiles(rawFiles) {
		if (rawFiles === undefined || rawFiles === null) return []
		if (!Array.isArray(rawFiles)) {
			throw invalid('CLAIM_INVALID_ARGUMENT', 'files must be an array of workspace-relative paths.')
		}
		if (rawFiles.length > 64) {
			throw invalid('CLAIM_INVALID_ARGUMENT', 'files accepts at most 64 paths per call.')
		}
		const result = []
		const seen = new Set()
		for (const raw of rawFiles) {
			if (typeof raw !== 'string') {
				throw invalid('CLAIM_INVALID_ARGUMENT', 'files entries must be strings.')
			}
			const value = raw.trim()
			if (value.length === 0 || value.includes('\0')) {
				throw invalid('CLAIM_INVALID_ARGUMENT', 'files entries must be non-empty valid paths.')
			}
			const absolute = path.resolve(this.root, value)
			const relative = path.relative(this.root, absolute)
			if (relative === '..' || relative.startsWith(`..${path.sep}`) || path.isAbsolute(relative)) {
				throw invalid('CLAIM_OUTSIDE_WORKSPACE', `Path "${raw}" is outside the workspace root. Only workspace paths can be claimed.`)
			}
			const normalized = relative === '' ? '.' : relative.split(path.sep).join('/')
			const key = normalized.toLowerCase()
			if (!seen.has(key)) {
				seen.add(key)
				result.push(normalized)
			}
		}
		return result.sort((a, b) => a.localeCompare(b))
	}

	_claimByOwner(ownerSessionId) {
		for (const claim of this.claims.values()) {
			if (claim.ownerSessionId === ownerSessionId) return claim
		}
		return undefined
	}

	_waiterByOwner(ownerSessionId) {
		for (const waiter of this.waiters.values()) {
			if (waiter.ownerSessionId === ownerSessionId) return waiter
		}
		return undefined
	}

	_claimView(claim, viewerSessionId) {
		return {
			claimId: claim.claimId,
			ownerSessionId: claim.ownerSessionId,
			task: claim.task,
			files: [...claim.files],
			editor: [...claim.editor],
			createdAt: iso(claim.createdAt),
			isMine: claim.ownerSessionId === viewerSessionId,
		}
	}

	_waiterView(waiter, viewerSessionId) {
		return {
			waiterId: waiter.waiterId,
			ownerSessionId: waiter.ownerSessionId,
			task: waiter.task,
			files: [...waiter.files],
			editor: [...waiter.editor],
			mode: waiter.mode,
			state: waiter.state,
			queuePosition: waiter.seq,
			createdAt: iso(waiter.createdAt),
			expiresAt: waiter.expiresAt === null || waiter.expiresAt === undefined ? null : iso(waiter.expiresAt),
			offerExpiresAt: waiter.offerExpiresAt === null || waiter.offerExpiresAt === undefined ? null : iso(waiter.offerExpiresAt),
			isMine: waiter.ownerSessionId === viewerSessionId,
		}
	}

	_blockerViewsForRequest(files, editor, options = {}) {
		const { ignoreClaimId, ignoreOwnerSessionId, includeWaiting = true } = options
		const out = []
		for (const claim of this.claims.values()) {
			if (ignoreClaimId && claim.claimId === ignoreClaimId) continue
			if (ignoreOwnerSessionId && claim.ownerSessionId === ignoreOwnerSessionId) continue
			if (resourcesOverlap(claim, { files, editor })) {
				out.push({ kind: 'claim', ...this._claimView(claim) })
			}
		}
		for (const waiter of [...this.waiters.values()].sort((a, b) => a.seq - b.seq)) {
			if (ignoreOwnerSessionId && waiter.ownerSessionId === ignoreOwnerSessionId) continue
			if (!includeWaiting && waiter.state !== 'OFFERED') continue
			if (resourcesOverlap(waiter, { files, editor })) {
				out.push({ kind: 'waiter', ...this._waiterView(waiter) })
			}
		}
		return out
	}

	_canGrantNow(files, editor, seq, ignoreClaimId) {
		const request = { files, editor }
		for (const claim of this.claims.values()) {
			if (ignoreClaimId && claim.claimId === ignoreClaimId) continue
			if (resourcesOverlap(claim, request)) return false
		}
		for (const waiter of this.waiters.values()) {
			if (waiter.seq < seq && resourcesOverlap(waiter, request)) return false
		}
		return true
	}

	_describeTargets(files, editor) {
		const targets = []
		if (files.length > 0) targets.push(...files)
		if (editor.length > 0) targets.push(`editor:${editor.join(',')}`)
		return targets.join(', ')
	}

	_describeBlockers(blockers) {
		return blockers.map(blocker => {
			if (blocker.kind === 'claim') {
				return `claim ${blocker.claimId} by session ${blocker.ownerSessionId} (task: ${blocker.task})`
			}
			return `${blocker.state === 'OFFERED' ? 'offered reservation' : 'queued waiter'} ${blocker.waiterId} by session ${blocker.ownerSessionId} (task: ${blocker.task})`
		}).join('; ')
	}

	_conflictMessage(blockers, files, editor) {
		const targets = this._describeTargets(files, editor)
		return `[CLAIM_CONFLICT] ${targets} is already held or queued: ${this._describeBlockers(blockers)}. Do not write it yet. Use claim_acquire with wait {mode:"block"} to wait in this turn, or {mode:"park"} (root sessions only) to get a followup wake-up, or choose other work.`
	}

	_newClaimId() {
		let id
		do {
			id = `claim-${randomUUID().slice(0, 8)}`
		} while (this.claims.has(id))
		return id
	}

	_newWaiterId() {
		let id
		do {
			id = `wait-${randomUUID().slice(0, 8)}`
		} while (this.waiters.has(id))
		return id
	}

	_createClaim(ownerSessionId, task, files, editor) {
		const claim = {
			claimId: this._newClaimId(),
			ownerSessionId,
			task,
			files: [...files],
			editor: [...editor],
			createdAt: this.now(),
		}
		this.claims.set(claim.claimId, claim)
		return claim
	}

	_inactiveResult() {
		return {
			status: 'BROKER_INACTIVE',
			message: this.inactiveReason ?? '[claim-broker] This Host is not the workspace broker owner.',
		}
	}

	async acquire(input = {}) {
		if (this._disposed) throw invalid('BROKER_DISPOSED', 'The claim broker has been disposed.')
		if (!this.active) return this._inactiveResult()
		const ownerSessionId = input.ownerSessionId
		if (typeof ownerSessionId !== 'string' || ownerSessionId.length === 0) {
			throw invalid('CLAIM_NO_AGENT', 'claim_acquire requires an agent session.')
		}
		if (input.signal && input.signal.aborted) {
			return { status: 'WAIT_CANCELED', message: '[claim-broker] The call was canceled before it was queued.' }
		}
		const files = this._normalizeFiles(input.files)
		const editor = normalizeEditor(input.editor)
		if (files.length === 0 && editor.length === 0) {
			throw invalid('CLAIM_INVALID_ARGUMENT', 'Provide at least one entry in files or editor.')
		}
		const wait = normalizeWait(input.wait)
		if (wait && wait.mode === 'park' && input.isSubagent === true) {
			throw new ClaimError('CLAIM_UNSUPPORTED_PARK', 'Subagent sessions cannot park: their turn must stay active. Use wait {mode:"block"} or end the subagent and ask again later.')
		}
		let task = input.task === undefined || input.task === null ? undefined : normalizeTask(input.task)

		const existingWaiter = this._waiterByOwner(ownerSessionId)
		if (existingWaiter) {
			return {
				status: 'ALREADY_WAITING',
				message: `[claim-broker] This session already has a ${existingWaiter.state} request (${existingWaiter.waiterId}). Use claim_accept for an OFFERED request, claim_wait_cancel to drop it, or wait for the original claim_acquire call to return.`,
				waiter: this._waiterView(existingWaiter, ownerSessionId),
			}
		}

		const own = this._claimByOwner(ownerSessionId)
		if (own) {
			if (task === undefined) task = own.task
			const filesCovered = files.every(file => own.files.some(candidate => pathCovers(candidate, file)))
			const editorCovered = editor.length === 0 || own.editor.length > 0
			if (filesCovered && editorCovered) {
				let changed = false
				for (const label of editor) {
					if (!own.editor.includes(label)) {
						own.editor.push(label)
						changed = true
					}
				}
				if (task !== own.task) {
					own.task = task
					changed = true
				}
				if (changed) {
					own.editor.sort((a, b) => a.localeCompare(b))
					this._audit('claim_extended', { claimId: own.claimId, ownerSessionId, files: [...files], editor: [...editor], idempotent: true })
					this._persist()
				}
				return {
					status: 'GRANTED',
					message: `[claim-broker] ${ownerSessionId} already owns this claim (${own.claimId}); it now covers the requested resources.`,
					claim: this._claimView(own, ownerSessionId),
					idempotent: true,
				}
			}
			const addedFiles = files.filter(file => !own.files.some(candidate => pathCovers(candidate, file)))
			const addedEditor = editor.length > 0 && own.editor.length === 0 ? editor : []
			const canExtend = this._canGrantNow(addedFiles, addedEditor, this.nextSeq, own.claimId)
			if (canExtend) {
				own.files = sortedUnique([...own.files, ...addedFiles])
				own.editor = sortedUnique([...own.editor, ...addedEditor])
				if (task !== own.task) own.task = task
				this._audit('claim_extended', { claimId: own.claimId, ownerSessionId, addedFiles: [...addedFiles], addedEditor: [...addedEditor] })
				this._persist()
				return {
					status: 'GRANTED',
					message: `[claim-broker] Extended ${own.claimId} with the free resources.`,
					claim: this._claimView(own, ownerSessionId),
					extended: true,
				}
			}
			const blockers = this._blockerViewsForRequest(addedFiles, addedEditor, { ignoreClaimId: own.claimId })
			this._audit('holding_claim_blocked', { claimId: own.claimId, ownerSessionId, files: [...addedFiles], editor: [...addedEditor] })
			return {
				status: 'HOLDING_CLAIM',
				message: `[claim-broker] You already hold claim ${own.claimId}, so you cannot queue while holding it. Release it with claim_release, then claim_acquire the combined resources with a wait. Blockers: ${this._describeBlockers(blockers) || 'an earlier waiter is ahead'}.`,
				claim: this._claimView(own, ownerSessionId),
				blockers,
			}
		}

		if (task === undefined) {
			throw invalid('CLAIM_INVALID_ARGUMENT', 'task is required when creating a new claim.')
		}
		if (this._canGrantNow(files, editor, this.nextSeq)) {
			const claim = this._createClaim(ownerSessionId, task, files, editor)
			this._audit('claim_granted', { claimId: claim.claimId, ownerSessionId, task, files: [...files], editor: [...editor] })
			this._persist()
			return {
				status: 'GRANTED',
				message: `[claim-broker] Granted ${claim.claimId}.`,
				claim: this._claimView(claim, ownerSessionId),
			}
		}

		if (!wait) {
			const blockers = this._blockerViewsForRequest(files, editor)
			this._audit('claim_conflict', { ownerSessionId, task, files: [...files], editor: [...editor], blockers: blockers.length })
			return {
				status: 'CONFLICT',
				message: this._conflictMessage(blockers, files, editor),
				blockers,
			}
		}
		if (wait.mode === 'block') {
			return this._enqueueBlock({ ownerSessionId, task, files, editor, wait, signal: input.signal })
		}
		return this._enqueuePark({ ownerSessionId, task, files, editor, wait })
	}

	_enqueueBlock({ ownerSessionId, task, files, editor, wait, signal }) {
		const waiter = {
			waiterId: this._newWaiterId(),
			ownerSessionId,
			task,
			files: [...files],
			editor: [...editor],
			mode: 'block',
			state: 'WAITING',
			seq: this.nextSeq,
			createdAt: this.now(),
			expiresAt: null,
			offerExpiresAt: null,
		}
		this.nextSeq += 1
		this.waiters.set(waiter.waiterId, waiter)
		this._audit('wait_enqueued', { waiterId: waiter.waiterId, ownerSessionId, task, mode: 'block', seq: waiter.seq, timeoutSeconds: wait.timeoutSeconds })
		return new Promise((resolve) => {
			waiter.resolve = resolve
			waiter.signal = signal
			waiter.onAbort = () => this._cancelBlockWaiter(waiter.waiterId, 'signal_aborted')
			if (signal) signal.addEventListener('abort', waiter.onAbort, { once: true })
			waiter.timer = this.setTimer(() => this._onBlockTimeout(waiter.waiterId), wait.timeoutSeconds * 1000)
			this._persist()
			this._drain()
		})
	}

	_enqueuePark({ ownerSessionId, task, files, editor, wait }) {
		const waiter = {
			waiterId: this._newWaiterId(),
			ownerSessionId,
			task,
			files: [...files],
			editor: [...editor],
			mode: 'park',
			state: 'WAITING',
			seq: this.nextSeq,
			createdAt: this.now(),
			expiresAt: this.now() + wait.expiresInSeconds * 1000,
			offerExpiresAt: null,
		}
		this.nextSeq += 1
		this.waiters.set(waiter.waiterId, waiter)
		this._setWaiterTimer(waiter, wait.expiresInSeconds * 1000, () => this._onParkWaitTimeout(waiter.waiterId))
		this._audit('wait_enqueued', { waiterId: waiter.waiterId, ownerSessionId, task, mode: 'park', seq: waiter.seq, expiresAt: iso(waiter.expiresAt) })
		this._persist()
		this._drain()
		return {
			status: 'QUEUED',
			message: `[claim-broker] Parked as ${waiter.waiterId}. End this turn normally; when the resources are free the broker sends a followup wake-up with claim_accept. If it expires first you will be notified.`,
			waiter: this._waiterView(waiter, ownerSessionId),
		}
	}

	_setWaiterTimer(waiter, ms, callback) {
		if (waiter.timer !== undefined) this.clearTimer(waiter.timer)
		waiter.timer = this.setTimer(callback, Math.max(0, ms))
	}

	_cleanupWaiter(waiter) {
		if (waiter.timer !== undefined) {
			this.clearTimer(waiter.timer)
			waiter.timer = undefined
		}
		if (waiter.signal && waiter.onAbort) {
			waiter.signal.removeEventListener('abort', waiter.onAbort)
		}
		waiter.signal = undefined
		waiter.onAbort = undefined
	}

	_drain() {
		if (!this.active || this._disposed) return
		let changed = false
		for (let launch = 0; launch < 1000; launch += 1) {
			let launched = false
			const waiters = [...this.waiters.values()].sort((a, b) => a.seq - b.seq)
			for (const waiter of waiters) {
				if (!this.waiters.has(waiter.waiterId) || waiter.state !== 'WAITING') continue
				if (!this._canGrantNow(waiter.files, waiter.editor, waiter.seq)) continue
				if (waiter.mode === 'block') this._grantBlockWaiter(waiter)
				else this._offerParkWaiter(waiter)
				launched = true
				changed = true
				break
			}
			if (!launched) break
		}
		if (changed) this._persist()
	}

	_grantBlockWaiter(waiter) {
		this._cleanupWaiter(waiter)
		this.waiters.delete(waiter.waiterId)
		const claim = this._createClaim(waiter.ownerSessionId, waiter.task, waiter.files, waiter.editor)
		const waitedSeconds = Math.max(0, Math.round((this.now() - waiter.createdAt) / 1000))
		this._audit('wait_granted', { waiterId: waiter.waiterId, claimId: claim.claimId, ownerSessionId: waiter.ownerSessionId, waitedSeconds })
		if (waiter.resolve) {
			waiter.resolve({
				status: 'GRANTED',
				message: `[claim-broker] Waited ${waitedSeconds}s and granted ${claim.claimId}.`,
				claim: this._claimView(claim, waiter.ownerSessionId),
				waitedSeconds,
			})
		}
	}

	_offerParkWaiter(waiter) {
		waiter.state = 'OFFERED'
		waiter.offerExpiresAt = this.now() + this.offerTtlMs
		this._setWaiterTimer(waiter, this.offerTtlMs, () => this._expireOffer(waiter.waiterId))
		this._audit('offer_created', { waiterId: waiter.waiterId, ownerSessionId: waiter.ownerSessionId, offerExpiresAt: iso(waiter.offerExpiresAt) })
		this._sendWake(waiter.waiterId)
	}

	_offerText(waiter) {
		return [
			`[claim-broker] The resources you parked for are now free: ${this._describeTargets(waiter.files, waiter.editor)}.`,
			`Request ${waiter.waiterId} is OFFERED until ${iso(waiter.offerExpiresAt)}.`,
			`Call claim_accept({waiterId:"${waiter.waiterId}"}) now to take the claim. If you no longer need it, call claim_wait_cancel({waiterId:"${waiter.waiterId}"}).`,
			'After accepting, re-read the affected files before editing; they may have changed while you waited.',
		].join(' ')
	}

	_expiryText(waiter, reason) {
		return `[claim-broker] Your parked request ${waiter.waiterId} for ${this._describeTargets(waiter.files, waiter.editor)} expired without being accepted (${reason}). It is no longer queued. Call claim_acquire again if you still need the resources.`
	}

	_sendWake(waiterId) {
		const waiter = this.waiters.get(waiterId)
		if (!waiter || waiter.state !== 'OFFERED') return
		let result
		try {
			result = this.wake({
				sessionId: waiter.ownerSessionId,
				waiterId: waiter.waiterId,
				reason: 'offer',
				text: this._offerText(waiter),
			})
		} catch (err) {
			result = Promise.resolve({ ok: false, error: err instanceof Error ? err.message : String(err) })
		}
		Promise.resolve(result).then(value => {
			if (this._disposed) return
			if (value && value.ok) {
				this._audit('wake_sent', { waiterId, ownerSessionId: waiter.ownerSessionId })
				return
			}
			this._audit('wake_failed', { waiterId, ownerSessionId: waiter.ownerSessionId, error: value && value.error ? String(value.error) : 'unknown' })
			const current = this.waiters.get(waiterId)
			if (current === waiter && waiter.state === 'OFFERED') this._expireOffer(waiterId, 'wake_failed')
		}, err => {
			if (this._disposed) return
			this._audit('wake_failed', { waiterId, ownerSessionId: waiter.ownerSessionId, error: err instanceof Error ? err.message : String(err) })
			const current = this.waiters.get(waiterId)
			if (current === waiter && waiter.state === 'OFFERED') this._expireOffer(waiterId, 'wake_failed')
		})
	}

	_notifyExpired(waiter, reason) {
		try {
			const result = this.wake({
				sessionId: waiter.ownerSessionId,
				waiterId: waiter.waiterId,
				reason: 'expired',
				text: this._expiryText(waiter, reason),
			})
			if (result && typeof result.catch === 'function') result.catch(() => {})
		} catch {
			// Best-effort notice only: the waiter is already gone.
		}
	}

	_onBlockTimeout(waiterId) {
		const waiter = this.waiters.get(waiterId)
		if (!waiter || waiter.state !== 'WAITING' || waiter.mode !== 'block') return
		this._cleanupWaiter(waiter)
		this.waiters.delete(waiterId)
		const waitedSeconds = Math.max(0, Math.round((this.now() - waiter.createdAt) / 1000))
		this._audit('wait_timeout', { waiterId, ownerSessionId: waiter.ownerSessionId, waitedSeconds })
		this._persist()
		if (waiter.resolve) {
			waiter.resolve({
				status: 'WAIT_TIMEOUT',
				message: `[claim-broker] Still blocked after ${waitedSeconds}s. The queue entry was removed. Call claim_acquire again to retry, or do other work.`,
				waitedSeconds,
			})
		}
		this._drain()
	}

	_cancelBlockWaiter(waiterId, reason) {
		const waiter = this.waiters.get(waiterId)
		if (!waiter) return
		this._cleanupWaiter(waiter)
		this.waiters.delete(waiterId)
		this._audit('wait_canceled', { waiterId, ownerSessionId: waiter.ownerSessionId, reason })
		this._persist()
		if (waiter.resolve) {
			waiter.resolve({
				status: 'WAIT_CANCELED',
				waiterId,
				message: '[claim-broker] The wait was canceled; no claim was granted.',
			})
		}
		this._drain()
	}

	_onParkWaitTimeout(waiterId) {
		const waiter = this.waiters.get(waiterId)
		if (!waiter || waiter.state !== 'WAITING' || waiter.mode !== 'park') return
		this._cleanupWaiter(waiter)
		this.waiters.delete(waiterId)
		this._audit('wait_expired', { waiterId, ownerSessionId: waiter.ownerSessionId })
		this._persist()
		this._notifyExpired(waiter, 'wait_expired')
		this._drain()
	}

	_expireOffer(waiterId, reason) {
		const waiter = this.waiters.get(waiterId)
		if (!waiter || waiter.state !== 'OFFERED') return
		this._cleanupWaiter(waiter)
		this.waiters.delete(waiterId)
		this._audit('offer_expired', { waiterId, ownerSessionId: waiter.ownerSessionId, reason })
		this._persist()
		if (reason !== 'wake_failed') this._notifyExpired(waiter, reason)
		this._drain()
	}

	release(input = {}) {
		if (!this.active) return this._inactiveResult()
		const ownerSessionId = input.ownerSessionId
		const claimId = input.claimId
		let claim
		if (claimId === undefined || claimId === null) {
			claim = this._claimByOwner(ownerSessionId)
		} else {
			claim = this.claims.get(claimId)
		}
		if (!claim) {
			return { status: 'NO_CLAIM', message: '[claim-broker] This session has no active claim to release.' }
		}
		if (claim.ownerSessionId !== ownerSessionId) {
			return { status: 'NOT_OWNER', message: '[claim-broker] Another session owns that claim; only its owner can release it.' }
		}
		this.claims.delete(claim.claimId)
		this._audit('claim_released', { claimId: claim.claimId, ownerSessionId })
		this._persist()
		this._drain()
		return {
			status: 'RELEASED',
			message: `[claim-broker] Released ${claim.claimId}. Waiting sessions have been advanced.`,
			claimId: claim.claimId,
			released: this._claimView(claim, ownerSessionId),
		}
	}

	list(input = {}) {
		if (!this.active) return this._inactiveResult()
		const ownerSessionId = input.ownerSessionId
		const mineOnly = input.mineOnly === true
		const claims = [...this.claims.values()]
			.sort((a, b) => a.createdAt - b.createdAt || a.claimId.localeCompare(b.claimId))
			.filter(claim => !mineOnly || claim.ownerSessionId === ownerSessionId)
			.map(claim => this._claimView(claim, ownerSessionId))
		const waiters = [...this.waiters.values()]
			.sort((a, b) => a.seq - b.seq)
			.filter(waiter => !mineOnly || waiter.ownerSessionId === ownerSessionId)
			.map(waiter => this._waiterView(waiter, ownerSessionId))
		let legacyClaims = []
		if (!mineOnly) {
			legacyClaims = readLegacyClaims(this.registryDir)
		}
		return {
			status: 'OK',
			workspaceRoot: this.root,
			epoch: this.epoch,
			now: iso(this.now()),
			guardMode: this.guardMode,
			claims,
			waiters,
			legacyClaims,
			...(this.ioError ? { ioError: this.ioError } : {}),
		}
	}

	waitCancel(input = {}) {
		if (!this.active) return this._inactiveResult()
		const ownerSessionId = input.ownerSessionId
		const waiterId = input.waiterId
		let waiter
		if (waiterId === undefined || waiterId === null) waiter = this._waiterByOwner(ownerSessionId)
		else waiter = this.waiters.get(waiterId)
		if (!waiter) {
			return { status: 'NO_WAITER', message: '[claim-broker] No matching queued request exists.' }
		}
		if (waiter.ownerSessionId !== ownerSessionId) {
			return { status: 'NOT_OWNER', message: '[claim-broker] Another session owns that queued request.' }
		}
		const id = waiter.waiterId
		this._cleanupWaiter(waiter)
		this.waiters.delete(id)
		this._audit('wait_canceled', { waiterId: id, ownerSessionId, reason: 'caller_canceled' })
		this._persist()
		if (waiter.resolve) {
			waiter.resolve({
				status: 'WAIT_CANCELED',
				waiterId: id,
				message: '[claim-broker] The wait was canceled by claim_wait_cancel; no claim was granted.',
			})
		}
		this._drain()
		return {
			status: 'WAIT_CANCELED',
			waiterId: id,
			message: '[claim-broker] The queued request was canceled; no claim was granted.',
		}
	}

	accept(input = {}) {
		if (!this.active) return this._inactiveResult()
		const ownerSessionId = input.ownerSessionId
		const waiterId = input.waiterId
		let waiter
		if (waiterId === undefined || waiterId === null) {
			waiter = [...this.waiters.values()].find(candidate => candidate.ownerSessionId === ownerSessionId && candidate.state === 'OFFERED')
		} else {
			waiter = this.waiters.get(waiterId)
		}
		if (!waiter) {
			return { status: 'NO_OFFER', message: '[claim-broker] No OFFERED request exists for this session.' }
		}
		if (waiter.ownerSessionId !== ownerSessionId) {
			return { status: 'NOT_OWNER', message: '[claim-broker] Another session owns that offer.' }
		}
		if (waiter.state !== 'OFFERED') {
			return {
				status: 'WAIT_NOT_OFFERED',
				message: `[claim-broker] ${waiter.waiterId} is ${waiter.state}; claim_accept only accepts an OFFERED request.`,
			}
		}
		if (this._claimByOwner(ownerSessionId)) {
			return {
				status: 'HOLDING_CLAIM',
				message: '[claim-broker] This session already holds a claim. Release it first, then call claim_accept again before the offer expires.',
			}
		}
		if (!this._canGrantNow(waiter.files, waiter.editor, waiter.seq)) {
			const blockers = this._blockerViewsForRequest(waiter.files, waiter.editor, { includeWaiting: false })
			return {
				status: 'CONFLICT',
				message: `[claim-broker] The offered resources changed state and cannot be accepted: ${this._describeBlockers(blockers)}. The offer remains until it expires.`,
				blockers,
			}
		}
		const claim = this._createClaim(waiter.ownerSessionId, waiter.task, waiter.files, waiter.editor)
		this._cleanupWaiter(waiter)
		this.waiters.delete(waiter.waiterId)
		this._audit('offer_accepted', { waiterId: waiter.waiterId, claimId: claim.claimId, ownerSessionId })
		this._persist()
		this._drain()
		return {
			status: 'GRANTED',
			message: `[claim-broker] Offer accepted; granted ${claim.claimId}. Re-read the affected files before editing.`,
			claim: this._claimView(claim, ownerSessionId),
			accepted: true,
		}
	}

	dropOwner(ownerSessionId) {
		if (this._disposed || !this.active) return
		let changed = false
		for (const claim of [...this.claims.values()]) {
			if (claim.ownerSessionId !== ownerSessionId) continue
			this.claims.delete(claim.claimId)
			this._audit('claim_released_on_dispose', { claimId: claim.claimId, ownerSessionId })
			changed = true
		}
		for (const waiter of [...this.waiters.values()]) {
			if (waiter.ownerSessionId !== ownerSessionId) continue
			this._cleanupWaiter(waiter)
			this.waiters.delete(waiter.waiterId)
			this._audit('wait_canceled_on_dispose', { waiterId: waiter.waiterId, ownerSessionId })
			if (waiter.resolve) {
				waiter.resolve({ status: 'WAIT_CANCELED', waiterId: waiter.waiterId, message: '[claim-broker] The owning session ended; the wait was canceled.' })
			}
			changed = true
		}
		if (changed) {
			this._persist()
			this._drain()
		}
		if (this.playOwnerSessionId === ownerSessionId) {
			this.playOwnerSessionId = null
		}
		if (this.playOwnerIntentSessionId === ownerSessionId) {
			this.playOwnerIntentSessionId = null
			this.playOwnerIntentAt = null
		}
	}

	dispose() {
		if (this._disposed) return
		this._disposed = true
		for (const waiter of [...this.waiters.values()]) {
			this._cleanupWaiter(waiter)
			if (waiter.resolve) {
				waiter.resolve({ status: 'WAIT_CANCELED', message: '[claim-broker] The broker is shutting down; the wait was canceled.' })
			}
		}
		this.waiters.clear()
		this.claims.clear()
		if (this.persist && this.active) this._persist()
		if (this.hasLock) this._releaseLock()
		this.active = false
	}

	_readPlayState() {
		const now = this.now()
		let data = null
		let filePresent = false
		try {
			const raw = fs.readFileSync(this.playLockStatePath, 'utf8')
			filePresent = true
			const parsed = JSON.parse(raw)
			if (parsed && typeof parsed === 'object') data = parsed
		} catch {
			// Missing, partial, or unreadable beacon files fail open: never lock on stale assumptions.
			data = null
		}
		const pid = data && Number.isInteger(data.pid) ? data.pid : null
		const heartbeatAtMs = data && typeof data.heartbeatAtMs === 'number' && Number.isFinite(data.heartbeatAtMs)
			? data.heartbeatAtMs
			: null
		const heartbeatAgeMs = heartbeatAtMs === null ? null : now - heartbeatAtMs
		const pidAlive = pid !== null && isProcessAlive(pid)
		const isPlaying = Boolean(
			data &&
			data.isPlaying === true &&
			heartbeatAgeMs !== null &&
			heartbeatAgeMs <= PLAY_HEARTBEAT_MAX_AGE_MS &&
			pidAlive,
		)
		if (!isPlaying) {
			// Leaving Play (or losing a live heartbeat/PID) re-arms the lock for the next Play run.
			// Pending agent Play intent survives Edit-mode reads while Unity compiles and reloads domains.
			this.playOwnerSessionId = null
			this.playLockReleasedForCurrentRun = false
			this._playObservedPlaying = false
			if (this.playOwnerIntentAt !== null && now - this.playOwnerIntentAt > this.playOwnerIntentWindowMs) {
				this.playOwnerIntentSessionId = null
				this.playOwnerIntentAt = null
			}
		} else if (!this._playObservedPlaying) {
			this._playObservedPlaying = true
			const hasFreshOwnerIntent = (
				this.playOwnerIntentSessionId !== null &&
				this.playOwnerIntentAt !== null &&
				now - this.playOwnerIntentAt <= this.playOwnerIntentWindowMs
			)
			this.playOwnerSessionId = hasFreshOwnerIntent ? this.playOwnerIntentSessionId : null
			this.playOwnerIntentSessionId = null
			this.playOwnerIntentAt = null
		}
		return { filePresent, isPlaying, pid, pidAlive, heartbeatAgeMs }
	}

	getPlayLockStatus() {
		const state = this._readPlayState()
		const ownerSessionId = state.isPlaying ? this.playOwnerSessionId : null
		return {
			active: state.isPlaying && !this.playLockReleasedForCurrentRun,
			isPlaying: state.isPlaying,
			isHumanPlay: state.isPlaying && ownerSessionId === null,
			ownerSessionId,
			pid: state.pid,
			pidAlive: state.pidAlive,
			heartbeatAgeMs: state.heartbeatAgeMs,
			releasedForCurrentRun: this.playLockReleasedForCurrentRun,
			filePresent: state.filePresent,
		}
	}

	releasePlayLock(ownerSessionId) {
		this.playLockReleasedForCurrentRun = true
		this._audit('play_lock_force_released', { ownerSessionId, isPlaying: this._readPlayState().isPlaying })
		return this.getPlayLockStatus()
	}

	_playLockDenial(input, files, playState) {
		if (!playState.isPlaying || this.playLockReleasedForCurrentRun) return undefined
		const baseTool = baseToolName(input.toolName)
		const args = input.args && typeof input.args === 'object' ? input.args : {}
		const isOwner = this.playOwnerSessionId !== null && input.ownerSessionId === this.playOwnerSessionId
		const lockKind = this.playOwnerSessionId === null
			? 'manual/unowned Play Mode'
			: `agent Play Mode started by session ${this.playOwnerSessionId}`
		const ownerText = `Current Play ownerSessionId: ${this.playOwnerSessionId ?? '(none — manual/unowned Play)'}.`
		const unlockText = 'It unlocks automatically when Play Mode stops (user clicks Stop), or call unity_play_lock({action:"release"}) only when the human user explicitly asks to override Play Mode protection.'

		// Editing C#/asmdef sources while playing triggers Auto Refresh domain reloads for EVERY session, including the owner.
		if (baseTool === 'write' || baseTool === 'edit' || baseTool === 'apply_patch') {
			const scriptTargets = files.filter(file => file.toLowerCase().startsWith('assets/') && PLAY_LOCK_SOURCE_EXT_RE.test(file))
			if (scriptTargets.length > 0) {
				return `[PLAY_LOCK_ACTIVE] Writing ${scriptTargets.join(', ')} during ${lockKind} can trigger Unity Auto Refresh compilation and a domain reload that interrupts Play. ${ownerText} ${unlockText}`
			}
		}
		if (isOwner) return undefined

		let blockedAction = null
		if (baseTool === 'manage_editor' && typeof args.action === 'string' && PLAY_LOCK_MANAGE_ACTIONS.has(args.action.toLowerCase())) {
			blockedAction = `manage_editor(action:"${args.action}")`
		} else if (baseTool === 'run_tests') {
			blockedAction = 'run_tests'
		} else if (baseTool === 'refresh_unity') {
			blockedAction = 'refresh_unity'
		} else if (baseTool === 'execute_code' && typeof args.code === 'string' && DISRUPT_PLAY_CODE_RES.some(re => re.test(args.code))) {
			blockedAction = 'execute_code with Play/AssetDatabase.Refresh/scene-loading code'
		} else if (PLAY_LOCK_SCRIPT_TOOLS.has(baseTool)) {
			blockedAction = baseTool
		} else if (baseTool === 'manage_script' && typeof args.action === 'string' && (args.action.toLowerCase() === 'create' || args.action.toLowerCase() === 'delete')) {
			blockedAction = `manage_script(action:"${args.action}")`
		}
		if (!blockedAction) return undefined
		return `[PLAY_LOCK_ACTIVE] ${blockedAction} is blocked by ${lockKind}; non-owner sessions must not stop/pause Play, run tests, refresh/recompile, or edit scripts. ${ownerText} Read-only inspection (read_console, manage_camera, read-only execute_code) stays allowed. ${unlockText}`
	}

	_recordPlayOwnerIntent(input) {
		if (typeof input.ownerSessionId !== 'string' || input.ownerSessionId.length === 0) return
		const baseTool = baseToolName(input.toolName)
		const args = input.args && typeof input.args === 'object' ? input.args : {}
		const entersPlay = (
			(baseTool === 'manage_editor' && typeof args.action === 'string' && args.action.toLowerCase() === 'play') ||
			(baseTool === 'run_tests' && typeof args.mode === 'string' && args.mode.toLowerCase() === 'playmode') ||
			(baseTool === 'execute_code' && typeof args.code === 'string' && ENTER_PLAY_CODE_RE.test(args.code))
		)
		if (!entersPlay) return
		this.playOwnerIntentSessionId = input.ownerSessionId
		this.playOwnerIntentAt = this.now()
	}

	_guardTargets(toolName, args) {
		if (toolName === 'write' || toolName === 'edit') {
			const filePath = args && typeof args === 'object' ? args.file_path : undefined
			if (typeof filePath !== 'string' || filePath.trim().length === 0) return undefined
			try {
				return { files: this._normalizeFiles([filePath]), editor: [] }
			} catch {
				return undefined
			}
		}
		if (toolName === 'apply_patch') {
			const patch = args && typeof args === 'object' ? args.input : undefined
			if (typeof patch !== 'string' || patch.length === 0) return undefined
			const touched = []
			for (const line of patch.split(/\r?\n/)) {
				const match = /^\*\*\* (?:Add File|Update File|Delete File|Move to): (.+)$/.exec(line)
				if (match) touched.push(match[1].trim())
			}
			if (touched.length === 0) return undefined
			try {
				return { files: this._normalizeFiles(touched), editor: [] }
			} catch {
				return undefined
			}
		}
		if (this.editorTools.has(baseToolName(toolName))) return { files: [], editor: [`tool:${toolName}`] }
		return undefined
	}

	guardCheck(input = {}) {
		if (!this.active || this._disposed) return undefined
		if (this.guardMode === 'off') return undefined
		const ownerSessionId = input.ownerSessionId
		const playState = this._readPlayState()
		const targets = this._guardTargets(input.toolName, input.args)
		const playLockReason = this._playLockDenial(input, targets ? targets.files : [], playState)
		if (playLockReason) {
			if (this.guardMode === 'audit') {
				this._audit('guard_would_deny', { toolName: input.toolName, ownerSessionId, files: targets ? targets.files : [], editor: targets ? targets.editor : [], reason: 'PLAY_LOCK_ACTIVE' })
			} else {
				this._audit('guard_denied', { toolName: input.toolName, ownerSessionId, files: targets ? targets.files : [], editor: targets ? targets.editor : [], reason: 'PLAY_LOCK_ACTIVE' })
				return playLockReason
			}
		}
		if (!targets) return undefined
		const files = targets.files
		const editorRequested = targets.editor.length > 0
		if (files.length === 0 && !editorRequested) return undefined

		const own = this._claimByOwner(ownerSessionId)
		const blockers = []
		for (const claim of this.claims.values()) {
			if (claim.ownerSessionId === ownerSessionId) continue
			if (editorRequested) {
				if (claim.editor.length > 0) blockers.push(claim)
			} else if (files.some(file => claim.files.some(candidate => pathCovers(candidate, file)))) {
				blockers.push(claim)
			}
		}
		for (const waiter of this.waiters.values()) {
			if (waiter.state !== 'OFFERED' || waiter.ownerSessionId === ownerSessionId) continue
			if (editorRequested) {
				if (waiter.editor.length > 0) blockers.push(waiter)
			} else if (files.some(file => waiter.files.some(candidate => pathCovers(candidate, file)))) {
				blockers.push(waiter)
			}
		}

		let conflictReason
		if (blockers.length > 0) {
			const blockerText = blockers.map(blocker => {
				if (blocker.claimId) return `claim ${blocker.claimId} held by session ${blocker.ownerSessionId} (task: ${blocker.task})`
				return `offered reservation ${blocker.waiterId} for session ${blocker.ownerSessionId} (task: ${blocker.task})`
			}).join('; ')
			const targetText = editorRequested ? `the Unity Editor (${this.editorTools.has(baseToolName(input.toolName)) ? input.toolName : 'editor'})` : files.join(', ')
			conflictReason = `[CLAIM_CONFLICT] ${input.toolName} targets ${targetText}, which conflicts with ${blockerText}. Do not run it yet. Use claim_acquire with wait {mode:"block"} or {mode:"park"} to queue, or choose other work.`
		}

		let strictReason
		if (this.guardMode === 'strict' && !conflictReason) {
			let covered = false
			if (own) {
				covered = editorRequested
					? own.editor.length > 0
					: files.every(file => own.files.some(candidate => pathCovers(candidate, file)))
			}
			if (!covered) {
				const targetText = editorRequested ? 'the Unity Editor' : files.join(', ')
				strictReason = `[CLAIM_REQUIRED] Strict guard mode is active for ${input.toolName} (${targetText}). Acquire a claim with claim_acquire before writing or using the Editor.`
			}
		}

		if (this.guardMode === 'audit') {
			if (conflictReason) {
				this._audit('guard_would_deny', { toolName: input.toolName, ownerSessionId, files, editor: targets.editor, reason: 'CLAIM_CONFLICT' })
			}
			this._recordPlayOwnerIntent(input)
			return undefined
		}
		if (conflictReason) {
			this._audit('guard_denied', { toolName: input.toolName, ownerSessionId, files, editor: targets.editor, reason: 'CLAIM_CONFLICT' })
			return conflictReason
		}
		if (strictReason) {
			this._audit('guard_denied', { toolName: input.toolName, ownerSessionId, files, editor: targets.editor, reason: 'CLAIM_REQUIRED' })
			return strictReason
		}
		this._recordPlayOwnerIntent(input)
		return undefined
	}
}

export function findWorkspaceRoot(startDirectory) {
	const start = path.resolve(startDirectory)
	let cursor = start
	let gitRoot = null
	while (true) {
		try {
			if (fs.existsSync(path.join(cursor, '.agent_registry')) && fs.statSync(path.join(cursor, '.agent_registry')).isDirectory()) {
				return cursor
			}
			if (gitRoot === null && fs.existsSync(path.join(cursor, '.git'))) gitRoot = cursor
		} catch {
			// Keep walking: an unreadable candidate is not a reason to pick a different workspace.
		}
		const parent = path.dirname(cursor)
		if (parent === cursor) break
		cursor = parent
	}
	return gitRoot ?? start
}
