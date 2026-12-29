# OneDeck API (async PvP backend)

Express + better-sqlite3 backend for ghost-deck async PvP and balance stats.
Single-file server (`server.js`), same deployment model as pkidle.

## Layout on server

```
/var/www/onedeck/
├── server/     # this folder (code)
└── data/       # SQLite db + admin_token.txt + pm2 logs (server-side only, never commit)
```

## Endpoints

| Method | Path | Purpose |
|--------|------|---------|
| POST | `/api/players/register` | `{username}` -> `{playerId}`; 409 on name conflict |
| POST | `/api/decks` | upload ghost deck snapshot; idempotent per `(fingerprint, game_version, session_num)` — same content re-uploaded to the same version + session returns HTTP `201` with `{deckId, flagged, poolEligible, deduped: true}` and reuses the existing row (keeping its snapshot fields while merging `pool_eligible` and `flag` upward only); different session or version inserts a new row (`deduped: false`). A deck whose content fingerprint is already flagged lands (or stays) flagged |
| GET | `/api/decks/opponents?playerId&gameVersion&maxSession&perSession[&minSession][&includeSelf=1][&targetRating&battleIndex&mmrSpread&depthStepPerBand]` | batch opponent decks (`perSession` default 2, 1..10; `minSession` default 0); flagged decks are never returned, decks CONTAINING an active combo are withheld too (multiset containment), `flaggedDeckIds` lists the flagged ids inside the requested range and `blockedCombos` carries the active combo card sets, both so the client can drop cached copies; `includeSelf=1` (client test toggle) drops the self-exclusion so the requester's own decks can come back. Optional band-targeted serving (omitting `targetRating` keeps legacy random serving): when a valid `targetRating` (100..4000) is given, each band `s` prefers raw `uploader_mmr` in `[targetRating - mmrSpread - step*(s-battleIndex), targetRating + mmrSpread - step*(s-battleIndex)]` (`mmrSpread` default 160, `depthStepPerBand` default 40, `battleIndex` default 0), filling thin intervals from nearest band-compensated `EffectiveRating` inside the existing maturity tiers (`soft`/`hardRest`/`rest` order preserved) so starved bands still return decks |
| POST | `/api/matches/report` | battle result, idempotent by `reportId`; optional `drawKind` (`natural` = both HP <= 0, `forced` = an L0 budget-cap conclusion, `abnormal` = non-contest void) + `ownerHp`/`enemyHp`. Non-empty `drawKind` outranks `won` (`won` stores `0`); a draw increments the ghost's `defense_draws_natural`/`defense_draws_forced` instead of `defense_wins`/`defense_losses` (D2 ruling 2026-11-26), and `forced` / `abnormal` also leave player `mmr` and `mmr_games` unchanged (`abnormal` touches zero `defense_*` counters); unknown kinds coerce to `''` (never a 400 — the client outbox drops the whole run on 4xx); `gameVersion` must equal the opponent deck's `game_version` (mismatch -> `400 game_version_mismatch` so stale cached ghosts cannot pollute this version's MMR or the ghost's defense stats; omitted `gameVersion` falls back to `deck.game_version`) |
| POST | `/api/loop-reports` | infinity-loop evidence against a ghost deck: `{playerId, gameVersion, opponentDeckId, verdict, seed, signals, payload}`. Verdict `EnemyDeck` (= a headless re-run proved the ghost loops by itself) flags the deck's CONTENT fingerprint and — when the payload carries a proven minimum (`oneMinimal`, not `truncated`/`multiSeedStable: false`, AND either `unbounded` true or both `workExplosion` and `productionWorkExplosion` true) — registers the minimized card set in the combo library (response: `comboKey`, `comboStatus`). `unbounded` is criterion v2 (plan §26, 2026-09-20): a periodic arrangement run the round boundary did not reset; `workExplosion` is a proven single-reveal cascade-work explosion (plan `plan-cascade-work-budget-cap-2026-12-27.md`, minimized with `WorkExplosionTripped` as predicate and verified on every `reproSeed`), and `productionWorkExplosion: true` proves the same minimized set also trips the work budget under `Production()` parameters (fatigue on, normal HP). Payloads with neither track (or `workExplosion` without `productionWorkExplosion`) are refused so neither a gate-bounded repetition nor an isolation-only explosion can register. Every other verdict is stored as evidence and changes no state. Idempotent per `(deck, fingerprint, seed, verdict, reporter)` |
| POST | `/api/stats/snapshot` | lifetime cumulative shop/winrate stats (upsert, retry-safe) |
| POST | `/api/runs` | one full run record with shop visits + combats, idempotent by `runId`; zero-combat runs are skipped (responds ok, stores nothing). Each combat carries optional `drawKind`/`forcedReason` (`rounds` / `totalReveals` / `cascadeWork`), `ownerHp`/`enemyHp`, `reveals` and the full-int32 `combatSeed` (`Rng.StableHash` is signed) |
| POST | `/api/cards/catalog` | card metadata per game version (upsert) |
| GET | `/api/meta/state?playerId&gameVersion` | outer-loop state: `xp`, `picksGranted`, `legacyMigrated`, `concludedRuns` (G high-water), `meta` tiers, the unlocked card ids (`unlocks`) and the fixed unlock catalog keys (`fixedUnlocks`, plan 2026-12-21). The first read also runs the one-time legacy migration (an account with an uploaded run/deck gets its version catalog unlocked) |
| POST | `/api/meta/commit` | one run-end settlement (`openId`, `xp`, `picksGranted`, `concludedRuns`, `unlocks`, `fixedUnlocks`, `meta`) - idempotent by `(playerId, openId)` and merged monotonically (xp / picks / tiers / concludedRuns never regress; unlocks / fixedUnlocks union). Unknown card ids come back in `ignored`, never a 400; fixed unlock keys are only length/format-bounded (the client filters its own catalog) |
| GET | `/api/health` | liveness |
| GET | `/admin?token=...` | HTML dashboard (includes the infinity gate section) |
| POST | `/admin/decks/unflag?token=...&deckId=..` | lift the flag on a single deck row |
| POST | `/admin/decks/unflag?token=...&fingerprint=..` | clear a content key: unflags every row carrying it AND deregisters it, so later uploads are not auto-flagged |
| POST | `/admin/combos/status?token=...` | body `comboKey` + `status` (`retired` / `active`) + optional `reason`: retire a combo (stop withholding decks that contain it — use it when the cards were patched) or bring it back |

## Infinity gate (plan §20 / §21 / §26)

A deck that loops forever by itself must never be served, at two granularities:

- **Deck content (P3).** The flag keys on the deck's card MULTISET fingerprint — not on `deck_id`,
  because uploads only dedupe within the same `(game_version, session_num)` — cross-session or
  cross-version re-uploads still insert new rows and a row-level flag would be evaded by them.
  One confirmed report flags; `loop_reports` keeps the reporter and the payload for the
  audit trail.
- **Combo library (P4).** A report whose evidence carries a PROVEN minimum (`unbounded`, or
  `workExplosion` together with `productionWorkExplosion`, plus 1-minimal, multi-seed stable, untruncated) also registers that card set, and from then on any deck CONTAINING
  the set is withheld — an offender cannot dodge the gate by padding their deck. Admin can retire a
  combo after the cards are patched, or reactivate it.
- **"Unbounded" is criterion v2 (§26, 2026-09-20).** The verdict must come from a PERIODIC
  arrangement run the round boundary did not reset: the once-per-round revive gate bounds a loop
  like `GRAVE_HEXER`×2 to ~4 cycles per round while rounds keep advancing, and flagging that was a
  false positive (measured: bounded forms top out at 4 cycles, true loops start at 18). Retiring the
  combos that no longer qualify is a supported admin path — the 2026-09-20 card-change re-scan
  retired 5 of 6 combos and unflagged 10 deck fingerprints on exactly this evidence.

Deployment: existing dbs migrate on boot (`ensureColumn` -> fingerprint backfill for rows that
predate the column -> transaction collapsing legacy duplicate `(fingerprint, game_version, session_num)`
rows onto the lowest `deck_id` survivor with one-way `MAX(pool_eligible)` / `MAX(flag)` merge -> partial
unique index `idx_decks_dedup_key ... WHERE fingerprint != ''`), so no manual migration step.
The backfill and dedupe must run before the index creation so pre-existing duplicates cannot make
`CREATE UNIQUE INDEX` abort boot. Always back up the live DB online (`scripts/backup-db.js`, see
Deploy) before deploying a server update that runs boot migrations.

## Draws (2026-11-26 draw plan)

Draws are recorded per kind and shown as draws (never as losses):

- **"Work-explosion" is single-cascade budget proof (plan-cascade-work-budget-cap-2026-12-27).** A deck that
  does not form an in-round periodic cycle can still explode inside ONE reveal (for example a
  HEXBLADE + curse-enhancement feedback loop). The client fuse trips `CombatBudgetGuard` CascadeWork,
  ddmin minimizes under `WorkExplosionTripped`, and only 1-minimal, untruncated, multi-seed stable sets
  whose minimum also trips the budget under `Production()` (fatigue and HP clocks on) on every
  `reproSeed` are reported with `workExplosion: true` and `productionWorkExplosion: true` (`unbounded`
  stays false). Isolation-only explosions (fatigue off, 100M-HP dummy) stay `unresolved` with empty
  `reportJson` and are never posted or ingested — they do not hang real clients (user ruling 2026-12-27).
  Explosions that do reproduce under `Production()` are also bounded by the client `CascadeWork` fuse
  (forced draw, `forced_reason = cascadeWork`, no heart loss) rather than crashing the player.

- `run_combats.draw_kind` holds `natural` / `forced` (draws) or `abnormal` (non-contest void) — the
  draw predicate is `draw_kind IN ('natural', 'forced')` and any non-empty `drawKind` outranks `won`
  (a payload with both stores `won = 0`).
  `forced_reason` (`rounds` / `totalReveals` / `cascadeWork`) is written only for forced draws; `owner_hp` /
  `enemy_hp` / `reveals` / `combat_seed` are display and audit data, never the authority.
- `match_reports.draw_kind` likewise; a draw increments the ghost deck's per-kind
  `defense_draws_natural` / `defense_draws_forced` and leaves `defense_wins` / `defense_losses`
  untouched (D2 ruling). `abnormal` leaves all four `defense_*` counters and player `mmr`/`mmr_games`
  untouched (backfill replay follows the same rule).
- `stats_snapshots.draws_natural` / `draws_forced` are nullable: a snapshot without them (legacy
  client) keeps the stored values via `COALESCE` in the upsert, so old clients never zero counters.
- Body limit is `900kb` (under nginx's 1 MB `client_max_body_size`); long forced-draw combats used
  to exceed the old `256kb` cap and the client dropped the whole run. The client additionally caps
  each combat's series to 500 samples (first 450 + last 50) before upload.
- The admin dashboard has an overview pair of draw counter cards and a "Draws · natural + forced"
  section (latest 50, LEFT JOIN decks so default-pool draws — `opponent_deck_id` NULL — still show);
  the card win-rate table lists `draws nat` / `draws forced`, the ghost defense table lists
  `defense draws nat` / `defense draws forced`, and the run page renders `draw (natural)` /
  `draw (forced: <reason>)` with HP-left and reveal counts.

## Tests

```bash
npm test        # node --test, throwaway DATA_DIR (tests/loopReports.test.js, tests/combos.test.js)
```

## Deploy

```bash
cd /var/www/onedeck/server
npm install --omit=dev
pm2 start ecosystem.config.js
pm2 save
pm2 startup          # then run the printed command
sudo cp nginx/onedeck.conf /etc/nginx/conf.d/onedeck.conf
sudo rm /etc/nginx/sites-enabled/default   # stock placeholder site
sudo nginx -t && sudo systemctl reload nginx
```

## Update deploy (code-only change, e.g. the P3/P4 infinity gate)

**Transport is the Alibaba Cloud Workbench CLI, not SSH** — this project's ECS ops have gone
through it since the backend first shipped (`无公网 IP 运维走 workbench-cli skill`, see
`tools/outputs/dump_catalog.py` for the same pattern). One-off invocations are stateless, so
chain everything that shares context with `&&` in a single call.

```
INSTANCE=i-uf66n1ofpudgn9b6rg7o      # onedeck box
REMOTE=/var/www/onedeck/server        # code
DB=/var/www/onedeck/data/onedeck.db   # db (DATA_DIR default resolves here)
```

```bash
# 0) one-time: install the CLI and configure credentials
curl -fsSL https://workbench-cli.oss-cn-hangzhou.aliyuncs.com/install.sh | bash   # Windows: install.ps1
#   ~/.workbench/config.json (chmod 600) — mode AK | RamRoleArn | CredentialsCmd | CredentialsURI
#   Windows: the installer refuses (MINGW/MSYS); download workbench-windows-amd64.zip, verify it
#   against the published checksums.sha256, and put workbench.exe on PATH.

# ⚠ Git Bash rewrites a REMOTE path argument (/var/www/...) into D:/Program Files/Git/var/www/...,
#   which fails with InvalidParameter.Path. Set MSYS_NO_PATHCONV=1 for every upload/download.
export MSYS_NO_PATHCONV=1

# ⚠ `download`'s LOCAL path must be Windows-shaped: a Windows CLI reads /tmp/x.js as D:\tmp\x.js
#   (and creates D:\tmp). Use e.g. C:/Users/<you>/AppData/Local/Temp/x.js.

# 1) back the live db up ONLINE first — WAL-safe: a plain `cp onedeck.db` can silently miss
#    pages still in onedeck.db-wal. (This is a new file; nothing is overwritten.)
workbench upload server/onedeck-api/scripts/backup-db.js "$REMOTE/scripts/backup-db.js" --instance-id $INSTANCE
workbench exec --instance-id $INSTANCE --output json --timeout 60 \
  --command "cd $REMOTE && node scripts/backup-db.js"

# 2) push the server files. `upload` refuses to overwrite without confirmation, so the
#    server.js replacement is written through the remote shell instead (same file, one command).
workbench exec --instance-id $INSTANCE --output json --timeout 60 \
  --command "cd $REMOTE && cp server.js server.js.prev-$(date +%Y%m%d-%H%M%S) && echo backed-up"
workbench upload server/onedeck-api/server.js "$REMOTE/server.js.new" --instance-id $INSTANCE
workbench exec --instance-id $INSTANCE --output json \
  --command "cd $REMOTE && node --check server.js.new 2>/dev/null || cp server.js.new /tmp/c.js && node --check /tmp/c.js && rm -f /tmp/c.js"
workbench exec --instance-id $INSTANCE --output json \
  --command "cd $REMOTE && mv server.js.new server.js && pm2 restart onedeck-api"
#   `npm install --omit=dev` belongs here ONLY when the dependency block changed — otherwise it
#   just churns node_modules on a live box. Check with: git diff <deployed-commit>..HEAD -- package.json
#   Note: `node --check` refuses the .new extension, hence the copy-to-.js dance above.

# 3) verify from the dev machine: health, and that the NEW route exists.
#    401 unknown_player = deployed; 404 not_found = still the old code.
curl -s http://8.153.150.197/api/health
curl -s -o /dev/null -w '%{http_code}\n' -X POST http://8.153.150.197/api/loop-reports \
  -H 'Content-Type: application/json' -d '{}'

# 4) verify the migration applied, then read the log tail
workbench exec --instance-id $INSTANCE --output json --command "cd $REMOTE && node scripts/inspect-db.js"
workbench exec --instance-id $INSTANCE --output json --command "pm2 logs onedeck-api --lines 30 --nostream"
```

`inspect-db.js` is read-only and prints `MISSING` for anything the code expects but the db lacks
(the boot migration adds columns and tables; the fingerprint backfill reports its row count in the
log). Both scripts resolve the db exactly like `server.js`, so no `DATA_DIR` is needed on the box.

`pm2 restart` is a service restart — per the workbench skill's own rule, announce it before running
it. **Rollback**: put `server.js.prev-<stamp>` back + `pm2 restart onedeck-api`; the db backup is
insurance for the unexpected, not a required rollback step. One caveat when rolling back across the
deck-dedupe deploy: `idx_decks_dedup_key` is a UNIQUE index on `(fingerprint, game_version, session_num)`
and pre-dedupe `server.js` does a plain `INSERT` on re-upload, which would hit `SQLITE_CONSTRAINT_UNIQUE`
(HTTP 500). Drop it on rollback if the old code must accept duplicate uploads:
`sqlite3 /var/www/onedeck/data/onedeck.db "DROP INDEX IF EXISTS idx_decks_dedup_key;"` (or via node
better-sqlite3).

## Ops notes

- Admin token lives at `data/admin_token.txt` (auto-generated on first boot,
  or set env `ADMIN_TOKEN`).
- Logs: `pm2 logs onedeck-api`.
- DB: `data/onedeck.db` (SQLite, WAL mode).
- Idempotency: deck uploads dedupe by `(fingerprint, game_version, session_num)`
  (HTTP 201 with `deduped: true` on reuse); cards append freely; match reports dedupe by `reportId`;
  runs dedupe by `runId`; stats snapshots upsert by
  `(playerId, kind, gameVersion, cardTypeID, sessionNum)` so retries never double-count.
- `trust proxy = true`: the app trusts X-Forwarded-For for rate-limit keys. This is
  safe only because it binds 127.0.0.1 behind nginx — never expose port 3000 directly.
- Local run: `npm install --omit=dev`, then `DATA_DIR=data node server.js`
  (PowerShell: `$env:DATA_DIR="data"; node server.js`) — binds 127.0.0.1:3000, db in
  `server/onedeck-api/data/` (gitignored). The default DATA_DIR resolves one level up
  and is meant for the ECS layout only.
