# Companion — what the research found, and what Patterns does about it

*Round 54 (`docs/PLAN.md` §72). The brief asked for Patterns and Bitfocus Companion to interact in
new ways — speed of setup, total control including the nodes around the desk, live feedback in
useful colours — and for the latest Companion development documents to be read first. This page is
the reading, dated September 2026, and where each finding landed. Sources at the end.*

## 1. Where Companion is

- **Companion 5.0** is the current release (5.0.5 at the time of reading). Modules are installable
  plugins since 4.0 — from the module store, or an offline bundle imported under *Modules* — and
  since 4.3 surfaces are modules too. 5.0's button graphics are a stack of elements (text, box,
  image, gauge, line, circle, groups) with an image library and fonts; actions can return a result
  into a variable; expressions have loops and control statements; **Companion announces its
  satellite ports over mDNS**.
- **The module base is 2.x** (`@companion-module/base` 2.1.3, June–August 2026; 2.0 in March).
  Breaking from 1.x: the entrypoint is the module's default export (no `runEntrypoint`), with
  `UpgradeScripts` as a named export; variable definitions are an object, not an array;
  `setPresetDefinitions(structure, presets)` takes sections with ids; `checkAllFeedbacks` is its
  own call; feedbacks lost their subscribe callbacks; `learn` returns only the learned values;
  `parseVariablesInString` is gone; the manifest needs `type: "connection"` and a `node22` or
  `node26` runtime. New: preset *sections* and *groups* (including template groups), *layered*
  presets built from graphics elements with **gauges**, *alternatives* (several variants of one
  preset, the host picks the first it can draw), *text* presets, feedback-based local variables,
  abort signals on actions and feedbacks, `secret-text` config fields, `isVisibleExpression` on
  fields, **`bonjour-device` config fields with `bonjourQueries` in the manifest** (a `type` and
  `protocol`, optional `port`, `txt` filters and address family; Companion browses with
  `@julusian/bonjour-service` and hands the module `address:port`, or null for *Manual*).
- **The host's checks**: `@companion-module/host` sanitises every preset — unknown action or
  feedback ids, unknown option keys, layered elements against a schema (coordinates 0–100,
  colours as integers), style overrides against declared element ids — and drops what fails with
  a warning. Patterns' module suite runs its presets through that same sanitiser.
- **Companion's own APIs for being driven**: the TCP remote-control API (port 16759, lines
  answered `+OK` / `-ERR`) with `SURFACE <id> PAGE-SET <n>` / `PAGE-UP` / `PAGE-DOWN`, `LOCATION
  <page>/<row>/<column> PRESS` / `DOWN` / `UP` / `ROTATE-LEFT` / `ROTATE-RIGHT` / `SET-STEP` /
  `STYLE TEXT|COLOR|BGCOLOR`, `SURFACES RESCAN`, `CUSTOM-VARIABLE <name> SET-VALUE|GET-VALUE`; the
  same over UDP, HTTP (`/api/location/<p>/<r>/<c>/press`, `/api/custom-variable/<name>/value`),
  OSC, Ember+ and Art-Net.
- **The Satellite API** (TCP 16622, WebSocket 16623; announced over mDNS as
  `_companion-satellite-tcp._tcp` and `_companion-satellite-ws._tcp` with the version in the TXT
  record): a client says `ADD-DEVICE DEVICEID=… PRODUCT_NAME=… KEYS_TOTAL=… KEYS_PER_ROW=… BITMAPS=…
  COLORS=… TEXT=…`, receives `KEY-STATE` with bitmaps, colours and text per key, sends `KEY-PRESS`
  and `KEY-ROTATE`, and since 4.2 may describe a complex layout; 5.0 adds compressed images.

## 2. What that meant for Patterns

1. **The module as it stood (2.8.0, base 1.11, node18) could not be loaded by Companion 5.** That
   came first: the port to base 2.x is 54.1, with every id kept so saved pages keep working, and a
   test suite that boots it on the real base with a fake host, so the next base change is a failing
   test rather than a venue.
2. **Speed of setup is discovery.** `bonjour-device` in the connection plus a desk that announces
   `_patterns._tcp` means the connection dialog lists "Patterns desk FOH-PC" and nobody types an
   address (54.2). Every node announces too, by kind, so a Companion can drive an arcade or a stage
   timer node directly. The desk browses back for `_companion-satellite-tcp` and names the
   Companion in the room.
3. **Total control, both ways.** The wire already had the nodes', the twin's, the stage's, the
   plan's and the arcade's verbs; the module gained their keys (54.1) and STATE gained the room
   around the desk so the keys light (54.4). The other direction — the desk turning the deck's
   pages — is Companion's TCP API as a device profile (54.3): a cue's `DEVICE Companion PAGE 3`.
4. **Live feedback in useful colours.** One palette on both sides, a hue per kind and a treatment
   per state, held equal by a test (54.4); the stage timer's key wears the timer's own colour and,
   on Companion 5, a ring of how far through — the first use of layered presets here, offered as
   an *alternative* with the plain key as the fallback.

## 3. Considered and left

- **Patterns as a Satellite surface** — the desk, a node or a phone page showing Companion's
  buttons. The protocol is simple enough (above) and it would put a Stream Deck on any screen
  Patterns has; but Companion's own emulator page already does that in any browser, and the desk's
  pages are the desk's. Left until somebody at a desk asks for it.
- **The module store.** Publishing the module to Companion's store is a submission, not code;
  until then the CI's `.tgz` is imported under *Modules*.
- **Template preset groups** (one template, many values) could replace the per-item *… — this
  show* presets; the per-item presets are simpler to read in Companion's list and cost nothing.
- **Companion's HTTP API** as the driving path instead of TCP: the TCP API answers every line,
  which is what a receipt needs; the HTTP profile is there for anything else.

## 4. Unverified here

No Companion ran in this environment. What is verified: the module boots on the real module base
(2.1.3), its manifest validates, its presets pass Companion's own sanitiser, every line it sends
parses on the desk, the desk answers a real mDNS query on the loopback, and the Companion profile's
lines are the documented ones. What a Companion 5 in the room will confirm: the `.tgz` importing,
the bonjour pick listing the desk, a layered key drawn, the TCP API answering `+OK`.

## 5. Round 55 additions

Two field fixes reached the deck. The armed web VT: a `web_vt` action (ARM at the mark or at a
time, MARK, DISARM, on the page on air or a named page), `web_armed` and `web_advert` feedbacks,
`web_vt` / `web_armed` / `web_armed_page` variables and three keys in the Web page category
(ARM VT, MARK VT, DISARM VT, lit steel blue while a page is armed), plus `web_fps` — the frames
the page delivered in the last second. The routing matrix: `audio_routing` (on, off, toggle),
`audio_route` (a source on a destination at a level, or off it) and `audio_vog` (duck, replace,
leave) actions, an `audio_routing_on` feedback, `audio_routing` / `audio_routing_words` variables
and a ROUTING key in the Audio category. Every line they send is in `test/lines.txt` and parsed by
the desk's own test. The module's version stays 3.0.0: the ids added are new, none changed.

## 6. Round 56 additions

The single-machine round reached the deck in three places. Trouble on the outputs:
`machine_render_faults` (frames of the last minute whose draw threw — the room saw the last good
picture instead) and `machine_faulting` (FAULT / ok), with a `render_faulting` feedback in the
screen colour `fault` (red). A cue settled by its boxes: `cue_last_pending` — the device receipts
the last cue still waits for, 0 once settled (its outcome reads *Requested* until then). The
boxes themselves: `devices_failing` (how many Interactive devices' last word was a failure),
`device_last_reply` (*Projector: POWR: OK — accepted*) and `device_last_failure` (*Projector:
INPUT HDMI 2 — no answer in 2 s*), with a `device_failing` feedback (any device, or a named one)
in the device colour `fault` (red) beside `device_open` (green). The palette rows are held equal
on both sides by the desk's test as before. The module's version stayed 3.0.0: the ids added were
new, none changed — and that is the rule round 57 learnt the hard way (§7).

## 7. Round 57 additions

**The version rule.** Companion 5 refuses a module whose id and version it already has (*Module
patterns v3.0.0 already exists*), and its file import wants the tgz, not the zip GitHub wraps
round a CI artifact. Every build that changes anything now moves the version — 3.1.0 this round —
in every file that carries it (the package, the manifest, `MODULE_VERSION`, the desk's
`CompanionModule.Version`, the HELLO), and a packaging test builds the module the way
`companion-module-build` does and checks what Companion's installer, scanner and process manager
check: the root directory, the manifest, a runtime Companion 5 bundles, the api version, the
entrypoint, the version everywhere. Installing a build: unzip the artifact, remove the old version
in Companion, import the tgz; the module's README says it in full.

**One variable, one feedback.** `machine_live_age`: the oldest camera or feed picture an output
drew in the last minute, from its arrival in the decoder to the end of the frame that drew it —
*33 ms*, or *n/a* with no live picture drawn. The IMAG number, for a button that shows the room's
delay is where it should be; the card's own delay and the screen's are not in it, and the desk's
super-check says the same. `live_age_over` lights a button when that age passes a limit (80 ms by
default — the super-check's red line) in the screen colour `fault`, so the IMAG operator's deck
goes red before the room notices. The palette rows are unchanged: the feedback wears a colour the
desk already holds.

## 8. Round 58 additions

**Two variables, two feedbacks, version 3.2.0.** `machine_memory_pressure`: the rung the desk's
media memory ladder stands on — *none*, *elevated*, *high* or *critical* — pictures, frame pools,
retiring frames and decks against their budget (six tenths of the app's ceiling for the machine's
class). The steps at each rung are the desk's own (the retired swept and the pictures trimmed,
then the pre-roll held back and the decks narrowed, then no preview-only source opened) and the
source on air is never touched, so a key that shows the rung tells the operator what the desk is
already doing about it. `memory_pressure_at_least` lights a button at a rung or past it (a
dropdown — elevated, high, critical; high by default) in the screen colour `fault`.
`inputs_pending`: a reopen staged under a source on air — a capture mode, a low-latency profile,
a clip's loop or the routing matrix's mode changed while the source is on the programme with the
outputs live waits until it leaves the air or the outputs go off — as the desk's words (*Low
latency change pending — Cam Link 4K is on air; applies when it leaves the air or the outputs go
off air.*) or empty; `inputs_change_pending` lights a button while one waits, in the screen
colour `offLook`: amber, a change since, not a fault. The palette rows are unchanged. By the rule
of §7 the version moves to 3.2.0 in every file that carries it; a deck with 3.1.0 installed
removes it first or keeps it beside the new one.

**The web VT's phase on the deck.** The `web_vt` words now end with what the page itself reported
— *at its mark (observed)*, *PLAYING (observed)*, *FAILED — the player did not answer* — never
what the desk sent; STATE's `web.arm` and `webArmed` rows carry `phase` for a page that wants the
word alone.

## 9. Round 60 additions

**The staged verbs on a key, version 3.3.0.** The desk's right-click menus (round 60) speak five
new lines, and a deck can speak them too: `screen_stage` — a look, a preset, a kind of picture,
the programme, or the look on air back (RESET) on one screen's PVW — and `pvw` — the same for
the programme's picture — put the next picture in the desk's preview and nowhere else. EDIT SAFE
opens by itself; the audience sees nothing until the desk's CUT or TAKE. A key at front of house
can therefore build the next look on the operator's preview without ever going live, which is
the one thing a bank of "put this on screen 2" keys could never promise before. `screen_pattern`
is the live twin: `SCREEN n PATTERN kind`, one screen's kind of picture, like `SCREEN n LOOK`.

**The menus on the wire.** `MENU SCREEN 2`, `MENU CUE 03.020`, `MENU LOOK Walk-in`, `MENU LT
Neon`, `MENU LAYER 1`, `MENU CLOCK`, `MENU PGM`, `MENU PREVIEW` answer the very menu the desk
would show, as JSON, each entry with its wire line and — when it cannot be chosen — why. Companion
cannot render a menu, so this is not a module feature; it is the road for a tablet page or a
script that offers the desk's own choices and sends the desk's own words back (docs/REMOTE.md).

**Considered and left.** A `menu` action that types a MENU query and shows the answer on a key:
a Stream Deck key has no room for a menu, and a variable holding the JSON would be a variable
nobody reads. Feedbacks for "a picture is staged on screen n's PVW": STATE does not carry the
staged flag yet; when it does, the feedback is one line in the module and one in the palette.
The module's version moves to 3.3.0 in every file that carries it; a deck with 3.2.0 keeps
working, its keys unchanged, and the three new actions appear when it updates.

## 10. Round 62 additions

- `RUN MONITOR <n|PGM|MAIN|OFF>` — the RUN surface's monitor, one screen drawn large for the
  caller's eye. The module's generic line action sends it as any line; a `run_monitor` action
  with the screens as a dropdown (from STATE's `screens`) is the next module round's line, with
  a feedback on STATE's `runMonitor` (`MAIN`, `PGM`, `OFF`, a screen's number or a canvas key).
  No version bump this round: nothing in the module changed.
- `MENU MONITOR` answers the monitor's menu as JSON like the other menus (round 60).
- The lower thirds a caller presses on the Run surface are the same `LOWERTHIRD` verbs the
  module already has; nothing new on the wire.

## 11. Round 63 additions

**CUT and TAKE on one screen, version 3.4.0.** The wall's tiles carry CUT and TAKE that put the
desk's preview on that screen alone, as its own picture — OWN lights up, the programme and every
other screen stay — and a deck can press them too: `screen_take` (screen number, TAKE with the
transition or CUT at once) sends `SCREEN n TAKE` / `SCREEN n CUT`. A TAKE preset per screen
(`screen_<n>_take`) sits in the Screens category, green while the screen shows its own picture.
EDIT SAFE must be open on the desk; the desk answers `ERR` otherwise, as it does for TAKE and
CUT. The look tally reads the screen as gone its own way, so a key lit for the look on air dims
the way it does after any per-screen send.

The module's version moves to 3.4.0 in every file that carries it; a deck with 3.3.0 keeps
working and lacks the one action.

## 12. Round 65 additions

**The pairing token, version 3.5.0.** A desk with a pairing token set (Remote page, TRUST) runs a
verb only from a connection that presented it. The connection's config gains a **Pairing token**
field; when it is filled the module sends `AUTH <token>` straight after `HELLO`, and the desk
answers `OK paired` (round 87, module 3.18.0: the module answers the desk's `NONCE` with `AUTH-PROOF`
instead, and the token stays off the network — see the round 87 section; from 3.18.1, round 89,
plain `AUTH` goes only to a desk on the module's own machine — see the round 89 section). Without
one nothing more is said, and an open desk needs nothing. A refusal over trust — `ERR not paired`
when the desk asks for a token the config lacks, `ERR wrong token` when it is not this desk's — sets
the connection's status to bad config with the words, so the Companion UI says what to type rather
than a key going quietly dead; `$(patterns:last_error)` carries the line as it does for every ERR.
Dashes, spaces and case in the token do not matter: the desk normalises before a constant-time
compare. NEW TOKEN on the desk cuts every paired deck off until the new token is typed into its
connection.

**One writer per connection on the desk.** The desk's replies come back in the order the lines
were sent, and `STATE` pushes are latest-wins behind them — a deck that reads slowly gets the
newest state, never a backlog — and a connection that stops reading is closed rather than kept;
the module reconnects as it always has. Nothing changes in what the module parses.

The module's version moves to 3.5.0 in every file that carries it; a deck with 3.4.0 keeps
working on an open desk and lacks the token field.

**Signal truth and the rig on the deck, version 3.6.0 (round 65.10).** Three actions: `screen_signal`
(`SCREEN n SIGNAL <words>` — the link's contract), `screen_testroute` (`SCREEN n TESTROUTE ON / OFF`
or bare to toggle — the diagnostic profile standing in for the contract while a path is proven) and
`rig_save` (`RIG SAVE <note>` — the rig saved as known good). Five feedbacks, evidence only:
`screen_signal_is` (a screen's result MATCH / MISMATCH / UNVERIFIED — UNVERIFIED is never a pass),
`signal_mismatch_any`, `rig_known_good` (the rig is the one saved), `rig_drift` (it moved) and
`commissioned` (every stage of the flow green). Variables `screen_n_signal`, `machine_inventory`
(the card, its driver, the displays, the audio, the power plan in one line), `machine_rig` and
`commissioning` / `commissioning_next` (the flow's headline and next step). A **Rig** preset page: a
signal key per screen (green MATCH, red MISMATCH; press toggles the test route), KNOWN GOOD (green
saved and unchanged, amber moved; press saves), COMMISSIONING and THIS MACHINE. Colours: the
`signal` family (match green, mismatch red) and the `rig` family (same green, drift amber). The
module reads STATE's `screens[].signal`, `machine.inventory`, `machine.rig` and `commissioning`
rows as the desk has sent them since rounds 65.6–65.10; a 3.5.0 deck ignores them.

## 13. Round 66 additions

**The God's Eye on the deck, version 3.7.0.** The desk's picture of the whole show — every display,
screen, source, device, deck, Companion heard, node, audio path, the audience room, the stream and the
cue stack, each with its light and its links — reaches the deck as one STATE row,
`eye{headline,worst,worstLight,worstWords,red,amber,green,grey,things,problems,focus,lens}`, and five
actions move the operator's eye on the desk: `eye_focus` (`EYE FOCUS <words>` — a screen's number, a
label or an id from `EYE`), `eye_next` / `eye_prev` (`EYE NEXT` / `EYE PREV` — the problems stepped,
reds first, then ambers), `eye_lens` (`EYE LENS all | video | control | audio | room | problems`) and
`eye_reset` (`EYE RESET`). Two feedbacks: `eye_worst` (the worst light in the picture is red / amber /
green) and `eye_problems` (something is red or amber). Variables `eye_headline`, `eye_worst` (the worst
thing by name and what is wrong), `eye_problems` (the count) and `eye_focus` (the id the eye is on, or
empty). An **Eye** preset page: GOD'S EYE (the headline, lit by the worst light; press steps to the
next problem), NEXT / PREV PROBLEM, RESET, a LENS key per lens, and WORST. The `eye` colour family
(red, amber, green) is held equal on both sides like every other, and the group **God's Eye** in the
connection's config keeps or drops the page. A 3.6.0 deck ignores the row.

The point on a show: a key that is red before anyone looks at the desk, and NEXT PROBLEM under the
operator's thumb — the desk's picture is already on the thing that is wrong when they turn to it. The
module never reads the picture itself: the desk's row is the truth, latest-wins like every STATE push.

## 14. Round 67 additions

**The next take and the groups on the deck, version 3.8.0.** STATE gains a `take` row — the wall's take
plan as the desk's picker has it (`scope`, `scopeLabel`, `words`, `where`, `taken`, `held` with reasons,
`outside`, `refusal`, and `next{set,words,wire,sting}`, the one-shot pending on the next TAKE) — and
`screens[].ticked`. Two actions: `take_next` (`TAKE NEXT <transition | STING name | CLEAR>` — a dropdown
of the ways to arrive, a rate in ms, a sting's name or number; the transition or video sting for the
next TAKE alone, the show's own transition never moved) and `screen_group` (`SCREEN n GROUP main |
confidence | info | repeater` — the screen's group, the same verb as the tile's right-click menu and the
Screens page's picker). Four feedbacks: `take_next_set` (a one-shot is pending), `take_next_sting` (it is
a video sting), `screen_group_is` (the screen is in the group named) and `screen_ticked`. Variables
`take_next` (the pending words, or empty), `take_scope` (the picker's label), `take_words` (the plan's
words, or the refusal) and `screen_n_group`. A **Take** preset page — NEXT TAKE (the plan), NEXT: CUT /
DISSOLVE / DIP / WIPE / PUSH / BRAND STINGER, NEXT: STING 1, CLEAR — and MAIN / CONF group keys per screen
on the Screens page. The `take` colour family (next amber, sting the stinger's brown) and `screen.group`
(sky) are held equal on both sides like every other. A 3.7.0 deck ignores the rows.

The point on a show: the operator arms a sting or a wipe for the next take from a key without leaving
the wall, the key stays amber until the TAKE spends it, and the plan key says what that TAKE will do —
and why it would do nothing — before the press. The module never plans a take itself: the desk's row is
the truth, latest-wins like every STATE push.

## 15. Round 68 additions

**The web page's picture on the deck, version 3.9.0.** STATE's `web` row gains `path` — how the page's
picture reaches the glass: `words` (*smooth 2 (67 ms) · decode 6.2 ms · 30 → 30 fps*), `smoothing`,
`depth`, `latencyMs`, `jitterMs`, `decodeMs`, `deliveredFps`, `presentedFps`, `underruns`, `dropped`,
`duplicates`, `held`, `poolStarved`, `poolBytes` and `capture` (what the browser is asked to hand over).
Variables `web_path`, `web_smoothing`, `web_latency`, `web_underruns` and `web_capture`; feedbacks
`web_smoothed` (the page on air is buffered) and `web_stalled` (its buffer has run dry). No new actions
and no new colours: the presenter family's shades serve. A 3.8.0 deck ignores the row.

The point on a show: a key that reads *smooth 2 (67 ms) · 30 → 30 fps* beside the page's name says the
video is smooth before the room does, and a stall lights a key rather than being noticed on the wall.

## 16. Round 69 additions

**The sound follows the picture, version 3.10.0.** Each screen names the output its sound leaves by
(`SCREEN n AUDIO <output>`; the new `screen_audio` action, blank or OFF for none), and the matrix derives
the route from what the screen shows now — the programme's sound while it shows the programme, its own
picture's while it shows one of its own, the repeated screen's while it repeats — moving with every take.
`AUDIO FOLLOW ON|OFF|TOGGLE` (the `audio_follow` action; a FOLLOW key beside ROUTING on the Audio page)
switches the derivation; the operator's own rows win where both name a crosspoint. STATE's `audioRouting`
row gains `follow`, `followWords` and `followed` (screen, source, destination, label, what), each
destination `row` (false for an output the picture alone routes to) and each lane `followed`; each
screen's row gains `audioOut`, `audioOutLabel` and `audioSource`. Feedbacks `audio_follow_on` and
`screen_sound_out` (screen *n* names an output); variables `audio_follow`, `audio_follow_words` and
`screen_n_audio`. Two shades: the audio family's `follow` (sky) and the screen family's `sound` (blue),
held equal on both sides by the palette test. A 3.9.0 deck ignores the rows.

**The memory on the deck, still 3.10.0.** Two variables beside `machine_memory_pressure`: `machine_memory_held`
reads STATE's `memory.residency.words` — what the desk holds in memory and why (*4 held (312 MB): 2 on air,
1 armed, 1 idle — the first lets go in 43 s*; the residency ledger of round 69) — and `machine_gpu_cache` reads
`machine.gpuCache.words` — Skia's GPU cache as governed (*GPU cache 48 MB of 128 MB (212 resources)*, or *no
GPU context (software rendering)*). A machine key can carry both under the pressure rung.

The point on a show: a video on the main screen and its repeaters and a playlist with a soundtrack of its
own on the info screens — the room hears the video through the main's and the repeaters' outputs, the
info screens' outputs carry the playlist, and the TAKE that puts the video on the info screens too moves
their sound with it. The deck's screen key reads the output; nobody re-routes on a cue.

## Sources

- github.com/bitfocus/companion-module-base — the monorepo's CHANGELOG (1.10 → 2.1.3), the
  manifest schema, and the typings read from the installed package (`base.d.ts`, `input.d.ts`,
  `feedback.d.ts`, `action.d.ts`, `preset/*.d.ts`, `graphics.d.ts`, `enums.d.ts`).
- github.com/bitfocus/companion-module-host — `instance.d.ts`, `internal/presets.js`,
  `schema/elements.js`.
- github.com/bitfocus/companion — `companion/lib/Service/TcpUdpApi.ts`, `Tcp.ts`,
  `MdnsAdvertise.ts`, `BonjourDiscovery.ts`, `Satellite/SatelliteApi.ts`,
  `Instance/Connection/Thread/Entrypoint.ts`, `Instance/Connection/ApiVersions.ts`,
  `webui/src/Components/BonjourDeviceInputField.tsx`, and CHANGELOG.md (4.0 → 5.0.5).
- github.com/bitfocus/companion-module-template-js — `companion/manifest.json`, `package.json`.
- RFC 6762 (multicast DNS) and RFC 6763 (DNS-based service discovery).

## 17. Round 72 additions

**Signal truth's PARTIAL, version 3.11.0.** A screen's result reads PARTIAL when everything the path
states agrees with its contract and a property the contract names was never stated by anyone — the
colour space Windows never reports, a bit depth or an encoding the driver left blank — and the far
end's own word (a processor's input status) is the witness that settles it: with it, MATCH; against
it, MISMATCH. `$(patterns:screen_n_signal)` carries the word; `screen_signal_is` gains the PARTIAL
choice; `signal_partial_any` lights amber while any contracted screen reads it; the `rig_signal_n`
keys are green MATCH, amber PARTIAL, red MISMATCH. MATCH alone is a pass — a key built on
`screen_signal_is` MATCH goes dark on PARTIAL, which is the point. The desk's Verify stage of the
commissioning flow reads amber with the property named; the Eye's screen node and its link to the
display read amber.

**The take ticket, still 3.11.0.** `$(patterns:take_landing)` is the ticket a TAKE under a video sting
froze at the press — "→ 1 · Left, 2 · Right when 'Whoosh' ends" — while the clip runs, empty
otherwise; `take_landing_pending` lights the sting's brown while one waits. What lands is what the
press promised, less only a screen locked since or gone from the rig, never more (ADR-015). A 3.10.0
deck reads PARTIAL as a word it does not colour and ignores the row.

## 18. Round 73 additions

**The Library on the deck, version 3.12.0.** A `library` action puts a Library tile — a factory
pattern, one of the show's images, videos or audio files, a saved web page, a preset, a brand kit —
on a preview, exactly what a click on the desk's Library page does: on the desk's editing target
(the tile selected on the wall, or the programme) with `LIBRARY <name>`, on the programme with `PVW
LIBRARY <name>`, on a screen by number with `SCREEN n PVW LIBRARY <name>`. `screen_stage` and
`pvw` gain the LIBRARY choice for the same words. The tile is named as the Library page lists it,
case-blind; a name the library lacks is refused with the words and nothing moves. Staged like every
PVW verb: EDIT SAFE opens by itself and the audience sees nothing until CUT or TAKE — a brand kit
applies its colours to the show and stages no picture.

`$(patterns:editing_target)`, `$(patterns:editing_kind)`, `$(patterns:editing_editor)` and
`$(patterns:editing_library)` read STATE's `editing` row — what the desk's editors are on ("Right",
"Fractal", "Fractals", "Mandelbrot") — so a key can label itself with the page a picture is edited
on; `library_selected` lights amber while a tile sits on the editing target (any, or a named one).
The Eye's desk node carries the same line. A 3.11.0 deck ignores the row and the choice.

**Timed lower thirds, still 3.12.0.** A new design leaves by itself five seconds after it has
arrived; `lower_third_for` puts a design on for this run's hold (`LT n FOR 8`; 0 or STAY keeps
it until hidden) and `lower_third_hold` sets the design's own hold, saved with the show (`LT n
HOLD 8`, `LT n HOLD STAY`). `$(patterns:lower_third_timed)` reads TIMED while the design on
screen will leave by itself and `$(patterns:lower_third_leaves_in)` counts the seconds down to a
tenth (empty when it stays); `lower_third_timed` lights amber for the same. The desk's chips
read "ON AIR · 3 s" and the Eye's desk node says when it goes.

**MIDI learn on the deck, version 3.13.0.** A key can arm the desk's MIDI learn for a wire line
(`midi_learn` — `MIDI LEARN LOOK Walk-in`; the next control moved on any open surface is bound
to the line, saved with the show), cancel it (`midi_learn_off`) or forget every control bound to
a line (`midi_forget`). `$(patterns:midi_learning)` reads the line a learn waits for,
`$(patterns:midi_bindings)` how many controls are bound, `$(patterns:midi_surfaces)` the
surfaces in the show with the open ones marked, and `$(patterns:midi_words)` the Eye's own line
("12 controls bound on APC40"); the `midi_learning` feedback lights amber while a learn waits —
for any line, or one carrying a word. The desk's right-click menus carry the same lines in their
MIDI group (`MENU …` answers them with scope `learn`), so a deck page can offer exactly what the
desk offers. A 3.12.0 deck ignores the row.

## 19. Round 74 additions

**Groups are kinds and the tile FOCUSED means, module 3.16.0 (round 81).** The canvas key sends
`CANVAS <letter> ON / OFF` (a desk before round 81 read `GROUP <letter>` for it and answers ERR to CANVAS —
update the desk with the module; they ship from one tree); a fade or take to GROUPS means every screen of
the ticked tiles' groups (main, confidence, info), a joined canvas being a canvas, not a group; a scoped
take lands on its screens alone, as their own pictures. Two variables beside the take plan's:
`take_focused` (the tile FOCUSED means, by its label; empty for the PGM tile, which is every armed screen)
and `take_groups` (the ticked tiles' groups, what TICKED GROUPS takes to), read from STATE's
`take.focusedLabel` and `take.groups`; `take_scope` can read *the main screens* and its kin; the
`screen_ticked` feedback's words say TICKED GROUPS reads the tick. `CompanionModuleContractTests` holds
the module's number to the desk's.

**The master rate on the deck, module 3.15.0 (round 80).** Two variables beside the machine's: `master_fps` is
the master rate in force — the setting, or the slowest display the show follows (a 50 Hz TV under a 60 fps show
runs the show at 50); 0 when unlimited — and `master_rate` the words the desk uses (*50 fps — following Lobby
(50 Hz); set 60*, *60 fps — Lobby refreshes at 50 Hz and is not followed* with the follow off, *every display's
own refresh*). They read STATE's `masterFpsEffective` and `masterRate`; the Screens page's FOLLOW THE DISPLAYS
switch is where the follow is turned.

**The desk's descriptor version, module 3.15.0 (round 80).** Every NAV and MENU reply carries `protocol`
(round 75.4); the module reads it into `desk_protocol`, and a desk that speaks a newer descriptor than the
module knows (1) shows a warning on the connection — *Desk protocol 2, this module knows 1 — update the
module* — while the keys keep working on what they understand. A desk on the same or an older version
raises nothing; the variable is the fact. `CompanionModuleContractTests` holds the module's number to the
desk's.

**The Navigator, version 3.14.0.** One page of keys that reads the desk itself. `nav_slot` (1–24)
is the grid: the Navigator lays a level on it — the rails (`NAV`), a rail's pages, a page's own
menu (`MENU PAGE Looks`: its looks, cues, designs, people, kinds, presets, media, screens,
overlays, tracks, games and its build verbs), a thing's right-click menu exactly as the desk shows
it (`MENU LOOK Walk-in`), a drawer's choices — and a press descends when the entry opens something
and sends the entry's line when it is one. `nav_home`, `nav_back`, `nav_prev` and `nav_next` are
the fixed keys; `nav_mode` (RUN: a thing's key fires its line; MENU: it opens the thing's menu),
`nav_follow` (the deck's page turns the desk's — `NAV <page>` — and the desk's page turns the
deck's, from STATE's `nav` row), `nav_text` (the words a build verb takes: `LOOK SAVE *` sends
`LOOK SAVE <text>`), `nav_rail` (straight to a rail), `nav_page` and `nav_menu` (straight to a
page's menu or a thing's), `nav_refresh`. `nav_desk` turns the desk itself — HOME, BACK, SETTINGS
TOGGLE / ON / OFF (`NAV HOME`, `NAV BACK`, `NAV SETTINGS …`) — and `nav_desk_page` goes to a page
with an item (`NAV Cues 03.020`, which opens the cue's settings column).

Every line the module sends is matched to its reply in order (a 5 s clock on each ask), so a
refusal lands on the key that asked: `$(patterns:nav_reply)` reads the last reply,
`$(patterns:nav_title)` the breadcrumb the desk answered (`PLAN › Looks › Walk-in`),
`$(patterns:nav_level)`, `nav_rail`, `nav_page`, `nav_menu`, `nav_where`, `nav_range` and
`nav_count` (the page of a level longer than the grid), `nav_mode`, `nav_follow`, `nav_text` and
`nav_pages`; per slot `$(patterns:nav_slot_n)` (the words), `nav_slot_n_wire` (the line),
`nav_slot_n_detail` and `nav_slot_n_group`. The feedbacks are the desk's own promises:
`nav_slot_on` (the entry's tick), `nav_slot_tone_is` (its tone — amber a preview, red live, blue
the stack, steel a go-to, orange a warning, sky a drawer, a rail's own hue on the rails and pages
levels), `nav_slot_drawer`, `nav_slot_disabled` (dimmed, the reason in its detail),
`nav_slot_empty`; `nav_level_is`, `nav_mode_run`, `nav_follow_on`, `nav_rail_is`, `nav_page_is`,
`nav_settings_open`, `nav_recording`. The desk's whereabouts are variables too —
`$(patterns:desk_page)`, `desk_rail`, `desk_settings`, `desk_back`, `desk_selection`,
`desk_where`, `desk_decks` — from STATE's `nav` row, and the deck tells the desk where it is
(`NAV DECK PLAN › Looks`), so the Remote page and the Eye read it.
Module 3.23.0 (round 98, Show Bus 1.3 §13.16.5): `desk_decks` names the decks alone — STATE's `decks` rows at `level` 0 —
so an app linked to the desk by `LINK` (a Stagewatch with an app key) is never a deck on a button, and `desk_app_links` names
each app link with its mark, what proved it (`key` or `token`) and its scope. Closing a link and revoking its key are the
operator's on the desk's Nodes page (APP LINKS, its buttons and right-click menu): the module sends neither.

**The recorder.** Press RECORD in Companion's action recorder: the module sends `RECORD ON`, and
every action the operator does on the desk itself comes back as `ACTION <line>` — the wire line
that reproduces it, in the operator's words (`LOOK Walk-in`, `CUE GO`, `SCREEN 2 PVW PATTERN
Grid`) — recorded as a `raw` action on the button; stop, and the button does it. A cue's own
steps, the schedule, the playlist, a sting and the recovery are not fed, nor are the deck's own
presses. `$(patterns:last_action)` reads the last line; the `raw` action's LEARN takes the desk's
next action as the key's line (30 s). Round 75: the desk accepts `RECORD ON` from a paired connection
only — the module presents the show's token on connect, so a deck given the token records as before, and
one without reads `not paired` in `$(patterns:last_error)`; an admin verb (`UPDATE APPLY`, `RESTART`) is
never fed, since the passcode rides it.

**Presets.** A Navigator section (HOME, BACK, PREV, NEXT, RUN / MENU, FOLLOW, SETTINGS, the
title, the deck's where, the 24 slots with their tone feedbacks), *Navigator — rails* (a key per
rail) and *Navigator — pages* (a key per page) from the desk's own table, coloured by the rail's
hue, and an Encoders section: `audio_level_knob` and `music_level_knob` for a Stream Deck+ —
`rotate_left` / `rotate_right` step the level the desk reported (`audio_level_step`,
`music_level_step`; absolute, clamped, nothing while disconnected) and a press is STOP ALL. Tick
**Navigator** in the connection's preset groups. A 3.13.0 deck ignores the rows.

## Round 108 — another release in a title's place, from a key (module 3.28.0)

- **Action *Lower third SWAP*** (`lower_third_swap`): `LT SWAP <title> WITH <release>`. The titles that came in a package and the releases there are of them are offered from STATE, and built again when they change; a name can be typed in either. It is the desk's own press: cues, looks and keys that name the title bring that release from then on, and nothing on a screen moves.
- **Refused by the desk** while either title is on air or in the preview, while a clip is on, and where nothing would change; the reason is in `$(patterns:last_error)`, as for every key.
- **`$(patterns:lt_1_release)` to `lt_8_release`:** which release a title is, empty for one that was drawn on the desk.
- **Feedbacks:** `lower_third_release_is` lights a key while the title is at that release, and `lower_third_swap_ready` while another one can go in its place, so not while it is up.
- **On an older desk** the choices are empty, and a line that is typed is taken for a title of that name and refused.
- `lines.txt` has the four lines of the action.

## Round 105 — a person's key stays theirs (module 3.27.0)

- **A key of *People — this show* sends the person** (3.27.0): `PERSON` and the `word` at the end of their row in STATE's `people`, which is the name while one person has it and else the desk's own id. It sent the place, so a row put in above in the
  speaker sheet made the key *Kim Lee* show somebody else. Of two people of one name each has a key of their own, with the role under the name; both light while either is on, for the light goes by the name. A key whose person is gone is refused by the desk, with the reason. Where an import gives such an id to somebody of another name, the import names both on the desk's page: that key shows the other one from then on.
- **Drag the key again if it came from an older module:** a key on a page is a copy, and an old one still sends `PERSON <n>`.
- **`lower_third_person`, the *person_n* bank keys and `/people/n` stay places:** whoever stands there. The desk's import says from which place on that is somebody else.
- **No action, variable, feedback or wire line is new:** `lines.txt` is unchanged.

## Round 105 — where the lower third on screen sits, on a key (module 3.26.0)

- **`$(patterns:lower_third_note)`** (3.26.0) is STATE's `lowerThirdNote`: the desk's sentence when the design on screen has no layout for the shape of an output that is on, or runs past its side
  there — *'Clean' has no tall layout: on 2 · Lobby (1080x1920) it draws the main one, which runs 733 px past the side.* — and empty when neither, or when none is on. It is read from what the
  audience sees, never from an edit under EDIT SAFE. The keys that fire a lower third are as they were: their reply says how far a title runs past a side, and still says Done.
- **A design's row in `lowerThirds` may end with `layouts`** (`square`, `tall`), left out when it has none. The module reads the row's number and name alone.
- **No action, feedback or wire line is new:** `lines.txt` is unchanged. A layout is made at the desk, because where a box sits is judged by eye, and an export has no verb, because a remote hand would
  write files on the show machine.

## Round 101 — a speaker message that never left reads `not-sent` (module 3.25.0, unchanged)

- **`$(patterns:stage_speaker_ack)` and the `stage_speaker_ack_is` feedback** read the same words; what moved is when the desk
  says them (101.2): `not-sent` whenever no byte of the message's request left the desk — the link dropped while it waited its
  turn, no connection could be made, or none within the call's 4 s — and `unconfirmed` only once the request was written and no
  answer came. A key lit on `unconfirmed` no longer lights for a message that never left; one lit on `not-sent` now does.
- No action, variable, feedback or wire line is new: `lines.txt` is unchanged and the version stays 3.25.0.
- **What the module does not read of round 101** (said by round 101's papers): the approval desk's words about this desk's
  context, which the Nodes card's line draws beside the key's standing (101.3, 101.6) — STATE carries no such field, and
  `$(patterns:stagewatch_key)` already reads the standing.

## Round 100 — a link the desk has closed is no open link on a key (module 3.25.0)

- **`told` on STATE's `decks` rows** (100.5). An app link this desk has told its last word — its operator's CLOSE, a revoke, a
  new token, a line the wire does not read — appends `told` true at the row's end while its connection has not yet ended; the
  row's words say *closing*. `told` stays true on the grey row of a link told before it ended, so a reader takes `ended` first.
- **`$(patterns:desk_app_links)` names open links only** (3.25.0, a minor version: the variable's reading changes): a row with
  `ended` or `told` is left out, as the desk's Run strip and Super Check leave it out. `$(patterns:eye_links_worst)` reads grey
  for a closing link, which the Eye draws grey and counts in no light, and its description and the `eye_links` feedback's grey
  choice say *not up yet, closing or ended*.
- No action, feedback or wire line is new: `lines.txt` is unchanged. `CONTEXT POST` (100.1) is another app's verb; the module
  sends none. The version moves to 3.25.0 in every file that carries it.
- **What the module does not read of round 100** (said by round 100's papers): STATE's `bus.apps[].posted`, `bus.posted` and
  `bus.postRefused` (100.1) reach no variable — a posted context is a told source on its app's card, and the deck's `eye_network`
  already says the network in one line; a device row's `unconfirmed` (100.6) reaches no variable or feedback either, so a line ended
  amber at a reconnect shows nothing on a deck while `devices_failing` rightly stays false (`docs/OPEN.md` L132).

## Round 99 — the God's Eye's show network on a key (module 3.24.0)

- **The show network in one line and one light** (3.24.0, a minor version: two variables, a feedback, a lens and a preset
  added; Show Bus 1.3 §13.16). STATE's `eye` row appends `apps`, `linksRed`, `linksAmber`, `network` and `linksWorst`.
  `$(patterns:eye_network)` is the Eye's one line of the show network — the apps it knows, the desk's links, the worst link
  with its card and what it says, what the bounds leave out — the same line the Super Check's *Eye network* row, STATE and the
  assistant's brief read; `$(patterns:eye_links_worst)` is the worst light among the desk's links (red, amber, green, or grey
  while every link is not up yet or has ended; empty with no link). The `eye_links` feedback lights a key by that light.
- **The NETWORK lens.** `eye_lens` carries `network` (`EYE LENS network`, a lens since round 99.4: the desk, every other app's
  card, every other Patterns node and the links between them); the Eye page gains LENS NETWORK and a NETWORK key that shows the
  line, is lit by the worst link and presses the lens. `lines.txt` gained the lens's line with 99.4; 99.5 added none.
- **What a deck still does not read.** STATE's `bus.apps[]` rows carry the light's `mark` and the held link's `link` state
  from round 99; the module reads neither (the Nodes page, the Eye and STATE say them). The Eye's marks and counted problems stay
  as L106 says; no Eye verb is new, and no key opens or folds a cluster (L107).
- The version moves to 3.24.0 in every file that carries it, once for the round.

## Round 96 — a Stagewatch window granted to the desk, and a link that proves itself (module 3.22.0)

- **A granted window on a key** (3.22.0, a minor version: two actions, a variable and two presets added; Show Bus 1.3
  §12). *Screen — a Stagewatch window granted to this desk* (`screen_window`) takes the screen, a **How** — *Stage it on
  the PVW* (the default: `SCREEN n PVW WINDOW <name>`, nothing on air until TAKE) or *Live, only once its page is ready*
  (`SCREEN n WINDOW <name>`) — and the window's name on Stagewatch. The desk takes the live line only once the window's
  page is ready there, and otherwise answers `ERR … is not ready on this desk — <why>; nothing changed. Stage it first: …`
  on the button's log; a TAKE key under a PVW that holds a window still opening is refused alike, so a deck never puts a
  page that is still loading on the air. *Stagewatch — ask its desk for a window* (`nodes_ask_window`) sends `NODES ASK
  WINDOW <name>`: the answer is *requested* — a person on Stagewatch decides, and the grant arrives on the desk's link.
  `$(patterns:stagewatch_windows)` reads STATE's `bus.stagewatch.windows` in the deck's words — each window by name, where
  the air shows it (`on air` and its screens, `in the preview — not on air`, `outputs closed`, `not shown`) and whether its
  page is ready (`ready`, or `not ready: <why>`); empty with none, or from a desk before round 96. Never an address: the
  desk publishes none. The presets (Nodes): **Stagewatch window — stage, then TAKE**, two steps on one key (screen 2's PVW,
  then its TAKE; edit the window's name), and **ASK lobby**. `test/lines.txt` gains `NODES ASK WINDOW lobby`, `SCREEN 1
  PVW WINDOW lobby` and `SCREEN 1 WINDOW lobby`; the STATE fixture carries a granted window, and the module's tests fill
  `stagewatch_windows` from it.
- **The link proves itself.** The desk's link to a Stagewatch 2.22 now proves its key with PeerLink (`LINK`) and records a
  floor; `$(patterns:stagewatch_link_flags)` no longer names `legacy` for such a link, and its light is the record's. The
  module's *lower floor* key (`STAGEWATCH FLOOR LOWER`) now has a floor to lower: it takes every floor the desk keeps for
  that Stagewatch, and the next dial asks for `LINK` again.
- **What the module does not do.** It has no variable of its own for STATE's `twin.windows` (the granted windows on air a
  takeover would show black): a deck reads that only where `$(patterns:twin_words)`, the Machine page's line, names it
  (OPEN L109). It draws no grant, and asks for none on its own: the ask is a person's press.
- The version moves to 3.22.0 in every file that carries it, once for the round.

## Round 94 — the speaker's one message, a clip held with its clock, and a clip by its key (module 3.21.0)

- **The speaker's message** (3.21.0, a minor version: variables, feedbacks and an option added). While the desk's stage
  follows a Stagewatch and its link can carry it, a deck's STAGE MESSAGE goes to that Stagewatch's speaker screen and the
  button's answer is `OK To Stagewatch Hall A's speaker: '…' — its receipt and the speaker's ACK come back here.`; the
  deck reads what came of it from STATE `stage`. `$(patterns:stage_speaker_from)` is where the speaker's message is —
  `stagewatch`, `desk` (the desk's displays only) or empty; `$(patterns:stage_speaker_ack)` its receipt's word —
  `requested`, `accepted`, `sent`, `seen`, `done`, `refused`, `unconfirmed` or `not-sent`; `$(patterns:stage_speaker_ack_by)`
  who answered, as the Stagewatch names them. The feedback *The speaker's message — its receipt is …*
  (`stage_speaker_ack_is`) lights a key on any of those words — a WRAP UP key amber while it waits, green once seen.
  `stage_pending` keeps its meaning and clears once a message sent through the Stagewatch is answered there. When the
  link cannot carry it the button's answer says why, and the message is on the desk's displays only. A desk before round
  94 sends none of the three: they read empty and the feedback lights for no word. From round 101 the desk says
  `not-sent` whenever no byte of the message's request left it and `unconfirmed` only once the request was written and no
  answer came (*Round 101* above).
- **A clip held with its clock.** The transport's PAUSE now holds a playlist item with its playlist's clock and a
  stinger's clip with its ending; STOP puts a playlist item back to its top, held, and is refused on a stinger's clip
  (`STINGER STOP` puts the show back). `$(patterns:video_pausable)` and `$(patterns:video_stoppable)` read STATE's
  `video.pausable` and `video.stoppable` (`yes` or `no`; `no` with no clip; empty from a desk that does not say), and the
  feedback *The clip on air can be paused — or stopped* (`video_can`) lights a PAUSE or a STOP key by them, so a STOP key
  goes dark under a stinger's clip before it is pressed.
- **A clip by its key.** The four video actions (*jump to the clip's last seconds*, *from the top*, *pause, play on or
  stop*, *move … to a point*) gain a **Clip key** option: empty is the clip on air, as before; a key from STATE
  `videos[]` (`vid:` and its file) sends `VIDEO <verb> … ON <key>` for that clip among the clips the programme holds — a
  layer's or a screen's own. The desk refuses a key it does not hold on air, a clip only the preview holds and the
  standby's pre-roll, each in its words. The action ids are unchanged, so saved pages keep working; `test/lines.txt`
  gains the seven `ON` lines.
- The version moves to 3.21.0 in every file that carries it, once for the round.

## Round 93 — the Stagewatch link's record and its verbs on a deck (module 3.20.0)

- **The link's own record** (3.20.0, a minor version: variables, a feedback and actions added).
  `$(patterns:stagewatch_link_state)` reads STATE's `bus.stagewatch.link.state` — off, finding, connecting, live, stale,
  down, held or refused — `$(patterns:stagewatch_link_light)` its light (red, amber, green or grey) and
  `$(patterns:stagewatch_link_flags)` its flags, comma-separated (`legacy` while the Stagewatch cannot prove itself to
  the desk, `keyless` while the desk reads its public view, `first` for a certificate pinned at first use, and the
  rest). The feedback *The Stagewatch link's own light, from its record, is …* (`stagewatch_link_light_is`) colours a
  key from the palette's `link` row, which the desk holds equal to its own (`CompanionPaletteTests`). A desk before
  round 93 sends no record: the three read empty and the feedback lights for no light, so the deck says nothing of a
  link the desk did not describe. `stagewatch_light` stays the linked app's light; a link the show needs that is down,
  held or refused is red on `stagewatch_link_light`.
- **The link's verbs on keys** (Show Bus 1.3 §13.16.6, the desk's G34): *Stagewatch link* sends `STAGEWATCH LINK
  AUTO|ON|OFF|AGAIN`, an address (`STAGEWATCH LINK 10.0.0.9:9924`) or a heard Stagewatch by its show network id
  (`STAGEWATCH LINK id:a1b2c3d4`); *Stagewatch follow* `STAGEWATCH FOLLOW ON|OFF`; *lower floor* `STAGEWATCH FLOOR
  LOWER` and *release* `STAGEWATCH RELEASE` (the desk follows no fact of a Stagewatch's, so it answers that nothing is
  held). `$(patterns:stagewatch_follow)` reads on or off and `$(patterns:stagewatch_pending)` the short fingerprint of a
  changed certificate waiting for ACCEPT. `test/lines.txt` gains the ten lines. Link again now ends every hold of the
  desk's key without dropping a live link, and is refused with the reason when nothing is held and no redial waits, so a
  key pressed again and again is never a stream of dials.
- **What the module does not do.** TRUST, ACCEPT and the Stagewatch key are a person's on the desk, beside the
  fingerprint: the module has no action for any of them, and the desk refuses their words from a deck (`ERR TRUST and
  ACCEPT are a person's choice on the desk, beside the fingerprint …`) — a departure from 13.16.6's "every surface" the
  desk's `docs/OPEN.md` L94 holds. A LINK from a deck never sends the desk's key where the deck chose: a key not yet
  bound to a Stagewatch is bound to nothing by it, and the link reads the public view until a person binds it on the
  desk.
- **App keys are not a deck's** (Round 98.3, Show Bus 1.3 §13.5). `KEY MAKE`, `KEY BIND` and `KEY REVOKE` — the keys
  another app proves `LINK` with on the wire — are the desk operator's, on its Nodes page and its key rows' right-click
  menus. The module sends none of them and `test/lines.txt` holds none; from a deck each is refused (`ERR KEY MAKE, KEY
  BIND and KEY REVOKE are this desk's operator's, on its Nodes page …`). A deck itself keeps the legacy proof
  (AUTH-PROOF) until its own round adopts `LINK`; it needs no app key.
- **What round 98 leaves to the module's own round** (the desk's `docs/OPEN.md` L55 and L122). The desk's wire port takes TLS
  as well as plain lines, told apart by the connection's first byte (Show Bus 1.3 §13.8.5); the module dials it plain, as
  before, speaking first with its HELLO, and proves the token with `AUTH-PROOF` — its TLS dial, with a pin per desk, is
  deferred to a module round of its own, and so is `LINK`. A deck is counted apart from the app links the desk accepted, which
  `desk_app_links` names; no feedback lights a button on an app link yet.
- **After the upgrade.** A desk that pinned a Stagewatch's certificate before round 93 reads that pin `first` until a
  person presses Trust on the desk; meanwhile `stagewatch_link_flags` names `first` and `keyless`, and every keyed link
  reads `legacy` and amber until both ends speak `LINK` (round 96).
- The version moves to 3.20.0 in every file that carries it; the module's legacy proof key is as round 92 read it (L89).

## Round 92 — no module change (3.19.1); the proof's key read against Show Bus 1.3

- **Nothing the deck reads moved.** Round 92 adds no verb, STATE field or action. The Stagewatch link's new words —
  which of a name's addresses refused and where it was reached — ride STATE's `bus.stagewatch.words`, which the module
  maps to no variable; `stagewatch_state`, `stagewatch_light`, `stagewatch_headline` and `stagewatch_key` read as
  before. The module's tests run with the round's papers, unchanged; one of them, the package test that imports the
  built entrypoint, leaves its unpacked copy in the temp path on every run (`docs/OPEN.md` L93).
- **The legacy proof's key, read against 1.3 §13.6.8** (the desk's copy of Show Bus 1.3 landed this round). The module
  keys `AUTH-PROOF` with the token stripped of every white space JavaScript's `\s` knows (U+00A0 and U+FEFF among them)
  and upper-cased by full mapping (`ß` → `SS`); 13.6.8 removes `-`, space, tab, CR and LF alone, upper-cases one UTF-16
  unit at a time by simple mapping, and does not prove a token that still holds a character 1.3's canonical form
  removes, saying "this token holds an invisible character — retype it". The desk compares as 13.6.8 does, so such a
  token's proof fails closed — the desk answers `ERR wrong token` and the status says the token is not the desk's, the
  wrong cause. A desk's own tokens are letters, digits and dashes, so only a token typed with an odd character meets it.
  The module keeps its rule this round; the patch that keys by 13.6.8 and says its words is the desk's `docs/OPEN.md`
  L89.

## Round 91 — what Stagewatch made of the desk's key, and the module pairs before it reads (modules 3.19.0 and 3.19.1)

- **What the linked Stagewatch made of the desk's key** (3.19.0, a minor version: a variable added).
  `$(patterns:stagewatch_key)` reads STATE's `bus.stagewatch.key`: `key` or `operator` (the desk's key speaks for this
  desk), `none` (Stagewatch takes the key and lets it speak for no node of the desk's — the desk's context and its
  proposals wait there while the timer still follows — or the link carries no key), `refused` (the desk holds every
  keyed call and the redial for the hold Stagewatch names, at least 60 s, while the timer follows the public frame), or
  empty while Stagewatch has said neither (a Stagewatch older than 2.18 sends no verdict; the desk then judges the key by
  its HTTP answers and says so in amber). While the link is live and its show not stuck, a refused key or one not
  accepted turns `stagewatch_light` amber and leads `stagewatch_headline` ("KEY REFUSED — …", "key not accepted for
  this desk — …"). A desk before round 91 has no such field, and the variable reads empty.
- **The desk shows its state only to a paired connection** (the desk's ADR-016, the maintainer's scope A). A desk with a
  token says `NONCE <hex>` as a connection's first line, once the connection has spoken (round 98: the desk says nothing
  before a connection's first byte, and the module speaks first with its HELLO), and no `STATE` — no greeting, no push, no `ACTION` feed — until
  its proof is answered `OK paired`; the greeting `STATE` is the line after that answer. Before pairing it answers the
  handshake and five reads only — `NAV`, `MENU`, `CUE LIST`, the arcade's and the room's status, `ASSISTANT` — and
  `STATUS`, `EYE`, `CONTEXT` and every other read answer `ERR not paired — this desk shows its state only to a paired
  connection …`. An open desk, and a deck on the desk's own machine while the desk trusts it, are greeted with `STATE`
  first as before.
- **The pairing order.** With the **Pairing token** field filled the module says `HELLO`, waits for the `NONCE` (asking
  for one after the wait, as 3.18.1 does) and asks the proof: `AUTH-PROOF` is sent as a question, so its answer is read.
  `NAV` — the Navigator's rails and pages — and `RECORD ON` (a recorder open across a reconnect) go once that answer is
  `OK paired` or `OK open`; a desk that offers no proof (another machine's, before round 87), a nonce that is not 32
  hex, or a proof whose answer never comes settles it too, without the pairing. A desk that greets with `STATE` before
  any `NONCE` (an open desk, a desk on this machine that trusts it, or one before round 91) has nothing to keep from the
  connection, so `NAV` goes at that greeting and the Navigator fills at once; the recorder still waits for the proof's
  `OK`. With the field empty nothing waits: `NAV` goes at once, since the desk leaves it open.
- **The words.** A desk that says `NONCE` to a connection with no token: the status reads *Pairing token needed — this
  desk asks for its pairing token and shows its state only to a paired connection: type it into this connection
  (Remote page, TRUST, on the desk)* — not the wrong-token words. A refusal as unpaired on a connection with a token
  that was never paired — a press that went before the proof's answer, a desk that offered no proof — is said in the
  log and `$(patterns:last_error)` and leaves the status as the pairing set it. Only on a connection the desk paired is
  it a token the desk no longer takes: *The desk did not take this connection's token — NEW TOKEN on the desk? Type its
  token again*.
- **NEW TOKEN on the desk.** The desk tells every connection that had paired `ERR not paired — the desk's pairing token
  changed …` and closes it. The module says the words above, its keys go dark as on any disconnect (no key stays lit
  from a `STATE` the desk no longer sends), and it reconnects: the old token's proof answers `ERR wrong token`, so the
  status reads *The pairing token is not this desk's* until the new one is typed.
- The version moves to 3.19.1 in every file that carries it. A 3.19.0 deck given the token keeps working on a round-91
  desk (it proves on `NONCE` and reads the greeting after `OK paired`, and `NAV` stays open); one with the field empty
  lights nothing from STATE until the token is typed, and says so only when a press is refused.
- **What the module does not read.** STATE's `bus.stagewatch.held` (the link held off a Stagewatch whose id two machines
  say), `bus.apps[].conflict` and `bus.dropped` (round 91's hello table) have no variable: while the link is held with
  nothing live, `stagewatch_light` is amber and `stagewatch_headline` says the conflict, so a key mapped to those sees
  it. No action was added in either version — the round adds no verb an operator presses.

## Round 89 — the token never in clear, and a stuck Stagewatch (module 3.18.1)

- **Plain `AUTH` only to this machine.** The module sends `AUTH <token>` only to a desk on its own machine, judged by
  the address the socket reached (127.0.0.0/8, `::1`, `::ffff:127.x`; the configured host only when it is an IP
  literal). With no `NONCE` by the wait's end it asks the desk for one (`NONCE`): any `OK` means the desk speaks NONCE —
  a nonce of 32 lowercase hex in it is proved with `AUTH-PROOF`, anything else is not, and plain `AUTH` never follows.
  Only an `ERR` (a desk before round 87) leaves plain `AUTH`, and only to loopback; a desk on another machine keeps the
  token from the module, and the connection says *The desk asks for no proof — update Patterns; the token stays here*.
  That `ERR` is the ask's answer, not a fault: it sets no `last_error`. `AUTH-PROOF` answers only a nonce of 32
  lowercase hex, and a connection that heard a `NONCE` never sends plain `AUTH`.
- **A stuck Stagewatch**: `$(patterns:stagewatch_stuck)` (yes / no) and a boolean feedback, read from STATE's
  `bus.stagewatch.stuck` — the linked Stagewatch says its show is stuck, and the desk shows no time from it. The other
  Stagewatch variables read as before; `stagewatch_light` is no better than amber and `stagewatch_headline` says the
  stall while it lasts.
- **A private page on the deck**: `$(patterns:web_page)` names a held page by its host and what the desk can do with it
  ("10.0.0.5 (private address, kept)"), never its pass.
- **What the module does not read**: the Stagewatch link's `carrier` and STATE's `control` row (a token seen in clear)
  are the desk's; 3.18.1 adds no variable for them, and the desk's Super Check and Nodes page say them.
- The version moves to 3.18.1 in every file that carries it. A 3.18.0 deck keeps working on a desk that says `NONCE`;
  it lacks `stagewatch_stuck`, and to a desk on another machine that gives no nonce it still sends plain `AUTH`.

## Round 87 — pairing by proof, and the show network (module 3.18.0)

- **The token never crosses the network.** A desk with a pairing token says `NONCE <hex>` right after its greeting (round 98: once the connection has
  spoken — the module's HELLO comes first);
  with the **Pairing token** field filled the module answers `AUTH-PROOF <hex>` — HMAC-SHA256 with the token (no
  dashes or spaces, upper case) as the key over the nonce and this connection's label (the HELLO name) — and the desk
  answers `OK paired`. A desk before round 87 says no nonce: plain `AUTH <token>` follows after a second and a half,
  as before. A round 87 desk takes plain `AUTH` from its own machine only, so a deck on another machine needs 3.18.0.
- **The show network as variables**: `$(patterns:showbus_heard)` (other show apps heard on UDP 9928),
  `$(patterns:stagewatch_state)` (off, live, stale, gone), `$(patterns:stagewatch_name)`,
  `$(patterns:stagewatch_headline)` (the linked Stagewatch's own headline), `$(patterns:stagewatch_light)` and
  `$(patterns:stage_follows)` (the Stagewatch the stage timer follows, or empty).

## Round 86 — the clip's transport (module 3.17.0)

- **Video — pause, play on or stop the clip on air** (`video_transport`): `VIDEO PAUSE`, `VIDEO PLAY`, `VIDEO STOP`.
  STOP is the clip's (back to its top, held) — never the outputs; bare `STOP` on the wire is still OUTPUTS OFF.
- **Video — move the clip on air to a point** (`video_seek`): from the top (`83`, `1:23`) → `VIDEO SEEK 1:23`, or
  from the end (seconds before it) → `VIDEO SEEK END 5`. Anything that is not a number or a clock time is not sent.
- Presets under **Presenter**: *VT ⏸ PAUSE* and *VT ▶ PLAY* beside *LAST 10 s* and *⟲ TOP*.
- The key that reads the clip (`$(patterns:video_chip)`) says *VT PAUSED 2:28* while it is paused.

