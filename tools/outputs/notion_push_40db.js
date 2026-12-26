// Status: active
// Evidence: docs/ConsistencyTool.md; tools/outputs/notion_query_40db.js
// Note: Generic job.json updater (updates/creates by CARD_TYPE_ID via DB query) for Notion 4.0 card DB; proactive OAuth refresh; companion to notion_query_40db.js.

// Push engine-ruled field updates to the Notion 4.0 card database via the
// official Notion MCP (same OAuth/session channel as notion_query_40db.js).
// Usage: node notion_push_40db.js <job.json>
//   job = {
//     updates: [ { id: "<CARD_TYPE_ID>", properties: { "<prop>": <sqlite value> } }, ... ],
//     creates: [ { properties: { "<prop>": <sqlite value>, ... } }, ... ]
//   }
// Page ids are resolved by re-querying the DB (url column) instead of being
// hardcoded, so the job file stays reviewable and side-effect free.
const fs = require("fs");

const DB_ID = "3c7827b8-c3c1-8002-8b45-000bc02fa836"; // 4.0 card database
const CRED = "C:/Users/damen/.kimi-code/credentials/mcp";
const TOK_FILE = CRED + "/notion-c4e3b68fbe50d678f30d0e3b-tokens.json";
const CLIENT_FILE = CRED + "/notion-c4e3b68fbe50d678f30d0e3b-client.json";
const TOKEN_URL = "https://mcp.notion.com/token";
const MCP_URL = "https://mcp.notion.com/mcp";
// Refresh ahead of the 8-hour expiry instead of retrying mid-run: a re-run
// after a partial push would replay updates (idempotent) but could duplicate
// a create that already landed.
const PROACTIVE_REFRESH_MARGIN_MS = 10 * 60 * 1000;

function readJson(p) {
	return JSON.parse(fs.readFileSync(p, "utf-8").replace(/^\uFEFF/, ""));
}

async function refreshToken() {
	const tok = readJson(TOK_FILE);
	const client = readJson(CLIENT_FILE);
	const body = new URLSearchParams({
		grant_type: "refresh_token",
		refresh_token: tok.refresh_token,
		client_id: client.client_id,
	});
	const resp = await fetch(TOKEN_URL, {
		method: "POST",
		headers: { "Content-Type": "application/x-www-form-urlencoded" },
		body,
	});
	if (!resp.ok) throw new Error("token refresh failed: HTTP " + resp.status);
	const fresh = await resp.json();
	tok.access_token = fresh.access_token;
	if (fresh.refresh_token) tok.refresh_token = fresh.refresh_token;
	tok.expires_in = fresh.expires_in;
	tok.obtained_at = Date.now();
	fs.writeFileSync(TOK_FILE, JSON.stringify(tok, null, 2), "utf-8");
	console.log("token refreshed (obtained " + new Date(tok.obtained_at).toISOString() + ")");
	return fresh.access_token;
}

async function ensureFreshAccess() {
	const tok = readJson(TOK_FILE);
	const ageMs = Date.now() - (tok.obtained_at || 0);
	if (!tok.access_token || ageMs > (tok.expires_in || 0) * 1000 - PROACTIVE_REFRESH_MARGIN_MS) {
		return await refreshToken();
	}
	return tok.access_token;
}

async function rpc(method, params, sessionId, access) {
	const headers = {
		"Content-Type": "application/json",
		"Accept": "application/json, text/event-stream",
		"Authorization": "Bearer " + access,
	};
	if (sessionId) headers["mcp-session-id"] = sessionId;
	const resp = await fetch(MCP_URL, {
		method: "POST",
		headers,
		body: JSON.stringify({ jsonrpc: "2.0", id: 1, method, params }),
	});
	const sid = resp.headers.get("mcp-session-id");
	const text = await resp.text();
	const ct = resp.headers.get("content-type") || "";
	// An expired token answers 401 with an empty body; JSON.parse("") would
	// surface as a bare "Unexpected end of JSON input" that no auth-retry
	// regex can match. Name HTTP auth failures before any parsing.
	if (resp.status === 401 || resp.status === 403) {
		throw new Error("auth error: HTTP " + resp.status + " " + (text || "(empty body)").slice(0, 200));
	}
	let payload;
	try {
		if (ct.includes("text/event-stream")) {
			const dataLines = text.split("\n").filter(l => l.startsWith("data: ")).map(l => l.slice(6));
			if (!dataLines.length || !dataLines[dataLines.length - 1]) {
				throw new Error("empty SSE payload (HTTP " + resp.status + ")");
			}
			payload = JSON.parse(dataLines[dataLines.length - 1]);
		} else {
			if (!text) throw new Error("empty body (HTTP " + resp.status + ")");
			payload = JSON.parse(text);
		}
	} catch (e) {
		if (/auth error/.test(e.message)) throw e;
		throw new Error("non-JSON response (HTTP " + resp.status + ", " + (ct || "no content-type") + "): " + (text || e.message).slice(0, 200));
	}
	return { sid, payload, status: resp.status };
}

function call(name, args, sid, access) {
	return rpc("tools/call", { name, arguments: args }, sid, access);
}

async function queryAll(sql, sid, access) {
	const PAGE = 100;
	let all = [];
	for (let offset = 0; ; offset += PAGE) {
		const res = await call("notion-query-data-sources", {
			data: {
				data_source_urls: ["collection://" + DB_ID],
				query: sql + " LIMIT " + PAGE + " OFFSET " + offset,
				mode: "sql",
			},
		}, sid, access);
		if (res.payload.error) throw new Error("query failed: " + JSON.stringify(res.payload.error));
		const text = (res.payload.result && res.payload.result.content || []).map(c => c.text || "").join("\n");
		let page;
		try {
			page = JSON.parse(text);
		} catch (e) {
			throw new Error("query returned non-JSON: " + (text || "").slice(0, 200));
		}
		all = all.concat(page.results || []);
		if (!page.results || page.results.length < PAGE) break;
	}
	return all;
}

(async () => {
	try {
		const job = readJson(process.argv[2]);
		const access = await ensureFreshAccess();
		const init = await rpc("initialize", {
			protocolVersion: "2025-06-18",
			capabilities: {},
			clientInfo: { name: "zcode-40db-push", version: "1.0" },
		}, null, access);
		if (init.payload.error) throw new Error("initialize failed: " + JSON.stringify(init.payload.error));
		const sid = init.sid;
		await rpc("notifications/initialized", {}, sid, access);

		// Resolve page urls for every id we intend to touch.
		const want = new Set(job.updates.map(u => u.id));
		const rows = await queryAll('SELECT "CARD_TYPE_ID", "url" FROM "collection://' + DB_ID + '"', sid, access);
		const urlById = new Map();
		for (const r of rows) if (r.CARD_TYPE_ID && r.url) urlById.set(r.CARD_TYPE_ID, r.url);
		const missing = [...want].filter(id => !urlById.has(id));
		if (missing.length) throw new Error("no Notion row/url for: " + missing.join(", "));

		for (const u of job.updates) {
			const res = await call("notion-update-page", {
				page_id: urlById.get(u.id),
				command: "update_properties",
				properties: u.properties,
			}, sid, access);
			if (res.payload.error) throw new Error("update " + u.id + " failed: " + JSON.stringify(res.payload.error));
			console.log("updated:", u.id, JSON.stringify(u.properties));
		}

		if (job.creates && job.creates.length) {
			const res = await call("notion-create-pages", {
				parent: { data_source_id: DB_ID },
				pages: job.creates.map(c => ({ properties: c.properties })),
			}, sid, access);
			if (res.payload.error) throw new Error("create failed: " + JSON.stringify(res.payload.error));
			console.log("created:", job.creates.map(c => c.properties.CARD_TYPE_ID).join(", "));
		}

		// Echo the touched rows back for eyeball verification.
		const verifyIds = [...want, ...(job.creates || []).map(c => c.properties.CARD_TYPE_ID)];
		const verify = await queryAll('SELECT "CARD_TYPE_ID", "中文名", "rarity", "ATK", "card desc", "tag", "状态", "Unity 配置状态", "生物", "utility" FROM "collection://' + DB_ID + '"', sid, access);
		for (const r of verify) {
			if (verifyIds.includes(r.CARD_TYPE_ID)) console.log("VERIFY:", JSON.stringify(r));
		}
	} catch (e) {
		console.log("FAILED:", e.message);
		process.exit(1);
	}
})();
