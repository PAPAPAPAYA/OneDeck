// Status: active
// Evidence: tools/dsh-preflight-guard/tests/preflight.test.js; docs/EvidenceFirst.md
// Note: Host-only preflight guard plugin entry point (onedeck-dsh-preflight-guard bundle).

import { createEvaluator } from './lib/rules.js'

export const name = 'onedeck-preflight-guard'
export const inject = ['tools']

export function apply(ctx, rawConfig = {}) {
	const config = rawConfig && typeof rawConfig === 'object' ? rawConfig : {}
	const warnSeen = new Set()
	const stats = { checked: 0, blocked: 0, failedOpen: 0, byRule: Object.create(null) }

	function warnOnce(key, message) {
		if (warnSeen.has(key)) return
		warnSeen.add(key)
		if (warnSeen.size > 64) {
			const first = warnSeen.values().next().value
			warnSeen.delete(first)
		}
		try {
			console.warn('[preflight-guard]', message)
		} catch {
			// Logging must never break tool execution.
		}
	}

	const evaluate = createEvaluator({ config })
	let disposed = false

	ctx.effect(() => {
		const disposeGuard = ctx.tools.guard((exec) => {
			if (disposed || !exec || typeof exec.name !== 'string') return undefined
			try {
				const sessionId = exec.agent && typeof exec.agent.id === 'string' ? exec.agent.id : undefined
				const cwd = exec.agent && exec.agent.session && exec.agent.session.header
					? exec.agent.session.header.cwd
					: undefined
				stats.checked++
				const hit = evaluate({
					toolName: exec.name,
					args: exec.arguments,
					sessionId,
					cwd,
				})
				if (!hit) return undefined
				stats.blocked++
				stats.byRule[hit.ruleId] = (stats.byRule[hit.ruleId] ?? 0) + 1
				return `[preflight-guard:${hit.ruleId}] ${hit.reason}`
			} catch (err) {
				stats.failedOpen++
				const msg = err && err.message ? err.message : String(err)
				warnOnce(msg, `guard failed open: ${msg}`)
				return undefined
			}
		})

		return () => {
			disposed = true
			try {
				disposeGuard()
			} catch (err) {
				warnOnce('dispose', `guard dispose failed: ${String(err)}`)
			}
		}
	})
}
