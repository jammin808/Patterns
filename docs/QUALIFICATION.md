# The qualification record

Nothing here is a claim until the row has been filled in on a real rig. This is the record the
round-63.5 review asked for (P0.2), written so a rig day can fill it without the papers open:
each matrix says what to set up, what to read — the STATE keys (`STATUS` on the wire, or the
Remote page's STATE), the Machine page's rows, `patterns.metrics.csv`'s columns — and what
passes. `docs/SOAK.md` has the seven steps and the four-hour soak's script; this is the record
of what they read. A release is qualified when every matrix has a row with a pass and the
build's manifest hash; a fail is a finding with the reading beside it, never a retry without one.

The header of every row: the date, the machine (CPU, GPU, RAM, the displays and their refresh),
the build (`round-<n>` and the commit from `Patterns-<tag>-manifest.json`), the manifest's libVLC
hash, and who ran it. `Patterns.exe --verify-runtime --report runtime.txt` first — its lines go
in the record before anything is switched on.

## 1. Companion 5 imports the module

**Set up.** Companion 5.0.5 or later on a machine on the desk's network; the desk's wire on
(Remote page: TCP and HTTP ports); the module's tgz from the release
(`jammin808-patterns-<version>.tgz`).

**Do.** Remove any `jammin808-patterns` already installed; import the tgz; add the connection
with the desk's address and port; open a page with `go`, `take`, `screen_take`, `pvw` and the
`machine_memory_pressure` feedback.

**Read.** The Remote page's decks line — *FOH deck (module <version>, …)*; STATE's `decks` row
(the name, the module version, the address); `machine_memory_pressure` reads *none* on an idle
desk; a `go` on a key moves the running order and its receipt lands on the key.

**Pass.** The import needs no second attempt; the decks line names the module's version; every
action on the page answers within a second and the feedbacks follow within two.

| date | machine | build / manifest hash | Companion | result | notes |
|------|---------|-----------------------|-----------|--------|-------|
|      |         |                       |           |        |       |

## 2. IMAG on a capture card, the profile off and on

**Set up.** A camera into a capture card (a Cam Link 4K or an HDMI card); a screen the room
sees beside the speaker; the card as a source on that screen; a clap at the lens.

**Do.** Record with Low latency off, then on (Inputs → the device → Low latency). Tick the box
while the camera is on air and watch the room: the reopen is staged, the picture never blanks.

**Read.** The glance line's *live* number (the app's share, decoder to frame); SYNC CHECK's
whole-chain figure; STATE `inputs.pending` while the reopen is staged; the super-check's *Live
input* row; frames dropped on a hitch (`drops` per sink on the glance line).

**Pass.** The whole chain falls by about the decoder's 80 ms confidence buffer with the profile
on while *live* barely moves; the *Live input* row is green (to 40 ms) or amber (to 80), never
red; no blank frame in the room on the staged reopen.

| date | machine | build / manifest hash | card | live off / on (ms) | chain off / on (ms) | result | notes |
|------|---------|-----------------------|------|--------------------|---------------------|--------|-------|
|      |         |                       |      |                    |                     |        |       |

Round 102 note: use round 102 or later (a reused buffer could draw an older picture before it), with Direct output ticked for the screen.
For the whole chain, film the stage and the screen in one shot on a phone at 240 frames a second and count the frames between a clap and its
picture, five times: a frame is 4.2 ms. PLAYER-RESEARCH §9 expects about 75 to 115 ms with both ticks and 175 to 215 without.

## 3. The thirty-minute soak

**Set up.** A capture card on air, a clip in the preview, three looks; the CSV on (Machine →
Metrics).

**Do.** Recall a look every minute for thirty minutes; a TAKE and a CUT each five minutes;
EDIT SAFE opened and closed each ten.

**Read.** CSV: `retiringMB`, `poolStarved`, `fenceOldestMs`, `renderP95`; STATE `memory`:
`hungFrames`, `quarantinedMB`, `fenceFaults`, `pressure`; STATE `census` at the end.

**Pass.** `retiringMB` returns to its floor between edits; `poolStarved` 0; `hungFrames` 0 and
`quarantinedMB` 0 throughout (a number there is a finding, named in `fenceFaults`);
`fenceOldestMs` under a second; the pressure rung never leaves *none* on a Standard machine
with one source; `census.openFrames` 0 and `census.hungFrames` 0 at the end.

| date | machine | build / manifest hash | retiringMB floor / peak | poolStarved | hungFrames | quarantinedMB | pressure rungs | result | notes |
|------|---------|-----------------------|-------------------------|-------------|------------|---------------|----------------|--------|-------|
|      |         |                       |                         |             |            |               |                |        |       |

## 4. The sixty-minute soak

**Set up.** As 3, with the web page as a second source and a deck on a third screen.

**Do.** As 3, for sixty minutes; the deck's pages turned each minute; the web page's VT armed
and taken once.

**Read.** As 3, plus `census.pictures`, `census.ledgerOwners` and the memory line's *media*
figure at the start and the end.

**Pass.** As 3; *media* flat within a picture budget's worth; `census.pictures` no higher at
the end than after the first ten minutes; the web VT reads *PLAYING (observed)* after the take.

| date | machine | build / manifest hash | media start / end (MB) | pictures 10 min / end | hungFrames | quarantinedMB | result | notes |
|------|---------|-----------------------|------------------------|-----------------------|------------|---------------|--------|-------|
|      |         |                       |                        |                       |            |               |        |       |

## 5. The mixed-refresh desk

**Set up.** Two outputs on one desk: a 50 Hz display and a 60 Hz display (or 59.94); the target
frame rate at 60; a clip with motion on both.

**Do.** Outputs on; change the 60 Hz display's refresh to 50 in the OS while the outputs are
live, then back; change the target frame rate to 50 and back.

**Read.** Each output's tech info chip (the sink, its pixels, the rate presented at, the
display's refresh, *render clock … Hz*); STATE `machine.renderClockHz` and
`machine.clockLimited`; the super-check's *Render clock* row; the glance line's drops per
sink before and after each change; `pacing.epochs` per sink on STATE's `outputs` rows.

**Pass.** The 50 Hz output presents at 50 in the 50 family, the 60 Hz output at 60; no drop is
counted on the frame of a change (a new epoch starts, the drops before it stay); *LIMITED BY
RENDER CLOCK* appears only when the render clock reads below what a display wants and is then a
finding about the machine, recorded; the *Render clock* row is green otherwise.

**Round 80, the follow.** With FOLLOW THE DISPLAYS on (the Screens page, the default) and the target at
60, the show runs at 50 on both outputs while the 50 Hz display is enabled: the super-check's *Master
rate* row reads *50 fps — following <label> (50 Hz); set 60* in green, STATE `masterFpsEffective` is 50
and `masterRate` the same words, the log carries *Master rate 50 fps — following …* once, the 60 Hz
output's chip says 50 of 60. Switch the follow off: the row goes amber naming the display, the outputs
read 60, the 50 Hz output drops as before. Disable the 50 Hz screen: the row goes back to *60 fps*. Record
the row's words in *notes*.

| date | machine | displays (Hz) | build / manifest hash | presented at | epochs | drops on change | clockLimited | result | notes |
|------|---------|---------------|-----------------------|--------------|--------|-----------------|--------------|--------|-------|
|      |         |               |                       |              |        |                 |              |        |       |

## 6. The four-hour soak

**Set up and do.** `docs/SOAK.md`'s seven steps, unchanged, for four hours; a Companion page
driving one GO a minute for the last hour.

**Read.** The CSV's columns at the end (`retiringMB`, `poolStarved`, `fenceOldestMs`,
`renderP95`, `switchP95`, `goP95`); STATE `memory` (`hungFrames`, `quarantinedMB`,
`fenceFaults`, `pressure`, the media figure); `census` after the outputs close; every ladder
transition in `patterns.log` with the reading that caused it. Round 69: STATE `machine.gpuCache`
(`hasContext` true on the rig, `usedMB` against `limitMB`, `purges`) and `machine.gc` (`gen2`,
`lohMB`, `lastPauseMs`) read every hour, and `memory.residency.letGo` at the end.

**Pass.** `retiringMB` flat, `poolStarved` 0, `hungFrames` 0, `quarantinedMB` 0, `fenceFaults`
empty, *media* flat, `renderP95` within the budget the Machine page shows for the target rate,
the census back at the baseline read after the first output opened (desks 1, nodes 0,
openFrames 0, retiredFrames 0) once the outputs close, and no more than one pressure
transition per dwell if any. Round 69: `gpuCache.usedMB` never above `limitMB`, `gpuCache.purges`
0 unless the rung left *none* (a purge on a quiet stage is a finding), `gc.lastPauseMs` under a
frame at the target rate while the outputs are live, `gc.lohMB` no higher after the outputs close
than after they first opened, and `residency.letGo` climbing only while the stage was still.

| date | machine | build / manifest hash | retiringMB | poolStarved | hungFrames | quarantinedMB | renderP95 | GPU cache used / limit · purges | LOH at open / close · worst pause | census at close | result | notes |
|------|---------|-----------------------|------------|-------------|------------|---------------|-----------|---------------------------------|-----------------------------------|-----------------|--------|-------|
|      |         |                       |            |             |            |               |           |                                 |                                   |                 |        |       |

## 7. The signal, the EDID and the far end on a real link

**Set up.** A screen on a real display or a processor input — an LED processor (Brompton,
Novastar), a projector on PJLink class 2, or a monitor on HDMI or DisplayPort — with the contract
the design asks for typed on the Screens page (`SCREEN n SIGNAL 3840x2160 50 RGB 8 SDR 709 HDMI`)
and the output opened on it.

**Do.** Read the technical view (DESIGN, ADVERTISED, REQUESTED, OBSERVED, RESULT). Load the
planned EDID (EXPORT EDID, or `GET /api/screens/<n>/edid.bin`) into the processor input or the
port's EDID emulator and reopen the output. For a processor with an input-status API, fill the
device card's *Input carries*, *Ask* and *Reads* and watch RECEIVED; for one without, read its
panel and type `SCREEN n RECEIVED <words>`. Then change one thing on purpose — the display's rate
to 60 on a 50 contract — and read the verdict.

**Read.** `SCREEN n SIGNAL` (the JSON: `design`, `advertised`, `observed`, `received`,
`result`, the `edid` object's `sha256` and `problems`); STATE's screen rows (`signal`); Super
Check's SIGNAL rows; the journal's verdict lines; `patterns-signal-report.txt` from
`Patterns.exe --signal-report` for the raw paths and EDIDs.

**Pass.** OBSERVED names the raster, the rate as an exact rational, the encoding and the depth
for every active path on the real GPU (not *not available from this Windows path*); the EDID
parses with no problems and its identity matches the display's label; after the planned EDID is
loaded the *Planned EDID* line reads green and OBSERVED is the contract; RECEIVED agrees with
the contract on the processor; the deliberate rate change turns the verdict to MISMATCH within
two seconds with the rate line amber, and back to MATCH when undone, with exactly two journal
lines.

| date | machine / GPU / driver | build / manifest hash | display or processor | connector | observed (raster · rate · enc · bits) | EDID id · problems | planned EDID presented | received | verdict on the rate change | result | notes |
|------|------------------------|-----------------------|----------------------|-----------|---------------------------------------|--------------------|------------------------|----------|----------------------------|--------|-------|
|      |                        |                       |                      |           |                                       |                    |                        |          |                            |        |       |

## 8. The known-good rig and the commissioning flow

**Set up.** The show machine as it will run the show: its displays, its processor, its audio
output, the desk's bindings and the contracts typed. The Machine page open (Admin → Machine).

**Do.** Walk the Technician's *Commission the rig* walkthrough from DISCOVER to KNOWN GOOD,
reading the COMMISSIONING block's next step at each stage; TEST ROUTE a screen and clear it;
SAVE KNOWN GOOD with a note. Then change one thing on purpose — a display mode, or unplug an
audio output — and read the KNOWN GOOD RIG block, Super Check's RIG rows and the journal.

**Read.** `COMMISSION STATUS` (the seven lines, the headline, the next step, the percentage);
`RIG STATUS` (the saved rig's note and time, the drift lines); STATE's `commissioning`,
`machine.inventory` and `machine.rig`; Super Check's RIG rows; the machine's THIS COMPUTER
block against what Windows' own Settings say for the GPU driver, the displays and the audio
endpoints.

**Pass.** Every stage goes green on the rig's own evidence with no line left UNVERIFIED; TEST
ROUTE holds the flow at CONTRACT and its clearing frees it; the inventory names every GPU
(driver version and date as the vendor's control panel shows them), every display with its EDID
hash, every audio endpoint with its shared-mode format, the power plan and the scheduling
switches, and the reading never stalls the desk's tick (the Machine page's tick budget shows no
slow area); after SAVE KNOWN GOOD the RIG rows are green; the deliberate change turns the drift
line amber (a mode) or red (an output gone) within one reading and journals once; undoing it
journals once more and the rows are green again.

| date | machine | build / manifest hash | stages green | test route held CONTRACT | inventory complete (GPU · displays · audio · power) | drift on the change | result | notes |
|------|---------|-----------------------|--------------|--------------------------|-----------------------------------------------------|---------------------|--------|-------|
|      |         |                       |              |                          |                                                     |                     |        |       |

## 9. The God's Eye on a rig

**Set up.** The show machine with the rig of §7 and §8 — several displays, a processor, a deck
running Companion 3.7.0, a device the desk drives, an NDI feed or a capture card as a source, the
audio routing on — and the desk on the Eye page (EYE in the rail, above NODES).

**Do.** Read the picture cold: every display, screen, source, device and deck of the rig should
be there with the light the Screens, Interactive and Remote pages give it, and nothing else.
Then break one link at a time and watch the rail and the page: pull a display's cable (its screen
red, the display gone), set a contract Windows does not send (MISMATCH), power a driven device
down (red), connect a deck without its pairing token (amber, *connected, not paired*), stop the
source's feed (amber, *no frame yet*). Press NEXT PROBLEM through them, double-click one, RESET,
right-click a screen (its tile menu) and a device (the Eye menu, OPEN and ASK). On the deck: the
Eye page's headline key and NEXT PROBLEM; from a controller, `EYE FOCUS screen 2`.

**Read.** The rail's EYE word and hue against Super Check's overall light; `EYE` on the wire
(the counts, the problems' order); STATE's `eye` row against the deck's `$(patterns:eye_headline)`;
the Machine page's tick line for the *health* area while the picture is steady and while it
changes; the canvas's smoothness while the camera moves (no hitch on the outputs' frame budget).

**Pass.** Every thing of the rig is in the picture once, with the same light the page that owns
it shows and a link to what feeds, drives or shows it; each break turns its thing and its link the
expected colour within one tick and the headline names it; NEXT PROBLEM walks reds before ambers
and the wall before the deck; RESET restores the exact view from before the focus; the deck's
headline key follows the rail's light within a STATE push; the *health* area of the tick stays
inside its budget with the Eye's gather on it (a steady show costs no rebuild), and a camera move
never shows on the outputs' frame budget.

| date | machine | build / manifest hash | things in the picture = things on the rig | breaks seen (display · contract · device · deck · source) | NEXT PROBLEM order right | RESET exact | deck follows | health area within budget | result |
|------|---------|-----------------------|--------------------------------------------|------------------------------------------------------------|--------------------------|-------------|--------------|---------------------------|--------|
|      |         |                       |                                            |                                                            |                          |             |              |                           |        |

## 10. The take under a sting, with the wall changing under it (round 72)

**Set up.** The show machine with two or more outputs on the wall, EDIT SAFE open, a video sting in
the library (a two-second clip is enough), a deck running Companion 3.11.0 or a controller on the
wire, and STATE open on a second screen (`curl` in a loop, or the deck's `$(patterns:take_landing)`).

**Do.** Each row is one press. Set the one-shot (`TAKE NEXT STING <name>`, or right-click TAKE),
build a look in the preview, press TAKE with the scope named, and during the clip do the thing in
the row: tick another tile; click another tile (focus); ARM a tile that was not armed; LOCK a tile
the press promised; LOCK every tile the press promised; unplug a display the press promised; load
another show. Then let the clip end and read where the preview landed.

**Read.** STATE's `take.landing` while the clip runs (the sting, the scope words, the targets, when
it was pressed) and its absence after; the Eye's desk node ("Landing → …"); the journal's `Take` row
at the landing (its words name the sting and any screen held since the press with the reason);
the wall (which tiles moved, which kept their picture, OWN lights); the TAKE key's face and STATE's
`take.next` (the one-shot spent at the press that fired, kept by a press that failed).

**Pass.** The clip covers the press's targets alone; the landing changes exactly the press's targets
less any locked since the press or gone from the rig, and nothing that arrived during the clip
(a tick, a focus, an ARM, a screen) is taken; a LOCK since the press holds that screen and the
journal's words say `locked since the press`; every promised screen locked since gives
`Sting could not move the show on — previous content back.` with `Nothing lands — …` in the journal
and the pictures from before the clip back; a press whose sting cannot fire (a missing file) leaves
the one-shot on the key and says so; a sting gone from the library clears the one-shot and says so;
a show loaded during the clip (§12) never lands the old show's ticket.

| date | machine | build / manifest hash | scope pressed | change during the clip | landed exactly the press's targets | held since named | nothing arrived was taken | STATE landing row seen / gone | one-shot kept on a failed press | result |
|------|---------|-----------------------|---------------|------------------------|-------------------------------------|------------------|---------------------------|-------------------------------|----------------------------------|--------|
|      |         |                       |               |                        |                                     |                  |                           |                               |                                  |        |

## 11. The sound follows the picture the room has, not the preview (round 72)

**Set up.** Two outputs whose sound leaves by two devices (an HDMI display with speakers and a
USB interface do), each named on the Screens page (Sound out), the matrix on (AUDIO ROUTING ON),
follow on, a clip with a soundtrack on the programme, EDIT SAFE open.

**Do.** With the programme's clip audible on both outputs, give one screen its own picture in the
preview (click its tile, change the pattern) and leave it there for a minute without taking; then
TAKE; then edit that screen again in the preview and press EDIT SAFE off (discard); then load a
look that gives the other screen its own picture through a cue (the air moves without a press).

**Read.** The Audio page's ROUTING words ("Sound follows the picture on 2 screens: …") and each
output's meter; STATE's `audioRouting.followed[].what`; the tile's right-click menu ("Sound out … —
the programme / its own picture"); the Machine page's audio graph line (rebuilds) and the tick's
*audio* area.

**Pass.** During the minute of preview editing every output carries what it carried before — the
programme's sound stays on the edited screen's output, the meter does not move, the words say
"the programme", and the graph reports no lane rebuilt; at the TAKE the edited screen's output
switches to its own picture's sound within one tick, the words and STATE follow, and the graph
reports one rebuild; the discard changes nothing; the cue's look moves the other output's sound as
the take did, without any press on the Audio page. The tick's *audio* area stays inside its budget
throughout (no plan resolved on the 50 ms tick — the graph's quiet-tick counter climbs, its rebuild
counter does not).

| date | machine | build / manifest hash | outputs and devices | preview edit moved nothing (words · meter · rebuilds) | TAKE moved the sound (ticks to switch · rebuilds) | discard moved nothing | cue's look moved it | audio area within budget | result |
|------|---------|-----------------------|---------------------|--------------------------------------------------------|----------------------------------------------------|-----------------------|---------------------|--------------------------|--------|
|      |         |                       |                     |                                                        |                                                    |                       |                     |                          |        |

## 12. A display topology change under the evidence (round 72)

**Set up.** The show machine with two displays on the card, contracts set on both screens (Screens page,
SIGNAL CONTRACT), the EDIDs read (Super Check's SIGNAL block shows them), the machine's inventory taken
(the Machine page), and the outputs on.

**Do.** Pull one display's cable and plug it back; swap the two cables between the card's ports; plug a
third display in while the desk is reading the signal view (SCREEN n SIGNAL in a loop on the wire); change
one display's mode in Windows' settings. After each, read the screen's signal view and Super Check.

**Read.** The log's "Screen topology changed." line and the Machine page's display-evidence count
(`DisplayEvidence.Invalidations`) beside it; the signal view's OBSERVED and ADVERTISED blocks against what
is now plugged; the RESULT on each screen (MATCH, PARTIAL naming what nobody stated, MISMATCH, UNVERIFIED);
the inventory's display list.

**Pass.** Every topology change increments the evidence count once and the next signal view is the new
rig's — never the old cable's EDID under the new display, never a mode that was; a read that races the
plug reports the rig (the query's loop), not an empty observation; a swapped cable reads MISMATCH on the
transport line where the contract names the connector; a screen whose contract names a colour space reads
PARTIAL with `colour space never stated` and a processor's input status turns it to MATCH.

| date | machine | build / manifest hash | change made | evidence count moved once | signal view is the new rig's | raced read reported the rig | PARTIAL named the property | far end settled it | result |
|------|---------|-----------------------|-------------|---------------------------|------------------------------|-----------------------------|----------------------------|--------------------|--------|
|      |         |                       |             |                           |                              |                             |                            |                    |        |

## 13. A restart the room never sees (round 76)

**Set up.** The show machine under the watchdog (Machine → Stability, the default), two or more outputs on
with a clip playing on one screen (a VT with sound) and the music playlist playing; a phone on the wire
reading `STATE` every second; a camera on the room's screens.

**Do.** Press RESTART on the Machine page (or `RESTART <passcode>` on the wire). Then, in another run, end the
desk's process from Task Manager while a clip plays (a crash) and let the watchdog relaunch it. Then, in a
third, hang the desk (a debugger's pause on the UI thread, or a stress tool) and start a second `Patterns.exe`
on the same folder by hand.

**Read.** The camera's recording of the screens across each restart; `patterns.watchdog.log` ("asked to be
replaced", "handed its screens to the replacement", exit 84); the new desk's status line ("Restarted — the
show was put back on", the takeover's words); STATE's `continuity` row (`handingOver`, `claimDeferred`,
`pendingResumes` back to 0); the clip's clock on the Run strip against the wall clock; the playlist's track
and position; `patterns.outputs.json` naming the new desk's pid and no other.

**Pass.** The RESTART shows one picture become the next on every screen and never the desktop; the clip
carries on within a second of where it would have been (not from its first frame) and the music in the same
track; the sound stays on the same outputs; two desks may sound the clip together for under a second and no
longer; the old desk's exit is 84 and the watchdog logs no new start. The crash shows the desktop for the
relaunch's boot only, then the same show with the clip resumed where it would be by now — note the gap's
seconds. The hung desk's screens keep their picture until the second desk's own windows are up over them,
and the hung process is ended only after the grace.

| date | machine | build / manifest hash | case (RESTART / crash / hung) | desktop seen (s) | clip resumed at ≈ where it would be | music same track | sound on the same outputs | doubled sound (s) | exit 84 and no new start | result |
|------|---------|-----------------------|-------------------------------|------------------|--------------------------------------|------------------|---------------------------|-------------------|--------------------------|--------|
|      |         |                       |                               |                  |                                      |                  |                           |                   |                          |        |

## 14. A hot-plug that blacks nothing, with identical displays (round 76)

**Set up.** The desk's monitor as the primary display, two identical projectors (the same model and mode) and
one different display, all on, each showing its own picture with a clip on one.

**Do.** Pull the desk monitor's cable (Windows promotes another display to primary); plug it back. Pull one
projector; plug it back. Pull both identical projectors together; plug them back in the other order. After
each, read the Screens page, STATE's `continuity.carriedOver` and the log's "carried over" lines.

**Read.** Which outputs went black and for how long; the log's "Display re-identified", "carried over",
"SCREEN UNPLUGGED", "SCREEN BACK" lines; each screen's picture against its placement's name.

**Pass.** No output the unplugged display had nothing to do with goes black or shows a first frame again;
the promoted primary stays on with its picture; the returned display comes back on with its own picture; the
identical pair comes back with each picture on its own glass — or, if they came back swapped, the row says so
(the model matches identical displays by coinciding id first) and the operator's swap on the Screens page is
one drag.

| date | machine | build / manifest hash | change made | other outputs stayed lit | primary promotion left the output on | returned display back on | identical pair swapped? | carriedOver moved | result |
|------|---------|-----------------------|-------------|--------------------------|--------------------------------------|--------------------------|-------------------------|-------------------|--------|
|      |         |                       |             |                          |                                      |                          |                         |                   |        |

## 15. A picture's sound on its own screen's output, and the leaving fade (round 76)

**Set up.** The matrix on (Audio page, ROUTING), three screens each with a named output (a multichannel or
USB card), a clip with sound as one screen's own picture, the programme on the others; a monitor row from
that screen's sound to the desk's own output.

**Do.** Listen at each output. Take the clip's screen back to the programme with a 1 s fade, then with a cut;
take a fresh clip onto the same screen while the first still plays; add and remove the monitor row.

**Read.** Which outputs carry the clip's sound (the Audio page's input rows: their lane and source, "N inputs
playing, M fading out"); the level meters across the take; STATE's audio rows.

**Pass.** The clip is heard on its own screen's output and the monitor output only; the fade take fades the
sound over the second and the cut take fades it over 120 ms — no click, no sound left playing under the
new picture; the fresh clip's sound starts once and the old one leaves; the monitor row adds and removes its
output without moving the sound.

| date | machine | build / manifest hash | outputs carrying the clip | fade take (ms heard) | cut take (click?) | fresh clip once | monitor row add/remove | result |
|------|---------|-----------------------|---------------------------|----------------------|-------------------|-----------------|------------------------|--------|
|      |         |                       |                           |                      |                   |                 |                        |        |

## 16. The take under a sting on tiles and canvases, with a LOCK (round 76)

**Set up.** Three screens, two joined as a canvas, a sting clip of a few seconds set as the next transition;
a look different from the air on the preview.

**Do.** TAKE from the canvas's wall tile with the sting; during the clip, drag the third screen flush into the
canvas. Repeat with the wall's TAKE and, during the clip, rename a screen. Repeat and, during the clip, LOCK
one of the promised screens. Read the landing each time (the status line, the journal's TAKE row, STATE's
take row, the Eye's desk node).

**Pass.** The canvas take is held with "changed since the press — now Canvas … of 1, 2, 3"; the renamed
screen's take lands; the locked screen is left as it was with "locked since the press" and the others land;
the sting's end puts the show back on every screen and a locked screen ends locked on the show, never on a
frame of the clip.

| date | machine | build / manifest hash | case (canvas grew / renamed / locked) | landing words | journal row | Eye's words | screens after the clip | result |
|------|---------|-----------------------|---------------------------------------|---------------|-------------|-------------|------------------------|--------|
|      |         |                       |                                       |               |             |             |                        |        |

## 17. The room hears what it sees (round 77)

**Set up.** Two screens on their own outputs (the desk's monitor with a named sound output, a TV on HDMI);
a clip with an obvious soundtrack on the programme; a YouTube page as the TV's own picture; the transition
on at one second; the matrix off, then on.

**Do.** With both screens following the programme: hear the clip. TAKE the page onto the TV alone. Turn the
desk monitor's outputs off. Take the TV back to the programme. Close every output. Repeat with the matrix on
and a monitor device named with the pick on the programme.

**Pass.** With the TV on its own picture and the desk monitor off, the clip fades out over the transition
and stays silent — on every output — and the page's sound is heard from the TV; the clip comes back at once
when the TV returns to the programme; with every output closed the desk hears the clip; with a monitor
device named and the pick on the programme, the clip is in the operator's ear and nowhere else while it is
on no live output. STATE's `audio` words and the Audio page agree at each step.

| date | machine | build / manifest hash | matrix | step | what sounded where | fade heard | STATE agrees | result |
|------|---------|-----------------------|--------|------|--------------------|------------|--------------|--------|
|      |         |                       |        |      |                    |            |              |        |

## 18. The show lock and the desk's own browser (round 77)

**Set up.** A YouTube page on a live screen with sound; Spotify (or another app) playing; the lock's audio
item on with no allowed list.

**Do.** LOCK THE MACHINE. Read the audio item's words. Unlock. Lock again and kill the desk (Task Manager);
start it. Lock, RESTART with the outputs live (the handover), and watch the lock's words on the new desk;
end the show on the new desk.

**Pass.** The page's sound survives the lock and the other app is muted ("1 other app's audio muted"); the
crash's next start says "other apps' audio put back" and the app is unmuted; through the handover the machine
stays held (no SHOW LOCK OFF from the old desk, no "previous run ended with the show lock on" from the new),
and the new desk's unlock puts the other app back to how it was before the first lock.

| date | machine | build / manifest hash | page's sound under lock | other app muted / put back | crash start words | handover words (old / new) | result |
|------|---------|-----------------------|-------------------------|----------------------------|-------------------|----------------------------|--------|
|      |         |                       |                         |                            |                   |                            |        |

## 19. A refused screencast asked again (round 77)

**Set up.** A YouTube page in the Library; the Media page's status line in view; `patterns.log` tailed.

**Do.** Put the page on a live screen; read the status line every few seconds for a minute; note the log's
screencast lines (the rung that took, "started after N refusal(s)", or the refusals with their next ask).
Read the frame rate on the status line before and after the screencast takes. Take a screenshot of the page
from the Media page's preview while the video plays.

**Pass.** A refused start is asked again within the backoff and the status line moves from "screenshot poll
(the screencast was refused …; asking again)" to "… fps · screencast (after N refusals)" or to the plain
rate; the rate after the screencast takes is the page's (24–30 fps for a video), not 20; the screenshot
shows the video, not black. A page whose screencast is never accepted is a row with the log's lines.
Round 78 note: the field's log of 2026-09-18 answered the first question — every rung refused (1× … 20× over
seven minutes, always E_INVALIDARG) — so the next row should also record the WebView2 runtime version and
whether the control had a surface (shown, non-zero size) at the first ask (PLAN §96.8).
Round 102 note: the desk asked for a second screencast beside the first, which the browser refuses at every rung; since 102.2 each ask
stops the running one first. So the row now expects **no refusal at all**: the status line reads the plain rate from the page's opening and
through a click to another video. Run `Patterns.exe --verify-runtime` first and copy its `WebView2:` line (the runtime version, the frames a
second, how a second start was answered). A refusal in the log after round 102 is a new fault, not this one.

| date | machine | build / manifest hash | refusals | rung that took | fps before / after | screenshot shows video | result |
|------|---------|-----------------------|----------|----------------|--------------------|------------------------|--------|
|      |         |                       |          |                |                    |                        |        |

## 20. The wall's CUT/TAKE truth (round 78)

**Set up.** Two screens on the wall; EDIT SAFE open; the outputs OFF; the show log tailed
(`patterns.showlog.jsonl`).

**Do.** Build a picture in the preview and TAKE it on tile 2; read the status line and the journal row.
Change the preview and TAKE tile 2 again; read tile 2's PGM miniature. TAKE tile 2 a third time without
changing anything. Then OUTPUTS ON and repeat the three presses. Then click tile 2 (the editors on it),
change one property, and TAKE tile 2; then click PGM and TAKE tile 2 again.

**Pass.** With the outputs off every Done row ends "The outputs are off — nothing is on the screens until
OUTPUTS ON." and the screens show nothing. The second take lands the new preview on tile 2 (the PGM
miniature and, once the outputs are on, the TV change). The third press is refused: "2 · … already shows
this picture — nothing to take. Change the preview, or SEND a picture to this tile first." — nothing moves,
the journal row says Refused. With the editors on tile 2 its PVW shows its own picture, the edit lights
PVW on the tile, and the take lands the edit while the programme's preview is unchanged; with the editors
back on PGM the tile's PVW is the programme's preview again and the take lands it. STATE's `take.pending`
names the tile while a picture waits on it and `take.outputsLive` reads the outputs.

| date | machine | build / manifest hash | outputs-off words | second take landed the new preview | third press refused | edit on the tile pending and landed | result |
|------|---------|-----------------------|-------------------|-------------------------------------|---------------------|--------------------------------------|--------|
|      |         |                       |                   |                                     |                     |                                      |        |

## 21. The show folder's lease across a live restart (round 78)

**Set up.** The supervised desk with the outputs live on one screen; Spotify enabled and connected;
`patterns.log` tailed; STATE read on the wire (`continuity.primary`).

**Do.** Admin → RESTART (the handover). While the two desks overlap, read the replacement's STATE and its
Machine page's Spotify status. After the old desk has left, wait a poll (a second or two) and read them
again. Edit the show in the replacement, close it cleanly, start Patterns again and check the edit is there
and no recovery restore runs. Then the abandoned case: with the outputs live, kill the old desk's process
from Task Manager during the overlap.

**Pass.** During the overlap the replacement's `continuity.primary` is false, its Spotify status reads
"Break music is run by the first Patterns window.", and its log says autosave is off "until that one
leaves". Within a poll of the old desk's exit the log reads "This desk owns the show folder now …",
`continuity.primary` is true, the Spotify status is the ordinary one, and the show file's timestamp moved.
The edit survives the clean close and the next start puts nothing back from a recovery record. The killed
old desk leaves the mutex abandoned and the replacement is primary within a poll all the same.

| date | machine | build / manifest hash | primary false during overlap | promoted within a poll | edit survived close | abandoned owner taken | result |
|------|---------|-----------------------|------------------------------|------------------------|---------------------|-----------------------|--------|
|      |         |                       |                              |                        |                     |                       |        |

## 22. The walk (round 79)

The scripted 15-to-30-minute walk the retrospective asked for in place of the nineteen checklists that
never recorded a result: one row per calendar day the maintainer picks up a build, and one after any
round that touches a platform path (display topology or hot-plug, audio endpoints, WebView2, the
process or the watchdog, the twin, the registry, CUT/TAKE). Non-blocking: a round whose row is blank
is written `unwalked` in its REVIEW section, which is a fact, not a stop. Any step the operator cannot
complete becomes a headless test driven through the input pipeline (the `DeskMenuPointerTests` shape),
not a footnote. The files go to `docs/field/round-NN/` (`docs/field/README.md`).

**Set up.** The show laptop with the TV on its HDMI and the desk's own display; the outputs off;
`patterns.log` tailed; the Machine page open on the desk's display.

**Do, in order, ticking each.**

1. **Version.** Read the Admin page's version (or STATE's `version`): `0.<round>.<run>+round-NN.<sha>`
   from a CI build, `0.<round>.0+round-NN.<sha>` from a script — never `1.0.0`.
2. **Outputs off, then on** (`Shift+F6`, `Shift+F5`): the TV comes up on the programme, the desk's
   display stays the desk; the Super Check's Outputs rows read green.
3. **A Fractal on the desk.** BUILD → Fractals, a scene, TAKE; the Render frame line moves; nothing
   on the desk stutters while it runs.
4. **A web page and a YouTube page on the TV.** BUILD → Media, a web item and a YouTube item, each
   taken; the Media page's web row names the path (screencast, or the poll and why) and its fps.
5. **TAKE the same tile three times** with the preview unchanged: the first press lands (the
   journal row's `effect` is Changed or OwnOnly, its `visibility` OutputsLive), the second and third
   are refused with the reason under the picker and no journal row says Done.
6. **RESTART with the outputs live** (Admin → RESTART): the TV never shows the desktop; the log has
   the handover lines; the recovery record's picture is what came back.
7. **Unplug the TV and plug it back.** Every other output stays lit; the log's SCREEN lines name the
   TV alone; the Super Check's display rows come back green.
8. **A right-click menu** on a tile and on the PREVIEW picture: opens at once; its Group and Next
   take entries read what the desk reads.
9. **The three lines.** With a moving pattern up, the Machine page's Start-up, Desk tick and Render
   frame lines, copied into the report.
10. **Desk monitors** (round 79): the Screens page's Desk monitors picker at 25 and at 60 — the
    tiles' motion follows it, the outputs' Render frame line does not move; if LIMITED BY RENDER
    CLOCK shows, its words name the display it follows or say the desk is not keeping up.
11. **OSC** (if it is on): the Super Check's REMOTE / OSC row is amber with its FIX until a bind
    address is set, green once bound.
12. **A private page** (round 89 — WebView2's resolution): `--verify-runtime`'s report has a `WebView2:`
    line that passes. Paste a Stagewatch window's address (`http://<stagewatch>:<port>/w/<token>`) as a web
    item and take it to the TV: black until Stagewatch says what the window shows, then drawn; the Media
    page's row, STATE's `web.url` and `web.page` and the Eye read `kept://…` or the host with "(private
    address, kept)", never the token; the Super Check's Private pages row is green. RESTART: the page comes
    back drawn, and `patterns.log` names the host only.
13. **The twin on the bind address** (round 89): with a bind address set (Remote page) and the standby on
    this machine in step, the Super Check's Twin row is green; pull the control network's cable for thirty
    seconds — no takeover, the standby stays in step (it dials 127.0.0.1); plug it back.
14. **A takeover without the secrets** (round 89): untick SEND SECRETS on the main (a settings file from
    before round 89 keeps it ticked) and put the private page of step 12 on air — the Machine page's twin
    line on both desks says what the standby is WITHOUT; `TWIN TAKEOVER` on the standby: the page is black
    there with the words; TAKE BACK: the main draws it again.
15. **The twin's first run** (round 92): copy the exe into an empty folder and start it there, so the desk is given a
    twin key: `patterns.log` has one line "Twin: this desk was given a key — a caller node that links needs the same
    key; read it on the Machine page, TWIN." and no line holds the key; the desk does not open on that line in its
    status strip; the Machine page's TWIN card shows the key. Turn remote administration on (a passcode) and read the
    web remote's ADMIN page's log from the phone: the same line, and no key. Close the desk and delete the folder.
16. **The twin's clock** (round 93 — Show Bus 1.3 §13.11): with the standby on this machine in step, `TWIN STATUS` (or
    STATE's `twin`) reads `clock` with `offsetMs`, `roundTripMs`, `samples`, `apart` false and `errMs` at its end —
    about half the round trip and a millisecond — and the Machine page's twin line names no CLOCKS APART. With a standby
    on a second machine whose clock is set 3 s off (its time server off for the walk), the main's line says "CLOCKS 3.0
    s APART — <standby>'s clock is ahead; set both machines to one time server" and `clocks[]` reads `apart` true with
    its `errMs`; set it 1.5 s off and the words go, since 13.11.5 counts the clocks apart only when the offset less the
    sample's error is past 2 s. Put the second machine's clock back.
17. **A Stagewatch window granted to this desk** (round 96 — WebView2 showing a grant; Show Bus 1.3 §12). A Stagewatch
    2.22 or later on another machine, over TLS, linked by key from the Nodes page; the TV on the outputs. (a) The Nodes
    card reads no `legacy` flag and STATE's `bus.stagewatch.link` reads `proof` `mutual` with its `floor` filled, and
    `patterns.log` names no key. (b) On Stagewatch, `window grant lobby <this desk's id>` (or this desk's `NODES ASK WINDOW lobby`,
    approved there): one journal row "granted to this desk: lobby", the Nodes page's grant row, STATE's
    `bus.stagewatch.windows` with `held` `stagewatch://…/lobby` and no address. (c) `SCREEN 2 WINDOW lobby` before
    anything is staged: refused with "not ready on this desk — …; nothing changed", the TV unchanged. (d) `SCREEN 2 PVW
    WINDOW lobby`: the PVW tile is black until Stagewatch's window says what it shows (never a white page, never the
    "address replaced" notice), then drawn; the Run strip's chip △ `SW lobby · PVW ONLY`. (e) TAKE on the tile: the TV
    shows the window; the journal row of the take (`effect` Changed, `visibility` OutputsLive) beside the tile, the
    chip ▣ `SW lobby · ON AIR 2`; then `SCREEN 3 WINDOW lobby` goes live in one press, its own journal row (verb
    `ScreenWindow`) read beside screen 3's tile. (f) Reinstall or renew the Stagewatch's certificate: the page does not
    open to the new certificate (black, with the words) until the link is accepted again. (g) Withdraw the grant on
    Stagewatch, then grant it and revoke the key, then restart the desk with the grant kept: each time the screen goes
    black (a withdrawal: the journal's "no Stagewatch window is granted to this desk now"), and after the restart the
    window comes back drawn from the kept grant once its page is ready. (h) The support bundle, `patterns.log`, the
    journal and STATE carry no `/w/` path.
18. **The twin's WINDOWS word** (round 96 — the twin). With step 17's window on air on screen 2 and the standby on this
    machine in step, holding no grant of its own: the Super Check's *Twin windows* row on the main is amber and names
    `lobby` and the grant to ask for (`… window grant lobby <the standby's id>`), the WATCHDOG tile amber, STATE's
    `twin.windows` the same words; the standby's own row says its `NODES ASK WINDOW lobby`. Grant `lobby` to the standby
    on Stagewatch: the main's row goes green. `TWIN TAKEOVER`: the window comes up on the standby from its own grant,
    ready-gated; TAKE BACK. No line of `patterns.log` on either desk holds a window's address.

**Pass.** Every step ticked with the readings it asks for; the three lines posted; the four files
committed. A step that fails is a row of `docs/OPEN.md` with the reading beside it.

| date | machine | build | steps ticked (1–18) | Start-up / Desk tick / Render frame | result | files |
|------|---------|-------|---------------------|-------------------------------------|--------|-------|
|      |         |       |                     |                                     |        |       |

## 23. The switcher wall's workflow (round 81)

**Set up.** Three screens on the wall — two main, one confidence (SETUP → Screens: Role) — EDIT SAFE
open, the outputs ON, the show log tailed (`patterns.showlog.jsonl`) and STATE open on a second screen
(`curl` in a loop, or a deck on module 3.16.0 with `$(patterns:take_focused)` and `$(patterns:take_groups)`).

**Do.** Each row is one press. Click tile 2's title, set the picker to FOCUSED, build a picture and TAKE.
Tick tile 1 and TAKE with TICKED GROUPS. Set MAIN SCREENS and TAKE; set CONFIDENCE SCREENS and TAKE. Set
ALL ARMED and TAKE. Click tile 2 (now OWN) and change one property; TAKE tile 2; TAKE tile 2 again; press
SEND on tile 2, then TAKE with FOCUSED; press PROGRAM on tile 2. LOCK tile 2 and press the wall's TAKE
with FOCUSED, then tile 2's own TAKE, then `SCREEN 2 TAKE` on the wire; unlock. Pick tile 3 in the
EDITING TARGET drop-down and read the wall.

**Pass.** The FOCUSED take changes tile 2 alone — OWN lights on it, the PGM miniatures of tiles 1 and 3
and the programme's preview do not move, no other tile lights OWN, EDIT SAFE stays open. TICKED GROUPS
with tile 1 ticked changes both main screens and not the confidence screen; MAIN SCREENS the same with no
tick; CONFIDENCE SCREENS the confidence screen alone. ALL ARMED moves the programme and every tile that
follows it; the OWN tiles keep their pictures. With tile 2 selected, the edit lights PVW on tile 2 and
tile 2 alone; its TAKE lands the edit and the programme's preview is unchanged; the second press is
refused with `already shows its own picture — nothing to take. SEND the programme's preview to its tile …`
and the journal row says Refused; SEND puts the programme's preview on tile 2's PVW (the status says so)
and the FOCUSED take lands it; PROGRAM puts tile 2 back on the programme. Every press on the locked tile
is refused with `2 · … is locked — it keeps its picture` and nothing moves; after the unlock the same
press lands. The drop-down highlights tile 3, the editors are on it, STATE's `take.focused` is its id
and `take.focusedLabel` its label, and the deck's `take_focused` reads it. Every journal `Take` row with
the outputs on reads Done · Changed · OutputsLive and its words name the screens taken.

| date | machine | build / manifest hash | FOCUSED alone, nothing pinned | GROUPS by kind | ALL ARMED keeps OWN | edit on the tile pending and landed | refused with SEND | SEND then FOCUSED landed | LOCK refused everywhere | drop-down = highlight = STATE | result |
|------|---------|-----------------------|-------------------------------|----------------|---------------------|--------------------------------------|-------------------|---------------------------|-------------------------|-------------------------------|--------|
|      |         |                       |                               |                |                     |                                      |                   |                           |                         |                               |        |

## 24. The recovery record's backup on a stick, and the flush's cost (round 83)

**Set up.** The show laptop running from the USB stick the README names (FAT32 or exFAT), a clip on air
with a timeline, `patterns.log` tailed, the Machine page open.

**Do.** (1) Run five minutes with the clip playing; read the persistence lane's timing on the Machine page
and the desk tick beside it — the recovery record is now flushed to the disk on each write, the playhead
is not. (2) Pull the stick's power the hard way (the laptop's battery out, or the stick yanked) mid-show,
twice. (3) Boot again each time and read the Super Check: a "Recovery record" row says the record was read
from its backup; no row says it read whole.

**Pass.** The air is put back after both pulls (the outputs open with the last picture, the clip resumes
near its position). No boot reads as "no crash" with the outputs left closed. The lane's timing with the
flush is written in the row; a figure past 50 ms a write on the stick is the number the next round governs.

| date | machine | stick (filesystem) | lane timing with the flush | pulls | put back after each | Recovery row read | files |
|------|---------|--------------------|----------------------------|-------|---------------------|-------------------|-------|
|      |         |                    |                            |       |                     |                   |       |

## 25. The recovery record's ladder after a tear (round 85)

**Set up.** As §24: the show laptop running from the USB stick, a clip on air with a timeline,
`patterns.log` tailed, the Machine page open, a file browser on the show folder.

**Do.** (1) Pull the stick's power the hard way mid-show; boot; read the Super Check — a "Recovery record"
row says the record was read from its backup, and the air is put back. (2) Let the desk run a minute:
the next writes put a whole record over the torn one, and `patterns.recovery.json.bak` still parses
(open it: a JSON object, not the torn text). (3) Pull again; boot; the row again says the backup was read
and the air is put back. (4) With the desk closed, write the four letters `null` into
`patterns.recovery.json`; boot; the row says the backup was read; the air is put back.

**Pass.** The air is put back after every pull and after the null; no boot reads as "no crash" with the
outputs left closed; the backup file parses at every step. A fail is a boot with the outputs closed or a
backup that holds the torn text.

| Build | Date | Machine | Stick | Pull 1 | Pull 2 | The null | Result |
|---|---|---|---|---|---|---|---|
| | | | | | | | unwalked |

## 26. The show network, the proof and the live hang rule (round 87)

**Set up.** The show laptop with a pairing token set (Remote page, TRUST), a second machine on the control network
running Stagewatch with an API key made for this desk, Companion 3.18.0 on a third machine (or the second), a clip
on air with the outputs live, `patterns.watchdog.log` tailed.

**Do.** (1) Nodes page: THE SHOW NETWORK lists the Stagewatch within four seconds; tick the link, leave the address
empty, type the key — the page reads "following …" and `/stage` on a phone shows the Stagewatch's time and colours.
(2) Pull the Stagewatch's network cable: within six seconds the stage page holds its time back ("gone quiet"); plug
it back: within a few seconds it follows again. (3) The Companion deck pairs (the Remote page lists it paired) — a
packet capture of the deck's connection shows no token. (4) From a fourth address not paired and not on OSC ALLOW,
send `/patterns/blackout 1`: `/patterns/error` answers "not paired", nothing moves. (5) Freeze the desk's UI thread
(the Machine page's test hang, or a debugger break) with the outputs live: the watchdog log says "silent for 10 s with
the outputs live" and the desk comes back with the air put back.

**Pass.** Every step as written; the hang ends inside fifteen seconds of the freeze. A fail is a stage page that shows
a frozen time, a token in the capture, a verb that ran from the stranger, or a hang that waits thirty seconds live.

| Build | Date | Machine | Stagewatch heard | Follow / quiet / back | Deck paired, no token on the wire | OSC stranger refused | Live hang | Result |
|---|---|---|---|---|---|---|---|---|
| | | | | | | | | unwalked |

**Round 91 (a note to this walk, not a section of its own).** On a build from round 91, with Stagewatch 2.18 or later
and Companion module 3.19.1: step (1) gains the key's verdict as a real Stagewatch says it on `/ws`. The link dials as a
node (`/ws?node=<this desk's show network id>&t=patterns&cid=…`, the id on the Nodes page's identity line) and the Nodes
card and STATE's `bus.stagewatch.key` read `key`. On the Stagewatch, let the desk's node key speak for another node: it
answers `ok` with `verified` none and its words, and its frames keep coming — the Nodes card says "key not accepted for
this desk — …" in amber, `bus.stagewatch.key` reads `none`, the stage timer still follows, and the context this desk
posts and its proposals wait; let it speak for this desk again ("Let it speak for…", in Stagewatch's Settings or its
Show network) and the card reads the key taken, one log line each way. Revoke the key: `ok:false` with its `retry` —
"KEY REFUSED — …" in amber, `refused`, no keyed call and no redial for the hold, the timer on the public frame, and the
log's line in Stagewatch's words. Step (3) gains the wire's order: from a machine that has not paired, open the wire
(`nc <desk> 9697`): its first line is `NONCE <hex>` and no `STATE`; `STATUS`, `EYE` and `CONTEXT` answer `ERR not paired
— this desk shows its state only to a paired connection …`, read beside `patterns.log`'s one line for that address
("Wire: <address> asked STATUS before pairing — refused: … (ADR-016) …") and the Super Check's REMOTE row *Wire reads*,
amber with the count; the deck, which proves the token, hears `OK paired` and its greeting `STATE` after it. A fail
adds: a `STATE` line or an answered read before `OK paired`, a refused key sent again inside its hold, or a key that
speaks for another node shown green. The row above stays as it is, unwalked.

**Round 92 (a note to this walk, not a section of its own).** On a build from round 92 the link reaches a Stagewatch
typed by a name at every address the name resolves to — IPv4 first, then IPv6, at most four — each address deciding its
own carrier and key, and the dial ends at the first address that answers. Step (1) gains a typed name: put the
Stagewatch's machine on the control network by two addresses (its wired and its Wi-Fi, say) and type its name in the
link's address instead of leaving it empty. Pull the cable of the address the link is on — `patterns.log`'s carrier
line names it, "(reached at <first>)": within one pass (at most 34 s) the Nodes page's show network line reads
"Stagewatch link: dialling <name> at <name>:<port> — <first> did not answer within 5 s; trying <second>…" (or
"refused", "unreachable" or "did not answer"), then follows, its words ending " · reached at <second> after <first> …";
STATE's `bus.stagewatch.words` says the same, and the carrier line names "(reached at <second>)". The order is the
desk's, read from these words, not from `Resolve-DnsName`, which shows the name server's order and not the sorted one
the desk's resolver gives. Plug it back and pull the second: the link follows the first again at its next dial. With
the key refused at the first address (step (1)'s revoked key), the second is never asked. A fail adds: a key sent plain
to an address that is not loopback, a refusal at one address taken to another, or a link that keeps redialling the one
address that does not answer. The row above stays as it is, unwalked.

**Round 93 (a note to this walk, not a section of its own).** On a build from round 93 the Stagewatch link runs on the
PeerLink core at level 0 (Show Bus 1.3 §13). Step (1) gains the first start after the upgrade: a Stagewatch whose
certificate an earlier build pinned reads `first` — the Nodes card, the Eye's card and STATE's `bus.stagewatch.headline`
say "Stagewatch <name> shows <short fingerprint> — compare it on its own screen; Trust sends it this desk's key. Until
then its public view is read without the key.", the stage timer follows the public frame, and the context post and the
approval queue wait; compare the fingerprint on the Stagewatch's own screen and press **Trust** beside it (or the card's
right-click entry, on the Nodes page or the Eye): one journal row, the key goes from the next dial, and the Super
Check's SHOW NETWORK row "Show network links" turns from its FIX naming Trust to △ amber `legacy` with "it ends once
<name> proves itself with PeerLink — nothing to press on this desk"; the Run strip reads "STAGEWATCH △ LIVE (legacy)".
Every change of the link's state is one journal row (origin Show network, verb `StagewatchLink`) and one log line, a
flapping link's repeats summed once a minute. Revoke the key on the Stagewatch and restart the desk inside its hold:
`patterns.linkholds.json` holds the target, the key's kid and the end — never the key — and the restarted desk presents
no key before that end, reading the public view meanwhile. Step (2) gains the beat: with the Stagewatch's approval queue
slow, the link's pings keep their 1.5 s and the stage page still holds its time back within six seconds of the pulled
cable; the record's `attempt` (STATE's `bus.stagewatch.link`) goes back to 0 only once the link has stayed up 10 s. From
the Companion deck (module 3.20.0): **Stagewatch link** OFF, AUTO and an address, **Stagewatch follow** OFF then ON (the
link's light amber, then red while it is down and the stage follows it, with no new dial), and **Link again now** while
a refused key's hold runs (the hold ends, the key goes at the next dial); `$(patterns:stagewatch_link_state)` and
`$(patterns:stagewatch_link_flags)` read the record. A fail adds: the key sent before Trust, a hold that a restart
forgets, a link the deck repointed carrying a key it was not bound to, or a journal row per beat. The row above stays as
it is, unwalked.

**Round 94 (a note to this walk, not a section of its own).** On a build from round 94, with the stage following the
Stagewatch and its certificate Trusted, step (1) gains the speaker's message through it. Send `STAGE MESSAGE Wrap up`
from the desk's stage panel (and once from the Companion deck, module 3.21.0): the reply reads "To Stagewatch <name>'s
speaker: 'Wrap up' — its receipt and the speaker's ACK come back here.", the message is on the Stagewatch's own speaker
screen once, and the journal holds one row for the send and one for the receipt's outcome (`applied`, or `accepted` then
bound), read beside `/stage` on a phone, which draws that one message and no second beside it. Press its ACK on the Stagewatch's screen: the desk's row reads `done` and who answered, and
`$(patterns:stage_speaker_ack)` reads `done`. Press ACK on this desk's `/stage` instead for a second message: it goes to
the Stagewatch (`/api/ack/<n>/seen/<this desk>`) and, on a Stagewatch that requires crew links, comes back refused in
its words with the button giving way to where it is answered. `STAGE CLEAR` clears this desk's message there and leaves
a message the Stagewatch's own operator typed. Step (2) gains a cable pulled while a message is on its way: the message
reads `unconfirmed` ("it may be on the speaker's screen"), is not sent again after the cable is back, and binds if the
Stagewatch's frame then shows it. With the key removed, a message stays on this desk's displays and the reply says why.
Beside it, with a playlist running: `VIDEO PAUSE` from the deck holds the playlist item and its "left" stops counting;
`VIDEO PLAY` runs both on with no part skipped; `VIDEO PAUSE ON vid:<a layer's clip>` holds that clip alone. A fail adds:
a message on both screens at once, a message sent twice, a refusal shown as `Done`, a clear that removes the
Stagewatch's own message, or a held playlist that moves on. The row above stays as it is, unwalked.

## 27. TLS, the pins, the approval queue and the node relay (round 88)

**Set up.** The show laptop (the desk) with a timer node on a second machine linked to it, Stagewatch 2.16 on a third
with a node key made for this desk, a tablet on the control network.

**Do.** (1) On the tablet open `http://<desk>:9696/tls`, download the certificate and trust it; open
`https://<desk>:9696/` — no warning; the fingerprint matches the Remote page's. (2) Tick Require HTTPS: the tablet's
`http://` is refused with the way to `https://`; the desk's own browser still opens `http://localhost:9696/`. (3) Link the
desk to the Stagewatch (Nodes page, the node key): the Nodes page says "pinned"; reinstall or renew the Stagewatch's
certificate: CERTIFICATE CHANGED on the Nodes page and the Eye until ACCEPT. (4) The timer node's stage shows the
Stagewatch's time with no link of its own; the desk's Eye shows the node's card with its stage line. (5) Ask the
assistant for a look; APPLY: the chip waits; approve it on the Stagewatch: the look lands in the preview on the desk and
the chip says applied.

**Pass.** Every step as written. A fail is a tablet that still warns after trusting, a changed certificate that
connects without ACCEPT, a node showing its own countdown while the desk follows, or a proposal that lands before it is
approved.

| Build | Date | Machine | Tablet trusts / Require HTTPS | Pin / changed / ACCEPT | Node follows by relay, its card on the Eye | Approved proposal lands | Result |
|---|---|---|---|---|---|---|---|
| | | | | | | | unwalked |

**Round 91 (a note to this walk, not a section of its own).** A certificate spans 825 days from round 91 (Show Bus 1.3
§10), and one longer than that is replaced once. On the first start of a round-91 build, a desk whose certificate rounds
88 to 90 made (1,826 days) makes a new one: the Remote page's fingerprint and `/tls` change, and `patterns.log` has one
line naming the old fingerprint ("TLS: this desk's certificate spans 1826 days, more than the 825 a show network allows
… — replaced once — a new one is made (every client that pinned sha256:… sees CERTIFICATE CHANGED once …)"). Step (1)'s
tablet, if it trusted the old certificate, warns once: download and trust the new one, and the step reads as written. A
Stagewatch from 2.19 replaces its own over-long certificate the same way (its SW19.5): step (3) then reads CERTIFICATE
CHANGED on the Nodes page and the Eye until ACCEPT, which is the step's own check. A fail adds: a second replacement at
the next start, or a tablet that still warns after trusting the new certificate. The row above stays as it is,
unwalked.

**Round 93 (a note to this walk, not a section of its own).** Step (3) reads ACCEPT as round 93's 93.4 made it: with
CERTIFICATE CHANGED on the Nodes page and the Eye (nothing of this desk's sent, the certificate looked at again at most
once a minute), the Nodes page's ACCEPT box is empty — never filled for you — and takes at least 8 hex of the
certificate shown now, compared on the Stagewatch's own screen (spaces dropped, either case). Fewer than 8 hex accept
nothing and say "Type at least 8 hex of the certificate Stagewatch <name> shows now — compare it on its own screen
first; nothing is accepted yet."; 8 hex of another certificate accept nothing and say "The waiting certificate begins
<short fingerprint> — not what was typed; compare it with Stagewatch <name>'s own screen. Nothing is accepted." Each
press is one journal row with no hex in it. From the deck, or `nc 127.0.0.1 9697` on the desk's own machine with plain
`AUTH <token>` (another machine proves the token with AUTH-PROOF's HMAC, as the deck does), `STAGEWATCH ACCEPT 8e8bc45b`
and `STAGEWATCH TRUST` answer `ERR TRUST and ACCEPT are a person's choice on the desk, beside the fingerprint …`, one
journal row each, nothing pinned. A fail adds: an ACCEPT
box filled by the desk, a changed certificate taken from the wire or a deck, or the typed hex in the journal or the log.
The row above stays as it is, unwalked.

**Round 96 (a note to this walk, not a section of its own).** Against a Stagewatch 2.22 or later, step (3) reads the
link's proof: the desk dials with `LINK` and sends no `Authorization` header (a capture on the control network shows
none), the certificate is pinned with no Trust pressed and the link has no `legacy` flag, and STATE's
`bus.stagewatch.link` reads `level` 1, `tls` `pinned`, `proof` `mutual` and `floor` `{tls:true, level:1, proof:"mutual"}`. Renewing the Stagewatch's certificate still reads
CERTIFICATE CHANGED until ACCEPT. Then point the link at a Stagewatch before 2.22 on the same address (or turn its LINK
off): the link is refused red ("… used to prove itself with PeerLink 1 over TLS; it now offers less — not linking")
until FLOOR LOWER on the Nodes page, after which it is followed amber `legacy`. A window granted over this link (§22 step
17) opens only to the pinned certificate. A fail adds: an `Authorization` header in the capture, a key in any file or
line, a lesser link taken without FLOOR LOWER, or a granted page opened to another certificate. The row above stays as
it is, unwalked.

**Round 98 (a note to this walk, not a section of its own).** The wire's port takes TLS too (Show Bus 1.3 §13.8.5). From the
tablet's machine (or any second machine), `openssl s_client -connect <desk>:9697` completes a handshake and shows the desk's
certificate, its SHA-256 the fingerprint the Remote page and `/tls` show; nothing is written before the handshake, and the
Super Check's REMOTE *Wire TLS* row counts the connection over TLS. Inside it, `HELLO walk` then `AUTH-PROOF` against the
`NONCE` pairs as on a plain line, and plain `AUTH <token>` is refused ("this machine only") and not marked as seen in clear.
`nc <desk> 9697` with no line sent is closed after 10 s with nothing written; a Companion deck on the same desk keeps
working plain. A capture of the TLS connection shows no line in clear. A fail adds: a line before the first byte, the TLS
connection's lines readable in the capture, a certificate other than the hello's, or a deck that stopped pairing. The row
above stays as it is, unwalked.

## 28. A page's pass, the twin's secrets, the trust rules and a stuck Stagewatch on two machines (round 89)

**Set up.** The show laptop as the main, with a pairing token and a bind address on the control network; a second
machine running the standby twin and Stagewatch 2.17 or later with a window open; a Stagewatch before 2.16 on another
machine (for step 5); Companion with the module 3.18.1 on a third machine (or the second); a phone on the control
network; `patterns.log` tailed on both desks; a packet capture on the control network.

**Do.** (1) Paste the Stagewatch window's address on a screen: it is drawn once Stagewatch says what the window shows;
STATE's `web.url` and the Eye read `kept://…`; the support bundle carries no token and no `patterns.webpasses.json`.
(2) The standby's twin line and the main's say the standby is WITHOUT the kept page and the boxes' passwords; tick
SEND SECRETS on the main (untick it first where a settings file from before round 89 kept it ticked): refused for a
standby on another machine, in the log and as a notice. (3) `TWIN TAKEOVER` on the second machine: the kept page is
black there with the words, the boxes with a password say what they lack; TAKE BACK: the main draws the page again.
(4) Stop Stagewatch's show thread (its stall): within a beat the stage page shows no time, the Nodes card and the
Eye's card are amber, `patterns.log` says "… says its show is stuck — the stage shows no time."; let it run: "… 's
show runs again." (5) Link to a Stagewatch on another machine that offers no TLS (one before 2.16): the Nodes line
says "… offers no TLS — the key stays on this desk", STATE's `bus.stagewatch.carrier` reads `keyless`, and the capture
holds no `Authorization` header. (6) The Companion deck pairs; the capture holds no token. (7) On the phone open
`http://<desk>:9696/` plain and type the token: the Super Check's Pairing token row is amber "seen in clear from <the
phone> — rotate it: NEW TOKEN", STATE's `control` names the phone, one journal row; NEW TOKEN clears it. (8) Point a
name at 127.0.0.1 in the laptop's hosts file and open `http://<that name>:9696/` in its browser: the page asks for the
token, `/api/state` answers 403 with the desk's words, and the log names the Host once. (9) From the third machine,
paired on the wire and not on OSC ALLOW, send `/patterns/blackout 1`: `/patterns/error` answers "not paired — …",
nothing moves, the Remote page's OSC line counts it; add the address to OSC ALLOW and send again: it lands.

**Pass.** Every step as written. A fail is a token or a pass in the capture, STATE, the Eye, the bundle or the log; a
frozen time counted on the stage; a kept page drawn on a machine whose book cannot open it; a standby on another
machine sent the secrets; a verb that ran from the rebound name or the unlisted controller.

| Build | Date | Machines | Page kept, drawn, bundle clean | Standby WITHOUT, SEND SECRETS refused | Takeover black, back drawn | Stall: no time, two lines | Keyless, no key in clear | Deck paired, no token | Token seen in clear, NEW TOKEN | Rebound name refused | OSC by the list | Result |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| | | | | | | | | | | | | unwalked |

**Round 96 (a note to this walk, not a section of its own).** On two machines, with a Stagewatch 2.22 or later linked
by key to both desks, `docs/DRILL.md` scenario 23 is the takeover with a granted window: before the failure the main's
*Twin windows* row names the window the standby lacks and the grant to ask for, the standby's names its own `NODES ASK
WINDOW`; after `TWIN TAKEOVER` the window is black on the standby with those words until a grant of its own opens it,
then ready-gated. The twin's `WINDOWS` word carries held forms and the node id only — the capture holds no window
address on the twin's port. A fail adds: a window address on the twin's link, a placeholder or another window drawn
where the window is black, or a row green while the standby lacks the grant. The row above stays as it is, unwalked.

**Round 98 (a note to this walk, not a section of its own).** On the main (Windows): make a key on the Nodes page (APP KEYS,
*Make key for…*, `main:<a Stagewatch's id>`, scope `drive`): the key shows once, and the Super Check's REMOTE *App keys* row
reads green, sealed to this Windows user; `patterns.appkeys.json` in the settings folder holds no `ptk_` text (open it in a text
editor) and the support bundle holds no such file; the journal's `AppKeyMake` row names the connector, the kid and the scope,
never the key. Copy the folder to another Windows user and start there: no key is in force, `patterns.log` says "App keys:
patterns.appkeys.json could not be opened by this Windows user or read — no app key is in force …", the file is set aside
as `.unreadable`, and nothing is written in plain. Send that key as plain `AUTH <key>` from the second machine: nothing opens, the key's row on
the Nodes page and the Super Check are amber "seen in clear", one journal row. Revoke it: the row leaves. A fail adds: the key
in the file, the bundle, the journal or the log; a sealed key readable by the other user; a key in clear that opened anything.
The row above stays as it is, unwalked.

## 29. The toolchain on the maintainer's PC (round 101)

Not a walk and not a matrix of the room: the one row that says the PC builds what CI builds. `global.json` at the root pins the SDK
— 10.0.404, `rollForward` `latestPatch`, no previews — so the accepted band is the **10.0.4xx** band from 10.0.404 up (round 101.5, the
maintainer's answer that this is the band a current Visual Studio carries; before it the pin named 10.0.115, the 10.0.1xx band). CI
installs it from `global.json` in every job (run 341, 43902954444, read 10.0.404 in each `setup-dotnet` step). OPEN L121's last open half
is this row.

**Do.** On the PC, in the repository's root: `dotnet --version` (it reads the SDK `global.json` selects, or refuses: "A compatible .NET
SDK was not found. Requested SDK version: 10.0.404", exit 155, when only another band is installed), `dotnet --list-sdks`, then
`dotnet build Patterns.sln -c Release -v q` and `build/publish-win-x64.cmd`.

**Pass.** `dotnet --version` names a 10.0.4xx SDK at 10.0.404 or above; the build and the publish end with 0 warnings and 0 errors. A
fail is the refusal's words, or a warning the band reports that CI's run on the same commit did not — the warning's rule and file beside it.

| Date | Commit | `dotnet --version` | `--list-sdks` (the 10.0 lines) | Build: warnings / errors | Publish | Result |
|---|---|---|---|---|---|---|
| | | | | | | not read |

## 30. A name in each script on an output (round 103)

What the suites cannot say: which of the show laptop's fonts answer, how the card draws them, and whether the line is right to somebody who
reads it. The pictures to compare with are `docs/images/line-*.png`.

**Set up.** The show laptop, the TV on its HDMI, the outputs on. `Patterns.exe --verify-runtime --report runtime.txt` first; copy its `Text:`
line, which names the font that answered for 中. On BUILD → Lower thirds import a list with one person for each script (an Arabic, a Hebrew, a
Hindi, a Thai, a Chinese, a Japanese in kanji alone and a Korean name), one with a `?` inside the name, as in "Dvo?ák", and one of about eighty
letters. Read the band.

**Do.** SHOW each of the first seven in the *Clean* design and read it on the TV, in motion and at rest. Then run the Super Check.

**Pass.** Each name joined, in order and with no box, by a reader's eye for the script where one can be found (say who, or "nobody"). The band and
the Super Check's *Names* row both name the last two people and why, and nobody whose name drew right. The desk does not stutter as the first name
in a script comes up. Write which font drew the Chinese name and whether the kanji have the forms a Japanese reader expects (OPEN L136).

| Date | Commit | `Text:` line | Arabic | Hebrew | Hindi | Thai | Chinese, and its font | Japanese | Korean | *Names* row's words | Read by | Result |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| | | | | | | | | | | | | not read |

## 31. A MIDI surface switched, pulled and closed (round 103)

What the suites cannot say: how a real driver answers when it is hurried. The tests hold a stand-in.

**Set up.** The show laptop, a MIDI surface on USB, in SETUP → Interactive as a MIDI CONTROL SURFACE with one pad learned. Nothing else holds the surface.

**Do.** Switch the surface's device off and on six times quickly. Pull the cable, wait five seconds and put it back. Press the learned pad. Then close
the desk with the surface open, and start it again.

**Pass.** The desk does not pause and stays up, or closes cleanly. The surface comes back each time and the pad works. While it waits, its status names
what it waits for. Copy any "took N s in the driver", "has not answered for" or "is waiting for the MIDI driver" line from `patterns.log`.

| Date | Commit | Surface | Off and on, six times | Cable out and in | Pad after | Closed with it open | Lines from the log | Result |
|---|---|---|---|---|---|---|---|---|
| | | | | | | | | unwalked |

## 32. Lower thirds exported beside a running show (round 104)

What the suites cannot say: what an export costs the outputs, how Windows treats a set that Explorer holds open, and whether a file lies over the wall's own picture.

**Set up.** The show laptop, the TV on its HDMI, the outputs on, a clip playing, the stack not armed. On BUILD → Lower thirds the *Clean* design with a hold of eight seconds and two people in the library.

**Do.** Let the clip run for a minute. Press EXPORT FILES, sizes `1920x1080, 3072x3072`, 50 frames a second, START, and let it run for a minute. ARM the stack and read the panel; DISARM and let it finish. Open the set's folder in
Explorer, go into `p0001`, and export the same set again. Then show *Clean* for the first person on the output, and lay `p0001_1920x1080_00060.png` over a still of it.

**Pass.** The clip and the outputs keep their rate. The panel says that it waits while the stack is armed, and no file is written in that time. The journal's `LowerThirdExport` row, read beside the folder, has the number of files that are in it. The second export
replaces the set, or says that it is kept under another name; no folder is a mix. Write the outputs' frames a second and the worst frame from `patterns.metrics.csv` for the minute before and the minute with the export, and the largest difference
between the file and the still (`Patterns.LowerThirds compare`).

| Date | Commit | fps / worst frame before | fps / worst frame with it | Waited while armed | The journal's row | Files in the folder | Folder open in Explorer | File against the wall | Result |
|---|---|---|---|---|---|---|---|---|---|
| | | | | | | | | | unwalked |

## 33. A lower third on a wide and a portrait output, and a set made again (round 105)

What the suites cannot say: a portrait output turned in Windows beside a wide one on a graphics card, both fades at once, and what reading and copying a set costs a running show.

**Set up.** The show laptop with two outputs, one of them turned to portrait in Windows' display settings, both on, a clip playing, the stack not armed, EDIT SAFE on. On BUILD → Lower thirds the *Clean* design, two people in the library.

**Do.** TALL over the stage, ADD TALL LAYOUT, TAKE. Show *Clean* for the first person and watch both outputs come in, hold and go. Read the Super Check's row *Layouts*. REMOVE the tall layout, TAKE, show it again and read the row again. Put the
layout back. Then EXPORT FILES at `1920x1080, 1080x1920`, START; change the second person's role and START again, with the clip playing.

**Pass.** Both outputs draw the title at the same instant, the portrait one in its own layout with nothing cut off. The row is green with the layout and amber without, naming the portrait output, and the title is seen past its side there. The panel lists the second person before the
second START; the journal's row says "2 outputs made again, 2 kept", and in the folder the first person's files keep the time they were first written. The outputs keep their rate: write the worst frame from `patterns.metrics.csv` for the minute before and the minute with the second export.

| Date | Commit | Both at once | Portrait inside its sides | The row with / without | The panel's list | The journal's row | Times kept | Worst frame before / with it | Result |
|---|---|---|---|---|---|---|---|---|---|
| | | | | | | | | | unwalked |

## 34. A package made beside a running show, and its copy on a stick (round 106)

What the suites cannot say: what copying and reading back several gigabytes costs a running show, how Explorer copies a folder of thousands of files, what a cheap stick gives back, and Windows' own refusals.

**Set up.** The show laptop with its outputs on, a clip playing, the stack not armed. A finished set of about 5 GB (two sizes, some eighty people, or a long hold). A USB stick of its own. A second Windows machine with the same build.

**Do.** PACKAGE → MAKE, and in the middle of it arm the stack for ten seconds, then DISARM. APPROVE it. Copy the folder to the stick with Explorer, press CHECK on the stick's folder while it is still copying, then again when Windows says it is done. Change one picture on the stick in an image editor and save it at the same place; CHECK. Put the
right picture back from the package and CHECK. On the second machine CHECK the stick, read the approval, and TAKE THE TITLES IN to an empty show.

**Pass.** The outputs keep their rate: write the worst frame from `patterns.metrics.csv` for the minute before and the minutes with MAKE. The panel says it waits while the stack is armed. The journal's row "made" and the one of the last check have the same twelve digits. The check of the half copy never says valid. The changed picture is named by its path and the package is not approved then. The second
machine says `valid` and `approved by`, with the same digits, and draws the title in the package's look, or names what is another here. Nothing appears on its outputs.

| Date | Commit | Set's GB / files | MAKE took | Worst frame before / with it | Waited while armed | Digits: made / stick / second machine | Half copy said | Changed file named | Approval on the second machine | Titles taken in | Result |
|---|---|---|---|---|---|---|---|---|---|---|---|
| | | | | | | | | | | | unwalked |

## 35. Another release in a title's place, between two GOs of one cue (round 107)

What the suites cannot say: that nothing moves on a real output while it is pressed, and how it goes under somebody's hands between two cues.

**Set up.** The show laptop with one output on, a video playing in the pattern, EDIT SAFE closed. Two releases of one package, `Clean-r001` and `Clean-r002`, that differ in a colour. TAKE THE TITLES IN of both. A cue that shows *Clean*, another with `LT OFF`, a deck's key for *Clean*, and a look saved with it.

**Do.** GO the cue, and while the title is up open its right-click menu. GO the second cue. When the title is gone, *Put another release in its place ▸* release 2. GO the first cue again, then the deck's key and the look. Take it off, press the same entry again, and GO. Then once more with EDIT SAFE open.

**Pass.** The entry is off while the title is up and says so. Nothing on the output moves at a press: write the worst frame from `patterns.metrics.csv` for that minute. After it the cue, the key and the look all bring release 2 with the person who was in the title, and after the second press release 1. The status line names both releases. The journal's rows of the GOs, read beside the output, name *Clean* each time.

| Date | Commit | Refused while up | Anything moved at the press / worst frame | Cue, key, look after it | After the second press | With EDIT SAFE open | Result |
|---|---|---|---|---|---|---|---|
| | | | | | | | unwalked |

## 36. A title taken off under a clip, and a swap from a deck (round 108)

What the suites cannot say: what the output shows at the last frame of a clip, and how the press goes on a real deck.

**Set up.** As for §35, with a clip on a key, a person without a photograph in the list, and the module 3.28.0: a key with *Lower third SWAP* for *Clean* and release 2, one for release 1, and the two feedbacks on them.

**Do.** Put *Clean* on and fire the clip; in the middle of it `LT OFF` from the deck. Read the output at the clip's end. Fire the clip again with nothing on, put *Clean* on during it, and read the end. GO somebody with a photograph, then the person without one. While *Clean* is up press the swap's key, then take it off and press it again, and GO. Press it once
while the clip plays. Then the key for release 1.

**Pass.** No title at the first clip's end, and *Clean* still up at the second's, without arriving again. The person without a photograph is beside the design's own picture or none, never the face before. The swap is refused while the title is up and while the clip plays, with the desk's words in `$(patterns:last_error)`; after it release 2 comes at the GO. The journal has one row for each press,
with the deck's name, beside what the output showed.

| Date | Commit | First clip's end | Second clip's end | Without a photograph | Refused: up / clip | GO after the swap | Journal's rows | Result |
|---|---|---|---|---|---|---|---|---|
| | | | | | | | | unwalked |

## 37. A picture taken under a title, and a title taken alone (round 109)

What the suites cannot say: that nothing moves in the title on a real output while the picture under it changes, and that a caller finds the words.

**Set up.** As for §36, with *Jane* and *Ann* in the list, both with a photograph, a title that stays until hidden, and EDIT SAFE open.

**Do.** Put *Jane* on. Type *Ann* into the title on the page and choose another pattern: TAKE. Then `LT PREVIEW <title> WITH Ann` and `LT PREVIEW OFF` from the deck, another pattern, and CUT. Type *Ann* again and close EDIT SAFE. Open it, *PVW* the title with *Ann*, change nothing else, and TAKE. TAKE once more.

**Pass.** *Jane* stands still on the output through the first three, with her photograph, and does not arrive again; the reply of the first two names *Ann* as not taken. *Ann* arrives at the fourth. The fifth is refused as nothing to take. One row in the journal for each take that was done, beside what the output showed.

| Date | Commit | Typed, TAKE | Tried and taken off, CUT | EDIT SAFE closed | Title alone, TAKE | Again | Journal's rows | Result |
|---|---|---|---|---|---|---|---|---|
| | | | | | | | | unwalked |

## What a fail means

A fail is a row with the reading that failed beside it and the log's lines from that minute
(`patterns.log`, `patterns.metrics.csv`), attached to the round's review. The build is not
qualified until the matrix passes on the same machine; a pass on another machine is another row,
not a substitute.
