// Status: active
// Evidence: AGENTS.md; docs/ClaimBroker.md
// Note: Host-only claim broker plugin entry point (onedeck-dsh-claim-broker bundle).

import { randomUUID } from 'node:crypto'
import {
	ClaimBroker,
	ClaimError,
	CLAIM_TOOL_NAMES,
	DEFAULT_EDITOR_TOOLS,
	GUARD_MODES,
	findWorkspaceRoot,
} from './lib/broker.js'

export const name = 'onedeck-claim-broker'
export const inject = ['tools', 'agents', 'sessions', 'workingDirectory']

const OUTPUT_SCHEMA = { type: 'object', additionalProperties: true }

function outputRender(_args, value) {
	const message = value && typeof value === 'object' && typeof value.message === 'string' ? value.message : ''
	const json = JSON.stringify(value, null, 2)
	return [{ type: 'text', text: message ? `${message}\n\n${json}` : json }]
}

function tool(name, description, parameters, execute) {
	return {
		name,
		description,
		parameters: { type: 'object', additionalProperties: false, ...parameters },
		output: { schema: OUTPUT_SCHEMA, render: outputRender },
		host: 'independent',
		execute,
	}
}

const WAIT_SCHEMA = {
	type: 'object',
	additionalProperties: false,
	properties: {
		mode: {
			type: 'string',
			enum: ['block', 'park'],
			description: 'block waits in this tool call. park queues, returns immediately, and wakes the root session with a followup; only root sessions may park.',
		},
		timeoutSeconds: {
			type: 'integer',
			description: 'block only. Default 120; range 1..600.',
		},
		expiresInSeconds: {
			type: 'integer',
			description: 'park only. How long to stay queued before giving up. Default 1800; range 60..14400.',
		},
	},
	required: ['mode'],
}

const TOOL_DEFINITIONS = [
	{
		name: 'claim_acquire',
		description: [
			'Acquire an exclusive claim for workspace files and/or the Unity Editor. Ownership is per session (subagents are separate owners); one active claim per session.',
			'New claims conflict with overlapping claims, OFFERED reservations, and earlier waiters. Without wait a conflict returns status CONFLICT: never write that path.',
			'wait.mode="block" keeps this call pending until granted or timeout. wait.mode="park" (root sessions only) returns QUEUED now: end the turn and wait for a followup telling you to call claim_accept.',
			'While holding a claim you may extend it only with free resources; otherwise you get HOLDING_CLAIM: release first, then acquire the combined set with wait. Paths are workspace-relative; a directory covers its subtree; "." covers the workspace. editor is a list of non-empty labels for the single global editor slot (e.g. ["execute_code"]).',
			'On GRANTED, re-read target files before editing. The broker is cooperative: it does not block pwsh, run_code, cua_run_code, external editors, or other DSH hosts.',
		].join(' '),
		schema: {
			properties: {
				task: { type: 'string', description: '1..120 character single-line task. Required for a new claim; optional when extending your current claim.' },
				files: { type: 'array', items: { type: 'string' }, description: 'Workspace-relative files or directories (at most 64). A directory covers all descendants; "." covers the whole workspace.' },
				editor: { type: 'array', items: { type: 'string' }, description: 'Optional labels claiming the one global Unity Editor slot; any conflict with another editor claim. Omit or [] for no editor claim.' },
				wait: WAIT_SCHEMA,
			},
			execute: async (args, exec, helpers) => {
				const broker = await helpers.brokerForExec(exec)
				return broker.acquire({
					ownerSessionId: exec.agent.id,
					isSubagent: helpers.isSubagent(exec.agent),
					task: args.task,
					files: args.files,
					editor: args.editor,
					wait: args.wait,
					signal: exec.signal,
				})
			},
		},
	},
	{
		name: 'claim_release',
		description: 'Release this session\'s own active claim (optionally by claimId; default your only claim). Frees the files/editor and advances queued waiters. Only the owning session can release its claim.',
		schema: {
			properties: {
				claimId: { type: 'string', description: 'Optional claim id. Omit to release your current claim.' },
			},
			execute: async (args, exec, helpers) => {
				const broker = await helpers.brokerForExec(exec)
				return broker.release({ ownerSessionId: exec.agent.id, claimId: args.claimId })
			},
		},
	},
	{
		name: 'claim_wait_cancel',
		description: 'Cancel this session\'s WAITING or OFFERED queued request (optionally by waiterId; default your current request). It does not release an active claim.',
		schema: {
			properties: {
				waiterId: { type: 'string', description: 'Optional waiter id. Omit to cancel your current queued request.' },
			},
			execute: async (args, exec, helpers) => {
				const broker = await helpers.brokerForExec(exec)
				return broker.waitCancel({ ownerSessionId: exec.agent.id, waiterId: args.waiterId })
			},
		},
	},
	{
		name: 'claim_list',
		description: 'List active claims, queued waiters, the guard mode and the broker epoch. Read this before a write or to diagnose a conflict. legacyClaims are read-only .md registry entries and are NOT enforced by the broker. mineOnly=true limits claims/waiters to this session.',
		schema: {
			properties: {
				mineOnly: { type: 'boolean', description: 'If true, only return your claims and queued requests.' },
			},
			execute: async (args, exec, helpers) => {
				const broker = await helpers.brokerForExec(exec)
				return broker.list({ ownerSessionId: exec.agent.id, mineOnly: args.mineOnly === true })
			},
		},
	},
	{
		name: 'claim_accept',
		description: 'Accept this session\'s OFFERED park request and turn it into an active claim. Call it immediately after the claim-broker followup and before offerExpiresAt. waiterId may be omitted if you have one offer. GRANTED means the resources are now exclusively yours; re-read affected files before editing.',
		schema: {
			properties: {
				waiterId: { type: 'string', description: 'Optional waiter id from the followup. Omit when you have a single OFFERED request.' },
			},
			execute: async (args, exec, helpers) => {
				const broker = await helpers.brokerForExec(exec)
				return broker.accept({ ownerSessionId: exec.agent.id, waiterId: args.waiterId })
			},
		},
	},
	{
		name: 'unity_play_lock',
		description: [
			'Inspect or override the Claim Broker Play Mode lock.',
			'"status" returns whether a manual or agent-owned Unity Play session currently blocks non-owner sessions from stopping Play, running tests, refreshing scripts, or editing Assets C# sources (the lock releases automatically when Play Mode ends).',
			'Only call release when the human user explicitly asks to override/unlock Play Mode protection — never on your own initiative to bypass a conflict. Normal release is automatic when Play Mode ends.',
		].join(' '),
		schema: {
			properties: {
				action: { type: 'string', enum: ['status', 'release'], description: '"status" reads Play lock state; "release" overrides the lock for the current Play run only (human request required).' },
			},
			required: ['action'],
			execute: async (args, exec, helpers) => {
				const broker = await helpers.brokerForExec(exec)
				if (args.action === 'status') return broker.getPlayLockStatus()
				if (args.action === 'release') return broker.releasePlayLock(exec.agent.id)
				throw new ClaimError('CLAIM_INVALID_ARGUMENT', 'unity_play_lock action must be "status" or "release".')
			},
		},
	},
]

function asObject(args) {
	if (args === null || typeof args !== 'object' || Array.isArray(args)) {
		throw new ClaimError('CLAIM_INVALID_ARGUMENT', 'Tool arguments must be a JSON object.')
	}
	return args
}

function isSubagent(agent) {
	return agent && agent.session && agent.session.header && agent.session.header.origin === 'subagent'
}

function errorMessage(err) {
	return err instanceof Error ? err.message : String(err)
}

export function apply(ctx, config = {}) {
	const guardMode = config.guardMode ?? 'conflict'
	if (!GUARD_MODES.includes(guardMode)) {
		throw new Error(`[claim-broker] config.guardMode must be one of: ${GUARD_MODES.join(', ')}.`)
	}
	const editorTools = Array.isArray(config.editorTools) ? [...config.editorTools] : [...DEFAULT_EDITOR_TOOLS]
	const brokers = new Map()
	const sessionRoots = new Map()
	let disposed = false

	const warn = (...parts) => {
		try {
			console.warn('[claim-broker]', ...parts)
		} catch {
			// Logging must not take the plugin down.
		}
	}

	async function resolveCwd(exec) {
		const agent = exec.agent
		const fromHeader = agent && agent.session && agent.session.header ? agent.session.header.cwd : undefined
		if (typeof fromHeader === 'string' && fromHeader.length > 0) return fromHeader
		if (ctx.workingDirectory && typeof ctx.workingDirectory.ensure === 'function') {
			const ensured = await ctx.workingDirectory.ensure(agent, exec.signal)
			if (typeof ensured === 'string' && ensured.length > 0) return ensured
		}
		if (agent) {
			const remembered = sessionRoots.get(agent.id)
			if (remembered) return remembered
		}
		throw new Error('[claim-broker] Cannot determine the workspace directory for this session.')
	}

	function brokerForCwd(cwd) {
		const root = findWorkspaceRoot(cwd)
		let broker = brokers.get(root)
		if (!broker) {
			broker = new ClaimBroker({
				root,
				guardMode,
				editorTools,
				playOwnerIntentWindowMs: config.playOwnerIntentWindowMs,
				wake: wakeSession,
			})
			brokers.set(root, broker)
			if (!broker.active) warn(broker.inactiveReason ?? `broker inactive for ${root}`)
			else if (broker.ioError) warn(`state persistence unavailable for ${root}: ${broker.ioError}`)
		}
		return broker
	}

	function peekBroker(cwd) {
		return brokers.get(findWorkspaceRoot(cwd))
	}

	async function brokerForExec(exec) {
		if (!exec.agent) {
			throw new ClaimError('CLAIM_NO_AGENT', 'Claim broker tools require an active agent session.')
		}
		const cwd = await resolveCwd(exec)
		const broker = brokerForCwd(cwd)
		sessionRoots.set(exec.agent.id, broker.root)
		return broker
	}

	async function wakeSession(info) {
		if (!info || typeof info.sessionId !== 'string') return { ok: false, error: 'invalid_wake_request' }
		let agent = ctx.agents.get(info.sessionId)
		if (!agent && ctx.sessionController && typeof ctx.sessionController.resolveAgent === 'function') {
			try {
				const resolved = await ctx.sessionController.resolveAgent(info.sessionId)
				if (resolved && resolved.agent) agent = resolved.agent
				else {
					const detail = resolved && resolved.error ? (resolved.error.message ?? JSON.stringify(resolved.error)) : 'agent not found'
					return { ok: false, error: `resolve_agent: ${detail}` }
				}
			} catch (err) {
				return { ok: false, error: `resolve_agent: ${errorMessage(err)}` }
			}
		}
		if (!agent) return { ok: false, error: 'agent_not_found' }
		const message = {
			id: randomUUID(),
			role: 'user',
			content: [{ type: 'text', text: info.text }],
			source: {
				kind: 'claim-broker',
				form: 'notice',
				reason: typeof info.reason === 'string' ? info.reason : 'offer',
				...(typeof info.waiterId === 'string' ? { waiterId: info.waiterId } : {}),
			},
		}
		try {
			agent.followup(message)
		} catch (err) {
			return { ok: false, error: `followup: ${errorMessage(err)}` }
		}
		let flushed
		try {
			if (ctx.sessions && typeof ctx.sessions.flush === 'function') {
				flushed = await ctx.sessions.flush(agent.session)
				if (flushed === false) warn(`session persistence did not acknowledge wake for ${info.sessionId}`)
			}
		} catch (err) {
			warn(`session flush failed for ${info.sessionId}: ${errorMessage(err)}`)
		}
		// The followup was admitted before the flush; it is already owned by the live agent.
		return { ok: true, flushed }
	}

	const helperSet = { brokerForExec, isSubagent }
	const toolInstances = TOOL_DEFINITIONS.map(definition => tool(
		definition.name,
		definition.description,
		{ properties: definition.schema.properties, ...(definition.schema.required ? { required: definition.schema.required } : {}) },
		async (rawArgs, exec) => {
			const args = asObject(rawArgs ?? {})
			return definition.schema.execute(args, exec, helperSet)
		},
	))

	ctx.effect(() => {
		const disposers = []
		for (const definition of toolInstances) {
			disposers.push(ctx.tools.register(definition))
		}
		disposers.push(ctx.tools.guard((exec) => {
			if (disposed || !exec || !exec.agent) return undefined
			if (CLAIM_TOOL_NAMES.includes(exec.name)) return undefined
			try {
				const cwdFromHeader = exec.agent.session && exec.agent.session.header ? exec.agent.session.header.cwd : undefined
				const cwd = typeof cwdFromHeader === 'string' && cwdFromHeader.length > 0
					? cwdFromHeader
					: sessionRoots.get(exec.agent.id)
				if (!cwd) return undefined
				const broker = peekBroker(cwd)
				if (!broker) return undefined
				return broker.guardCheck({
					ownerSessionId: exec.agent.id,
					toolName: exec.name,
					args: exec.arguments,
				})
			} catch (err) {
				warn(`guard failed open: ${errorMessage(err)}`)
				return undefined
			}
		}))
		return () => {
			disposed = true
			for (const dispose of disposers) {
				try {
					dispose()
				} catch (err) {
					warn(`disposer failed: ${errorMessage(err)}`)
				}
			}
			for (const broker of brokers.values()) {
				try {
					broker.dispose()
				} catch (err) {
					warn(`broker dispose failed: ${errorMessage(err)}`)
				}
			}
			brokers.clear()
			sessionRoots.clear()
		}
	})

	ctx.on('agent/disposed', (event) => {
		try {
			const agentId = event && event.agent ? event.agent.id : undefined
			if (!agentId) return
			sessionRoots.delete(agentId)
			for (const broker of brokers.values()) broker.dropOwner(agentId)
		} catch (err) {
			warn(`agent/disposed handling failed: ${errorMessage(err)}`)
		}
	})
}
