# Branch line live

Use the desktop Godot viewer for the show. It already owns the 3D world,
camera optics, input, screen effects and audio listener. A browser wrapper
would require a second rendering path or video encoding; Godot .NET cannot
export this project directly to the web. The lightweight web control room
observes the server independently. A future browser renderer can implement
[protocol v3](RUNTIME.md#wire-protocol-v3) without any AI credentials.

## Direction

One server-side `BroadcastDesk` serves the world. The Narrator (`INarrator`)
sets the tone, selects `single`, `pip`, `split2` or `quad`, directs each
ordered subject and shot, and supplies the angle, rationale and entire
exchange or deliberate silence in one strict JSON call. `split2` maps to the existing
v3 `split` layout. The model can stay with a race, switch to a quiet
driver or compare two journeys even when a different engine ranks first.
The desk logs the heuristic leader beside the result for comparison.

The report includes the branch clock, current panes and shot age, recent
layouts and commentary, gate owners, active drivers’ jobs, positions and
signed speeds, continuous on/off time and sampled airtime over three minutes.
The fallback scores stops/departures/drops 6, schemes/couplings/refuelling 8,
races, low supplies, buffer mischief, denials and recoveries 10. Heat fades
by 0.45 per simulated second; rank also reflects lead rotation. These are
**hints** to the model. Only offline/fallback mode uses score thresholds to
select layouts and rotates through the six shots.

Fresh highlights and gate acquisitions trigger a decision. Closely spaced
events coalesce during speech, a pending request or an eight-second request
interval. Ordinary cuts hold at least five seconds, urgent highlights can
interrupt after 2.5 seconds (four-second request spacing). Reconsider after
22 seconds while active or 28 when quiet. Production and playback hold the
picture. No two layout changes within nine seconds. Prompt for a driver
after 70 seconds off screen; at 85 seconds insert the longest overdue driver
at the next safe cut. A repair drops the entire script.

Strict structured output is checked against the current driver roster,
unique panes, shot vocabulary, layout count and booth fields. Allow eight
seconds for the script and five for parallel TTS, with a combined freshness
limit of 12 wall or simulated seconds. A newer urgent highlight, changed
lead job or destination, or a late result invalidates the script. Errors, missing
key, no audience, paused world and budget exhaustion use the rule director.
Unsubscribing the last viewer cancels work. The dashboard shows `ai`,
`rules-repair` or `rules-fallback`, reason, cost and latency.

SubViewports share the same World3D and independent practical focus; the print pass runs
over the composite, then sharp labels and captions. Scenery streams around
every subject. A short dip masks layout changes. Only the main camera listens.
Local layout locks may add context angles or hide secondary subjects.

## The booth

These are AI-generated voices, not recordings of a cast. All dialogue and
performances are original. Never request a real person's voice, quote a book
or script, reproduce a scene or add a face or protected artwork. The project
uses its own faceless stock. The controller's guest and narrator are broadcast
roles, not new simulation drivers. [Voice data](../data/broadcast/voices.json)
contains the exact acting directions, provenance and audition lines.

| Role | Selected / alternative | Audition and perspective |
|---|---|---|
| Fat Controller | onyx / cedar | Lower, measured delivery (5.21 vs 3.82 s); first-person dispatch and pride in teamwork |
| Thin Controller | ash / ballad | More pitch movement and stronger level; dry, affectionate narrow-gauge colour. TV guest, not asserted identical to the books' controller |
| Narrator | marin / sage | Clearer level and quicker phrasing (4.06 vs 5.90 s); neutral scene-setting, hopes and connections |

The [style guide](../data/broadcast/booth.json) is part of the prompt.
The Narrator casts 2–6 alternating lines featuring both controllers, or
an empty array. For context the desk supplies the ten most recent aired
exchanges and rolling simulated-hour event counts (including race starts,
**not** inferred wins, schemes, buffer taps and refuels). Repeated three-word
openers or five-word phrases mute the exchange without losing a good shot.
Frequently reused words outside the current cast/jobs are flagged for
retirement. The guide prohibits load counts. A second check holds back
spoken digits without matching subject, event and tally, and common
spelled-out counts above two. This is a guardrail, not a semantic proof.

`SODOR_NARRATOR_MODEL` selects one of the following metered models. Results
below are small live auditions on 23 December 2026, three decisions each,
not a controlled benchmark: the guide was tightened after the first two.

| Model | Median text latency | Mean script + plan | Producer notes |
|---|---:|---:|---|
| `gpt-6-luna` | 2.56 s | $0.000235 | Kept reading out job status and quizzing its partner |
| `gpt-5.4-mini` | 2.49 s | $0.002054 | Invented crates and treated four sites as one yard |
| `gpt-6-sol` | 2.44 s | $0.004756 | Good speed but repeated the same approach and hat joke |
| `gpt-6.2-sol` (default) | 4.23 s | $0.005129 | Strongest connected replies and scene changes; the pipeline hides much of the wait |

Use low reasoning for 6.2 Sol (it rejects `none`), none for the rest;
650 completion tokens maximum. Other model names fail closed rather than
guessing prices. The account's instruction-capable speech model remains
`gpt-4o-mini-tts`. Six cached auditions gave median voiced pitches around
89/125/199 Hz for onyx/ash/marin, more separation than cedar/ash or
ballad/marin. Each line adds mood and individual delivery notes to the
voice instructions. A single MP3 per line is shared regardless of audience.
Audio over 18 characters/s at nominal 128 kbps gets one retry. A SHA-256
identifier covers model, voice, text, instructions and format. The in-memory
cache is bounded to 16 MiB and ten minutes; restart clears it. No speech
requests are made by Godot. Standalone uses the core fallback policy with
`LocalConversation` captions. Missing keys or failed calls fall back likewise.

Only subscribers activate production. Up to five seconds before the next
safe cut, the desk can prepare the next scene behind the outgoing picture.
There is a three-second minimum breath after an exchange. Godot fetches
the next line while playing the current one. It measures 10 ms windows
at −50 dBFS, trims only leading and trailing room tone with 40/50 ms of
protection, holds the speaker-coloured caption to the trimmed clip end,
then waits the requested 150–400 ms (40–100 ms for a cut-in). The server
still holds the picture for the untrimmed duration, so a quiet tail
becomes breathing room between exchanges rather than between speakers.
Late joiners receive the current shot and start with the next exchange.
Pausing cancels production, stops playback and clears queued lines.

## Costs and credentials

Keep `OPENAI_API_KEY` in the optional ignored `.env` only. Compose passes it
at runtime. Never publish expanded Compose output or inspect container env
in logs. Only point `OPENAI_URL` at a trusted OpenAI-compatible API root.
Set `SODOR_TZ` for local midnight (default America/New_York). The named
volume stores a daily JSON entry, atomically replaced before requests and
reconciled after responses. The $3 limit covers direction (including the
whole script) and speech. Older commentary ledger totals are
preserved without inventing a historical category breakdown. The writing
estimate uses UTF-8 byte count plus overhead as a token ceiling; reconciliation
uses reported tokens at $2/$10 per million input/output for both Sol models,
$0.10/$0.50 for Luna or $0.75/$4.50 for 5.4 mini (standard-rate
estimate; verify [pricing](https://developers.openai.com/api/docs/pricing)
when changing models). Speech is estimated at 14 characters/s with headroom,
then charged at about $0.015/min using returned byte duration. This is an
application estimate, not an invoice guarantee. Failed or interrupted calls
retain the reservation. At $1.50 and $2.40 normal director requests slow
to 20 and 45 seconds apart; rules can cover stale shots. The last $0.30
is protected from new direction calls. When the remaining budget cannot fund
a booth reservation, cameras run on rules and local captions replace voice
until midnight. The dashboard alone does not activate production.

The previous planning estimate was $0.74/hour; its recorded five-minute
window actually cost $0.09306, **$1.12/hour**. In the new 394-second review
window, 28 finished requests cost $0.161808 and 56 voiced lines $0.065388:
**$2.08/hour** at that busy opening pace. The raw ledger delta including
an in-flight reservation was $0.253768 ($2.32/hour). This buys more dialogue,
not more hours. Pacing slows as the budget fills. Use settled deltas, not
viewer count; activity, script length, history and interruptions change the
rate. Luna is the lower-cost option if airtime matters more than wit.

`scripts\audition.ps1` is an explicit **paid** six-clip operation. Run with
the regular studio idle (one ledger writer). It uses the same volume and a
private ignored `.tools\auditions` reuse cache. Never commit these artifacts.
Tests use fakes and no external services.

## Sound and review

`godot/Soundstage.cs` synthesizes every non-speech sound from scratch at
22.05 kHz in memory. The original eight-bar 6/8 reed and plucked bass music
and effects are project source, with no recordings, samples or third-party
licence dependencies. Quarter wheel turns drive exhaust bursts, regulator
controls level and rail joints follow distance. Braking, coupling, valve,
injector, vehicle horns and motors respond to motion or events. Gate bells,
crusher, water and gulls have fixed positions. Wind and birds follow the
listener. Voice ducks Music by 13 dB and SFX by 7 dB with a short attack
and softer release. A master limiter protects the output.

Esc opens the mixer, mute and local preferences. F1 takes over, `?` toggles
help, F2 rejoins, H shows instruments. For review append `--layout pip`
(`single`, `split`, `quad` also work), `--settings` or `--wait-line` to
the screenshot command. To verify a real remote choice without overriding
it, use `--wait-ai-layout split2` (or `single`, `pip`, `quad`) instead of
`--layout`. This waits for 45 frames on the requested AI layout; set
Godot’s `--quit-after` before `--` to bound the wait if it never occurs.
`--record <absolute-path.wav>` records about
20 seconds from Master then exits. For a longer take without exiting,
run `.\scripts\start-viewer.ps1 -NoBuild -Look classic -Record "$pwd\.tools\booth.wav" -RecordSeconds 90`
with an existing `.tools` folder. Headless uses the silent playback path.
