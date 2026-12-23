# Branch line live

Use the desktop Godot viewer for the show. It already owns the 3D world,
camera optics, input, screen effects and audio listener. A browser wrapper
would require a second rendering path or video encoding; Godot .NET cannot
export this project directly to the web. The lightweight web control room
observes the server independently. A future browser renderer can implement
[protocol v3](RUNTIME.md#wire-protocol-v3) without any AI credentials.

## Direction

One server-side `BroadcastDesk` directs the world. In broadcast mode the
Fat Controller’s `IDirectorBrain` selects `single`, `pip`, `split2` or
`quad`, each ordered subject and shot, a short reason, and a booth cue
(speaker or silence, angle and first line). `split2` maps to the existing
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
at the next safe cut. A repair drops the original booth cue.

Strict structured output is checked against the current driver roster,
unique panes, shot vocabulary, layout count and booth fields. One worker
has a four-second deadline. A newer urgent highlight, over 12 simulated
seconds of drift or a late result invalidates the request. Errors, missing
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

Direction reuses the studio’s configured `gpt-6-sol` with reasoning off:
there is no separate cheaper configured text model, and strict JSON lets
one request (240 completion tokens maximum) cover both the picture and
the next sentence. The booth’s pacing still decides when to deliver it.
For additional turns a worker writes for visible subjects, duties, events
and the previous six lines using the same model (80 tokens maximum). A single
server-generated `gpt-4o-mini-tts` MP3 is shared regardless of audience.
Audio over 18 characters/s at nominal 128 kbps gets one retry. A SHA-256
identifier covers model, voice, text, instructions and format. The in-memory
cache is bounded to 16 MiB and ten minutes; restart clears it. No speech
requests are made by Godot. Standalone uses the core fallback policy with
`LocalConversation` captions. Missing keys or failed calls fall back likewise.

Only subscribers activate the booth. Energy starts at 0.75, gains event
heat divided by 12 up to 1 and loses 1/30 per second. Below 0.08 the booth
rests. As energy fades, the target falls from 20 to 10 words and the gap
grows from one to ten seconds beyond clip duration and a 0.6-second guard.
Every third voice leaves a 13-second rest. Major events can break that rest
but never cut across another voice. Late joiners receive the current shot
and start with the next line. Viewers queue and time captions locally, so
network latency can offset playback slightly.

## Costs and credentials

Keep `OPENAI_API_KEY` in the optional ignored `.env` only. Compose passes it
at runtime. Never publish expanded Compose output or inspect container env
in logs. Only point `OPENAI_URL` at a trusted OpenAI-compatible API root.
Set `SODOR_TZ` for local midnight (default America/New_York). The named
volume stores a daily JSON entry, atomically replaced before requests and
reconciled after responses. The $3 limit covers direction (including the
bundled line), additional commentary and speech. Older ledger totals are
preserved without inventing a historical category breakdown. The writing
estimate uses UTF-8 byte count plus overhead as a token ceiling; reconciliation
uses reported tokens at $2/$10 per million input/output (standard-rate
estimate; verify [pricing](https://developers.openai.com/api/docs/pricing)
when changing models). Speech is estimated at 14 characters/s with headroom,
then charged at about $0.015/min using returned byte duration. This is an
application estimate, not an invoice guarantee. Failed or interrupted calls
retain the reservation. At $1.50 and $2.40 normal director requests slow
to 20 and 45 seconds apart; rules can cover stale shots. The last $0.30
is protected for writing and voice. When the remaining budget cannot fund
a booth reservation, cameras run on rules and local captions replace voice
until midnight. The dashboard alone does not activate production.

For planning, 1,000 input and 120 output tokens cost about $0.0032 per
direction, or **$0.58/hour** at 180 decisions/hour. At 120 four-second
voice clips and 30 additional $0.0015 writing calls per hour, the full
show is about **$0.74/hour** before pacing. Activity, interruptions and
clip length vary; use the ledger deltas rather than multiplying by viewers.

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
20 seconds from Master then exits. Headless uses the silent playback path.
