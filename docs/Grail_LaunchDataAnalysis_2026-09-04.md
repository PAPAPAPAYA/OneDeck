# Grail (Sokpop Collective) — Steam Launch Data Study

- **Data collected**: 2026-09-04, 01:42–02:30 UTC (day 4 after launch). All Steam numbers are point-in-time snapshots via the public Steam Web API.
- **Purpose**: competitive reference for OneDeck's async-PvP design (deckbuilder + autobattler + async PvP). See `plans/plan-async-pvp-client-2026-09-03.md`.
- **TL;DR**: 145 reviews in ~3.5 days (91% positive, "Very Positive"); estimated day-1 sales 1,400–1,900 units, week-1 ~7,000–10,000, month-1 13.5k–26k, year-1 24k–44k (year-1 band cut ~40% after genre-decay calibration against 9 comparable games). Wishlist figures are not publicly obtainable.

## 1. Game Overview

| Item | Value |
|------|-------|
| Title / AppID | Grail / 3597200 |
| Developer | Sokpop Collective (lead: Tijmen "Tio") |
| Released | 2026-09-01 (Win + Mac) |
| Price | $9.99 base, -20% launch discount → $7.99 (CN region ¥42 → ¥33.6) |
| Sokpop title # | 112th game, self-described "biggest game ever" |
| Genre | Fantasy deckbuilder **autobattler**: you build the deck, battles play out automatically; async PvP against other players' deck snapshots |
| Meta systems | Ranked ladder (trophies), seasons, monthly cosmetic reward track, Legacy Store; content updates announced free (anti-pay-to-win stance), 4th character in development |
| Demo | Free demo live since at least early July 2026, removed at full launch; save data + trophies carried over; demo players received a compensation gift |
| Post-launch ops | v1.0.2 shipped on day 1 (character unlock grind 200→100 trophies, responding to the dominant early complaint); servers maintenance window 2026-08-28 |
| Press | Rock Paper Shotgun preview 2026-07-14 |

Launch-date announcement news post: 2026-07-09.

## 2. Review Growth (Steam `appreviews` API)

Snapshot totals: **145 reviews — 131 positive / 14 negative ≈ 90% positive → "Very Positive"** (score desc fetched 02:15 UTC 2026-09-04).

Per-day (UTC, from full 144-review dump at 01:42 UTC):

| Date (UTC) | New reviews | Positive |
|------------|------------|----------|
| 2026-09-01 (launch) | 48 | 44 |
| 2026-09-02 | 55 | 52 |
| 2026-09-03 | 39 | 33 |
| 2026-09-04 (first ~1.7 h) | 2 | 2 |

- Launch-day peak: 2026-09-01 17:00–21:59 UTC (~5–7 reviews/hour).
- Current tail: ~1–3 reviews/hour ≈ 35–40/day.
- CCU (ISteamUserStats GetNumberOfCurrentPlayers): 658 at 01:40 UTC, then 639 / 626 — a third-party crawl reported "all-time peak 485 on Sep 1", so the real peak is ≥ 658; concurrent players were still rising on day 4.

### Snapshot anchoring & normalization (added 2026-09-08)

Recheck snapshot times drifted (02:15 → 02:06 → 07:00 → 03:10 → 12:15 UTC), which makes naive "+N in 24 h" comparisons and CCU trends misleading. Conventions from this point on:

1. **Cumulative totals / deltas**: anchored to UTC midnight whenever feasible, so cumulative counts share boundaries with the per-day intake chain. Point-in-time totals as actually observed stay in the recheck sections as raw readings; the series below is the reference.
2. **Per-day intake**: full UTC calendar days (unchanged). "Day N" = Nth UTC calendar day since launch day (launch 2026-09-01 13:00 UTC).
3. **CCU**: only same-clock-hour samples are comparable (≈02:00 UTC = US prime). Cross-hour comparisons (e.g. §10's 07:00-trough vs 02:06-peak "−12%") mix intraday cycle into the trend.
4. Delta windows must state their exact length; never label a drifting window "24 h".

Normalized cumulative series (UTC-midnight anchored, from the intake chain):

| UTC date (00:00) | Cumulative reviews |
|------------------|--------------------|
| Sep 2 | 48 |
| Sep 3 | 103 |
| Sep 4 | 142 |
| Sep 5 | 184* |
| Sep 6 | 219* |
| Sep 7 | 245* |
| Sep 8 | 267 |
| Sep 9 | 287† |
| Sep 10 | 296† |
| Sep 11 | 316‡ |
| Sep 12 | 325‡ |
| Sep 13 | 340‡ |
| Sep 14 | 347 |
| Sep 15 | 357 |
| Sep 16 | 366 |
| Sep 17 | 373 |
| Sep 18 | 380 |
| Sep 19 | 385 |
| Sep 20 | 394 |
| Sep 21 | 399 |
| Sep 22 | 400 |
| Sep 30 | 436 (month-1 close) |
| Oct 9 | 468 |
| Oct 13 | 480 |
| Nov 7 | 477 [score] (store tooltip — a narrower corpus than the rows above; **not** "net of removals", corrected 2026-11-23 — see §13 Nov 23) |
| Nov 23 | 527 [all] (community-hub list, same basis as this chain) · 492 [score] (store tooltip) |
| Dec 26 (03:34 UTC sample, day 117) | 581 [all] (community-hub full crawl, US-Pacific posted dates: 503 up / 78 down) · 541 [score] (store tooltip and appdetails: 86%, "Very Positive") |
| Dec 27 (12:45 UTC sample, day 118) | 583 [all] (community-hub full crawl, US-Pacific posted dates: 505 up / 78 down) · 543 [score] (store tooltip and appdetails: 86%, "Very Positive") |

\* Day-4 intake: §9 first reported 43; cumulative reconciliation on Sep 7 (249 = 219 + 26 + 4, exact) favors 42, so the chain standardizes on 42 (±1 on the Sep-5..8 anchors). Raw point-in-time readings, kept for reference: 145 @ Sep 4 02:15 · 186 @ Sep 5 02:06 · 230 @ Sep 6 07:00 · 249 @ Sep 7 03:10 · 279 @ Sep 8 12:15.

† Sep 9 anchor = **287 exact** (dual-sample totals at 03:32 UTC, zero Sep-9 reviews existed before 04:38 UTC): day-8 final intake is therefore **20** (267 + 20), one more than the 19 first chained from cache-gapped lists. Sep 10 anchor = 287 + day-9 intake 9.

‡ Sep 11–13 anchors corrected on 2026-09-13: the first pass (written Sep 12) mis-derived the UTC day boundaries (off by ~4 h → day-10/day-11 first reported as 17/11). Correct full-day closures from raw timestamps: **day-10 (Sep 10) = 20, day-11 (Sep 11) = 9, day-12 (Sep 12) = 15**, and the chain closes exactly: 296 + 20 + 9 = 325 (Sep 12 00:00), + 15 = 340 = observed totals (Sep 13 03:21, whose newest review is Sep 12 21:34 — the appreviews edge cache was ~6 h stale at sampling). Raw point-in-time readings now: … 287 @ Sep 9 03:32 · 299 @ Sep 10 02:56 · 327 @ Sep 12 05:55 · 340 @ Sep 13 03:21. Standing lessons: (1) partial-day rates are recorded as observations only, never chained forward; (2) UTC day boundaries must come from a script (`1788220800 + N·86400` from the verified Sep 1 00:00 epoch), never from mental date arithmetic.

Like-for-like CCU (≈02:00–03:10 UTC samples only): 658 (d4) → 634 (d5) → 593 (d7) ≈ −5%/day in the US-prime window. Off-peak readings (556 @ Sep 6 07:00, 464 @ Sep 8 11:57) are not comparable and are excluded from trend claims.

## 3. Review Language Distribution

Full-dump counts (n = 144) matched per-language `query_summary` totals exactly (sum = 144), so this is complete, not sampled:

| Language | Reviews | Share | Positive rate |
|----------|---------|-------|---------------|
| english | 108 | 75.0% | 91% (98/108) |
| schinese | 13 | 9.0% | 100% (13/13) |
| spanish | 5 | 3.5% | 80% |
| japanese | 3 | 2.1% | 2/3 |
| brazilian | 3 | 2.1% | 100% |
| polish / german / french / latam | 2 each | 1.4% each | all positive |
| russian / koreana / dutch | 1 each | 0.7% each | all positive |
| danish | 1 | 0.7% | 0/1 |

Notes: English-dominated coverage typical of a self-published indie; Simplified Chinese is the #2 language at 9% with zero negative reviews.

## 4. Sales & Revenue Estimates

Method:

- **Reviews → units multiplier 30–40×** (empirical median ≈ 35×, r/gamedev study; band widened for launch-discount/demo-conversion effects).
- Decay-corrected extrapolation of Grail's own review curve against genre benchmarks (§5).
- Prices: $7.99 during launch discount (~first 2 weeks), $9.99 after; month-1 blended $8.79 (60% discounted / 40% full), year-1 blended $9.30 (mostly full price, occasional -25% sales).
- FX: **1 USD = 6.736 CNY** (2026-09-04, open.er-api.com).

| Period | Review assumption | Est. units | Gross revenue (before Valve 30%) | Net after Valve 30% |
|--------|-------------------|-----------|----------------------------------|---------------------|
| Day 1 | 48 (measured) | 1,400 – 1,900 | $11.2k–15.2k ≈ **¥7.5万 – 10.2万** | ¥5.3万 – 7.2万 |
| Week 1 | ~245 (measured D1–D3 + tail) | 7,000 – 10,000 | $56k–80k ≈ **¥37.7万 – 53.8万** | ¥26.4万 – 37.7万 |
| Month 1 | ~450–650 (2.0–2.6× week 1) | 13,500 – 26,000 | $119k–229k ≈ **¥80万 – 154万** | ¥56万 – 108万 |
| Year 1 | ~800–1,100 lifetime (1.5–2.0× month 1) | 24,000 – 44,000 | $223k–409k ≈ **¥150万 – 276万** | ¥105万 – 193万 |

Confidence notes:

- Day-1 / week-1 rows are anchored on measured review counts; the multiplier band is the dominant uncertainty.
- The **year-1 row is the corrected estimate**. The first-pass model (year-1 = 3.3–4.4× month 1 ≈ ¥345万–501万 gross) was **too optimistic**; see §5.
- Unit prices use USD as the settlement currency; regional prices (e.g. CN ¥33.6 ≈ $4.7) mean the real blended ASP sits between the CN-denominated and USD-denominated views — realistic month-1 gross is likely in the lower-middle of the stated band.
- Not deducted: refunds (card roguelikes typically 5–10%), taxes, platform marketing.

## 5. Genre Decay Calibration (9 comparable games)

### Method and limitations

- Fetched full review timelines for 9 deckbuilder/roguelike comps via the `appreviews` cursor API.
- **API limitation discovered**: the review cursor only reaches back ~30 days. Launch-window (week-1/month-1) curves of older games are therefore not reconstructable this way; an early first-pass "M1/W1" ratio table built from windowed data was invalid and discarded. Wayback Machine snapshots of the comp store pages were unavailable for their launch weeks, so no external week-1 anchors either.
- What remains valid and is used here: **lifetime review totals** + **last-28-day intake** (window fully inside the cursor range) + official launch dates via `appdetails`.

### Long-tail calibration table (measured 2026-09-04)

| Game | Lifetime reviews | Last 28 days | Tail rate (% of lifetime / 28d) | Launch (verified via appdetails) |
|------|------------------|--------------|--------------------------------|----------------------------------|
| Dungeon Clawler | 3,970 | 45 | **1.13%** | 1.0: 2026-04-30 (EA since 2024-11) |
| Shogun Showdown | 7,021 | 73 | 1.04% | 2024-09-05 |
| Dicey Dungeons | 11,854 | 109 | 0.92% | ~Jul 2019 |
| Slice & Dice | 2,569 | 18 | 0.70% | ~2023 (EA) |
| Stacklands | 30,242 | 200 | 0.66% | 2022-04-08 |
| Cobalt Core | 4,376 | 28 | 0.64% | ~Sep 2023 |
| Backpack Battles | 20,670 | 128 | 0.62% | 1.0: 2025-06-13 (EA 2024-04) |
| Wildfrost | 8,833 | 30 | 0.34% | 2023-04-12 |
| Luck be a Landlord | 11,526 | 28 | 0.24% | ~2022 |

(Unmarked launch dates are approximate from public release history; lifetime totals and 28-day intakes are exact API values.)

### Findings

1. **Genre steady-state decay: monthly review intake = 0.24%–1.13% of lifetime total** (0.6–1.1% for actively-updated games; 0.25–0.35% once dormant).
2. Cross-check of the original Grail model: assuming year-1 = 3.6× month-1 implies a month-10–12 intake of 1.8–2.4% of lifetime per month — **2×+ above the most active comp measured**. Rejected.
3. Corrected model: year-1 = 1.5–2.0× month-1 implies a month-12 tail of 0.4–0.9% of lifetime — inside the measured band, top end justified only by sustained season/content cadence.
4. Caveats: Stacklands' tail is possibly inflated by *Stacklands 2000* buzz; Dungeon Clawler's tail reflects a 1.0 relaunch only 4 months prior.
5. Grail-specific upside: async PvP + seasons + free updates support retention (Backpack-Battles-like shape, upper band); downside: $9.99 is 2–3× Sokpop's historical $3–4 price, which may push the reviews→units multiplier above 40× (fewer units per review).

### Fresh-launch cohort anchor (August 2026 releases)

Same-genre games launched 3–4 weeks before this study — their entire life-to-date fits inside the 30-day review-cursor window, so their true day-1 counts are directly measurable (found via web search of genre launches; the store search API was rate-limited this session):

| Game | Launch | D1 | D3 | W1 | Total at ~4 weeks | Positive | Note |
|------|--------|----|----|----|--------------------|----------|------|
| **Montabi** | 2026-08-06 | **48** | 84 | 109 | 149 (29d) | 95% | Creature-collector deckbuilder, published by Akupara Games |
| **Re:Night** | 2026-08-04 | **43** | 82 | 143 | 166 (31d) | 91% | SRPG × deckbuilder |
| **Lucky Shot** | 2026-08-07 | **42** | 80 | 117 | 164 (28d) | 98% | Roguelike deckbuilder |
| Dominocalypse | 2026-08-13 | 4 | 8 | 9 | 12 (22d) | 100% | Dominoes × deckbuilder; near-zero traction |
| Hell Deck | 2026-08-03 | 3 | 19 | 38 | 173 (32d) | 88% | Budget-priced (≈ NZ$2); slow-burn growth via W2–W4 |
| Combolands: Roguelike Citybuilder | 2026-08-24 | 145 | 332 | 762 | 923 (11d) | 98% | Strong-launch contrast point (3× Grail's D1) |

Interpretation:

1. Grail's day-1 count (48) sits exactly in the **42–48 band** of three mid-size indie deckbuilders (Montabi / Re:Night / Lucky Shot). That cohort reached **149–166 reviews by week 4** (D1→W4 multiple ≈ 3–4×) with 91–98% positive scores.
2. Grail is running **~2–3× hotter than its own day-1 cohort**: 145 reviews by day 4 vs peers' 80–84 at D3, projected week-1 ~235 vs peers' 109–143. The excess is consistent with Sokpop's existing audience + demo carry-over conversion rather than a genre-generic effect.
3. Model cross-check: scaling the cohort's trajectory (≈220–280 year-1 reviews → ~7k–11k units at 30–40×) by Grail's measured 2–3× launch advantage lands inside the corrected year-1 band in §4 (24k–44k units) — the two independent estimates agree.

4. For OneDeck's own sales modeling this cohort is the cleanest genre anchor available: **day-1 ≈ 40–50 reviews → ~7k–11k year-1 units** (30–40× multiplier + genre decay), to be scaled by a launch-advantage coefficient — Grail itself measures ≈ 2.5–3× versus its day-1 cohort at week 4.

## 6. Wishlist Data — Not Publicly Obtainable

- Valve exposes wishlist data only to the developer in Steamworks; no public API.
- SteamDB no longer publishes wishlist history; Gamalytic and Sensor Tower (VG Insights) require paid API keys; SteamSpy blocked by Cloudflare; the devs have asked for wishlists but never published a number.
- Indirect signals only:
	- Demo live ≥ 8 weeks before launch (Next-Fest-style exposure window), removed at launch with save carry-over — a standard wishlist-conversion setup.
	- Dev's own framing ("our biggest game ever") and the price jump from the studio's usual $3–4 to $9.99 imply wishlist totals meaningfully above prior Sokpop titles.
- A real wishlist curve is only obtainable from the developer or a paid Sensor Tower / Gamalytic subscription.
- *(Addendum 2026-09-18: the pre-launch figure was later obtained — **21,857 outstanding wishlists** via Gamalytic's `game-details` API while it still flagged Grail as unreleased and served the stat on the free tier. Conversion analysis in §12.)*

## 7. OneDeck-Relevant Observations

- **Async PvP shape**: opponents are other players' deck snapshots; ranked ladder scored in trophies with rank-gated matching ("you can't be matched against builds that continued their run if you haven't"); seasons + monthly cosmetic track + Legacy Store for late acquisition — cosmetics-only monetization, free content updates to protect the PvP environment from pay-to-win.
- **Launch ops cadence**: day-1 patch responding to the top progression complaint (unlock grind halved) + one-time compensation gift to demo players; announced offline mode and private lobbies as post-release work — directly relevant reference points for `onedeck-api` scope.
- Review-language mix (75% EN / 9% zh-CN) is a realistic early benchmark for a mid-size self-published card game.

## 8. Verification Checkpoints

- **2026-09-11**: if Grail's total reviews land near ~235, the week-1 extrapolation holds.
	- *Status 2026-09-05*: day-4 intake held at 43 (vs 39 on day 3) instead of decaying; 235 will be crossed around Sep 8, week-1 tracking to **~270–290 reviews** (≈ 8,000–11,000 units). See §9.
	- *Status 2026-09-06*: 235 crossing on Sep 6 (2 days ahead of the revised estimate); day-5 intake 35 confirms the decay curve; week-1 tracking ~270–275 reviews, inside the revised band. See §10.
	- *Status 2026-09-07*: 249 total by day 7 03:10 UTC; day-6 intake ~26 confirms the decay curve; week-1 ≈ 275 on track. See §11.
	- *Status 2026-09-08*: week 1 closed at **267 reviews** (48/55/39/42/35/26/22) — ~1% under the revised 270–275 band; the week-1 → units call (≈8,000–11,000 at 30–40×) stands.
- **2026-09-18**: if the daily rate has dropped below ~15/day, month-1 settles toward the lower band (~450 reviews).
	- *Status 2026-09-08 (interim)*: day-7 intake 22, day-8 tracking ~23/day (12 reviews by 12:15 UTC) — still above the 15/day trigger; month-1 mid-band currently favored.
	- *Status 2026-09-09 (interim, 03:32 UTC)*: day-8 closed at **19** — the 9/8 partial-day extrapolation (~23) overshot; decay to the 15/day trigger now projected around Sep 10–11. Like-for-like CCU (03:10–03:32 UTC): 593 (d7) → 468 (d9) ≈ −11%/day, softening faster than reviews. Negatives flat at 26 (zero new in 15 h). Month-1 increasingly points to the low band (~450–500 reviews); final call at this checkpoint.
	- *Status 2026-09-10 (interim, 02:56 UTC)*: day-9 intake **9** — the 15/day trigger was crossed a day early, so the low-band month-1 condition is already met (projection ≈470–510 reviews ≈ 14k–20k units at 30–40×). Day-10 running 3 reviews by 02:56 UTC (morning block). Like-for-like CCU flattened: 468 (d9) → 465 (d10). Negatives 26 → 25 (one flip/deletion). §12 on Sep 18 closes the call on the full UTC-anchored series.
	- *Status 2026-09-12 (interim, 05:55 UTC)*: *(day counts corrected 2026-09-13 — see the ‡ footnote in §2: day-10 = 20, day-11 = 9, not 17/11)* floor band is noisy at 9–20/day, not a monotone decay. Negatives 25 → 28 (+3: genre-fit "not got the sauce", a first-ever *update-blame* negative alleging post-launch nerfs "ruined the fun from the demo" and calling the game punitive, plus one uncaptured). Watch item: CCU 325 @ 05:55 UTC is an off-anchor reading (05:55 vs the 02–03 UTC comparable block); US-prime sample on Sep 13 will tell whether the d9–d10 plateau (468/465) broke. First czech review in the language mix.
	- *Status 2026-09-13 (interim, 03:21 UTC)*: day-12 = **15** (rebound, highest since day 7) **but with 5 negatives in one day — the worst cohort yet (33% negative)**. New dominant theme: the *endgame* — (a) EN: "played for hours to finally beat the final boss and take the grail… the game then slaps me, says FAIL, and ends my run" (finale reads as a bug or a trap); (b) EN 25 h: undefeated PvP records (10 fights) yet "the final boss (Computer) is just stupidly broken… terrible balancing, no player satisfaction"; (c) EN: "very bad community… cheating, corrupting, abusing" (first community-conduct negative); (d) zh-CN: "除了第二个英雄…其他英雄都太垃圾了…10小时就腻了…深度不深" (character imbalance + shallow depth); (e) DE: "bugs". The endgame/finale now joins matchmaking and patch-nerfs as a design-level complaint axis — and unlike ops issues, it hits the moment of maximum emotional investment. Like-for-like CCU: 468 (d9) → 465 (d10) → **359 (d13)** — the plateau broke, ≈ −8%/day over the last 3 days. Day-13 partial = 0 known (edge cache ~6 h stale at sampling). Month-1 tracking ≈ **510–580 reviews ≈ 15k–23k units** (low-band upper edge to mid-band lower edge). §12 on Sep 18 closes the call.
	- *Status 2026-09-15 (interim, 12:03 UTC)*: day-13 closed at **7**, day-14 at **10**, day-15 partial 3 by 08:59 — floor band now 7–20/day, centered ≈12/day. Anchors: Sep 14 = 347, Sep 15 = 357 (±1: totals 361 @ 12:03 vs 360 surfaced rows — one review hidden by the list-cache gap). Negatives +2 (33 → 35, spike cooling): (a) EN 3.4 h "disappointing vs The Bazaar" grab-bag — low agency, weak balance, punishing upgrades, poor post-battle UI, energy SFX, broken borderless mode, 60 fps cap, font issues at high res; (b) EN 17 h: abandoned 12 runs ("skill matters less than luck"), crash on the final day via transition-animation freeze, and **Continue starts a new run instead of restoring the save** — first save-continuity complaint. Language: EN-dominant (16/20), german 2. Month-1 tracking ≈ **500–520 reviews ≈ 15k–21k units**. CCU 277 @ 11:53 UTC is off-anchor (EU-evening sample), trend check deferred to the §12 anchor. §12 on Sep 18 closes the call.
	- *Status 2026-09-16 (interim, 14:12 UTC)*: day-15 closed at **9** (anchor Sep 16 = 366; totals 372 = 336/36, 90.3%), day-16 running 4–6 by 08:04 UTC (edge-cache lag stretched to ~6–8 h this session). Floor band steady at ~9–12/day. Negatives +1 (35 → 36): EN 14 h "Algebraic Formula Battle Simulator" — argues total deck energy cost must stay net-positive across every shuffle, so randomized play order means one bad sequence drains the run; forced drafting of every pulled card blocks experimentation until the formula is solved. A new sub-flavor of the agency axis: *the game is a solved equation, the player just watches the dice*. First dutch review (75.8 h playtime — a Dutch veteran). Month-1 tracking ≈ **500–520 reviews ≈ 15k–21k units** (unchanged). CCU 321 @ 14:12 UTC off-anchor; anchor check at §12.
	- *Status 2026-09-17 (interim, 03:47 UTC)*: day-16 closed at **7** (new floor; anchor Sep 17 = 373, totals 376 = 339/37, 90.2%), day-17 partial 2 by 02:47 UTC. Negatives +1 (36 → 37): EN 1.3 h, pacing — loves deckbuilders with a constant "engine revving" feel, "here I feel like I'm constantly running on fumes"; **refunded** (second refund in the negative pool) yet still recommends trying it — "the refund window fits a couple of runs", and a demo would help. Constructive tone, voted down anyway. Like-for-like CCU: 359 (d13) → **317 (d17)** = −3%/day — the bleed decelerated from −8%/day. Month-1 tracking **≈490–510 reviews ≈ 15k–20k units** (straddling the low-band boundary). §12 tomorrow (Sep 18, 00:00 UTC anchor) closes the call.

## 9. Recheck — 2026-09-05 (day 4–5)

Snapshot at 02:06 UTC 2026-09-05:

| Metric | Value | vs 2026-09-04 |
|--------|-------|---------------|
| Total reviews | **186** (168 pos / 18 neg, 90.3%, "Very Positive") | +41 in 24 h; positive rate 91% → 90.3% |
| Day-4 intake (Sep 4, full UTC day) | **43** (37 pos) | day 3 was 39 — **no decay yet** |
| CCU | **634** | flat (626–658 band) |

Per-day intake now: 48 → 55 → 39 → 43 → (day 5 in progress).

### Findings

1. **The assumed days-4–7 decay (~25/day) has not materialized** — intake is holding at ~40/day. Week-1 forecast revised up to ~270–290 reviews (8,000–11,000 units at 30–40×); the §8 checkpoint is expected to be crossed ~3 days early.
2. **Language mix shifting east**: of the 48 reviews since Sep 4 00:00 UTC — english 32 (67%, down from 75%), schinese 7 (15%, up from 9%), plus first tchinese and koreana entries. East-Asian reviewers remain almost entirely positive.
3. **Positive rate of the new cohort dropped to 85%** (41/48). Negative-review themes on days 4–5: QoL complaints (a "tutorial replays every match" bug), archetype balance ("sword archetype loses to everything, poison clears at full HP"), flat upgrade bonuses / shallow synergy, and one fundamental "autobattling cards isn't fun". The v1.0.2 patch fixed the top launch complaint (unlock grind), but the complaint mix is rotating toward QoL details and build depth — an early-warning indicator for the score. Watch whether the 90.3% holds over the next few days.
4. **Cohort advantage widening**: Montabi needed 29 days to reach 149 reviews; Grail passed 186 by day 4.5 — the ≈2.5–3× launch-advantage coefficient from §5 holds and may be understated.

## 10. Recheck — 2026-09-06 (day 5–6)

Snapshot at 07:00 UTC 2026-09-06:

| Metric | Value | vs 2026-09-05 |
|--------|-------|---------------|
| Total reviews | **230** (207 pos / 23 neg, 90.0%, "Very Positive") | +44 in 28.9 h (02:06→07:00 UTC, see §2 normalization); cumulative rate pinned at 90% |
| Day-5 intake (Sep 5, full UTC day) | **35** (30 pos) | day 4 was 42 — **decay resumed (-17%)** |
| CCU | **556** | 634 → 556 (**first real dip, -12%**) |

Per-day intake: 48 → 55 → 39 → 42 → 35 → (day 6 in progress).

### Findings

1. **Back on the revised curve**: the days-4 plateau was transient; day-5 intake matches the corrected model (~30/day for days 6–7). Week-1 forecast holds at **~270–275 reviews ≈ 8,000–11,000 units**; the §8 checkpoint (235) is crossed on Sep 6, two days ahead of the revised estimate.
2. **East-Asia share keeps climbing**: of 46 reviews since Sep 5 00:00 UTC — english 28 (61%), schinese 9 (20%), japanese + koreana 6 (14%). CJK ≈ one third of the new cohort; still near-zero negative there except one zh-CN "content unfinished" complaint.
3. **Marginal positive rate stuck at 85% for a second consecutive window** (39/46). Cumulative 90% is carried by launch-window stock; the score floor depends on whether the new complaint mix keeps rotating.
4. **Complaints moved from ops → QoL → design**: the new dominant negative is *irreversible branching under RNG*. A Korean negative explicitly benchmarks the direct competitor: don't expect Backpack Battles — there is no way to re-route a bad branch, so a lucky opponent just wins. First direct-comp comparison in the review base; plus "content not finished" (zh-CN), UI/settings polish, RNG dependence.
5. **OneDeck takeaway**: snapshot-async PvP amplifies RNG blame. Backpack Battles ships reroute/mitigation sinks; a game without them (Grail's branching) gets design-level negatives that ops patches cannot fix. Post-defeat mitigation options may set the review-score floor for this genre — worth reflecting in OneDeck combat/reroll design.

## 11. Recheck — 2026-09-07 (day 6–7)

Snapshot at 03:10 UTC 2026-09-07:

| Metric | Value | vs 2026-09-06 |
|--------|-------|---------------|
| Total reviews | **249** (226 pos / 23 neg, 90.8%, "Very Positive") | +19 in 20 h; cumulative rate 90.0% → 90.8% |
| Day-6 intake (Sep 6, full UTC day) | **~26** (≈25 pos) | day 5 was 35 — corrected-model decay (−26%) |
| CCU | **593** | 556 → 593 (+7%, recovered) |
| USD/CNY | 6.7194 | 6.736 on Sep 4 |

Per-day intake: 48 → 55 → 39 → 42 → 35 → ~26 → (day 7 running ~30/day pace in the 00:00–03:10 UTC block).

### Findings

1. **Week-1 forecast locked in**: day-6 intake landed on the corrected model (~30/day for days 6–7). Week-1 total tracking ≈ **275 reviews ≈ 8,000–11,000 units**, inside the §10 revised band; no model change needed. Next checkpoint (2026-09-18, <15/day → month-1 low band): day 6 at ~26/day is still above the trigger.
2. **Negative-pressure relief**: zero new negatives in the 20 h window (23 → 23). The only Sep-6 negative is a QoL/polish complaint (EN, 9.6 h: "interesting but needs polish; UI choices frustrating; video settings don't work correctly") — ops-level, not design-level. Marginal positive rate rebounded to ~96–100% (vs 85% in the two prior windows) and the cumulative rate ticked up to 90.8%; the §9/§10 early warning did not escalate.
3. **Language mix**: fresh 25-review window (Sep 6 04:03 → Sep 7 03:10) — english 18 (72%), japanese 3, koreana 2, italian 1 (first), brazilian 1, **schinese 0** — first window without zh-CN reviews since launch week; East-Asian share cooled to 20% (from ~33%), read as window volatility rather than trend. *(Corrected 2026-09-08: the closing claim "zh-CN lifetime negative count remains 0" was wrong and contradicted §10 — zh-CN negatives stood at 3 lifetime as of Sep 8: Sep 4 archetype-balance, Sep 5 "content unfinished", Sep 7 a 200-h Backpack Battles veteran's balance critique; zh-CN totals 33 = 30 pos / 3 neg, 91% positive.)*
4. **Intake is now region-cyclical**: the day-7 early block (00:00–03:10 UTC = US prime time) delivered 4+ reviews while Sep-6 EU hours were slow — daily totals sampled in EU-morning hours will understate the pace; prefer 24 h+ windows.
5. **Sales implication**: day-6 ~26 reviews × 30–40× → ~800–1,000 units/day; cumulative week-1 ≈ 8,000–11,000 units unchanged; month-1 bands unchanged.
6. Data-quality note: Steam's `appreviews` edge cache served stale lists intermittently this session (one "recent" page dated ~2 days back while totals were fresh); totals were cross-checked on two independent fetches and the day-6 count reconciled against the cumulative chain (219 + 5 + 21 + 4 = 249, ±2).

## 12. Recheck — 2026-09-18 (day 18, checkpoint close-out)

Snapshot at 03:56 UTC 2026-09-18. The scheduled 00:00 UTC automation run did not fire; taken manually. The list endpoint served ~26 h stale pages this session, so the day-17/day-18 split carries ±1–2.

| Metric | Value | vs 2026-09-17 |
|--------|-------|---------------|
| Total reviews | **380** (343 pos / 37 neg, 90.3%, "Very Positive") | +4 / 24.2 h |
| Day-17 closure (Sep 17) | **4** (confirmed exact on 2026-09-21) | day-16 was 7 |
| Day-18 partial (to 03:56) | **0** (newest review was Sep 17 17:41 — first-pass timestamp misread, corrected 2026-09-21) | — |
| CCU | **283** (03:56, anchor-comparable) | 317 → 283 (−11%) |

Final intake chain (UTC days): 48 → 55 → 39 → 42 → 35 → 26 → 22 → 20 → 9 → 20 → 9 → 15 → 7 → 10 → 9 → 7 → 4 → (day-18 partial 0 at sampling). Cumulative anchor: **Sep 18 = 380 exact** (raw reading 380 @ 03:56 with zero day-18 reviews at sampling).

### Findings

1. **Checkpoint verdict (§8, 2026-09-18)**: the <15/day trigger fired on day 9 and held — day-16 closed at 7, day-17 at ≈4. **Month-1 verdict: low band, ≈490–510 reviews ≈ 15k–20k units; net ≈ $88k–119k ≈ ¥59万–80万** (FX 6.726). The mid band (550–650) is unreachable without an external event (season-1 content, a streamer wave).
2. **Week-1 verification (the §8 original checkpoint)**: 267 actual vs ~235 projected — +14%; the 270–275 revised band was essentially exact (267, −1%).
3. **CCU (anchor-comparable series)**: 658 (d4) → 634 (d5) → 593 (d7) → 468 (d9) → 465 (d10) → 359 (d13) → 317 (d17) → 283 (d18). Two phases: −8%/day (d10–d13), then −3.3%/day (d13–d17). CCU is decaying slower than review intake over the same windows — consistent with a retained core (season/ladder players log in but rarely review).
4. **Negatives**: 37 total, but only +4 in the final 5 days (the day-12 five-negative cohort was the spike). Cumulative rate pinned at 90.2–90.3% for the whole week. Day-18 taxonomy: matchmaking/PvP fairness (3–4) · balance/character (4–5) · endgame/finale design (3) · update nerfs (2) · agency/formula (2–3) · tech: crashes/save/UI (5–6) · pacing/refund (2) · community conduct (1) · genre-fit (1–2). No new theme since Sep 13.
5. Ops cadence observed: no new patch announced through day 18 in the review corpus; the update-blame complaint thread (§10–§12) therefore remains unaddressed as of this snapshot.

### Wishlist-conversion addendum (added 2026-09-18)

Pre-launch outstanding wishlists: **21,857** (Gamalytic `game-details` API; surfaced via its unreleased-state free tier — see §6 addendum).

| Window | Est. units | Wishlist-equivalent conversion (of 21,857) |
|--------|-----------|--------------------------------------------|
| Day 1 | 1,440–1,920 | **6.6–8.8%** (mid ≈7.7%) |
| Week 1 | 8,000–10,700 | **37–49%** (mid ≈43%) |
| Month 1 | 15,000–20,000 | 69–91% — impossible as true conversion |

Interpretation:

- These are *wishlist-equivalent* rates, not true conversion: the numerator includes buyers who never wishlisted (Sokpop's 112-game brand audience buying on release day, demo players converting directly, external traffic).
- A month-1 figure of 69–91% of the entire pre-launch pool exceeds any plausible true conversion — **the wishlist pool explains at most ~half of week-1 sales** at typical 15–30% week-1 benchmarks. The rest is brand-direct + demo carry-over, which is exactly why actual week-1 (8.0k–10.7k units) beat Gamalytic's wishlist-regression *month-1* prediction (7.8k) within seven days.
- Benchmark context: typical indie D1 conversion ≈5–10%, week-1 ≈15–30%. Grail's D1 sits inside the band; week-1 runs ~1.5–2× the band — consistent with a demo-installed fanbase that bypasses the wishlist reminder entirely.
- OneDeck takeaway: when a launch is fueled by an installed demo / prior-title fan base, wishlist count is a misleading sizing metric — it understates month-1 by 2–3× pre-release and overstates "conversion" post-release. Size by audience-carrying assets (demo installs, prior-title owners), not wishlists alone.

## 13. Post-close-out monitoring (§12 settled the checkpoint; this section tracks drift only)

**2026-09-21 (11:42 UTC, day 21):** totals **399 = 355 / 44 (89.0%)**, +19 rows since Sep 18 00:00 minus one deleted review. Anchors: Sep 19 = 385, Sep 20 = 394, Sep 21 = 399. Chain: … 4 → 5 → 9 → 5 → (1 on day 21).

- **Intake**: the 5–9/day floor keeps sagging (day-17 closed at 4). Month-1 call tightens to **≈450–465 reviews ≈ 13.5k–18.5k units** — exactly on the §12 low-band line, slightly below the 15k–20k first pass.
- **Negatives re-accelerated**: +7 in 3 days (37 → 44), marginal cohort negativity ≈35% (days 18–20) vs ~10% in launch week. Flagship: the day-19 negative (EN, 35.6 h, **8 votes — most-upvoted negative of the launch**) — "runs feel great until around turn 6, then a crapshoot… card pool too big and too synergy-dependent (Attack needing Bleed, Bleed wanting Burn, Burn needing Shock)… winning feels lucky rather than skilled… no real changes since beta". It now occupies the store page's helpful sort. Cumulative rate 89.0% and drifting −0.4pp/day; tier risk ("Mostly Positive" <80%) is far, but helpful-sort visibility risk is live.
- Theme deltas this batch: synergy-web legibility (the Attack→Bleed→Burn→Shock chain), "adds little over the demo / same cards every run" (the Sokpop-shallow axis), first German negatives (2), clarity-vs-Bazaar (feedback legibility). Endgame/finale axis quiet this batch.
- CCU 212 @ 11:42 UTC is off-anchor (EU midday); anchor-comparable trend check deferred.

**2026-09-22 (05:08 UTC, day 22):** totals **400 = 356 / 44 (89.0%)** — one review in 17.4 h; day-21 closed at **2** (chain … 4 → 5 → 9 → 5 → 2), day-22 partial 0 known. Negatives flat (44) for the first time since the day-19 spike; the deletion/flip noise from Sep 21 resolved (+1 pos, totals +1, no vote changes). Near-anchor CCU 181 @ 05:08 UTC vs 283 @ d18 — the steepest step yet (−36% over 4 days, caveat: 05:08 vs 03:56 sample times). Month-1 call tightens again to **≈420–435 reviews ≈ 12.8k–17k units**, now *below* the §12 low-band line — week-3 intake collapsed faster than the launch-week cohort tables implied it would. Store-page risk unchanged: the 8-vote balance negative still owns the helpful sort; no developer response visible in the review corpus as of this pull.

**2026-09-29 (02:11 UTC, day 29):** totals **433 = 377 / 56 (87.1%)** — +33 reviews and **+12 negatives in 6.9 days** (worst negative accumulation rate since launch week: ≈1.7/day). Known day closures (list lags ~7.5 h; 9/23–24 inferred): … 2 | ≈4–5 → ≈4–5 → 5 → 2 → 9 → 6 | day-29 partial 1–2. Month-1 (Sep 1–30) closes tomorrow at **≈436–440 reviews ≈ 13k–17.5k units; gross ≈ $115k–154k, net ≈ $81k–108k ≈ ¥54万–73万** — final, below every pre-launch third-party prediction band's midpoint discipline (Gamalytic M1 7.8k units was beaten ~1.8×, but the doc's own corrected low band 13.5k–26k is exited at the bottom).

- **New negative axes this week**: (a) *ranked system design* — "ranked is progressive, not elo-based; playing more by default raises rank" (first matchmaking-system-as-design complaint, distinct from the old fairness axis); (b) *Zappy balance* — EN 9.3 h with 5 votes (rising flagship contender): "Zappy is currently broken and makes up 80% of my matchup losses… watching the agonizing combo particles without your card choices even impacting the game" — merges balance + spectator-agency; (c) *UX mess* (2 votes), (d) *handheld perf* — FR: crashes on Rog Ally X; (e) genre-fit "zero innovation, different coat of paint". The helpful-sort top is now contested between the 8-vote synergy-web negative and the 5-vote Zappy one.
- zh-CN flow continues positive (3 in this batch, incl. a 75 h veteran; lifetime zh-CN negatives still 3).
- CCU 197 @ 02:11 UTC (anchor-comparable): 317 (d17) → 283 (d18) → 197 (d29) ≈ −4.3%/day over 11 days — slow bleed, no collapse; d22's 181 reading now looks like intraday noise, not a cliff.

**2026-10-10 (01:44 UTC, day 40 — month-1 final):** totals **469 = 407 / 62 (86.8%)**; month-1 (Sep 1–30) closed at **436 reviews ±1** (interim days Sep 23–29 carry ±2 list-backfill noise; month boundary exact). Month-1 verdict vs all prior bands:

- **Units ≈ 13.1k–17.4k (30–40×); gross ≈ $115k–153k; net ≈ $81k–107k ≈ ¥54万–72万.** Just under the §12 low-band floor (13.5k) — the week-3 collapse decided it: week 1 alone was 267 reviews = 61% of the entire month.
- Prediction scorecard: Gamalytic pre-launch M1 7.8k → beaten 1.7–2.2×; doc's own corrected band 13.5k–26k → landed at the floor (−3%); cohort model (§5: D1 40–50 reviews → Y1 7k–11k) → Grail did ~15k in month 1 alone, confirming the 2.5–3× launch-advantage coefficient and its fanbase-fueled origin.
- **October drift (Oct 1–9): 33 reviews ≈ 3.7/day; 5 negatives ≈ 15% marginal** (cooled sharply from the day-19–29 spike). Cumulative rate stabilized at 86.8%.
- New negative axes in October: **always-online requirement for a single-player game** (EN, 2 votes — first DRM-axis complaint), **low-end iGPU performance** (zh-CN, 5 min played, 4 votes — zh-CN negative #4 lifetime), **won't launch after windowed-mode switch + support no-response** (pt-BR). Known axes (repetition, card-description clarity, RNG-vs-endboss) continue.
- Demo veterans still trickling in: month-2 reviews include playtimes of 287 h, 156 h, 109 h — the pre-launch demo cohort is a months-long review annuity.
- CCU 163 @ 01:44 UTC (anchor-comparable): 197 (d29) → 163 (d40) ≈ −1.7%/day — slow bleed, no collapse; the retained core is holding.
- For OneDeck: the month-1 shape (61% of reviews in week 1, then −50%+ weekly decay with no content update to catch it) is the exact failure mode §12 flagged for a seasons game without a season-1 drop in month 1.

**2026-10-14 (01:12 UTC, day 44 — patch-history correlation, first ISteamNews pull):** totals **480 = 415 / 65 (86.5%)**, +11 in 4 days (≈2.75/day), negatives +3 (steady 0.75/day). CCU **138** @ 01:12 (anchor-comparable): 163 (d40) → 138 (d44) ≈ −4%/day.

Patch timeline (ISteamNews `GetNewsForApp`): 9/2 v1.0.2 cheaper unlocks · 9/4 v1.0.3 faster rank climb · 9/9 v1.1.0 exploit fix + **ghost wipe** + balancing · 9/10 v1.1.1 hotfix · 9/30 **v1.2.0 October update** (new cards/traits/enemies, Mabel rework, October reward track, OST as paid DLC; solo dev declares monthly update cadence) · 10/1 v1.2 hotfix (rank-decay server job overran "**due to the increase in players**", ranks manually corrected) · 10/2 macOS hotfix · 10/6 v1.2.1 (per-card balancing: Mop poison halved, Bayonet buffed, crash fixes).

Correlations:

1. **9/9 v1.1.0 balancing → 9/11 update-blame negative (2-day lag)**: "harsh nerfs to damage builds… updates ruined the fun from the demo" — the first patch-blame review was a direct response to this patch, and the day-12 five-negative cohort partially traces back to it.
2. **9/30 v1.2.0 bent no curve**: review intake continued down (Oct ≈ 2.75–3.7/day vs 4.8/day in Sep 23–29) and CCU kept decaying. But the 10/1 hotfix records an "increase in players" large enough to break the rank-decay server job — a transient season-start return wave that never showed in sampled CCU and produced no review uplift. Textbook confirmation of the month-1 finding: **a month-boundary content drop lands outside the churn window and cannot rescue it**.
3. **10/6 v1.2.1** is the first balance pass aimed at the meta complaints — but it tunes individual card numbers (Mop poison halved, etc.) without touching the pool-size/legibility axis the 8-vote negative centered on, and arrived 17 days after that review. No "they fixed it" praise reviews in the corpus yet.
4. **Two-tier response pattern confirmed across the whole launch**: ops-level complaints (unlock grind, rank climb speed, exploit) each got a patch within 1–3 days; design-level complaints (synergy-web legibility, Zappy dominance, ranked-not-elo) had no dedicated response as of day 44. The 10/1 rank-decay bug also retroactively validates the 9/29 "ranked is progressive, not elo" complaint — the rank system was genuinely misbehaving.
5. M2 tracking: Oct 1–14 = 44 reviews ≈ 3.3/day → **M2 projection ≈ 95–105 reviews ≈ 2.9k–4.2k units** (k ≈ 0.7 of month 1). Ghost wipe on 9/9 is the same clean-slate move OneDeck's async-PvP backend should budget for post-patch.

**2026-11-07 (05:10 UTC, day 68 — data-source outage session):** the `appreviews` endpoint 302-redirects every request variant this session (documented params, age-gate cookies, full browser headers, legacy `start_offset` — Location: store root), steamcommunity.com is TCP-unreachable, and Gamalytic's free-tier game-details now returns 403 "requires an API key" (the §6 addendum loophole is closed). Only the store page's embedded summary tooltips, ISteamNews and CCU were reachable — no per-day chain, language mix or negative-taxonomy refresh this session. Pos/neg splits are inferred from the tooltip percentages (Steam floors them; the 47-review recent window pins its split exactly, the 477-review lifetime split carries ±2).

| Metric | Value | vs 2026-10-13/14 anchors (appreviews) |
|--------|-------|--------------------------------------|
| Total reviews (store page) | **477, ~85% positive ("Very Positive")** — pos/neg inferred **≈408 / ≈69 (range 406–410 / 67–71)** | **−3 total over 24 days; pos down ~5–9, neg up ~2–6** |
| Trailing 30 days (Oct 8 → Nov 7) | **47 = 36 pos / 11 neg exact, 76%, "Mostly Positive"** | first trailing-window reading in this doc — tier sits below the lifetime badge |
| CCU | **88** @ 05:06 + 05:20 UTC (two samples) | off-anchor hour (05:00 vs the 02:00 US-prime block) — recorded, trend check deferred |
| USD/CNY | 6.686 | 6.726 on Sep 18 |

- **Trailing-window tier drop**: the store page now renders **"Mostly Positive"** for the trailing 30 days while the lifetime badge holds "Very Positive" — marginal cohort negativity ≈23% (11/47), continuing the Oct 1–9 drift (15%).
- **Reconciliation gap (unresolvable this session)**: trailing-30d (47) minus the Oct 8–14 segment (≈18, from the doc's anchors) implies ≥ ~29 new reviews in Oct 15–Nov 7, yet the cumulative pool *fell* 3 — implying **~30+ removals over 24 days** (deletions, refund purges, or profile privatizations) or a corpus discrepancy between the store-page aggregate and the appreviews totals. Deletion-shadowing makes every intake figure here a lower bound. Re-anchor the chain with appreviews when the block lifts. *(2026-11-23: withdrawn — no removal wave; 477 is a [score] total read against [all] anchors. See the Nov 23 entry below.)*
- **Intake**: trailing-window arithmetic ≈1.2/day for Oct 15 → Nov 7 (vs 3.7/day Oct 1–9, 2.2/day Oct 10–14) — the decay steepened again. **M2 (October) intake ≈ 65 reviews ≈ 2.0k–2.6k units** (lower bound), well below the Oct 14 projection of 95–105 (k≈0.7): realized k ≈ 0.15 of month 1.
- **v1.3.0 "November update" (posted 2026-10-31 ~11:14 UTC, live Nov 1)**: the **Zappy month** — 4 new Zappy cards (Doohickey, Exo-rig, Bearing, Shredder) + 2 new Zappy traits (Scrapper, Resourceful) + Sanguine, refreshed reward track, and a **4th-character preview event "Fay's cards shop"**, with **Fay announced for December**; balance pass (Hoarder / Bloodletting / Dungarees / Pickled nuts / Auger). First content response aimed at a design-axis complaint (Zappy dominance, the 5-vote Sep-29 flagship contender) — but additive (more Zappy cards/traits), not a rework of the complained mechanic, and the pool-size/legibility axis is untouched. Third consecutive on-cadence monthly drop.
- For OneDeck: the monthly cadence has so far outlived the trailing window's goodwill — the tier slipped **before** the November drop landed. Watch whether v1.3.0 / Fay bend the trailing window; the §13 Oct 10 lesson (month-boundary content drops land outside the churn window) remains the base case.

**2026-11-23 (10:38–12:46 UTC, day 84 — data-source recovery, basis reconciliation, flagship hand-over):** `appreviews` still answers `302 → store root` — for every appid tried incl. a control (Slay the Spire), from two independent egresses (HK, BR), with cookie sessions and header variants — so the block is endpoint-side, not IP- or app-specific. Three substitutes filled the gap: the store tooltips (+ `appdetails.recommendations.total`), `appreviewhistogram` (weekly up/down rollups from release + a 30-entry daily `recent` array), and a **cursor-paged crawl of the steamcommunity review hub** (53 pages → 527 review cards: verdict, text, helpful votes, playtime, posted date in US Pacific, "Product refunded" marker). Endpoints: Appendix.

**Basis labels from this entry on**: **[score]** = what Steam counts toward the review score (store tooltip, histogram); **[all]** = every public review (hub list ≡ the historical `appreviews` `purchase_type=all` dumps).

| Metric | Value | vs 2026-11-07 anchors |
|--------|-------|----------------------|
| Total reviews — [score] | **492, 85%, "Very Positive"** (store tooltip; `appdetails` agrees) | +15 in 16 days = exactly the histogram's Nov 7–21 daily sum → **zero net removals** on this basis |
| Total reviews — [all] | **527 = 455 / 72 (86.3%)**, newest Nov 21 (hub list, same basis as the Sep–Oct chain) | **480 = 415 / 65** @ Oct 14 → +47, negatives +7 |
| Trailing 30 days — [score] | **35 = 31 / 4, 88.6%, "Very Positive"** (histogram `recent`, Oct 23 → Nov 21 UTC; tooltip identical) | 47 = 36 / 11, 76%, "Mostly Positive" → **tier recovered** |
| CCU | 64–65 @ 10:38–10:44 UTC · **80** @ 12:46 UTC | off-anchor hours (US night / EU late morning); the 01:00–03:00 UTC series (138 @ d44) needs a same-hour re-sample |
| Price | **$9.99 → $7.99 (−20%)** "Special Promotion" ending 2026-11-23 18:00 UTC · CN ¥42 → ¥33.6 | first discount since the launch window |
| USD/CNY | 6.6813 | 6.686 on Nov 7 |

- **The Nov 7 "reconciliation gap" is withdrawn.** The hub list reproduces the historical anchors almost to the review: ≤ Sep 7 **271** vs 267 · ≤ Sep 14 **359** vs 357 · ≤ Sep 21 **398** vs 400 · ≤ Oct 14 **482** vs 480; negatives ≤ Sep 28 **55** vs 56, ≤ Oct 12 **65** vs 65. There was **no ~30-review removal wave** — Nov 7's 477 (and today's 492) are [score] totals read against [all] anchors. The [all] − [score] gap is launch-window-concentrated (+25 by Sep 7 against the histogram and +27–31 ever since; +34–35 against the tooltip), the signature of reviews excluded from the score (non-Steam-purchase activation is the usual cause; hub cards carry no purchase-type marker, so unverified here). Residual: histogram rollups sum to 499 vs the tooltip's 492 — 7 reviews of unknown composition. Standing rule: label the basis on every figure and never chain across bases.
- **Intake [all]**: M1 final **442** = 386 / 56 (Oct 10's "436 ±1" under-counted Sep 23–29: the hub has 44 reviews for Sep 22–30 vs the 36 the chain implied) · **M2 final 63** = 48 / 15, 2.0/day, 23.8% negative · M3 to date (Nov 1–23) **22** = 21 / 1, 0.96/day. Weekly [score]: 19 (Oct 6–12) → 14 → 7 → 14 (Oct 27–Nov 2) → 4 → 4 → 9 (Nov 17–21, partial). M2 landed at **≈0.14× month 1** (Oct 14 projected 95–105 on k ≈ 0.7); M3 projects to ≈28–29 ≈ 0.85k–1.2k units. Cumulative **527 ≈ 15.8k–21.1k units** (492 [score] → 14.8k–19.7k — the multiplier's calibration does not distinguish the bases), gross ≈ **$142k–189k**, net ≈ $99k–133k ≈ **¥66万–89万**. Year-1 tracking: the November slope (~1/day) extrapolates to ≈810 lifetime reviews by Aug 2027 → 24k–32k units, the **floor of the §4 corrected band** (24k–44k); only sale- and Fay-driven spikes move it off the floor.
- **The tier recovery is window rolloff on a tiny n, not a turnaround.** The trailing window's four negatives: the Oct 25 flagship, an Oct 30 RNG complaint, a refunded genre-fit (Oct 31), a Nov 4 "autobattlers might not be for me". Marginal negativity by week [score]: 36.8% (Oct 6–12: 7 of 19 — crash / perf / always-online / content) → 21.4% → 28.6% → 14.3% → 25% (1/4) → **0% (0/4) → 0% (0/9)**. The window is veteran-dominated: 17 of 36 hub reviews carry ≥50 h (10 carry ≥100 h), median 56.7 h among positives; the ≥50 h share of positives ran 36% (Sep) → 60% (Oct) → 48% (Nov). "The Bazaar" is named in 68 of 527 reviews but only 3 of the last 45 — the launch-window framing has faded. The newest positive-with-request axis is an **endless mode** (3 of the trailing positives, led by a 157 h / 4-vote review).
- **Patch cadence**: no post since v1.3.0 (Oct 31) — 23 days, the longest announcement gap since launch (previous: Sep 10 → Sep 30, 20 days). v1.3.0's balance pass has drawn no update-blame review: 22 reviews and 1 negative in the three weeks after it (v1.2.0 drew two patch-blame negatives — Oct 1, Oct 14).
- **First discount**: −20%, "Special Promotion" ending Mon Nov 23 18:00 UTC (10:00 PST) — the standard Fri 10:00 → Mon 10:00 PT weekend window, so live since ≈Nov 20 18:00 UTC (start inferred from the window, end read off the page). Too early to read: the Nov 17–21 cluster (10 reviews, all positive, 7–176 h playtime) is veterans writing late reviews, not deal buyers.
- **Negatives since the Oct 14 snapshot [all] (7)**: balance / RNG-vs-meta (Oct 14 "the rabbit keeps more unbalanced after every patch", the Oct 25 flagship, Oct 30 "like winning the lottery… 70 plus hours and i haven't gotten that satisfaction yet", bench-marked against Balatro / Monster Train) · always-online for a single-player game (Oct 20, 2 votes — DRM axis repeat) · genre-fit ×2 (Oct 31, refunded: slow combat at max speed, card readability, "linear and sequential" vs simultaneous combos in other autobattlers; Nov 4) · zh-CN reroll economy (Oct 19, below). Already in the Oct 14 count but first recorded here: a beta tester's "extensive feedback… none of them made it into the launch" — 4 GB-VRAM performance, a card-click UX bug, dev non-response (Oct 12). "Product refunded" marker: 8 lifetime (7 negative).
- **Chinese-language reviews [all, script-detected]**: **50 = 9.5% of the list** (44 / 5 / 1 by month), **10 negative (20%)** — correcting the running tallies above (Sep 29 "3 lifetime", Oct 10 "#4"): the list already held 9 by Oct 9. Axes beyond the launch ones: region-matching latency + 60 fps lock (Sep 17, 70.6 h), a patch nerfing the reviewer's favourite build (Oct 1, 30.4 h), "too little content" (Oct 9, 40.7 h), reroll economy (Oct 19, 8.2 h: "四五十金币刷完都不一定见得到需要的构筑"). Includes one traditional-Chinese review.
- **Flagship hand-over**: the Thornleaf negative is **gone** — absent from the full hub list, and its profile URL now redirects to the author's review list (account intact) — deleted sometime after Oct 14. Its successor tops the helpful sort: **Oct 25 · 24.2 h · 26 helpful votes + 5 awards in 4 weeks** (≈0.9 votes/day — slightly behind its predecessor's 34 votes in 3.5 weeks), #3 of all 527 reviews by raw votes behind two launch-week positives (31, 31). Full text and checklist below. The axis is new: not the card pool's synergy web but **the opponent pool** — "sweaty builds", "you've let the new characters run amok" — plus five concrete asks.
- **For OneDeck**: (1) in async PvP the difficulty curve *is* the ghost pool, and it hardens on its own as casual players churn — "I never see those type of decks fighing me anymore" is the pool homogenizing in week 8. Difficulty-banded ghost selection and a standing set of curated reference decks belong in the launch scope, not after the first "sweaty builds" review. (2) A non-rated track (story / achievements with no ladder consequence) is the new flagship's most concrete ask — cheap insurance for the PvE-minded half of the audience. (3) A deleted flagship does not retire an axis: it resurfaced five weeks later under a new author with a sharper diagnosis. Count axes, not reviews. (4) At ~1 review/day one negative moves the trailing tier by ~3 points — do not read tier at this sample size.

**2026-11-26 (02:20 UTC, day 87 — post-discount review wave):** basis note: `appreviews` still 302s; this session used `appdetails.recommendations.total` ([score], 505), `appreviewhistogram` (13 rollups + 30 daily `recent` entries, via proxy), hub page 1 (`browsefilter=mostrecent`, 10 cards), ISteamNews, and CCU — all through the system proxy.

| Metric | Value | vs 2026-11-23 |
|--------|-------|---------------|
| Total reviews — [score] | **505** (`appdetails.recommendations.total`; histogram rollup-sum 512 = 436 up / 76 down, the same +7 offset as Nov 23) | 492 → **+13 in 3 days** (vs ~1/day in early Nov) |
| Trailing 30 days — [score] | **44 = 41 up / 3 down, 93.2%, "Very Positive"** (histogram `recent`, Oct 27 → Nov 25) | 35 = 31 / 4, 88.6% → **tier strengthened further** |
| Daily [score], post-discount | Nov 23: 2/0 · Nov 24: **7/0** · Nov 25: **4/0** | **13 up, 0 down in 3 days** |
| Price | **$9.99, 0% discount** — the −20% Special Promotion ended on schedule (Nov 23 18:00 UTC) | discount live on Nov 23 |
| CCU | **71** @ 02:20 UTC (anchor-comparable block) | 138 @ d44 01:12 → 71 (−49% over 43 days ≈ −1.6%/day, slowest bleed phase yet) |
| News | none since v1.3.0 (Oct 31) — 26 days, the longest gap ever; Fay = the December drop per the v1.3.0 announcement | on cadence, nothing due until ~Nov 30 |

- **The post-discount review wave is real and clean**: hub page 1 (most-recent) shows 10 cards posted Nov 24–25, **all Recommended** — hours 4.1 / 4.1 / 5.1 / 8.4 / 10.0 / 25.9 / 32.3 / 36.3 / 54.5 / 78.6 / 118.1: a mix of short-session deal buyers and 25–118 h returning veterans. Trailing-30d negatives collapsed to 3 (93.2%); zero negatives in the last 6 days of the window. **A −20% weekend discount buys not just units but a positive-review annuity** — the discount cohort reviewed 1–3 days after purchase, post-sale-end.
- **Basis discipline held**: [score] 505 (tooltip/appdetails) vs [all] ≈540–542 (hub first page proves 10–11 new all-positive cards Nov 24–25; full [all] re-crawl deferred — the +13 [score] delta is the safe headline).
- Rollup-sum vs tooltip offset still exactly 7 (512 vs 505) — same residual as Nov 23, composition still unknown.
- CCU like-for-like (01–03 UTC block): 138 (d44) → 71 (d87) — the decay keeps decelerating (−8%/day d10–13 → −3.3% d13–17 → −1.6% d18–87). The retained core is now ~70 concurrent players.
- For OneDeck: the discount→review-annuity effect (19 up / 0 down across the sale weekend + 3 days) is the strongest lever observed all launch — a discount does double duty as a unit driver and a review-score repair tool. Time discounts to trailing-window dips, not just revenue windows.

**2026-12-08 (00:18 UTC, day 99 — Fay launch effect):** basis [score] via `appdetails.recommendations.total` + histogram (hub bodies not parseable this session; verdicts/hours/dates parsed). Price $9.99, no discount. **v1.4.0 December update went live Dec 1: Fay, the 4th hero, released on the promised cadence**, followed by v1.4.1 hotfix on Dec 2 — the longest-gap streak (26 days) ended exactly on schedule.

| Metric | Value | vs 2026-11-26 |
|--------|-------|---------------|
| Total reviews — [score] | **525** (`appdetails`; histogram rollup-sum 533 = 455 up / 78 down, offset now +8) | 505 → +20 in 12 days ≈ 1.7/day (up from ~1/day) |
| Trailing 30 days — [score] | **34 = 32 up / 2 down, 94.1%, "Very Positive"** | 44 = 41 / 3, 93.2% → second consecutive strengthening |
| CCU | **93** @ 00:18 UTC (anchor-comparable) | 71 (d87) → **93 (+31%) — the 44-day decline reversed** |
| Fay-window daily [score] | Nov 30: 1/1 · Dec 1: 2/0 · Dec 2: 2/1 · Dec 3: 2/0 · Dec 5: 3/0 · Dec 6: 1/0 · Dec 7: 2/0 | ≈1.7/day, ≈92% positive marginal |

- **The Fay update is the first event that reversed a curve**: CCU had bled −49% over 43 days (138 → 71) and then jumped +31% to 93 at the same sampling hour. The §13 Oct-10 lesson ("month-boundary drops land outside the churn window") gets its complement — **the day-1-of-season hero drop landed *inside* the retained-core window and worked**: lapsed players returned, and the bleeding stopped.
- Review shape of the Fay week (hub page 1, 10/10 Recommended, Dec 2–7): hours 6.9 / 10.7 / 22.9 / 27.2 / 35.2 / 47.9 / 66.5 / 67.0 / 88.0 / **229.2** — returning veterans dominate, incl. a 229 h review. Marginal negativity ≈8% (1 of 13 in the histogram window tail).
- M3 (November) closed ≈ **37–40 [score] / est ≈ 45–50 [all]** (≈0.75× month 2 — slower than M2's 63 but on ~1.7/day post-Fay pace M4 projects ≈ 50 [score]).
- Patch cadence healthy again: v1.4.0 (Dec 1) + next-day hotfix (Dec 2) mirrors the launch-window pattern; no patch-blame negatives in the Fay window.
- For OneDeck: the two-curve lesson is now complete — **month-boundary updates don't retain; day-1-of-season hero/content drops do**. OneDeck's season rollover should front-load its hero/new-mechanic reveal into the season's first 48 hours (returning players log in for the reset; the new hero is what keeps them), and pre-announce it inside the trailing window while goodwill is measurable.

**2026-12-26 (03:34–03:41 UTC, day 117 — post-Fay fade, Winter Sale discount without a review wave, monthly cadence broken for January):** `appreviews` still 302s (`302 → store root`). Sources this session (all via system proxy): full `steamcommunity` hub crawl (**59 non-empty pages → 581 unique [all] cards**, posted dates 2026-09-01 → 2026-12-25 US Pacific, non-increasing page order throughout, review IDs matched from `RequestCurrentUserRecommendationVotes`), hub `browsefilter=toprated` page 1, store tooltips, `appdetails` (`cc=us` / `cc=cn`), `appreviewhistogram`, ISteamNews, three CCU samples, FX. Price is −20% again (Winter Sale).

| Metric | Value | vs prior anchors |
|--------|-------|------------------|
| Total reviews — [score] | **541, 86%, "Very Positive"** (`appdetails.recommendations.total` and store tooltip agree; `86%` of 541 pins the split to **466–470 up / 71–75 down**; histogram rollup-sum **549 = 467 up / 82 down**, offset vs tooltip still **+8** as on Dec 8) | 525 (d99) → **+16 in 18.14 days = 0.88/day** (vs 505 → 525 = +20 in 12 days ≈ 1.7/day over d87 → d99); vs Nov 23's 492 = +49 in 33 days |
| Total reviews — [all] | **581 = 503 up / 78 down (86.6% pos / 13.4% neg)**, newest hub Pacific date Dec 25 | 527 = 455 / 72 (Nov 23) → **+54 total (+48 up / +6 down) over 33 days**; **[all] − [score] gap widened from +35 to +40** |
| Trailing 30 days — [score] | **37 = 31 up / 6 down (83.8% exact; Steam floors to 83%), "Very Positive"** (store tooltip; `floor(31/37·100) = 83` and `floor(30/37·100) = 81` pin 31/6 uniquely). Histogram `recent` (Nov 27 → Dec 26 partial) sums to **34 = 28 up / 6 down** — the 3-review difference is the tail of Nov 26 inside the tooltip's rolling 30-day window (Nov 26 = **3 up / 0 down** [score] by weekly-rollup subtraction below) | 34 = 32 / 2, 94.1% (Dec 8) and 44 = 41 / 3, 93.2% (Nov 26) → **badge tier held at Very Positive, margin weakened sharply**: trailing negatives 2 → 6 (marginal neg rate 5.9% → 16.2%) |
| CCU | **59** at three samples — 03:34:01, 03:38:33, 03:40:05 UTC (= Dec 25 19:34–19:40 US Pacific, Christmas evening) | vs **93** @ 00:18 UTC (d99): **−36.6%**; vs **71** @ 02:20 UTC (d87): **−16.9%**. Caveats: 03:35–03:40 is 1.3–1.4 h later than d87 and 3.3 h later than d99, and samples US Christmas night — consistent with the Fay bump having been given back (and dropped below pre-Fay), not a clean same-clock-hour pair |
| Price / FX | **−20% Special Promotion, "Offer ends 4 January"**: US **$9.99 → $7.99**, CN **¥42.00 → ¥33.60** (`appdetails` cc=us / cc=cn; store HTML rendered HK$ 66 → 52.80 at viewer IP) · USD/CNY **6.6886** (2026-12-26 00:02 UTC) | $9.99 (0% discount) on Dec 8 — Winter Sale −20% started between Dec 8 and Dec 26 (start day not captured in this pull); FX 6.6813 on Nov 23 |

- **Monthly closures ([all], US-Pacific hub dates) and M4 projection**:
	- **M1 (Sep)** unchanged final **442 = 386 / 56** (12.7% neg).
	- **M2 (Oct) revised down by 1: 63 = 48 / 15 → 62 = 47 / 15 (24.2% neg)** — one October positive review has left the public hub list since Nov 23. Counts point to removal rather than a flip (total −1, positives −1, negatives unchanged at 15; hub carries no `date_updated` markers), so one October positive was deleted or its profile made private. Second observed [all] disappearance after Thornleaf's flagship deletion — [all] also churns, not only [score].
	- **M3 (Nov) closed at 45 = 43 / 2 [all] (4.4% neg)** — Dec 8's 45–50 [all] estimate landed right on its floor. **M3 [score] ≈ 41–42 (band 40–43)**: exact Nov 3–30 from the four Tuesday-week rollups = **38 = 36 up / 2 down**, plus Nov 1–2 (hub shows 4 all-positive [all] on Nov 1–2 Pacific dates, inside the 14-review Oct 27–Nov 2 UTC rollup of 12/2). Dec 8's 37–40 [score] guess missed low because it extrapolated ~1/day and under-weighted the post-promo tail: **Nov 24–30 added 19 [score] (18/1)** — hub [all] for Nov 24–30 is also **19 = 18 / 1**, and Nov 23 Pacific itself filled in 4 more positives after the Nov 23 04:46 PST pull (which had caught Nov 1–21 = 22 = 21/1 and 0 on Nov 22 — reproduced exactly). M3/M2 = 45/62 ≈ **0.73×** (M2/M1 = 62/442 ≈ **0.14×**).
	- **M4 (December) is tracking below M3, breaking the post-Fay projection of ≈50 [score]**: Dec 1–25 = **32 = 27 / 5 [all] (15.6% neg)** and **28 = 23 / 5 [score] (82.1% pos, histogram `recent`, UTC)**. Split: **Dec 1–7 (Fay launch week)** = 16 = 15 / 1 [all] (6.2% neg) and 13 = 12 / 1 [score] (1.86/day, 92.3% pos) → **Dec 8–25** = **16 = 12 / 4 [all] (25.0% neg)** and **15 = 11 / 4 [score] (0.83/day, 26.7% neg)**. Trailing 14 full UTC days (Dec 12–25) [score] = **12 = 8 / 4 (66.7% pos)**. Extrapolating Dec 8–25 rates over the remaining 6 days (Dec 26–31) adds ≈5 [score] / ≈5 [all] → **M4 projection ≈ 33 [score] (band 30–38) and ≈ 37 [all] (band 33–42)** — ≈0.82× of M3 on both bases.
	- **Lifetime economics & year-1 band**: [all] 581 × 30–40 = **17.4k–23.2k units**; at ~$9 blended gross ≈ **$157k–209k**, net after Valve 30% ≈ **$110k–146k ≈ ¥73万–98万** (FX 6.6886). [score] 541 → 16.2k–21.6k units (gross ≈ $146k–195k, net ≈ $102k–136k ≈ ¥68万–91万). Adding 8 remaining full months (Jan–Aug 2027) at 25–40 [all]/month (+200–320) projects **≈780–900 lifetime [all] by year-1 close (Sep 1, 2027) ≈ 23k–36k units** — the **bottom half of §4's corrected 24k–44k band**, unless a later sale repeats the review-annuity effect. No January update pushes toward the lower end.
- **Weekly [score] shape — the Dec 15 week is the worst split since launch** (Tuesday 00:00 UTC buckets anchored to launch weekday, verified from `rollups` epochs): Nov 17 wk **11/0** → Nov 24 wk **18/1** → Dec 1 wk **12/1** → Dec 8 wk **5/0** → **Dec 15 wk 3/3 (50% positive / 50% negative — highest negative share of any week since launch; previous worst was the Oct 6 wk at 7/19 = 36.8% neg; tiny n = 6)** → Dec 22 wk partial (Dec 22–26) **4/1**. Cross-checking the two histogram arrays, every full `recent` daily-week sum matched its `rollups` bucket exactly (Dec 1–7 = 12/1, Dec 8–14 = 5/0, Dec 15–21 = 3/3; partial Dec 22–26 also sums to 4/1, matching the Dec 22 partial rollup), so the histogram was fresh to within hours on Dec 26. Note also on the +8 offset: tooltip 86% of 541 pins [score] to 466–470 up / 71–75 down, while rollups sum to 467 up / 82 down — the rollup-minus-tooltip residual is **Δup −3..+1, Δdown +7..+11** (net +8), i.e. it skews negative. Composition remains unverified, consistent with non-score-counted reviews skewing negative.
- **All 5 December [all] negatives are score-counted and map 1:1 onto the histogram's December UTC negatives**: December hub negatives = 5, histogram Dec 1–25 [score] downs = **5** (Dec 2: 1 · Dec 17: 2 · Dec 21: 1 · Dec 22: 1); none is marked "Product refunded", all remain public. Dates line up once US-Pacific day spans (PST = UTC−8, so Pacific day D runs D 08:00 → D+1 08:00 UTC) are applied (e.g. Dec 16 Pacific spans Dec 16 08:00 → Dec 17 08:00 UTC, and UTC has 0 down on Dec 16 vs **0/2 on Dec 17**):
	1. **Dec 2 Pacific — `ephe` (Japanese, 27.5 h on record, 0 votes)**: "ラスボス強すぎて萎える" — "The final boss is too strong, it killed my motivation" (Dark Desire endboss axis).
	2. **Dec 16 Pacific — `mageofduck` (EN, 57.8 h, 13 votes + 1 award)** — full text below; pure unranked / meta-escape ask.
	3. **Dec 16 Pacific — `ams040811040811` (Korean, 93.0 h on record, 0 votes)**: "개발자가 테스트도 안해보고 개사기 카드 찍어냄. 운빨 너무 심하고 캐릭터간 밸런스가 전혀 안맟음. 개발자가 유기한 게임임" — "The dev churned out broken cards without even testing; way too much RNG and character balance totally mismatched; a game the dev has abandoned." **Korean-script negative #2 lifetime** (14 Hangul-script [all] reviews total = 12 Rec / 2 Neg; the first was a 1.7 h refunded genre-fit review on Sep 5) and the first non-refunded Korean negative. Posted Dec 16, **before v1.5.0**.
	4. **Dec 21 Pacific — `Tcka!` (EN, 0.9 h, 0 votes)**: genre-fit — *"not really a 'game' in the traditional sense… windowed on the side while doing something else… Status effects seem to be busted"* (praises the music). Repeat of the low-agency autobattler-fit axis — the only negative in Nov 24–30 was likewise low-agency fit (Nov 29 Pacific, Dr.LakeVibes25, 0.5 h refunded: *"you do not get to do much… the game battles are just a simulation"*).
	5. **Dec 22 Pacific — `王五` (zh-CN, 4.9 h, 0 votes)**: "无法裸连 没加速器的慎买" — "Cannot connect directly (without a VPN/accelerator); buy with caution if you don't have one." **Always-online / China connectivity axis resurfacing** (after Sep 17's zh-CN matchmaking-latency + 60 fps lock complaint and Oct 20's EN DRM complaint). Posted on v1.5.0's date, but complains about network connectivity, not the patch.
- **Flagship thesis validated; a fast-climbing challenger now voices it**:
	- `elderon_moongazer` (Oct 25) holds at **31 votes (+5 awards)** — **#1 negative and #3 overall by raw votes** out of 581, and **#3 on `toprated` page 1** behind two 32-vote launch positives (Arzaac, badtiming220). Velocity dropped to **≈0.15 votes/day (+5 in 33 days)** from ≈0.9/day in its first month; playtime unchanged at 24.2 h.
	- **`mageofduck` (Dec 16) reached 13 votes (+1 award) in 10 days (≈1.3/day)** — now **#2 negative by raw votes** (overtaking Sep 23's 12-vote "finding hopefully 1 card" review) and **#8 on `toprated` page 1**. Net result: **two of the top eight slots on `toprated` page 1 are now negatives making the same opponent-pool / unranked-mode argument** (#3 elderon and #8 mageofduck on that weighted sort; by raw votes elderon is #3 overall and mageofduck is tied for #11 at 13 votes — two reviews at 13, ten higher). Its wording restates elderon's asks #2 and #3 almost verbatim (play unranked, against AI/"robots", willing to forfeit trophies).
- **Patch cadence & the January cancellation (ISteamNews)**:
	- **v1.4.1 (Dec 2 14:58 UTC)** — 29 h after v1.4.0 (Dec 1 09:59 UTC) the dev cited telemetry: *"Looking at the stats she is a little bit too powerful compared to the other ones, so here is a big balancing patch already."* Mostly nerfs: Zweihander 150→100 base dmg, Thorn bleed 4→2, Blue Rose wrath/bleed cut, Rend bleed cut, Crown of thorns 8–20→5–11, Taunt wrath 18–40→10–25 (energize 1→2), Blood pact cost 3→4, Dragonslayer cost 8→9, Surcoat/Pauldron/Greaves shield cuts, plus self-damage/blessing fixes and Castle/Monastery shield buffs.
	- **v1.5.0 (Dec 22 14:39 UTC)** — small mid-cycle update after a **20-day announcement gap** (Dec 2 → Dec 22, tying Sep 10 → Sep 30 for the longest post-launch gap; the strict 30th/31st/1st month-boundary run of 9/30 → 10/31 → 12/1 has ended). Verbatim opener: *"Hey everyone, small update here as I've been taking some time off this month and a bit earlier too so there won't be a January update. Happy holidays and until next time!"* → **Solo-dev monthly content cadence is officially paused: there will be NO January 2027 update.** Content: 1 Fay card (`Back harness`), 2 traits (`Phlegmatic`, `Melancholic`), 9 fixes, and a second broad balance pass: Blessings now halve only unblocked damage, Wrath halved while holding blessings, Cleave 40–100% → 30–60%, Greatshield 120–360 → 100–250, **Zealous nerfed a second time in 20 days (20–50% → 10–25% on Dec 2 → 8–14% on Dec 22)**, Ardent 20–50% → 15–30%, Rend & Hand mirror cost 2→3, Praline/Bandage wraps/Chandelier tuning; buffs to War table (energize 2), Irritable, Epee, Encore, Chain; Firecracker added to all hero pools for the rest of December.
	- **Reception so far**: v1.5.0 is only **3.5 days old** (Dec 22 14:39 → Dec 26 03:40 UTC); Dec 22–25 [score] = 3 up / 1 down (plus Dec 26 partial 1/0). Neither Dec 21 nor Dec 22's negative mentions the patch (genre-fit and VPN connectivity respectively), and **zero December review texts contain "patch", "1.4", "1.5", or "nerf"** — **no patch-blame reviews for either v1.4.1 or v1.5.0** (contrast v1.1.0 Sep 11, v1.2.0 Oct 1/14). The December backlash is framed as **meta-build saturation and balance/RNG state**, not "this patch ruined it" — even though the meta/balance negatives cluster two weeks after v1.4.1. The bigger risk is structural: **January has no content drop scheduled to arrest decay**, the condition behind M1 → M2's collapse, now on a smaller retained core (~59–93 CCU) with only the Winter Sale running.
- **Winter Sale has not repeated the Nov discount annuity so far**: Nov 26's lesson was that a −20% weekend discount buys a positive-review annuity (Nov 24–30 delivered **18 up / 1 down [score]**, 94.7%). Winter Sale −20% is live (ends Jan 4), yet the discount-window stretch **Dec 17–25 [score] = 9 = 5 up / 4 down (55.6% pos)** and **Dec 18–25 = 7 = 5 / 2 (71.4%)** show **no review wave and negative-skewed intake** (Dec 24–25 added just 2/0). Caution on tiny n and uncertain start day (between Dec 8 and Dec 26): the November annuity peaked **1–3 days after the promo ended** (Nov 23 18:00 UTC → Nov 24–25 surge), and returning veterans have largely already reviewed — December's 27 positives still have a **median of 41.9 h on record with 13/27 (48%) at ≥50 h** (up to 563.1 h), alongside a few 1.7–11.1 h newcomers. Fresh deal buyers review later and thinner. **Decisive check window: Jan 4–7 (post-sale-end +1 to +3 days).**
- **Language & theme drift (script-detected [all])**: Chinese-script (≥1 CJK ideograph U+4E00–U+9FFF, no kana/hangul) = **54 = 9.3% of 581 (45 / 5 / 1 / 3 by Sep / Oct / Nov / Dec), 11 negative (20.4%)**. Against Nov 23's recorded `50 (44/5/1), 10 neg`: Oct (5) and Nov (1) and the 10 pre-Dec negatives match exactly; **all 3 post-cutoff additions are December-dated (2 positive + 1 VPN negative)**, and Sep differs by +1 (45 vs 44) from the script-detector boundary (Nov 23's exact regex was not saved). Traditional-only characters appear in 3 of the 54 (Sep 4, Sep 9, Sep 30 — Nov 23 said "one"). Non-English Dec additions also include the Japanese endboss negative (Dec 2) and the Korean negative (Dec 16); Hangul reviews continue positively into late Nov (Nov 28, 119.9 h). **"The Bazaar"** is named in **71/581 lifetime** but only **3 of the last 45 cards by recency** and **1 December review** (Nov 23: 68/527, 3 of last 45) — comparison framing stays faded. **`endless`** appears 9 times lifetime, **0 in December** (Nov 23's endless-mode request cluster has gone quiet). Complaint center of gravity has shifted from launch-window *build-finding* (30-gold rerolls, synergy web) to **ghost-pool meta concentration and tuning churn**.
- **For OneDeck**:
	1. **Unranked / AI / curated-pool demand is now a repeat, high-velocity signal, not one review's quirk**: #1 negative (31 votes) and #2 negative (13 votes in 10 days) independently demand opponent choice, AI/robot decks, or a non-rated queue — and mageofduck explicitly volunteers halved or zero trophy gain as the price of admission. For OneDeck's async PvP: ship difficulty-banded ghost selection, AI/reference decks, and a non-rated mode (even at reduced or zero trophy reward) in the launch scope. A progression discount on non-rated play is acceptable to the players asking for it; mandatory meta matchmaking is the churn driver.
	2. **A new hero re-engages veterans without resetting the lifecycle curve**: Fay reversed CCU for a week (71 → 93) and doubled review intake (1.86/day), then intake halved to 0.83/day with 26.7% [score] negatives — and the loudest December complaint is still facing sweaty meta decks. Expect ~1 week of lift from a hero drop, not a regime change; schedule retention mechanics (ghost-pool diversity maintenance, curated meta-breaking pools) to kick in at week 2, not launch day.
	3. **Stacking nerfs without structural relief invites meta-concentration complaints**: v1.4.1 (Dec 2) and v1.5.0 (Dec 22) shipped two broad nerf-heavy balance passes 20 days apart (double-nerfing Zealous 20–50% → 10–25% → 8–14%) while leaving the ranked-only ghost pool untouched. Reviews blamed the *meta pool*, not patch numbers — but heavy-handed meta nerfs in a game where opponents are player snapshots push everyone toward the remaining few optimal lines faster. In OneDeck, pair balance passes with ghost-pool diversity tooling rather than relying on number cuts alone.
	4. **Design for content-free months explicitly**: Sokpop's solo dev stepping back for January is a predictable capacity constraint for small teams. Async-PvP games depend on a fresh ghost pool even when no new cards ship — OneDeck should budget automated season-rollover / seed / pool-injection tooling (and dev capacity buffers) so a skipped content month does not leave players locked in a 4-week-old meta.
	5. **Do not book a discount's review benefit on sale-week intake**: the Nov weekend promo paid off *after* it ended (post-Nov 23); Winter Sale's first stretch looked neutral-to-negative. Judge sale effects on a post-sale +3-day window, and time trailing-window dips to promotions whose audience has not already reviewed.

**2026-12-27 (12:45–12:49 UTC, day 118 — two new positive reviews, zero new negatives on either basis, trailing negative count stuck at 6):** `appreviews` still blocked (`302 → https://store.steampowered.com/` store root, verified via redirect chain). Sources this session (all via proxy): full `steamcommunity` hub crawl (**59 non-empty pages + page 60 empty → 583 unique [all] cards**, posted dates 2026-09-01 → 2026-12-27 US Pacific, non-increasing page dates throughout, 583/583 unique review IDs matched from `RequestCurrentUserRecommendationVotes`), hub `browsefilter=toprated` page 1, store tooltips, `appdetails` (`cc=us` / `cc=cn`), `appreviewhistogram`, ISteamNews, three CCU samples, FX. **Delta window vs Dec 26's 03:34:30 UTC snapshot = 33.19 h (1.383 days)** — drifted from the morning UTC anchor; CCU was sampled at 12:45 UTC (US early morning), outside the 02:00–03:10 UTC comparable block.

| Metric | Value | vs prior anchors |
|--------|-------|------------------|
| Total reviews — [score] | **543, 86%, "Very Positive"** (`appdetails.recommendations.total` on cc=us and cc=cn and store tooltip agree; `86%` of 543 pins the split to **467–472 up / 71–76 down**; histogram rollup-sum **551 = 469 up / 82 down**, net offset vs tooltip still **+8** — shifted from Δup −3..+1 / Δdown +7..+11 on Dec 26 to **Δup −3..+2 / Δdown +6..+11** as both new ups entered `rollups`) | 541 (Dec 26 03:34 UTC) → **+2 in 33.19 h** (point rate ≈1.45/day is small-window noise); vs 525 @ Dec 8 00:18 UTC (d99) = **+18 in 19.52 days = 0.92/day**; vs Nov 23's 492 = +51 in 34.09 days |
| Total reviews — [all] | **583 = 505 up / 78 down (86.6% pos / 13.4% neg)**, newest hub Pacific date Dec 27 | 581 = 503 / 78 (Dec 26) → **+2 = +2 up / 0 down** (exact 1:1 match to the two new hub cards `Sakiko` and `weirdough`); negatives unchanged at **78**; **[all] − [score] gap unchanged at +40** (527/492 = +35 on Nov 23 → 581/541 = +40 on Dec 26 → 583/543 = +40) |
| Trailing 30 days — [score] | **36 = 30 up / 6 down (83.3% exact; Steam floors to 83%), "Very Positive"** (store tooltip "83% of the 36 user reviews in the last 30 days"; `floor(30/36·100) = 83` while `floor(29/36·100) = 80` and `floor(31/36·100) = 86` pin 30/6 uniquely). Histogram `recent` (Nov 28 → Dec 27 partial) sums to **36 = 30 up / 6 down — identical to tooltip today** | 37 = 31 / 6 (83.8% exact) on Dec 26 → total −1 (**up −1, down ±0**); trailing negative share **16.2% (6/37) → 16.7% (6/36)** — essentially flat at ~1 negative per 6 reviews, badge tier held at Very Positive |
| CCU | **67** at all three samples — 12:45:39, 12:48:22, 12:49:07 UTC (= 04:45–04:49 US Pacific, US early morning) | vs **59** @ 03:35 UTC Dec 26: **+13.6%**; vs **93** @ 00:18 UTC (d99): **−28.0%**; vs **71** @ 02:20 UTC (d87): **−5.6%**. **Not like-for-like**: 12:45 UTC is ~10 h later than the 02:00–03:10 UTC comparable block; recorded as point-in-time only (zero variance across three samples over 3.5 min) |
| Price / FX | **−20% Special Promotion, "Offer ends 4 January"**: US **$9.99 → $7.99**, CN **¥42.00 → ¥33.60** (`appdetails` cc=us / cc=cn) · USD/CNY **6.690327** (2026-12-27 00:02 UTC) | Unchanged discount and price vs Dec 26 (**8 days left** in Winter Sale from this pull, ending Jan 4); FX +0.03% vs 6.6886 |

- **New reviews and exact trailing-30d reconciliation**:
- **The two new [all] cards**: (1) **`Sakiko` (Dec 27 Pacific, Recommended, 13.0 h on record, 0 votes, Traditional Chinese)** — praises the genre tier ("在組牌遊戲有tierA~S的等級"), solo-dev offline-boss design ("他單人roguelike配離線玩家當boss作法很聰明") and card variety ("卡牌很多﹑暫時未遇到一些主流毒瘤deck" = many cards, has not yet run into mainstream degenerate meta decks), then asks for **more heroes**: "如果制作組繼續經營多作幾個英雄就頂級了" ("if the devs keep at it and make a few more heroes it'll be top-tier"). Organic player-side demand for hero cadence landing right after the **no-January-update** announcement. (2) **`weirdough` (Dec 26 Pacific, Recommended, 1.3 h on record, 0 votes, EN)** — "One of the best deckbuilders I've ever played". Also first recorded from page 1 (already inside Dec 26's 581 count): `Not Finland` (Dec 25, 1.7 h, 2 votes, Recommended) praises deck-thinning freedom and effect legibility while complaining that *"Watching battles feels the waste of time"* and rules are not explained to new players. The newest three positives span **1.3 h / 1.7 h / 13.0 h** — short-session newcomers/deal buyers are now appearing alongside veterans.
- **Negatives still map 1:1 between [all] and [score]**: December hub negatives = **5** (Dec 1–26 Pacific), histogram UTC [score] downs Dec 1–26 = **5** (Dec 2: 1 · Dec 17: 2 · Dec 21: 1 · Dec 22: 1 — same five reviews shifted by PST = UTC−8 day boundaries; zero "Product refunded", zero deletions). December ups show **[all] 28 (Dec 1–26 Pacific) vs [score] 24 (Dec 1–26 UTC)** — the same **+4** gap as Dec 1–25 on Dec 26, so today's new positives added **nothing** to that offset (open-month Pacific-vs-UTC boundary + any non-score-counted December ups).
- **Trailing 30-day math closes to the review**: the tooltip window cutoff advanced from **Nov 26 03:34 UTC** to **Nov 27 12:45 UTC**. Subtracting known daily bars from the Nov 24 weekly rollup (**18/1** for Nov 24–30: Nov 24 `7/0`, Nov 25 `4/0`, Nov 28 `3/0`, Nov 29 `0/0`, Nov 30 `1/1` are in `recent`, summing to 15/1, leaving 3/0 for Nov 26+27) plus Nov 26's known 3/0 pins **Nov 27 = 0/0 [score]** and puts all **3 up / 0 down of Nov 26 inside the aged-out `[Nov 26 03:34, Nov 27 12:45 UTC)` slice**. Those 3 ups aged out while **2 ups entered** (Dec 27 UTC `2/0`; Dec 26 added 0 after 03:34 UTC because Dec 26's full-day bar is still `1/0`, already present at Dec 26's pull) → `31 − 3 + 2 = 30` up and `6 − 0 + 0 = 6` down. It also explains why tooltip (**30/6**) now equals `recent` Nov 28→Dec 27 (**30/6**): Nov 27 is `0/0`.
- **Monthly & weekly shape — M4 still tracking below M3 on both bases**:
- **Closures unchanged**: M1 **442 = 386 / 56 [all]** · M2 **62 = 47 / 15 [all]** (24.2% neg) · M3 **45 = 43 / 2 [all]** (4.4% neg; [score] ≈41–42).
- **M4 (December)**: Dec 1–26 = **33 = 28 / 5 [all] (15.2% neg)** and **29 = 24 / 5 [score] (82.8% pos, UTC)**. Post-Fay **Dec 8–26** = **17 = 13 / 4 [all] (23.5% neg, 0.90/day)** and **16 = 12 / 4 [score] (75.0% pos, 25.0% neg, 0.84/day)** — virtually identical to Dec 8–25's 0.83/day [score], confirming the 33-hour `+2` burst is noise around an unchanged ~0.84–0.90/day post-Fay rate. Trailing 14 full UTC days (Dec 13–26) [score] = **12 = 8 / 4 (66.7% pos)** — unchanged from Dec 12–25 (Dec 26's `1/0` replaced Dec 12's `1/0` as it aged out); last 7 full UTC days (Dec 20–26) = **7 = 5 / 2 (71.4% pos)**. Extrapolating Dec 8–26 rates over the remaining 5 full days (Dec 27–31) adds ≈4.5 [all] / ≈4.2 [score] → **M4 projection ≈ 38 [all] (band 34–43) and ≈ 33 [score] (band 30–38)** — **≈0.83× of M3 [all] (37.5/45) and ≈0.79× on [score] (33/41.5)**.
- **Weekly [score] (Tuesday 00:00 UTC buckets)**: Nov 17 wk `11/0` → Nov 24 wk `18/1` → Dec 1 wk `12/1` → Dec 8 wk `5/0` → Dec 15 wk `3/3` → **Dec 22 wk partial (Dec 22–27 12:45 UTC) `6/1` (85.7% pos, 7 reviews)**. Cross-check passed on all four partial/full overlaps today: `recent` sums for Dec 1–7 = `12/1`, Dec 8–14 = `5/0`, Dec 15–21 = `3/3`, and Dec 22–27 (`4/1` through Dec 26 + `2/0` on Dec 27 = `6/1`) match their `rollups` buckets exactly → **histogram fresh to within minutes on Dec 27**.
- **Winter Sale review annuity — tiny green shoots, still far from November's 18/1, verdict window remains Jan 4–7**:
- Full-sale-to-date [score] over 10 full UTC days (**Dec 17–26**) = **10 = 6 up / 4 down (60.0% pos)** (improves from Dec 17–25's 5/4 = 55.6% via Dec 26's `1/0`); Dec 18–26 = **8 = 6 / 2 (75.0%)**. Including today's partial Dec 27 UTC (`2/0`), Dec 17–27-to-date = **12 = 8 / 4 (66.7%)**. Sale intake is no longer negative-skewed on the stretch, but is nowhere near November's post-promo **18/1 (94.7%)** annuity.
- Cohort mix: two of the three newest positives sit at **1.3–1.7 h on record** (the fresh-buyer band, still inside or near Steam's 2 h refund window), yet December's **29 positives still average veteran-heavy**: **median 40.0 h on record, 13/29 (45%) at ≥50 h** (max 563.1 h). Fresh Winter Sale buyers who purchased in the Dec 17–26 window and are still playing may review **after Jan 4** (matching November's 1–3 day post-sale-end lag); 8 full days of sale remain.
- **Lifetime economics & year-1 scenarios (updated to 583 [all] / 543 [score], FX 6.690327)**
- **Cumulative units**: [all] 583 × 30–40 = **17.5k–23.3k units** (17,490–23,320; 35× mid **20,405 ≈ 20.4k**); [score] 543 × 30–40 = **16.3k–21.7k units** (16,290–21,720; mid 19.0k). The multiplier calibration applies to the [all]/`purchase_type=all` review pool; quoting [score] gives the lower bound.
- **Cumulative revenue — two explicit conventions**: (a) **Series-standard nominal ASP ≈ $9** (comparable to prior entries): gross **$157k–210k** ($157.4k–209.9k); net after Valve 30% **$110k–147k ≈ ¥73.7万–98.3万**. (b) **Regional-price + refund-adjusted** (ASP **$8.0–9.0** reflecting CN ¥33.6 ≈ $5 / ¥42 ≈ $6.3 low-price-region mix, less Valve 30% and refunds modeled at 7% → net ×0.651 of gross): actual receipts **$91.1k–136.6k ≈ ¥60.9万–91.4万** (**mid ≈ ¥75.5万 / ~$112.9k** at 35× and ASP $8.5). Neither deducts income/withholding taxes.
- **Year-1 close (Sep 1, 2027 — 248 days away) scenarios** from today's 583 [all] on convention (b) (ASP $8.0–9.0, net of Valve 30% and 7% refunds; `+Δ` includes ~3–5 [all] for the remainder of Dec 27–31):
- **Baseline** (Jan–Aug 25–40 [all]/month → total `+203–325`): **≈786–908 lifetime [all] → 23.6k–36.3k units** (35× mid ~29.6k); receipts **≈¥82.2万–142.4万 (mid ~¥109.7万)** — ¥99.4万–153.1万 on the pure $9 ASP / Valve-only convention. Sits in the **bottom half of §4's corrected 24k–44k band** (unchanged from Dec 26's 780–900 projection, nudged +6 by the higher base).
- **Pessimistic** (no Jan update and post-Fay decay slides to 15–20 [all]/month Jan–Aug → `+123–165`): **≈706–748 [all] → 21.2k–29.9k units**; receipts **≈¥73.8万–117.3万 (mid ~¥94.2万)**.
- **Optimistic** (content cadence resumes after January or Summer Sale 2027 repeats a strong review annuity, 50–60 [all]/month Jan–Aug → `+403–485`): **≈986–1,068 [all] → 29.6k–42.7k units**; receipts **≈¥103.1万–167.5万 (mid ~¥133.1万)**. Requires an explicit content/discovery catalyst — current organic post-Fay intake (~0.84/day [score]) cannot reach it.
- **Flagship & theme drift**:
- `elderon_moongazer`: unchanged at **31 votes (+5 awards)** in 33.19 h, playtime still 24.2 h — **#1 negative / #3 overall by raw votes** and **#3 on `toprated` page 1** behind the two 32-vote launch positives (Arzaac, badtiming220, both also unchanged at 32). Lifetime velocity since Nov 23's 26 votes = +5 in 34.09 days ≈ **0.15/day**.
- **`mageofduck` keeps climbing**: **13 → 15 votes (+1 award)**, playtime still 57.8 h — **+2 votes in 33.19 h (+1.45/day over the last 33 h; lifetime ≈1.36/day over ~11 days since Dec 16)**. Still **#2 negative by raw votes** (well ahead of Sep 23's 12-vote review), now **tied #9–#10 overall by raw votes** (8 reviews strictly above 15; two at 15 — mageofduck and Worm Boyfriend), and **still #8 on `toprated` page 1**. Positions on `toprated` did not move, but the vote moat of slot #8 over the rest of page 1 widened (next negative is now 12 votes, off page 1). **Two of the top eight `toprated` slots remain the two opponent-pool / unranked-mode negatives (#3 and #8)**.
- **Chinese-script** (`≥1` U+4E00–U+9FFF, no kana/hangul, same formula as Dec 26) = **55 = 9.4% of 583 (45 / 5 / 1 / 4 by Sep / Oct / Nov / Dec), 11 negative (20.0%)** — Dec rises 3 → 4 solely from `Sakiko` (another Traditional-Chinese entry). Hangul count unchanged at 14, kana 14. **"The Bazaar"** named in **71/583 lifetime (12.2%)** — still **3 of the last 45 cards by recency** and **1 December review** (count unchanged at 71, denominator +2); `endless` **9 lifetime / 0 December** (unchanged).
- **Patch cadence & blame audit**: no ISteamNews posts since **v1.5.0 (Dec 22 14:39 UTC)** — 5.09 days ago at this pull. Re-verified across all **34 December [all] review texts** (Dec 1–27): **zero mention "patch", "1.4", "1.5", or "nerf"**; the only 2 occurrences of "update" are positives praising *"regular updates"* (Dec 24 `Nate Fosters` 131.7 h, Dec 7 `Zuva Deity`). Neither v1.4.1 nor v1.5.0 has drawn a patch-blame review. **January 2027 update remains officially cancelled.**
- **For OneDeck**:
1. **Meta-pool fatigue is playtime-graduated, not uniform**: `Sakiko` at 13.0 h explicitly notes *not* having met mainstream degenerate decks yet, whereas the loudest unranked/meta negatives come from **24.2 h** (elderon) and **57.8 h** (mageofduck) players. In async PvP, casual/new players naturally face softer early pools; the wall hits once they reach the ladder band where ghost pools have converged. Difficulty-banded ghost selection and curated/AI fallback decks should protect the **20–60 h** progression band specifically.
2. **Players name hero cadence as the value engine when it pauses**: `Sakiko`'s closing ask ("keep making a few more heroes") arrived on the same day the January cancellation is live — direct evidence that a new hero is what the community remembers as ongoing support. For OneDeck, if a content drop must be skipped in a month, substitute a cheap **ghost-pool rotation / seed / curated-ruleset event** so the ladder does not feel frozen.
3. **Two nerf-heavy passes, zero patch-blame reviews**: players blame *who they fight* (meta ghost pool) rather than *number changes* (Zealous double nerf, Blessings/Wrath cuts) — a clean separation between numeric balance dissatisfaction and matchmaking-pool dissatisfaction. Budget engineering toward pool-diversity tooling before shipping a third consecutive nerf wave.
4. **Judge Winter Sale on Jan 4–7, not on Christmas-week intake**: trailing [score] is flat at 30/6 (83.3%) with 16.7% negatives inside the window. A post-Jan-4 review uptick without new content would isolate the discount-annuity lever from the content-drop lever (Fay's Dec 1 lift); a flat Jan 4–7 after the sale ends strengthens the pessimistic year-1 branch above.

### The flagship negative, full text (Thornleaf, 2026-09-19)

Author Thornleaf · English · 35.6 h at review · helpful votes **8 (Sep 21) → 34 (Oct 14)** — a 4× surge in 3.5 weeks, now very likely the most-upvoted review on the store page, ahead of every positive. *Status 2026-11-23: gone from the public list — absent from the full hub crawl, profile URL redirecting to the author's review list (account intact); deleted sometime after Oct 14. Successor below.* Full translation (original ≈330 words):

> 这款游戏潜力巨大，但它触犯了卡组构建游戏的头号大忌。好卡太难获得了。
>
> 每一局的开局体验都很棒，但大约到第 6 回合左右就变成纯粹看运气了。每一轮你都要花 30 金币去寻找一件能契合你策略的东西，结果一无所获。没有卡，也没有特性。然后你就会输给一个整套都是 8 张金卡、3 个已升级且主题统一的对手。某些地点的数值成长也很糟糕（说的就是"农田"）。
>
> 即使赢了也同样缺乏成就感，因为你很少是真正"构筑"出一副好卡组的，通常只是看运气捡到好东西或者捡不到。所以即便你拿到一副很强的卡组，你也只会觉得自己运气好，而不是技术强。这主要归因于卡池太大且太特化了。即便你走某个流派，该流派里也有一半的卡必须混入另一个流派才能发挥作用。遇到主题相符但只有在额外加入 5 张不合主题的卡时才好用的卡，这种循环让人极其挫败。这款游戏里满是这类卡：攻击卡需要流血卡才强，而大部分流血卡又想让你用灼烧，一半的灼烧卡又只有配合感电才好用。这方面设计得很不好，很可惜，因为这款游戏本身有不少可取之处。
>
> 我几个月后可能还会再试试，但自测试版以来没有任何实质改变，所以我不太乐观。

OneDeck checklist extracted from it: shop reroll economy (30-gold dead pulls), pool size vs theme cohesion (cross-theme dependency chains read as noise), location/encounter scaling, "win felt like luck" = rating system must attribute wins to visible decisions, and beta→1.0 perceived-stagnation (patch notes existed but did not change the reviewer's mind — patches must touch the complained axis to register).

### The successor flagship negative, full text (elderon_moongazer, 2026-10-25)

Author elderon_moongazer · English · 24.2 h on record (playtime unchanged since Nov 23; "hrs on record" = total playtime at scrape) · helpful votes **26 (+5 awards) by Nov 23 → 31 (+5 awards) on Dec 26 → 31 (+5 awards) on Dec 27**, nine weeks after posting — still **#3 of all 581 (Dec 26) / 583 (Dec 27) reviews by raw votes**, **#1 among negatives**, and **#3 on the community-hub `toprated` helpful-sort page 1** (Dec 26 and Dec 27). Vote velocity slowed from ≈0.9/day in its first four weeks to **≈0.15/day (+5 in 33 days)** over the following month. Runner-up among negatives changed on Dec 16: the Sep 23 "finding hopefully 1 card" review stalled at 12 votes and was overtaken by **mageofduck (13 votes, Dec 16)** — full text below. Full translation (original ≈330 words):

> 测试版的时候我很爱这款游戏，喜欢它的方向和它做的事情。系统容易理解，有一点学习曲线，但你能跨过去。然而正式发售之后，我觉得它随机性太重，要对抗的"卷王"构筑也太多，已经不好玩了。我想弄明白测试版之后新加的剧情，可只要我选错一次（为了拿这个恩典 Grace），别人的卷王构筑就把我彻底碾压。我想爱这款游戏，但现在的平衡完全是垃圾，你们放任新角色撒野，毁掉了一局又一局。要是再让我碰到一套纯拖时间的兔子（Rabbit）或者"零费"松鼠（Squirrel）构筑……
>
> 我希望看到的东西：
>
> 1. 让我从几个对手里挑，就像我们打普通怪物时那样。
> 2. 放一些 AI 卡组进来，而不只有玩家。不是所有人都能运气好到开局就成型，可我现在已经再也碰不到那种（没成型的）卡组了。
> 3. 做一个非 PvP 模式？我想看剧情，想刷成就，而不是被无数套离谱的卡组轮番轰炸。一个不影响天分、或者影响很小的模式。
> 4. 把老鼠（Rat）平衡一下，让它能对抗 Rabbit 和 Squirrel——我好几局里一只 Rat 都没见过，这说明你们把某些角色做得太强了。
> 5. 别让玩家靠维基页面才能学会怎么玩你的游戏，能不能把 Grace 标在卡上？比如在"计划（Plans）"卡上加个小白圈，或者干脆标在卡框上。要手动翻的卡太多了，还得等特定事件触发才能拿"好结局"，游戏内本身给点提示会很有帮助。
>
> 我特别希望这款游戏能成为我会推荐给朋友的东西，就像测试版时我做的那样。我会每隔几个月再试一次，到时候也许会重写这篇评测。但在那之前，我没法推荐这款我曾经在测试版里如此热爱的游戏。2.5/5

OneDeck checklist extracted from it: ghost-pool difficulty drift (the served pool hardens as casual decks churn out — banded selection + curated reference decks), opponent choice as an agency lever (pick from N candidate ghosts the way PvE encounters are picked), a zero-rating-impact mode for story / achievement play, faction presence as a balance signal ("I haven't seen a Rat in several runs"), and in-game legibility of key objectives (mark them on the card face; never outsource to a wiki). Reading the two flagships side by side: Thornleaf blamed the *card pool* (synergy web), this one blames the *opponent pool* — in async PvP the meta the player faces is itself a balance surface.

### The new runner-up negative, full text (mageofduck, 2026-12-16)

Author mageofduck · English · 57.8 h on record at the Dec 26 and Dec 27 scrapes · helpful votes **13 (+1 award)** ten days after posting (**Dec 26**) → **15 (+1 award)** on Dec 27 (11 days after posting, **+1.45/day over the intervening 33 h, ≈1.36/day since posting — faster early velocity than elderon's ≈0.9/day first month**), overtaking the 12-vote Sep 23 review to become **#2 negative by raw votes** and ranking **#8 on `toprated` page 1** (held on both Dec 26 and Dec 27; **#9–#10 overall by raw votes on Dec 27**). Directly convergent with elderon's asks #1–#3 (pick opponents / AI decks / non-rated mode). Full translation (original 104 words; Steam masks profanity in the source as `♥` characters):

> 我真的很喜欢这款游戏的机制和玩法。要是他们允许我们不打排位就好了。现在感觉就像一遍又一遍地撞上同一批版本强势（meta）构筑，一头撞墙。让我去打机器人或者别的什么都行。哪怕把奖杯（trophies）减半、甚至全扣掉我也愿意，我只想能安安心心地玩这款该死的游戏，而不用先去学 meta。这就是为什么现在那么多卡牌对战游戏（TCG）玩起来让人受不了。我只是想玩玩、找点乐子，而不是被迫跟那帮执着于 meta 构筑、让人窒息的玩家死磕。

OneDeck checklist extracted from it (and what is new vs elderon): the pain is framed as **enforced ranked matchmaking**, not the core design ("I truly love the mechanics"). Where elderon asked for story/achievement play, mageofduck asks for *the same game without ranked stakes* and explicitly prices that preference at **50–100% of trophy rewards** — a concrete tuning parameter for OneDeck's non-rated queue (reduced trophy reward is acceptable to the requester; what they want to opt out of is the meta ladder). Combined with elderon at #3 and mageofduck at #8 on `toprated` page 1, mode segregation / opponent-pool relief is now the **most visible live criticism on the review hub**.

## Appendix: Data Provenance

| Endpoint | Use |
|----------|-----|
| `store.steampowered.com/appreviews/{appid}?json=1&filter=all&language=all&num_per_page=100&purchase_type=all&cursor=…` | full review dump (dates, language, votes); per-language totals via `language=` filter. **Blocked since ≥ 2026-11-07**: `302 → store root` for every appid and egress tested — use the two fallbacks below |
| `store.steampowered.com/appreviewhistogram/{appid}?l=english` | [score] weekly `rollups` (up/down from release; **buckets start Tuesday 00:00 UTC anchored to launch day Sep 1, 2026 = Tuesday — Tue→Mon weeks, not Mon→Sun**, verified 2026-12-26 across all 17 rollups) + `recent` (30 daily entries ending on fetch day; **includes the partial fetch-day bar**, so sum by date range rather than blindly across all 30); reachable while `appreviews` is not; nominally cached ~1–2 days, fresh to within hours on Dec 26 and **to within minutes on Dec 27** (including the partial Dec 22 week `6/1`, which matched `recent`'s Dec 22–27 sum `6/1` including Dec 27's two partial-day ups) |
| `steamcommunity.com/app/{appid}/reviews/?browsefilter=mostrecent&filterLanguage=all` → follow each page's `MoreContentForm` (`homecontent/` + **all** hidden inputs: `userreviewscursor`, `userreviewsoffset`, `p`, etc.; form id/name gains a numeric suffix like `MoreContentForm2` on fragments) | [all] full-list fallback, 10 cards/page; full crawl Dec 26 = 59 non-empty pages / 581 unique cards, dates Sep 1–Dec 25 (US Pacific), strictly non-increasing page dates; Dec 27 = 59 non-empty pages + page 60 empty / 583 unique cards, dates Sep 1–Dec 27. Fields: verdict, text, helpful votes, **current playtime ("X hrs on record" = playtime at scrape, not necessarily at review time)**, US-Pacific posted date (format switches from `"Posted: 25 December"` on page 1 to `"Posted: December 16"` on `homecontent/` fragments; year omitted = 2026), "Product refunded" marker, helpful awards. Review IDs from `RequestCurrentUserRecommendationVotes([...])` when ID count equals card count. No language or purchase-type field and **no `date_updated` marker anywhere in the saved HTML** (0 hits across all pages checked Dec 27 — review edits do not bump hub dates/order); `userreviewsoffset` alone is ignored. Helpful-sort cross-check: `?browsefilter=toprated` (page 1 worked; a `p=1..3` fetch repeated the same 10 cards on p=2–3, so paginate via the page's form cursor if deeper ranks are needed) |
| `store.steampowered.com/api/appdetails?appids=…&cc=us` (also `cc=cn`) | price (`price_overview`: currency, initial/final/discount_percent — pass explicit `cc=` because store HTML renders viewer-IP currency, HK$ here), `recommendations.total` (= **[score]** total; 541 on both cc=us and cc=cn on Dec 26, 543 on Dec 27, cc-independent). Store HTML tooltips carry exact recent/lifetime % and counts (Dec 26: "83% of the 37 user reviews in the last 30 days" / "86% of the 541 user reviews"; Dec 27: "83% of the 36 user reviews in the last 30 days" / "86% of the 543 user reviews"); discount end in `.game_purchase_discount_countdown` text (day/month only, e.g. "Offer ends 4 January") |
| `api.steampowered.com/ISteamUserStats/GetNumberOfCurrentPlayers/v1/?appid=…` | live CCU |
| `api.steampowered.com/ISteamNews/GetNewsForApp/v2/?appid=…` | dev news posts (patch cadence, demo history) |
| `store.steampowered.com/search/results/?sort_by=Released_DESC` | new-release scan (rate-limited; partial) |
| `open.er-api.com/v6/latest/USD` | FX snapshot |

Third-party pages attempted and blocked/paywalled: SteamSpy (Cloudflare), Gamalytic (API key), Sensor Tower / VG Insights (timeout / account), SteamDB (no wishlist data), Wayback Machine (no launch-week snapshots for the comps), SteamCharts (404 for this appid, 2026-11-23).

External sources: [Steam store page](https://store.steampowered.com/app/3597200/Grail/), [SteamDB](https://steamdb.info/app/3597200/charts/), [GameDiscoverCo on Stacklands (450k copies)](https://newsletter.gamediscover.co/p/how-one-of-sokpops-almost-100-steam), [r/gamedev reviews-to-sales ratio](https://www.reddit.com/r/gamedev/comments/13pmidl/ratio_of_steam_reviews_to_copies_sold/), [RPS preview](https://www.rockpapershotgun.com/deckbuilder-grail-quells-the-fear-in-my-heart-of-playing-the-wrong-card-by-pinning-all-of-the-strategy-on-the-deckbuilding).
