// Status: active
// Evidence: tools/dsh-preflight-guard/tests/preflight.test.js
// Note: Workspace root resolution and bounded fuzzy path suggestions for preflight guard.

import fs from 'node:fs'
import path from 'node:path'

const SEARCH_ROOTS = ['Assets', 'docs', 'plans', 'tools', 'Packages', 'server', '.agents']
const SKIP_DIRS = new Set([
	'library', 'temp', 'obj', 'logs', '.git', 'node_modules', '.vs', '.idea',
	'.agent_workspace', '.agent_registry', 'bin', 'build', 'builds', '__pycache__',
])

export function findWorkspaceRoot(startDir, fallbackRoot = null) {
	let dir = typeof startDir === 'string' && startDir.length > 0 ? path.resolve(startDir) : null
	let hops = 0
	while (dir && hops < 12) {
		try {
			if (fs.existsSync(path.join(dir, 'AGENTS.md')) || fs.existsSync(path.join(dir, '.git'))) return dir
		} catch {
			// ignore permission errors while walking up
		}
		const parent = path.dirname(dir)
		if (parent === dir) break
		dir = parent
		hops++
	}
	if (fallbackRoot) return path.resolve(fallbackRoot)
	return typeof startDir === 'string' && startDir.length > 0 ? path.resolve(startDir) : process.cwd()
}

export function findBrokerStatePath(workspaceRoot) {
	return path.join(workspaceRoot, '.agent_registry', 'broker', 'state.json')
}

export function livePathStatus(targetPath) {
	try {
		fs.statSync(targetPath)
		return 'exists'
	} catch (err) {
		return err && err.code === 'ENOENT' ? 'missing' : 'unknown'
	}
}

export function splitStemTokens(stem) {
	const spaced = stem
		.replace(/([a-z0-9])([A-Z])/g, '$1 $2')
		.replace(/([A-Z]+)([A-Z][a-z])/g, '$1 $2')
		.replace(/[_\-\s]+/g, ' ')
	return spaced.toLowerCase().split(/\s+/).filter(t => t.length >= 2)
}

export class PathHintIndex {
	constructor(options = {}) {
		this.ttlMs = options.ttlMs ?? 15000
		this.budgetMs = options.budgetMs ?? 80
		this.maxEntries = options.maxEntries ?? 20000
		this.maxResults = options.maxResults ?? 5
		this.now = options.now ?? (() => Date.now())
		this.cache = new Map()
	}

	_listFiles(rootDir) {
		const cached = this.cache.get(rootDir)
		const now = this.now()
		if (cached && now - cached.at < this.ttlMs) return cached.files

		const files = []
		const started = this.now()
		let visited = 0
		const stack = [rootDir]

		const topEntries = this._safeReaddir(rootDir)
		for (const entry of topEntries) {
			if (entry.isFile()) files.push({ full: path.join(rootDir, entry.name), rel: entry.name.replace(/\\/g, '/') })
		}

		while (stack.length > 0) {
			if (files.length >= this.maxEntries) break
			if ((visited & 255) === 0 && this.now() - started > this.budgetMs) break
			const current = stack.pop()
			const entries = this._safeReaddir(current)
			for (const entry of entries) {
				visited++
				const full = path.join(current, entry.name)
				if (entry.isDirectory()) {
					if (!SKIP_DIRS.has(entry.name.toLowerCase())) stack.push(full)
				} else if (entry.isFile()) {
					if (entry.name.endsWith('.meta')) continue
					const rel = path.relative(rootDir, full).replace(/\\/g, '/')
					files.push({ full, rel })
					if (files.length >= this.maxEntries) break
				}
			}
		}
		this.cache.set(rootDir, { at: now, files })
		return files
	}

	_safeReaddir(dir) {
		try {
			return fs.readdirSync(dir, { withFileTypes: true })
		} catch {
			return []
		}
	}

	suggest(rootDir, targetPath, maxResults = this.maxResults) {
		const base = path.basename(targetPath).toLowerCase()
		const stem = path.basename(base, path.extname(base)).toLowerCase()
		const queryTokens = splitStemTokens(path.basename(base, path.extname(base)))
		const ext = path.extname(base)
		const isDirQuery = targetPath.endsWith('/') || targetPath.endsWith('\\') || ext === ''
		const seen = new Set()
		const candidates = []

		for (const relRoot of SEARCH_ROOTS) {
			const absRoot = path.join(rootDir, relRoot)
			if (livePathStatus(absRoot) !== 'exists') continue
			const entries = this._listFiles(absRoot)
			for (const entry of entries) {
				if (seen.has(entry.full)) continue
				const b = path.basename(entry.full).toLowerCase()
				const s = b.slice(0, b.length - path.extname(b).length)
				let score = 0
				if (b === base) score = 1000
				else if (s === stem && stem.length > 0) score = 700
				else if (stem.length >= 4 && (s.startsWith(stem) || s.endsWith(stem))) score = 500
				else if (stem.length >= 5 && b.includes(stem)) score = 420
				else if (queryTokens.length > 0) {
					const candTokens = new Set(splitStemTokens(path.basename(entry.full, path.extname(entry.full))))
					let hits = 0
					for (const qt of queryTokens) if (candTokens.has(qt)) hits++
					if (hits >= Math.min(2, queryTokens.length) && hits > 0) score = 100 + hits * 60
				}
				if (score <= 0) continue
				if (isDirQuery && path.extname(entry.full) !== '') continue
				seen.add(entry.full)
				candidates.push({ rel: entry.rel, score: score - Math.min(entry.rel.length, 120) * 0.2 })
			}
		}
		candidates.sort((a, b) => b.score - a.score || a.rel.localeCompare(b.rel))
		return candidates.slice(0, maxResults).map(c => c.rel)
	}
}
