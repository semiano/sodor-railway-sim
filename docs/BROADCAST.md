# Branch line live

Use the desktop Godot viewer for the show. It already owns the 3D world,
camera optics, input, screen effects and audio listener. A browser wrapper
would require a second rendering path or video encoding; Godot .NET cannot
export this project directly to the web. The lightweight web control room
observes the server independently. A future browser renderer can implement
[protocol v3](RUNTIME.md#wire-protocol-v3) without any AI credentials.

## Direction

The railway director's deterministic camera policy runs on authoritative
snapshots, not an AI request per frame. It considers coupling approaches,
loading, deliveries, gates and service calls. Recent stops/departures/drops
score 6, schemes/couplings/refuelling 8, races, low supplies, buffer mischief,
signal denials and recoveries 10. Event scores fade by 0.45 per simulation
second. Ranking adds one point per seven wall seconds waiting, discounts the
previous lead by six, and promotes overdue leads after 85 seconds.
The minimum shot is ten seconds; ordinary changes wait up to fifteen.
Production and playback hold the shot while a line is prepared and delivered.

Two simultaneous scores of at least four share a split if within two points,
otherwise the secondary goes in a brass-framed inset. Three or more fill
a four-up grid; a fourth context shot fills an empty slot. Otherwise stay
full screen. Tracking, chase, pass, wide, cab and pan angles rotate. SubViewports
share the same World3D and independent practical focus; the print pass runs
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

One worker writes for the visible subjects, duties, events and previous six
lines using `gpt-6-sol`, no reasoning, 80 completion tokens. A single
server-generated `gpt-4o-mini-tts` MP3 is shared regardless of audience.
Audio over 18 characters/s at nominal 128 kbps gets one retry. A SHA-256
identifier covers model, voice, text, instructions and format. The in-memory
cache is bounded to 16 MiB and ten minutes; restart clears it. No speech
requests are made by Godot. Standalone uses the same core policy with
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
reconciled after responses. The $3 limit covers both models. The writing
estimate uses UTF-8 byte count plus overhead as a token ceiling; reconciliation
uses reported tokens at $2/$10 per million input/output (standard-rate
estimate; verify [pricing](https://developers.openai.com/api/docs/pricing)
when changing models). Speech is estimated at 14 characters/s with headroom,
then charged at about $0.015/min using returned byte duration. This is an
application estimate, not an invoice guarantee. Failed or interrupted calls
retain the reservation. An unaffordable call latches captions until midnight.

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
the screenshot command. `--record <absolute-path.wav>` records about
20 seconds from Master then exits. Headless uses the silent playback path.
