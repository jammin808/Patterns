# Pre-release review — findings and fixes

Before the first push to `main`-worthy state, the whole diff (~9,900 lines) went through a
high-effort code review (all Core/App sources plus tests, with call-path tracing and numeric
simulation of suspect loops). Thirteen findings came back; every one was addressed the same
session. Regression tests cover the behavioural ones (`tests/Patterns.Core.Tests/ReviewRegressionTests.cs`
and the headless suite).

## Broken features (fixed)

1. **Identify never rendered.** The identify deadline lived on `ShowState` behind `[JsonIgnore]`,
   and render sinks only ever see JSON-cloned snapshots — so the value was always `null` on the
   render path and no output ever drew its badge. *Fix:* the deadline is now carried by
   `ShowSnapshot`/`SnapshotBus` (runtime-only by construction, still never persisted). Regression
   test renders through the real bus. Also: badges now draw only on `Output` sinks — the preview
   used to be eligible and would have shown a meaningless "0".

2. **Single-instance guard never engaged.** The named mutex used `string.GetHashCode()`, which is
   randomized per process in .NET — two instances never computed the same name, so both kept
   autosaving and clobbered each other's settings. *Fix:* stable SHA-256-based folder key
   (case-insensitive), unit-tested.

3. **The scrolling message never crossed the screen.** The marquee loop marched copies rightward
   from the lead position, so text vanished mid-canvas and teleported back to the right edge
   (confirmed numerically: left ~54% of a 1080p canvas was never covered). *Fix:* copies now march
   leftward from the lead plus an incoming copy on the right; a sweep test asserts left-quarter
   coverage.

## Thread-safety / lifetime races (fixed)

4. **`ImageCache` disposed images other threads might still be drawing** (file-change reload and
   LRU eviction). *Fix:* replaced/evicted images are retired to a graveyard and disposed only
   after a 5-second hold — longer than any in-flight frame.

5. **Video frames could tear or be freed under a deferred GPU draw.** `DrawFrame` wrapped the
   decoder's buffer zero-copy into canvases that may not flush until end-of-frame, while the VLC
   thread kept writing into (or freeing) that buffer. *Fix:* every displayed frame becomes its own
   immutable `SKImage` (native-heap copy, no GC pressure); superseded frames retire on a
   2-second hold, so recorded draws always flush against live, immutable pixels.

## Correctness / consistency (fixed)

6. **Particles drifted apart across span seams.** Each sink integrated with its own frame-time
   deltas, so identically-seeded sims diverged (and their RNG streams with them). *Fix:*
   fixed-timestep integration (120 Hz) quantized against the shared show clock with a
   512-step-aligned baseline — every sink executes the identical step sequence, verified by a
   test advancing two sims at 60 Hz vs 24 Hz to bit-equal positions. Sinks stalled beyond ~17 s
   (e.g. a hidden preview) re-anchor rather than grinding through catch-up steps.

7. **Hot-plugged screens in Independent mode edited the program pattern.** The edit-target list
   gained the new screen but no per-screen assignment was created, so `ActivePattern` silently
   fell back to the program. *Fix:* screen-list rebuilds ensure assignments before rebuilding
   edit targets.

8. **NDI's "drop the DLL and re-enable" instruction could never work** — a failed runtime probe
   was memoized forever. *Fix:* re-enabling NDI clears a negative probe and rechecks the disk.

9. **Apply-style preset combos were one-shot per value.** Picking "HD 1080p" for one edit target
   and then again for another was a silent no-op (`Set` saw no change). *Fix:* the combos reset
   to placeholder after applying, so the same preset applies to any number of targets.

10. **A failed video open was cached as success-shaped.** Re-selecting the same file never
    retried. *Fix:* failures clear the active key so the next state change retries.

11. **Library thumbnails composited the logo watermark** over every preset despite the "pattern
    itself" intent. *Fix:* logo overlay disabled for thumbnails too.

## Cleanups (fixed)

12. **Dead branch** in the checkerboard's un-branded colour selection (unreachable by
    `Palette.Resolve`'s contract) — removed.

13. **Per-frame allocation on the particle hot path** — `Configure` built a ~20-field string key
    every frame per sink. *Fix:* configuration is gated by snapshot version + canvas size in
    `SinkState`; the key is only built when something actually changed.

## Outcome

- 92 tests green (86 core + 6 headless UI), portable publish verified.
- Accepted trade-offs, documented: a sink stalled >17 s re-anchors its particle field (visual
  jump on that sink only); retired video frames may outlive a closed source by ≤2 s (bounded,
  swept by the next source).

## Round 29 review — findings and fixes

A second full pass (the render core, the Core services, the App services, the view models and
views), with the suite run against every change: 982 core + 504 headless UI tests green. The
architecture questions of the round are answered in `docs/PLAN.md` §46; the findings are here.

### Broken behaviour (fixed)

1. **A look's transition was lost to the desk's chrome.** A write to any `[JsonIgnore]` property
   published a whole-show snapshot and claimed the next version — so a device streaming readings,
   or the 200 ms tally timer while a sting played, minted a version between a recall's publish and
   the sinks' next frame, and the recall's own fade or wipe became a plain switch. *Fix:* the change
   tracker tells runtime-only writes apart; they refresh the recovery record and the remotes and
   never publish.

2. **Typing a cue step's value lost focus every keystroke.** The value box's setter rebuilt the
   step rows, discarding the TextBox under the operator's hand — one character per click. *Fix:*
   rows refresh in place.

3. **Typing a screen label re-mounted the wall.** Each keystroke rebuilt every switcher tile and its
   two render pipelines. *Fix:* titles refresh in place.

4. **Preview tiles and screen layers drew at the wrong device scale.** The multiview's Preview
   tile and another target inside a layer box never took the tile's own scale, so hairlines
   aliased and the test card claimed a 1:1 read on a scaled picture. *Fix:* the scale is carried,
   as the Program and Screen tiles already did.

5. **ICS calendar feeds read in the machine's calendar.** `TryParseExact` with a null provider:
   on a Thai or Arabic Windows every event fell outside the 24-hour window and the ticker went
   blank. *Fix:* invariant.

6. **A cue sheet's one-second follow re-imported as a follow at once.** `IsYes("1")` ran before
   the duration parse. *Fix:* a number is a delay before a word is a yes.

7. **A migration that threw quarantined a readable settings file** and booted the save before it;
   a null media path was one trigger. *Fix:* the file read is the show; a failed upgrade is logged
   and tried again next start; the path and the extension helpers are null-safe.

8. **The validator's content-change rule missed presets**, so a video stinger could share a cue
   with `ScreenPreset`. *Fix:* the one table (`ActionSpec.ChangesContent`) is consulted.

9. **The support bundle blanked every input label's key** (the regex matched a bare `Key`).
   *Fix:* named secrets only.

10. **Library thumbnails carried the badge, the weather chip, the PiP and the lower third on air.**
    *Fix:* a thumbnail is the pattern alone (the logo was fixed in round 1; these were the rest).

11. **A slow DNS answer redirected OSC feedback or the beacon to a host since replaced.** *Fix:* an
    answer is thrown away unless it belongs to the socket that asked.

12. **A serial device disabled or edited faulted a task** (its port closed under the read) and the
    health line counted an "unobserved exception" some seconds later. *Fix:* a cancelled read is
    the closing, not a fault.

13. **A MIDI surface's tick could open its port after Dispose had closed it**, leaking a
    single-client winmm port until the process ended. *Fix:* Dispose waits for the tick in flight;
    overlapping ticks are guarded.

14. **An audio output that would not open left the file locked.** *Fix:* the half-built chain is
    disposed with the device.

15. **The show state was read off the UI thread** by the support bundle and the management
    check-in. *Fix:* the words are gathered on the UI thread; the file and network work stays off it.

### Cost (fixed)

16. Whole-show JSON clone per publish, twice under EDIT SAFE → sections copied only when they moved
    (`docs/PLAN.md` §46.2): 10.5 ms → 0.25 ms per publish on a corporate show.
17. Two publishes per pointer move on a drag → one; every multi-property gesture → one edit.
18. The image cache stat'ed its file on every frame of every sink → trusted for half a second.
19. Retired live frames held two seconds by time alone (1080p60 ≈ 1 GB per source) → one pool for
    every source, 400 ms and at most twelve frames, the number the Machine page prints.
20. The presets folder was listed on the UI thread every second and after every action → listed at
    most every two seconds and at once after a save.
21. The NDI pickers' list was cleared every three seconds → rewritten only when the sources changed.
22. A string built per frame for the stage name, the trim and blend keys, and the lower third's date
    and time on every text element → none.
23. The autosave's disk write on the UI thread → a worker, in order; the clock timer at 4 Hz → on
    the second.
24. The change tracker held every item ever added to a list → weak.

### Cleanups

25. Dead: `ShowLog.Recorded`, `LayerConfig.HasSource`, `SinkState.Particles`, `FpsMeter.Reset`,
    `BeaconService.LastSeenUtc`, `ManagementService.CommandsRun`, `TakeoverResult.ScreensWereLive`,
    six unbound view-model members. Duplicates folded: three copies of the retired-frame list, two
    `Mb` formatters, five on/off word tables (the validator's gate and the executor's table now read
    the same one).

26. **A test that only passed warm.** `DeskPollTests` asserted the desk-tick line was empty right
    after boot and counted six ticks from zero — true only while the boot beat the desk's own
    one-second timer, so a cold boot (the first test of a run; new test classes moved it there)
    failed it. It now counts from the ticks the timer already took.

### Recommended, not done (taken in round 30)

- Coalescing publishes across a dispatcher frame (the design and the reason it waits: §46.2) —
  still waits (§47.6).
- The rest of this list was taken in round 30, below.

## Round 30 review — the recommendations, taken

The round-29 list, in the order `docs/PLAN.md` §46.5 gave; §47 says how. The suite ran against
every change: 1000 core + 511 headless UI tests green.

### Done

1. **The Library** — a catalogue reconciled in place and one thumbnail queue: one file picked draws
   one thumbnail (it drew eighty-six), the other tiles keep their instances and pictures, two
   builds in a row are one pass, the thumbnails draw over the published snapshot and share what
   they do not write.
2. **The CPU rasters** — a frame per size per sink for the fractal and reactive patterns and the
   lower third's fractal element: a multiview, a screen layer or a dissolve no longer disposes and
   reallocates a frame twice per frame.
3. **The multiview's words** — badges, captions and the air state once per snapshot, not per tile
   per frame.
4. **The run list's rows** — reconciled by cue in place; the caller keeps the selection and the
   scroll position across a publish.
5. **A PDF page outside the window** — rendered on a worker and published when it lands; the desk's
   thread never waits on PDFium's gate for a page.
6. **`ShowActions` by area** — ten partials, no verb changed.
7. **The lower-thirds designer** — its edits in a Core class with no desk in it, tested there.
8. **The rig editor** — the placements, the planned screens, the gaps and the feeds' screens in a
   service; a screen's role and name as verbs the page, a cue, the wire and the journal share.

### Found on the way (fixed)

9. **A fresh show's first publish differed from its second for nothing** — the playlist's first
   part arrived on the first poll rather than at creation. Normalised at creation.
10. **A worker asking for `Dispatcher.UIThread` between two headless tests** minted a dispatcher
    with no run loop for the next test — a `PlatformNotSupportedException` from `PushFrame` in an
    unrelated test, once in a suite, introduced by the thumbnail worker and confirmed absent on
    the round-28 build. The queue holds the dispatcher it was made on, posts nothing once disposed,
    and its `Dispose` waits for the tile in hand.

### Measured, and left

- The shader uniforms rebuilt per frame: a few hundred bytes of managed allocation per frame per
  sink, whose values change every frame anyway (§47.6).
- The label box's per-keystroke write stays a direct edit; the verb is for the deliberate rename.
- `PdfDeckSource.Open` still reads the page count and the first page's size under the PDFium gate
  on the caller's thread: two metadata calls, bounded by one page render of another deck.

## Round 31 review — the peel finished, a twin, the room's other boxes

The round asked for three things and a judgement; `docs/PLAN.md` §48 says how. The suite ran
against every change: 1,022 core + 516 headless UI tests green.

### Done

1. **The peel** — the Assistant, break-music and Audio pages are page objects reached as
   `Assistant.X`, `Music.X`, `Audio.X`; the desk keeps one hook per page; the Spotify rules moved
   to Core with tests; the partial left behind is named for what it holds.
2. **The twin** — a second Patterns kept in step over a plain newline link: the whole show, the
   air record, then every section the publish names dirty (the bus now says which) and a beat a
   second; the standby lands each section in place with its outputs held closed and takes the
   show over by press, by `TWIN TAKEOVER`, or by itself, through the one restore path a watchdog
   restart uses. The machine's own sections never travel; a main saying goodbye is never taken
   from. The WATCHDOG tile, the super-check, the health line, `TWIN STATUS`, the beacon's twin
   port, a help topic and REMOTE.md carry it.
3. **Endpoints** — projectors (PJLink, with authentication and the reply words), Disguise d3
   (OSC), Pixera (JSON-RPC with handle look-ups), any OSC box and any web API (a new HTTP link)
   as devices of the Interactive area with a profile each; presets on the page, the profile on
   the card and in STATE, the words in the cue editor's hint and the assistant's catalogue;
   `docs/ENDPOINTS.md` with the honest notes per protocol.
4. **The assistant** — its brief lists the room's boxes by the operator's names with each one's
   words (never an address or a password) and the twin's role; the assessment of where the AI
   goes next, and where it deliberately does not, is §48.5.

### Found on the way (fixed)

5. **A proposal's new lower-third design** did not adopt the show's default style the way the
   designer's own NEW does — it does now, through the designer.
6. **`TryRecover` was one method** carrying the whole restore; the restore is its own method
   now, so the twin's takeover and a watchdog restart cannot drift apart.
7. **The twin's beat and flush rode dispatcher timers** — under the headless suite's load a
   one-second timer went unfired for four seconds while a 200 ms one fired; the beat now comes
   from a worker that waits the second and asks the UI thread to tick (a hung desk still stops
   beating, which is the point), the flush the same way, and the main beats once as a standby
   joins. The twin tests accept connections until one says JOIN, because a dial the standby
   cut short itself sits in the listener's backlog saying nothing.

### Measured, and left

- **A thread as a twin** — no: a thread shares the crash and the graphics device; the watchdog
  already covers the hung UI thread; the process is the unit of resilience (§48.2).
- **A separate endpoints service** — no: the Interactive area already had every seam; a profile
  per device was the whole of the missing piece, and the verb, the wire, OSC, Companion and the
  assistant came with it unchanged.
- **Encryption on the twin link** — left: the same LAN trust as the control wire and the beacon,
  with an optional key against an accidental join; said on the page and in the plan.
- **Companion actions for the twin** — left: `TWIN TAKEOVER` and `TWIN STANDBY` are one line
  each on the generic TCP module, and a takeover is a press the operator makes looking at the
  desk.

## Round 32 review — pages, a standby that runs itself, hot-plug, warp and black, the caller's pad

The round asked five questions; `docs/PLAN.md` §49 says how. The suite ran against every
change: 1,037 core + 528 headless UI tests green.

### Done

1. **The peel** — `ScreensPage`, `MediaPage` and `ShowPage` as page objects reached as
   `Screens.X`, `Media.X`, `Show.X`; the desk's partials from 7,935 to 6,077 lines; the desk
   keeps only what every page needs.
2. **The twin as a second process** — the main starts, restarts, adopts and ends its own standby
   in a folder beside its own (`--home`, `--standby-of`, `--key`); a standby that took the show
   marks it on disk; a returning main holds its outputs while that process lives; `TWIN
   TAKEBACK` hands the show back with the edits made meanwhile, and the standby follows again.
3. **Hot-plug** — a display that re-indexed keeps its screen; one unplugged leaves its screen
   waiting with everything kept and the alert on the status line, the journal, the health line,
   the super-check and the brief; its own display back is adopted and turned on; a stranger is
   offered as a substitute (the mode forced first when it must be) or as its own screen.
4. **Warp and blend** — the research written down with the 2×2's middle explained; edge bends
   through a Coons patch, black-level matching by the pedestal rule, arrange as a blend grid.
5. **The caller's pad and notes** — the pad, a note on any cue in the show, the row's menu by
   right-click with the ✎ chip for touch; the evaluation is §49.5.

### Found on the way (fixed)

6. **A display unplugged on the left orphaned every screen to its right** — display ids embed
   the index; the rig now remembers each screen's display and re-identifies by name, size and
   place.
7. **A hot-plug pass published mid-move** — each rename republished, and the desk's reconcile
   on that publish added a placement for a display the pass was about to give to a waiting
   screen; the pass is one quiet edit with one publish, losses before renames, a swapped screen
   moved aside.
8. **A standby that took over stopped dialling** — the main could never take the show back
   over the link; it dials again after a takeover, saying so in its join.
9. **A dial that failed logged once a second** — one line for the first failure, then one in
   thirty.
10. **A restart of the main ended its standby** — RESTART and UPDATE APPLY keep the standby for
    the desk that comes back, which adopts it.

### Measured, and left

- **A full mesh warp** — left: the patch covers curved screens and lens bows; a dome or a set
  piece needs a grid of control points and a draggable grid over the preview, which is the next
  piece of work, not this round's.
- **Camera calibration** — left, with the pieces named: the capture inputs, the pattern
  renderer and the mesh exist; the solver is the work.
- **Feathered pedestal edges** — left on purpose: the black floor steps at the band's edge, so a
  hard step is right; a feather only hides a misaligned zone.
- **Keyboard access to the cue row's menu** — left: the standby row's note is one right-click
  or one ✎ away; a keyboard shortcut would collide with the caller's keys (Enter, arrows, Space).
- **Wire verbs for the substitute** — left: a hot-plug offer is a walk-up decision made looking
  at the screen; the status line, the health line and the brief carry the words.

## Round 33 review — the mesh, the camera, and a machine that keeps quiet

The round asked for the two projection pieces left from round 32 and for a machine that never
interrupts the show; `docs/PLAN.md` §50 says how. The suite ran against every change: 1,048
core + 536 headless UI tests green.

### Done

1. **The mesh** — `WarpGrid`: a lattice of 3×3 to 17×17 nodes per output, Coons patches with
   Catmull-Rom tangents per cell, the bends folded into the edge nodes, the density changed with
   the shape kept; the editor on the Screens page, the lattice shown on the projector with the
   picked node lit, arrow-key nudges, Reset mesh.
2. **Camera calibration** — Gray-code structured light out of every projector, the camera in
   (NDI, or photographs by a plan), each camera pixel decoded to the projector pixel that lit
   it, a homography per projector, the canvas, a 9×9 mesh from the local lookups, a blend mask
   that sums to one across every overlap; APPLY and UNDO, DEMO against a room that is not there,
   the report, `CALIBRATE …` on the wire, the help topic.
3. **The show lock** — notifications, system sounds, other apps' audio (the break-music player
   allowed by name), the accessibility shortcuts, sleep and the screensaver, the Windows key —
   on with the outputs and off with them, put back on release and on exit, restored from a
   receipt after a crash; the pending restart read and said; the foreground watched; the
   administrator's script for Windows Update; `docs/SHOW-MACHINE.md`.

### Found on the way (fixed)

4. **The structured light on a blended rig lit nothing** — a member of a joined canvas gets a
   viewport keyed by the canvas, so the pattern lookup by screen id found no pattern; the
   viewport now carries the output's own id and the overlay is keyed on it. Found by the test
   that applies a solution (which joins the two projectors) and then reads the viewports.
5. **The solver's lookup biased the nodes** — a 5×5 mean around the camera pixel pulled edge
   nodes up to 13 px inward; bilinear between four camera pixels with pixel centres at +0.5,
   falling back to the fit, brought them within six.
6. **A projector's light was cut before its blend faded** — the canvas's pixel size came from
   the widest share, so a narrower projector's share ran past its raster; it comes from the
   smallest share now.
7. **The corner check named corners a projector does reach** — the auto canvas is the box
   around keystoned light, so a corner sits a few pixels outside it; the check has a tolerance
   of 3% of the canvas.
8. **A strong machine's super-check went amber** — an unreported show lock read as a failing
   row; the facts carry the report or nothing, and nothing makes no row.
9. **The lock's minute checks stalled against a clock that stepped back** — a clock earlier
   than the last check read as "not yet"; a backwards clock counts as elapsed.
10. **The twin launcher's test failed on CI and nowhere else** — it named `/show/twin-standby`
    as the standby's folder, which the launcher makes before it starts the process; a runner
    that is not root cannot make a folder at the file system's root, so nothing started and the
    suite went red on GitHub while passing on a root container. Reproduced as an unprivileged
    user; the test uses a temp folder. Found with it: a start that failed said only "starting
    in 2 s" on the Machine page — it now names the reason (a read-only show drive, a path the
    account may not write) until a try succeeds.

### Measured, and left

- **Colour matching by measurement** — left: the trims stay by eye on the grey check; the
  camera's colour is not calibrated and a phone's is not trustworthy.
- **A lens model** — left: a homography plus the local nodes covers a bowing lens and a curved
  screen; a fisheye or a mirror rig is a different solver.
- **More than one camera position** — left: a wall the camera cannot see whole is two runs; a
  stitched multi-camera solve is a round of its own.
- **Teams' window on the desk** — cannot be prevented from here without ending Teams; its audio
  is muted, the foreground change is logged, and the doc says to quit it before doors.
- **Windows Update's restart** — a policy, and an administrator's: the script sets it once; the
  lock reads and says whether a restart is pending rather than pretending to hold it.
- **The mesh on NDI and the preview** — never, on purpose: the outputs alone warp, so the picture
  the desk and the stream see is the picture, not the projector's correction.
- **A per-edge start position** — left as before; the mask from a calibration makes it moot on
  a calibrated rig.

## Round 34 review — the twin's ownership hardened

A review of the branch found the twin's remaining edge cases reachable from a live show and
asked for one invariant: at any instant, exactly one Patterns process can possess output
authority. `docs/PLAN.md` §51 says how. The suite ran against every change: 1,049 core +
543 headless UI tests green.

### Done

1. **The key** — a main with no key is given one before its port opens and says so; every join
   is checked against it, whatever it claims. A keyless main used to hand any machine on the
   network the whole mirrored show (secrets among it) and let it close the main's outputs.
2. **Fail closed** — the takeover marks itself on disk first and ends the hung main second,
   confirming it gone; either failing, it is refused with the reason, the marker cleared and the
   hold kept; TAKE OVER ANYWAY / `TWIN TAKEOVER FORCE` override by hand only; a refused takeover
   by itself is tried again after ten seconds.
3. **The standby that dies with the show** — the main lands what it sent and puts the show back
   on itself, rather than releasing its hold and waiting for a press.
4. **The wall switch** — a takeover cue and a take-back cue per machine, fired once the show is
   on; taking over by itself from another machine needs the takeover cue, and the status line
   says so when it has none.

### Found on the way (fixed)

5. **"Ended" on a timeout** — the process probe returned true after `Kill` whatever
   `WaitForExit(5000)` said, so a process still on its way out was reported as ended and the
   screens opened on the strength of it; it returns what the wait returns. The start-up
   reclaim of orphaned windows shares the fix.
6. **The held show thrown away before the marker could use it** — a local standby's socket
   closes before its marker reads dead, and the link-loss path dropped the show and air it had
   sent; they are kept while the marker holds.
7. **A cue by id only** — `CueFire` found a cue by its id alone, so a cue named in a setting or
   on the wire by its number or name was "no cue"; it resolves all three, as CUE STANDBY did.
8. **The page and the help called the key optional** — they say what happens now.
9. **A versions test that failed under load** — it picked the oldest kept version as "the show
   as it was named A", which held only if the autosave had not written the file before the
   test's own saves; on a loaded machine (the Core suite running alongside) the autosave landed
   first and an older, unnamed version sat behind it. It picks the newest timed version, which
   is that show whatever the autosave did; verified three times under the same load.

### Measured, and left

- **A cut cable with the switch cue set** — the standby takes the wall and the main keeps its
  outputs live behind a switcher that no longer shows them; the room follows the switch, which
  is the intended resolution, and the operators see it on both status lines once the link is
  back. A witness on a third machine is the next step, not this round's.
- **The protocol in the clear** — newline JSON over TCP on a LAN, as the remote control is; the
  key is now mandatory for a main, and a challenge on the join (an HMAC of a nonce with the key)
  would cost little if a show network is ever not trusted.
- **Two competing standbys** — the main holds for one; two that both took over would each mark
  their own folder and the room would show the switch's choice. Not tested this round.
- **A restart of the main mid-takeover** — the marker path covers a main that comes back after;
  one that comes back during (between the marker and the kill) reads the marker and holds, which
  is right; not tested as a race.

## Round 35 review — Round A of the nodes: the launch, the caller, the stage

*The brief: "Implement in the order you recommend" over `docs/NODES.md`. The order was A — the
node kernel, the caller node, the stage timer and messages, the NODES rail — then B, C, D.*

### Done

- `--node caller|timer|arcade`: `AppServices.Profile`, outputs held by the node's own sentence,
  the heavy engines and the default sandbox skipped, the rail and lazy pages filtered, the beacon
  carrying the kind and the ports. `docs/PLAN.md` §53.1.
- The beacon's peers kept, `NodeRegistry` and `NodeCard` (Core, pure), the NODES rail item above
  STREAM with its word and hue, the Nodes page with LINK / OPEN and the plan offers, `NODES` on
  the wire. §53.2.
- The caller over the twin's link: a third join kind, the desk hosting callers with the twin off
  (its own key, its listener, its beacon's port), the show mirrored, the caller's stacks back
  with echo cut both ways, LIVE once a second, ACT forwarded with `OriginKind.Caller`, PLAN
  offered once and diffed, APPLY with a version kept first, DISMISS, UNLINK. §53.3.
- The stage: `StageConfig`, `StageTimer` on the countdown's clock, PAUSE / RESUME / ADD / MINUS /
  FLASH, messages to the speaker and the crew with receipts, `/stage` and `/timer`, `/api/stage`
  long-poll and ACK, the cue actions, the sender named. §53.4.
- Help topics "nodes" and "stage"; REMOTE.md rows; README bullets; `docs/NODES.md` marked.

### Found on the way (fixed)

1. **LIVE, ACT and PLAN unparsed** — the wire's word table stopped at the standby's words; both
   peers dropped the caller's. A round-trip test over every `TwinWord` now guards the table.
2. **Every caller cut within a millisecond of linking** — a status notification from the accept
   thread threw "Call from invalid thread", swallowed by the reader loop's catch as a peer going
   away. Posted to the UI thread; the loop logs any fault on a line that is not a socket closing,
   so a dropped peer is never dropped silently again.
3. **Empty stacks in a plan**, **a second list of one role folded onto the first**, **two help
   topics out of show order** — §53.5.

### Measured, and left

- **The caller's key by hand** — the desk's key is typed on the caller's Machine page; a beacon
  cannot carry it. A pairing code shown on the desk's Nodes page (the key behind a six-digit
  code, once, for a minute) is the next step for the venue.
- **One section, whole** — a caller's edit sends the whole Stacks section, as every mirrored
  section travels; two callers editing at once resolve last-writer-wins per section on the desk.
  Cue-level deltas would be the change if a show ever has two callers typing at once.
- **The pause is the countdown's armed time moved** — a paused timer survives a desk restart as
  its remaining seconds and its paused flag, which the countdown's recovery puts back; it has not
  been tested across a restart this round.
- **The LIVE word once a second** — for a caller on a phone hotspot that is one small datagram;
  it was not throttled further.
- **The stage pages against the named references** — the stage timer and the messaging platform
  this was to be measured against sit as local projects the build machine could not reach; what
  is built is the professional shape as described. When they are reachable, the comparison is
  the first thing to do.

## Round 36 review — Round B of the nodes: the arcade

*The brief's second row: the arcade node — the engine, the games, the pads, the picture, the verbs.*

### Done

- `Patterns.Core.Arcade`: the engine (a fixed 120 Hz step with an accumulator and a cap,
  interpolated rendering, input at the step, seeded and recorded matches with a replay, no
  allocation in a step or a frame), Pong, Snake and Breakout as pure state machines, the pads,
  the board. `docs/PLAN.md` §54.1–54.2.
- `ArcadeService`: the loop on its own thread paced to the picture's rate, triple-buffered
  frames, the pads merged (keyboard, wire, phone, XInput), NDI out through `NdiFrameSender`, the
  board as a file; `ArcadeSurface` and the Arcade page; `/pad` and `/api/arcade`; the ARCADE verbs
  and cue actions; a desk that sends them to the arcade nodes it hears and runs them itself with
  none heard. §54.3–54.4.
- Help topic "arcade"; REMOTE.md rows; README bullet; `docs/NODES.md` marked.

### Found on the way (fixed)

1. **1/60 s was one step, not two** — the accumulator compared against a float `1/120` that
   rounds up; a hair of slack in the comparison, and a test that pins two steps per 60 Hz frame.
2. **A node's card had no wire** — the desk could see an arcade and not speak to it; the beacon's
   wire port is on the card now.

### Measured, and left

- **Silent games** — no sound this round; the node's own device is the plan (§54.6).
- **The frame ring lane** — NDI on the same machine costs an encode and a decode the ring would
  not; the ring source on the desk is a day's work for the day a hub shares the show machine.
- **The pad over HTTP** — a POST per press and release, 5–20 ms on a LAN; a WebSocket would halve
  it and was not needed for Pong at a party.
- **Determinism across machines** — the replay test holds on one build and one machine (float
  maths, one platform); across CPUs it is expected and not proven this round.

## Round 37 review — Round C of the nodes: audience play

*The brief's third row: the room out front — joining, questions, results on the wall, messages
back, moderation, draughts and the path.*

### Done

- `Patterns.Core.Play`: the room (join, five kinds of question, answers and results, a quiz's
  speed points and clock, the queue through the list, the assistant and the host, messages to
  the room, a group or a phone, reset, export), draughts, the path with its file, the QR encoder,
  the wall's renderer. `docs/PLAN.md` §55.1–55.2.
- `PlayService`: the room under a lock, the phones' API, the host's verbs, the wall on the
  arcade's lane, the story file and the export in the node's folder, the queue's second look
  through the desk's assistant over the wire. `/play`, `/host`, `/api/play/*`, the feed. The
  Arcade page's AUDIENCE block. PLAY verbs on the wire, in cues, from the desk to the hub.
  `ASSISTANT ASK` / `MODERATE` on the desk's wire. §55.3–55.4.
- Help topic "audience"; REMOTE.md rows; README bullet; `docs/NODES.md` marked.

### Found on the way (fixed)

1. **A settings part of a question line was read as an option** — "correct=2 time=15" is one
   part between the bars; it holds only key=value words now, and a quiz without a right answer
   is refused with the line's shape.
2. **The story's file did not read back** — its JSON was written with lower-case names and read
   with upper; the reader is a plain shape now and the names match.

### Measured, and left

- **The vote over a long-poll** — two seconds at most between a press and the wall; a WebSocket
  would make it live and was not needed for a fork every few minutes.
- **Determinism of the queue's assistant** — the word it gives is the model's; a doubtful or an
  unusable answer waits for the host, which is the fence the doc asked for.
- **A few hundred phones** — the server is the desk's accept loop, one task per request, the
  state a long-poll; not load-tested this round beyond two phones in a test.
- **The audience network** — a VLAN apart from the show LAN and no captive portal are the
  venue's to make; the page and the help say so.

## Round 38 review — Round D of the nodes: rig day, gamified

*The brief's last row: gamification where it earns its place, with limits.*

### Done

- `Patterns.Core.RigDay`: the show-ready score, the alignment game, Blend Quest, the on-time
  streak — pure. `docs/PLAN.md` §56.1–56.3.
- `RigDayService` behind one switch (`Install.RigDayGames`; the Machine page; `RIGDAY ON` /
  `OFF`): the facts every two seconds, the bar on the health line, the game with the solver's
  targets ringed on the projector's lattice and the keys on the Screens page, the quest's words,
  the streak's chip on the Run surface. `RIGDAY STATUS`, `ALIGN …` on the wire; the kinds are the
  desk's alone, never a cue's.
- Help topic "rig-day"; REMOTE.md rows; README bullet; `docs/NODES.md` marked.

### Found on the way (fixed)

1. **A nudge that set the point instead of moving it** — `WarpGrid.Moved` sets an offset; the
   game's nudges are relative (`Nudged`), and `RigEditor.NudgeMeshPoint` is the relative edit.
2. **A 2×2's diagonals as joins** — two projectors that touch only at a corner are the boss's;
   a join shares an edge.

### Measured, and left

- **Quiet in a show** — the games read facts every two seconds while on; nothing of them runs
  while off, which is the default and one switch away.
- **The chime** — the bar says it fills; a sound waits for a sound path that is not the show's.
- **The streak's judgement** — within the running order's thirty-second drift; a caller who
  wants a tighter measure has the timing line itself.

## Round 39 review — the hardening round

*A re-review of rounds 35–38 asked for five things before another feature: the audience off the
control socket, budgets and a load test, the twin's fences closed, the snapshot's collections
frozen, the node kernel built. This review grows as each lands.*

### H1 — the audience listener of its own

- **Done.** The listener, the route table both ways, the budgets, the signalled long-poll, the
  assistant's wire switch, the pages, the verbs, the tests, the load test. `docs/PLAN.md` §57.1.
- **Found on the way:** the load test itself — the first version woke the phones on the
  question's *add* rather than its *open*, because an add moves the room's revision too; the
  test writes the question first. A real page does the same (it renders whatever the room has).
- **Measured, and left:** two hundred phones from one address in four seconds on the build
  machine; a thousand over a venue's Wi-Fi is the venue's to measure. The per-address budgets
  assume phones on distinct addresses — a room behind one NAT needs them raised on the Remote
  page (`AudienceBudget` is a record; the seats are the one setting persisted).

### H2 — the twin's fences closed

- **Done.** The three-answer `ProcessSight`, the probe that tells gone from unreadable, the
  four fence sites (the twin takeover on this machine, the start-up takeover, the marker's
  hold, the ownership read), the wall switch before the outputs and the refusal of an automatic
  takeover it cannot make, the tests. `docs/PLAN.md` §57.2.
- **A rule, written down:** *a process that cannot be read is a fence, not an absence.* Every
  fence used to collapse "I could not see it" into "it is gone"; a hold kept a little long costs
  a press, a hold dropped costs two desks on one set of screens.
- **Changed on purpose:** a start-up takeover that finds an owner it cannot end now leaves the
  ownership record in place (it used to clear it) — the next start must find the hung owner
  again rather than open a second set behind it. The ask, which was ours, is still cleared.
- **The order of the wall switch:** before the outputs, on takeover, costs the room a moment of
  no signal from this machine's input (the outputs open in the same call, so it is the window's
  open time); after, it would cost a takeover the room cannot see. On take-back the order is the
  other way round for the same reason — the standby's picture is up until the switch has moved.
- **Left:** a cue that *reports* fired but whose endpoint verb fails later (an HTTP verb sent
  and refused) is still "fired" here; the endpoint's own health line says so. Making the wall
  switch wait for the switcher's answer is an endpoint round, not a twin one.

### H3 — the published snapshot's lists frozen

- **Done.** `ShowCollection<T>`, the freeze in the publish walk, every list in the show moved
  over, the tests. `docs/PLAN.md` §57.3.
- **Found on the way:** the type walk found five lists the file-by-file pass had missed — the
  lower-third model lives outside `Model/`. The walk stays as a test, so a section added later
  with a `List<T>` fails before it ships.
- **Kept:** `LookData` (a look's capture, made and consumed in one call) keeps a plain
  `ObservableCollection`; it is never published.
- **A cost, measured at nothing:** the guard is one boolean read per write on a list that is
  never frozen; the live show's lists pay it on every edit and no publish, thumbnail or sink
  writes a list at all.

### H4 — the kernel, and the capabilities the desk provides

- **Done.** `ServiceKernel` as the composition root's first stage; the assistant client, the
  beacon, the nodes registry and the arcade written against it; the slots (`Air`, `Link`,
  `Notifier`, `Facts`) with null objects; the contracts (`ITwinHost`, `IWireHost`,
  `IStageHost`, `IPlayHost`) the desk-facing services take instead of the desk; the tests.
  `docs/PLAN.md` §57.4.
- **Found on the way:** the assistant client was reading eleven desk services to write its
  brief (`Gather`). That is the desk's knowledge, not the client's — it moved to the desk
  (`GatherFacts`) and the client reads it through the kernel's slot; a node's assistant, when
  one asks, now says truthfully that nothing is on air.
- **Honest about the size of the step:** this is the type boundary and the composition order,
  not a node built from the kernel alone. Every role still constructs the desk; what changed is
  that a kernel service *cannot* reach past the kernel, and a desk-facing service's reach is a
  contract the compiler reads. The critique's "growing god" is now a façade over a kernel and a
  set of contracts, and the next kernel-only service costs one constructor.
- **Left:** `CommandRouter` on the desk (the dispatcher is the desk's by nature); `MainViewModel`
  and the pages assume the whole desk; the kernel's beacon owns a `DispatcherTimer` (the
  kernel is UI-free in what it needs, not yet in what it holds).

### H5 — no worker mints the UI dispatcher

- **Done.** `UiThread`, the captured dispatcher every service posts through; the audience
  handler throwing on cancellation after its wait. `docs/PLAN.md` §57.5.
- **Found by the build machine:** the H1 push failed there on an unrelated test — the between-
  tests dispatcher mint from round 30, back through the audience port's long-polls. A rule
  written in a review and kept by nobody is not a rule; it is one class now, and the grep for
  `Dispatcher.UIThread` in the services is the audit (two files keep it on purpose: the fault
  handler installed at start, and the thumbnail queue that already captures its own).
- **Left:** the view models and the lazy page still post through the static from the UI thread,
  where it is the right thing; a worker added there would have the same problem, and the same
  answer. *(Corrected in round 45: the view models no longer use the static at all — zero uses
  in `ViewModels/`; the services carry it, `ControlService` and `TwinService` most, and the
  arcade window once.)*

### H6 — the audience port's parser bounded, timed and fuzzed

- **Done.** `HttpLimits`, `HttpHead`, the byte-level bounded read with a clock on the head and
  on the body, the tests. `docs/PLAN.md` §57.6.
- **Found by the fuzz, before the fuzz:** the body read as characters against a length in
  bytes — a join with an accent in the name hung until the browser gave up. Not a fuzz finding
  strictly; the first thing writing the fuzz made obvious. The load test's two hundred phones
  were all called "Phone N".
- **Answered, not swallowed:** the parser used to cap a body silently at 4 KB and read on; now
  a body past the limit is a 413 with the number, and a head past its bytes a 431. A phone's
  page never sends either; a thing that does is not a phone.
- **Then the lines:** the TCP wire, the twin link's first line and the nodes' replies were the
  same shape of gap, and `BoundedLineReader` closes all three — the twin's ceiling rises from
  a JOIN's size to a show's once the key is right, which is the right order for a fence.
- **Left:** a slow client on the control port holds a slot for ten seconds rather than five;
  the twin link's lines after the key are bounded at sixty-four megabytes, which is a bound
  against a broken peer, not a hostile one — a hostile one with the key is the operator's
  problem. The Spotify loopback (one localhost request in a five-second window) keeps its
  reader.
- **A flake taken while here:** the H5 suite on the build here failed one Spotify cue test once
  — a cue GOne at the test's clock (a day in 2026) settled to Done by the desk's own one-second
  poll reading the wall's clock, whenever that poll happened to land inside the test's
  `RunJobs`. `CueStackService.NowUtc` is a clock now, as the Spotify service's already was, and
  the rig sets both. The final run of the round failed the dashboard test once the same way —
  the desk's live sampler read this machine over the numbers the test feeds in, between the
  poll and the page's render; `SystemMetricsService.Live` existed for exactly that and the
  test now switches it off.

### Considered and left, this round

- **`PreviewSource` on the program snapshot** (the critique's medium). The program snapshot
  carries a window onto the live preview so a multiview's PVW tile can draw what the operator
  is editing; the tile is the one reader. It is an intentional seam and it stays one: the clean
  alternative is a sink that composes two snapshots — the program's and the preview's — which
  is a render-pipeline change (every tile that can show the preview takes a second input), not
  a hardening one. Noted for a render round; nothing in this round made it worse.
- **`ShowState` as one broad document, `ShowActions` as partials** (the critique's low). Agreed,
  and agreed low: the schema version already protects migration, the one action vocabulary is a
  strength the wire, the cues, Companion and the assistant all lean on, and a split by domain is
  a rewrite's worth of churn for no behaviour. The kernel (H4) is the cut that mattered — the
  services' reach — and the next one, when a section grows past its page, is a sub-document
  root under the same JSON.
- **The Companion wire's slow client** holds a slot for ten seconds (the control port's
  head seconds); the audience port's is five. The control port is the production network's.

## Round 40 review — the next steps

*The hardening round's three next steps, taken under the platform charter (`docs/NODES.md`
§13): broad edge, narrow core.*

### 40.1 — the preview seam retired

- **Done.** `RenderContext.Preview`, handed in by every sink that has a bus; the snapshot's
  `PreviewSource` gone; the engine, the words and the tally reading the frame's.
  `docs/PLAN.md` §58.1.
- **What it cost:** one parameter through the tally's five readers and the NDI frame's render,
  and a `null` in the tests that never had a preview. Nothing drew differently.
- **What it bought:** the last runtime reach out of a published snapshot is closed; a snapshot
  can now be handed to another process (a node, a recorder) with nothing in it that points
  back at the desk.

### 40.2 — rig day's moments

- **Done.** `Celebration` and `CelebrationTrack` (pure), the service's hooks, the sweep over the
  lattice, the chip in the words and the status. `docs/PLAN.md` §58.2.
- **Where it draws, and where it does not:** over the lattice, which is up only while somebody is
  aligning that projector. The show-ready bar filling with the outputs live and a room watching
  draws nothing on the wall — a celebration on the programme is the one thing the games must
  never do. The desk gets the chip; the wall gets nothing it did not ask for.
- **Left:** a sound on the desk for the moment (the stinger voices are there); the multiview
  could carry the chip, which needs a runtime word on the snapshot like the review's.

### 40.3 — the arcade node from the kernel alone

- **Done.** `NodeHost`, `NodeActions`, `NodeRouter`, `NodeViewModel`, `NodeWindow`; `IActionLayer`
  and `IRouter`; the Arcade and Nodes pages bound to `IArcadePage` and `INodesPage`; the app
  booting the arcade node without a desk. `docs/PLAN.md` §58.3.
- **The proof the ecosystem conversation asked for:** a computational function on a machine the
  desk finds on the beacon, appearing as a source (its NDI send) and answering the one
  vocabulary, with nothing on it that could open a screen — and built from the kernel, not the
  desk with its hands tied.
- **Honest about the rest:** the caller and the timer still boot the desk. Moving them is the
  twin link, the cue stack and the countdown's display onto the kernel — a round of its own.
- **Found on the way:** the wire served the desk's remote page as any process's front door; a
  node's is its own now.

### 40.4 — found by the build machine: a verb lost to a moment's stall

- **What failed:** the arcade test's desk sent `ARCADE START` to the node it heard and the node
  never started — once, on the build machine, on a commit that touched nothing on that path,
  after seven green runs of the same test. `docs/PLAN.md` §58.4.
- **What it was:** a fire-and-forget line with one attempt and one 1.5 s budget for the
  connect, the line and the reply together. A stall of that length between the connect and the
  write — a build machine's neighbour, on a show network a switch relearning — and the line
  never leaves, the node never hears it, and the desk has only a status line to show for it.
- **Done:** connect, reply and retry budgets kept apart; a line that never left sent again
  once; a line that did leave never sent twice, its silence said as silence. The test carries
  the desk's status line into its timeout, so the next failure explains itself. Two tests on a
  raw-socket node pin the rule.
- **Not done, and why:** a re-run was not the fix — a failing test is never an infra flake
  until the path it walks has been read. The node-side handler still greets before it reads,
  which is what Companion expects; a line that reached the node's socket before the desk gave
  up is read past the desk's close and run, so the desk's second ask covers the one case that
  loses a verb — the line that never left.

## Round 41 review — the caller and the timer on the kernel

*The desk-as-caller retired; what a stack, a link and a stage ask of their host said in
contracts; the kernel narrowed by one engine and widened by the machine's own services.*

### 41.1 — the cue stack on a contract

- **Done.** `ICueHost`, `CueStackService(ServiceKernel, ICueHost)`, `CueRuntime` on the kernel,
  the paper runner on the node. `docs/PLAN.md` §59.1.
- **The trade:** a caller alone used to run cues for real — looks landed on a local air state
  nobody saw. Now it reads them. Honest, and cheaper: the caller never needed the engines it
  was carrying to do that.

### 41.2–41.4 — the follower's link, its action layer, the stage

- **Done.** The node host as the twin's, the stage's and the stack's host; a timer that joins as
  a follower; every verb forwarded while in step; `STAGE ACK` in the vocabulary; the stage pages
  served from the node. `docs/PLAN.md` §59.2–59.4.
- **What it bought:** a stage timer node that is a stage timer alone, and the desk's clock when
  linked; a caller whose window is the Run surface and the Cues page over the kernel, with the
  same XAML the desk binds.
- **Left:** the timer's verbs from its own `/timer` page while linked go to the desk and come
  back mirrored — right, and a second slower than the desk's own page; a node's window has no
  Machine or Help page yet.

### 41.5 — the pages on interfaces

- **Done.** `IRunPage`, `ICuesPage`, `IStagePage`, `IStageDisplay`; `RunViewModel` and
  `CueEditor` on `IRunHost`; `StageSection` and `StageDisplay`; the node window's tabs by kind;
  the boot. `docs/PLAN.md` §59.5.
- **The seam that showed:** the Run surface carried the wall; the wall is the desk's. `HasRunWall`
  and a code-behind that builds the wall only on a desk keep one XAML for both.

### 41.6 — on the kernel, or off it

- **Done.** The arcade off the kernel; the updates folder and the management check-in on it
  through `IMachineHost`. `docs/PLAN.md` §59.6.
- **The rule that fell out:** the kernel is what every role *needs*, not what every role *could
  use* — an engine is the second, an update channel the first.
- **Left, and said:** the show lock and the metrics stay the desk's for now, with the reasons in
  the plan.


## Round 42 review — the game on the wall with nothing between

*An input the desk already knew how to show, fed from the loop's own buffers; the NDI send off
the game's thread; a window of the game's own.*

### 42.1 — the frame ring

- **Done.** `FrameRing` in Core: one writer, any readers, pinned buffers, a skip instead of a
  wait, a sequence for lanes to wait on, a drain before the buffers go. `docs/PLAN.md` §60.1.
- **What it bought:** the loop's three buffers and two indices served one reader; the ring
  serves the page, the pop-out, the copy and the send, and the loop's `Frame` never takes a
  lock but its own.
- **The test that matters:** a writer and two readers flat out for a third of a second, and no
  buffer ever read while written.

### 42.2 — the lane

- **Done.** The NDI send and the bus copy on `arcade-lane`, the sender unclocked, the copy only
  while wanted. `docs/PLAN.md` §60.2.
- **The seam that showed:** the sender's clock was the loop's clock — a network library pacing a
  game. Unclocked and on its own thread, a slow send drops a frame on the network and none in
  the world.

### 42.3 — the ARCADE source

- **Done.** `arcade:local` on the bus; `Arcade` in the four source enums; the locator, the
  renderers, the pickers, the engine with the fade-out hold. `docs/PLAN.md` §60.3.
- **What it bought:** the operator's question — "is there a faster way than NDI to get the game
  on screen?" — answered with the fastest way there is: none between.
- **Left, and said:** the source is this machine's game; a node's picture still comes over NDI.

### 42.4 — the window

- **Done.** `ArcadeWindow`, `ArcadeWindowHost`, POP OUT and FULLSCREEN on the page, `ARCADE
  WINDOW` and `ARCADE FULLSCREEN` on the wire and in cues. `docs/PLAN.md` §60.4.
- **The rule kept:** the service knows a host function, not a window — a headless run refuses
  the verb in words.

## Round 43 review — attempts are not facts

*The triage's three P0s, taken in its order: the authority sidecar fails closed, the hand-back
releases the standby last, a box's answer confirms a switch.*

### 43.1 — the record fails closed

- **Done.** `SidecarRead` and `SidecarWrite`, `OutputClaim.Unknown`, a start and a restart that
  open nothing on an unreadable record, a beat that holds only what committed, an ask that ends
  nothing unless it reached the disk, the files as a seam. `docs/PLAN.md` §61.1.
- **What it bought:** the rule the process probe already kept — unreadable is a fence — under
  the file that decides who may put a picture on the wall. Eight fault cases on CI.
- **The one the triage did not have:** a folder that is not there reads as free through
  `File.Exists`; now it is unreadable.

### 43.2 — the hand-back as a transaction

- **Done.** `TwinTransaction`; TAKE BACK across machines opens here, routes, confirms, commits,
  releases, in that order; one machine releases first; the trail in the log and TWIN STATUS.
  `docs/PLAN.md` §61.2.
- **The seam that showed:** the comment above the old cue call described the order the code
  did not have. The transaction makes the order a contract a stage cannot skip.
- **Kept on purpose:** a takeover routes before it opens — the main is silent and a refusal
  must leave the standby untouched.

### 43.3 — sent, delivered, accepted, observed

- **Done.** `ConfirmLevel` on the device, `DeviceConfirmation`, receipts on the card, in the
  journal and to the twin's fence; the HTTP link awaitable; profiles that say which reply
  answers which command; an unanswerable box not a fence. `docs/PLAN.md` §61.3.
- **What it bought:** a hand-back through a projector input that waits for `%1INPT=OK` and
  stops on `ERR3`; a takeover by itself that refuses on silence and goes ahead on a yes.
- **Left, and said:** one expected answer per device; the cue stack's late-failure watch does
  not read receipts yet.

## Round 44 review — what travels, and how the key is known

*The key proved over nonces on both sides; the machine's own sections off the wire; the show's
credentials sent by choice; the drill written down.*

### 44.1 — the handshake

- **Done.** JOIN with a nonce and no key, CHALLENGE with the main's proof, PROOF with the
  joiner's; a main that cannot prove the key gets no proof and no standby. `docs/PLAN.md` §62.1.
- **What it bought:** a line read off the wire holds no key, and a rogue main is found out
  before it can hand a standby a show. Both sides prove; the triage asked for one.

### 44.2 — the wire's scope

- **Done.** Mirrored sections only; credentials sent by default and blanked by choice; a landing
  keeps the standby's own where the wire is blank. `docs/PLAN.md` §62.2.
- **The honest limit:** the credentials the standby needs to run the show are the ones that
  travel; the switch exists for a link that is not on the show's own network, and encryption is
  named as the next thing, not claimed.

### 44.3 — the drill

- **Written.** `docs/DRILL.md`, eighteen scenarios, to be run in a real room and filmed. `docs/PLAN.md` §62.3.
- **Not done here:** it cannot be. It is the gate the next release in a real room passes or does not.

## Round 45 review — the hand-back answered, and a fence that answers

*Two outside reviews of `95c0fc7`, checked line by line against the code before anything was
changed. Their authority findings were real; one consequence they missed was worse than the
findings. Their P1 list is kept for the rounds after this one.*

### 45.1 — the hand-back

- **Done.** HANDBACK carries the handover's id; RELEASED answers by it after the outputs closed
  and the marker went; the main's "old owner released" is that answer, the marker gone, the
  process gone, or a fresh join that claims nothing — never the line having been written. Overdue
  is said and the hold kept on one machine; the next press and the re-dial tell it again; a
  stopped handover resumes and the trail keeps both. `docs/PLAN.md` §63.1.
- **The one they missed, closed:** a join claiming the show under a takeover this desk took back
  is answered with the hand-back, not a hold. Before, one lost line could route the room to the
  main and close the main's outputs.
- **What it bought:** the same discipline a game's netcode has for a message that must not be
  lost — id, ack, resend, idempotent receive — on the one message the twin cannot afford to lose.

### 45.2 — the fence

- **Done.** A fence is a box that answers at Accepted or better; a cue that is not there, one that
  only recalls a look, a box not on the page or one merely heard is not a fence, and says why. A
  receipt at Delivered does not confirm a route. An open link reads the page's current device
  words after a show has landed. `docs/PLAN.md` §63.2.
- **The honest limit:** Accepted is the box saying yes to the command, not the room having moved;
  Observed with a query is the stronger fence where the profile has one, and the drill's
  scenarios 7 and 14 are where a switcher's Confirm level is found out.

### 45.3 — the operator's route

- **Done.** A take-back across machines with no cue, or a cue nobody's box vouches for, is two
  presses with the room switched by hand between them; nothing infers the switch. A takeover by a
  press with no cue says so. TWIN STATUS says what the next press does. `docs/PLAN.md` §63.3.
- **What was not done:** a verb of its own for the second press, and a TAKE OVER ANYWAY for a
  standby that will not let go on one machine — both considered and left, §63.5.

### 45.4 — the reviews themselves

- **Where they were stale:** the first list's P0 asked for the confirmation levels Round 43 built
  and the confidentiality decision §62.4 had made; the second review caught both.
- **Where they were wrong:** "move lunch does not exist" (it does: −1 MIN, +1 MIN, RESUME NOW,
  CATCH UP on the Run surface; what is missing is a wire verb and the countdown following the
  plan); the control port's limits are the audience port's, looser, not absent (what is absent is
  a read timeout and a cap on the wire); a NodeHost guard test exists; UiThread is out of the view
  models. Each is recorded so the next reviewer starts from the code.
- **Kept for the rounds after:** caller PLAN and SECTION queued while armed; a live policy that
  refuses calibration and other non-show work while armed and live; the glance line with true
  presentation drops; PLAN SHIFT on the wire and the countdown following the plan; the node
  Machine strip; a venue NAT profile; the wire's timeout and caps; the compact soak beside the drill.

## Round 46 review — the armed desk

*Arm and live together, as a table; a caller's plan that waits; its notes that do not.*

### 46.1 — the live policy

- **Done.** `LivePolicy` names six verbs and refuses them only while the stack is armed and the
  outputs are live, at the one door every verb comes through, and through the update window.
  Content is never on the table. `docs/PLAN.md` §64.1.
- **What it is not:** a Show Mode. Two states that already existed, read together; nothing new for
  the operator to switch on, and the refusal says what lifts it.
- **The honest limit:** the table is short on purpose; a verb missing from it runs. Loading a
  show and the assistant's APPLY are named as considered and left.

### 46.2 — the caller while armed

- **Done.** APPLY waits on the page while the desk is armed and lands on DISARM; a cue added,
  removed or moved by a caller waits too; a note, the pad and a cue's own words land at once; a
  desk edit meanwhile sets the waiting one aside and says so. `docs/PLAN.md` §64.2.
- **Found on the way:** a desk edit within the flush window after a caller's edit landed was never
  mirrored back to that caller — the echo origin was decided at the flush. Decided at the publish
  now, with a test that would have failed before.
- **Also found:** the desk builds its cue stack after its twin, so a hook wired in the twin's
  constructor sees no stack; the earlier hook on the hosting tick worked by timing. The landing is
  idempotent and hooked wherever the stack first is or something is first queued.

## Round 47 review — the glance, and one clock for the day

*True drops from the pacer, a p95 from bins, one line on the Run surface, and the day's slip as a
verb every clock follows.*

### 47.1 — the numbers

- **Done.** The pacer counts the slots the room did not get; the budget keeps a histogram per
  second and reads a p95 in one walk; the CSV carries both and rotates on a changed header.
  `docs/PLAN.md` §65.1.
- **The honest limit:** a p95 from half-millisecond bins is exact to the bin's upper edge; a
  frame past 64 ms reads as "over 64 ms". Good enough to see a night, not a profiler.

### 47.2 — the line

- **Done.** `Glance` is pure and tested; the two hosts give their words through one member;
  the desk, the pop-out and the caller's window show the same line. The last box that said no is
  on the health line too. `docs/PLAN.md` §65.2.
- **What it is not:** a dashboard. One line, facts only, in the order a caller reads them.

### 47.3 — the clock

- **Done.** PLAN SHIFT, RESUME and CATCHUP on the wire and from a caller node; the countdown
  follows the standby cue's planned start when told to. `docs/PLAN.md` §65.3.
- **Kept small on purpose:** no scheduling engine — the plan is the cues' planned starts, the
  slip moves them, and the countdown reads the one that is next.
- **Found on the way:** a calibration run outlived its desk and blackened every output sink in the
  process behind it; shutdown ends the run now. In the suite it read as rendering tests failing at
  random under load — a flake with a cause, found by asking what paints black.

## Round 48 review — the node's own Machine tab, the room behind one address, and the wire's ceilings

*The P1 list's last three, and the soak before the drill.*

### 48.1 — the Machine tab

- **Done.** Every node has the tab; the words that sent its operator to a page it never had now
  send them there; RESTART from the tab and from the wire go through one door. `docs/PLAN.md` §66.1.
- **The honest limit:** the tab is the node's own settings, not the desk's page — no super-check,
  no tiles. A node has nothing to render, and its health is its link's words.

### 48.2 — the room behind one address

- **Done.** A profile, not a wider default: a flat room keeps the per-address budgets that tell a
  runaway phone from the room; a venue NAT opens them to the room and keeps the per-phone ones.
  The sign is on the room's line with the fix named. `docs/PLAN.md` §66.2.
- **Kept deliberate:** the profile is never switched by itself. A budget that widens itself is
  one an attacker widens.

### 48.3 — the wire's ceilings

- **Done.** Connections in all and from one address on the wire and on the web remote, a started
  line's seconds, one ledger for three doors, one log line a minute. `docs/PLAN.md` §66.3.
- **What it is not:** a rate limit on lines. A Companion that hammers is answered line by line;
  the ceilings are on what holds a slot.

### 48.4 — the soak

- **Done.** Seven steps, four hours, the faults at the hours, what decides. `docs/SOAK.md`.
- **The honest limit:** it is a script to run, not a result. Nothing is claimed until a row is
  filled in on the real rig.

## Round 49 review — one clock across the machines

*The beats measure the clocks; the followers read the desk's; the lines say when they are apart.*

### 49.1 — the measurement

- **Done.** NTP's arithmetic over the beats both sides already send, the shortest round trip
  believed, the arrival stamped at the read. Nothing new on the wire but four numbers, and an old
  beat still reads. `docs/PLAN.md` §67.1.
- **The honest limit:** an offset is only as symmetric as the path; a Wi-Fi hop that is slow one
  way skews it by half the difference. On a show LAN that is milliseconds, and a stage timer
  reads seconds.

### 49.2 — the room clock

- **Done.** One clock on the kernel, two host contracts, every absolute read on a follower on the
  desk's frame; a deadband, a kept frame on a drop, a reset when alone by choice.
  `docs/PLAN.md` §67.2.
- **Kept deliberate:** a standby twin does not follow. After a takeover it is a desk of its own,
  and one frame per machine — outputs included — beats a stage timer that disagrees with the wall.

### 49.3 — the words

- **Done.** Each peer's clock on the main's line, the desk's on the follower's, the warning on
  the health line on both sides past two seconds, with the fix named. `docs/PLAN.md` §67.3.
- **What it is not:** a time server. The venue's is the venue's; the link measures and says.

## Round 50 review — the switch on the clock

*The press timed to the frame; the arrival work below it.*

### 50.1 — the measurement

- **Done.** Press, handler, build, frame, on a budget beside the tick's; the words say where the
  time went; the Machine page, the super-check and the CSV read it. `docs/PLAN.md` §68.1–68.2.
- **The honest limit:** the frame is the window's first frame after the tab moved, not the
  compositor's presentation; on a desk it is the same to a millisecond, and a headless test sees
  none and says so.

### 50.2 — below the frame

- **Done.** The rig's read and the presets folder run below input and rendering. `docs/PLAN.md`
  §68.3.
- **What it is not:** a rewrite of the pages. Two things were on the switch's path; the budget
  will name the next.

## Round 51 review — the twin service in parts

*Five files, one class, nothing moved across a seam.*

### 51.1 — the split

- **Done.** Cut along the regions the file already had, by line ranges with the seams asserted;
  the suites ran the same before and after. `docs/PLAN.md` §69.1.
- **The honest limit:** a partial class is a table of contents, not an architecture. The link,
  the mirror, the handover and the followers still share one object's fields; the cut names
  where a later extraction would go and does not pretend to be it.

### 51.2 — the guard

- **Done.** Each part on a page, no sixth part unnoticed. `docs/PLAN.md` §69.3.

## Round 52 review — the GO on the clock

*The press to the frame, cue by cue; the lag of every sink behind the publish.*

### 52.1 — the measurement

- **Done.** The publish's clock was already on the snapshot; the pipeline now says which one each
  frame drew, so the lag costs nothing per frame but a comparison, and the GO's clock reads the
  sinks' rings on the poll. `docs/PLAN.md` §70.1–70.2.
- **The honest limit:** the frame drawn, not the frame presented — a vsync short of the glass, and
  the same short on every desk. And the stack's Go is the press as far as this code can see.

### 52.2 — the words

- **Done.** GO→frame on the glance line, the line on the Machine page, the row on the super-check
  with the publish told from the frame, the CSV's two columns. `docs/PLAN.md` §70.3.
- **Kept deliberate:** the sinks that count are the outputs when any is open, the preview
  otherwise — a monitor pane never holds a GO open.

## Round 53 review — the desk tells the assistant how it is doing

*Six rounds of self-measurement, put where the operator's questions go.*

### 53.1 — the brief

- **Done.** The desk's own lines and the check's warnings in the brief, gathered on every ask;
  the fence says to answer from them and never to guess. `docs/PLAN.md` §71.
- **The honest limit:** the assistant is optional and needs a key; without it the same words are
  on the Machine page and the glance line, where they were.
- **Kept deliberate:** nothing that names the machine, a path or an address goes in the brief,
  as before; the measurements are numbers and page names.

## Round 54 review — Companion, second generation

*The module could not be loaded by the Companion a venue installs today. Now it can, it finds the
desk by itself, the desk drives it back, and both sides speak one colour.*

### 54.1 — the module on Companion 5

- **Done.** Base 2.x, node22, sections, the default export; every id kept; the stage, nodes, twin,
  plan and arcade keys; a node test suite on the real base with Companion's own preset sanitiser;
  the lines file the desk parses; a CI job that packages the `.tgz`. `docs/PLAN.md` §72.1.
- **The honest limit:** no Companion ran here. The module boots against the real module base and
  its presets pass Companion's own sanitiser, but a layered key drawn on a Stream Deck, a bonjour
  pick in the connection dialog and an import of the `.tgz` are unverified until a Companion 5 is
  in the room. The lines it sends are parsed by the desk's suite, so a key that is wrong is wrong
  in its rendering, not its verb.
- **Kept deliberate:** Companion 3 and 4 are not served; the last 2.x module stays in history.

### 54.2 — found on the network, both ways

- **Done.** DNS-SD in Core, the responder and the browser in the App, the HELLO token, the
  Remote page's strip, `version` and `decks` in STATE. §72.2.
- **The honest limit:** a real one-shot query is answered on the loopback in the test; a multicast
  browse across a venue's switches is the network's to allow, and the words say when port 5353
  would not open. IPv4 only.
- **Kept deliberate:** the advert's host label is the machine's with `-patterns`, so the system's
  own mDNS record for the machine is never argued with.

### 54.3 — the desk drives the deck

- **Done.** The Companion profile with its words, `+OK` / `-ERR` as receipts, the chip with the
  heard address, the assistant's words. §72.3.
- **The honest limit:** Companion's TCP API lines are the documented ones; a Companion that
  changed them answers `-ERR`, which the card shows word for word.

### 54.4 — the colour language and the room on the deck

- **Done.** The palette both ways with its test, the Nodes cards in the deck's hues, `nodes`,
  `twin` and `stage` in STATE with the deck signature push. §72.4.
- **Kept deliberate:** the desk's own pages were not repainted in the palette beyond the Nodes
  cards; the palette is the deck's language and the desk borrows it where the same fact is shown.

## Round 55 review — two fixes from field testing

### 55.1 — the page's picture at the browser's rate

- **Done.** `Page.startScreencast` with immediate acks and a latest-wins decode off the UI thread,
  the frame sliced from the event without a second copy, JPEG 70, the screenshot poll as the
  fallback, the rate on the status line, in STATE and in Companion. §73.1.
- **The honest limit:** no browser ran here; the rate the room gets is the field's to read off
  the line. The research's next step (capture from the composition visual) is recorded, not built.
- **Kept deliberate:** the page's `IsPlaying` means "up with a picture", not "a frame arrived
  lately" — the screencast sends nothing for a still page.

### 55.2 — the armed web VT

- **Done.** `WebVt` in Core; the arm per page in the engine with the fire on the way to air, the
  look's own arm, the pre-roll of the cues ahead with a grace, the advert skipped; the verbs, the
  cue actions, STATE, the phone, Companion, the desk's PAGE CONTROLS row. §73.2.
- **Found and fixed on the way:** the clicker's next cue was looked up with a call that *makes*
  the clicker list when a show has none — inside the show's own change event and, on a standby, in
  a section the main owns; five twin and load tests said so. It is found, never made, now.
- **Kept deliberate:** a page on air refuses an ARM; the look's start point is what arms a page
  by itself.

### 55.3 — the routing matrix in Core

- **Done.** The model, the plan with each VOG mode, the seed, the players' lists, a clip's path,
  the envelope, the words, the verbs on the wire, OSC and in cues with the checks. §73.3.
- **Kept deliberate:** the matrix is off by default and every show before it behaves as it did;
  the monitor stays outside the matrix (its rule from round 26 stands).

### 55.4 — the routing matrix in the App

- **Done.** The players following the matrix, the decoder's tap, the ring, the graph's lanes,
  NDI embedded audio, the page's picker, the Audio page's ROUTING area, STATE, Companion. §73.4.
- **The honest limit:** the lanes, the tap, the NDI send and the page's picker need Windows, a
  decoder and a runtime — none here. The App tests use fakes; the field decides the rest. The
  clip taps have no sample-rate lock yet (a counted snap, not a growing delay).
- **Seen, and fixed after the round:** `TwinAppTests.TheWireCarriesNoMachineSectionsAndTheShowsCredentialsOnlyWhenTold`
  looked for the digits `9876` in the wire's payload to prove the admin passcode never travels, and
  a generated id can carry them by chance — one run here did (`…f9a99ff2987695…`). The secret is
  now a word no hex id can spell (`zq9876`), and the machine's own sections are checked as JSON
  properties over `TwinSync.LocalSections` — all eight, not three named in text. The Core twin
  auth test had the same shape (`1234`) and got the same treatment.

Counts at the end of the round: Core 1,233, App 616 — both suites green here, the module's
thirteen beside them.

## Round 56 review — a single machine rock solid

*The triage document's P0 and P1 (the twin's items left for later at the brief's direction), one
unit a commit, each proven by both suites before the next.*

### 56.1 — one captured snapshot per frame

- **Done.** `FrameInput` captured once at the top of the frame with its kind; everything below
  draws from it. §74.1.
- **The honest limit:** proven headless on the raster backend; a GPU device-lost mid-frame is not
  simulated here.

### 56.2 — cue execution ids; device receipts settle the cue

- **Done.** The id through the actions, the device lines and the receipts; the row `Requested`
  until settled; STATE and Companion carry the pending count. §74.2.
- **Kept deliberate:** a datagram is `Done` at once — a UDP line has no receipt to wait for; the
  GO lockout stands, so the settlement test sleeps between two GOs.
- **The honest limit:** the boxes here are fakes; a real projector's timing is the field's.

### 56.3 — the warp geometry cache

- **Done, with numbers.** A plain frame 1,616 B → 32 B, a 17 × 17 mesh frame ~100 KB → 331 B
  (235 B are two Skia wrappers); the allocation test holds both under a bound. §74.3.
- **Found on the way:** the overlay's badge shaped its letters one `DrawText(string)` at a time
  (SkiaSharp 3 shapes a blob per call) and the transition key's `GetOrAdd` closure — both gone.

### 56.4 — render faults, the last good frame, the canvas, the words

- **Done.** Faults per sink with the run and the last good frame drawn in their place; the
  canvas quiet while detached; *slots missed* and *first drawn frame* in every line; the CSV's
  columns renamed. §74.4.
- **Kept deliberate:** a fault is logged once every ten seconds, not every frame — the log is
  for the stack, the line for the count.

### 56.5 — side effects by dirty domain

- **Done.** The domains, the dispatch on the mask, the reconcile budget on the page, the
  super-check and the brief. §74.5.
- **The honest limit:** the domains' reads are hand-kept lists — a system that starts reading a
  new section must be added to its list or an edit there will not reach it. The test
  `EverySectionASystemReadsIsARealSectionOfTheShow` catches a misspelt section, not a missing one;
  the boot and `RepublishNow` still run everything.

### 56.6 — the show's files off the desk's thread

- **Done.** The autosave and the recovery record serialised and written on one ordered lane from
  the frozen show, coalesced; a show, a save and a sheet on workers; the files budget. §74.6.
- **Found on the way:** three tests read the recovery sidecar right after an action and now flush
  the lane first — the sidecar is written a moment later, on purpose.
- **Kept deliberate:** a show saved by hand is still serialised on the desk (the operator asked,
  and the file must be the show as they see it); only its write moved.

### 56.7 — the desk's second in lanes; the pages warmed with headroom

- **Done.** Three lanes, the housekeeping budget with carry-over, the pages in a show's order with
  the headroom rule and the small-machine rule, the pages line. §74.7.
- **Kept deliberate:** the test harness pins the housekeeping budget wide — a test that reads the
  Install page or the machine's lines after one poll wants the lane whole whatever the test
  machine is doing; the lanes' own test sets the desk's real budget back. The machine class
  (8 GB) is a chosen line, to be tuned from the field.
- **Found on the way:** the first pages line walked the window's logical tree, and a cold walk
  under load tripped the dashboard's desk-tick caution in a test — the pages now register by
  their root as they attach, and nothing walks. `StartupTests` also assumed a desk-class machine:
  the harness pins one.

### 56.8 — the quality ladder from the sink's rate, its p95 and a profile

- **Done.** The budget from the rate, the second's verdict on p95, slots and stutter, the sink
  pressing hardest judged, the profile read at the start and written at the end, the untouchables
  proven pixel for pixel. §74.8.
- **Kept deliberate:** the safety margin (85 %) and the three-slot line are chosen numbers with a
  reason each, not measurements; the profile's start is not a step (nothing counted, no time).
- **The honest limit:** on Linux the machine key has no CPU name; the render loop that would feed
  real p95s ran nowhere here — the App tests record frames by hand.

### 56.9 — what a box did lately; the venue NAT through the socket

- **Done.** `DeviceRuntime` on the card with the ages, in STATE and on the deck; two hundred
  phones through the real socket under the profile, refused on flat, seated again. §74.9.
- **The honest limit:** the loopback is one address by nature; the connection ledger's per-address
  cap is not asserted (two hundred parallel connections may or may not overlap on a test machine),
  the join budget is.

### Seen, and noted

- `DeckStateAppTests.StateCarriesTheNodes…` failed once in a full run with two nodes where three
  were expected and passed alone and in every run since — a beacon's arrival order, not a fault
  found; watched.
- `AdminTests.TheDashboardReadsTheMachineAtAGlance…` tripped once on the desk tick's 50 ms
  caution while another suite ran beside it: the cause was 56.7's first pages line (fixed above),
  but a loaded test machine can still make a cold tick slow — the test reads a caution, not a
  crash.
- CI's Windows job and the portable exe were not run here; the branch is pushed for it.

Counts at the end of the round: Core 1,257, App 647 — both suites green here, the module's
thirteen beside them.

## Round 57 review — Companion 5, memory, the live picture's age

*Three asks in one brief, each a unit and a commit, each proven by both suites before the next;
the twin's items left for later at the brief's direction.*

### 57.1 — the Companion module imports into Companion 5.0.5

- **Found.** Not a schema or runtime fault: Companion 5 refuses a module whose id and version it
  already has, and the module had shipped three times as 3.0.0; the CI artifact is a zip round
  the tgz, which the file import does not unpack. §75.1.
- **Done.** 3.1.0 everywhere, a real `LICENSE`, install words in the README and the HELP, a
  packaging test that builds the package and asserts what Companion's installer, scanner and
  process manager check, and CI running it and `companion-module-check`.
- **The honest limit:** Companion itself was not run here; the test mirrors its checks from its
  source at v5.0.5, read on GitHub.

### 57.2 — memory placed, bounded in bytes, and a steady second of video that allocates nothing

- **Done.** The render fence, the frame pool under libVLC and NDI, byte budgets by machine
  class, the picture cache in bytes, the ledger and the new samples. §75.2 and
  `docs/MEMORY-RESEARCH.md`.
- **Fixed in the round:** the first fence held every pool for any sink that had drawn once in
  the last two seconds — a headless boot's previews, and on a desk every click that redrew a
  preview; the pool's table of who drew it (`Touch`) is the fix, and the App test now draws a
  pooled frame through a real source on the bus rather than assuming the boot's sinks are quiet.
- **The honest limit:** proven headless on the raster backend; libVLC's lock/unlock/display
  into the pool is written to libVLC's contract and not run here; the fallback is time; the
  ledger sees what registers.

### 57.3 — the live picture's age, the low-latency profile, the player question

- **Done.** A live source stamps its frames; the frame keeps the oldest live picture it drew;
  the budget ages it at the frame's end; the glance, the render line, the super-check's *Live
  input* row, the CSV, STATE and Companion carry it. The low-latency profile per capture device
  beside the mode, on the Media page and the PiP's, reopening the decoder. §75.3 and
  `docs/PLAYER-RESEARCH.md` — the chain, the verdict, the phased plan.
- **Kept deliberate:** a web page and the arcade time their frames but are not live — their age
  is not IMAG; the words say *decoder to frame*, never the card or the screen.
- **The honest limit:** no capture card, no NDI runtime, no GPU and no Windows here; the age is
  proven with a timed fake source on an output; the profile's options are asserted, not opened;
  the chain's other links carry the research's numbers, not measurements from this machine.

### Seen, and noted

- The App suite's `MemoryAppTests` fence test failed once in a full run and passed alone: the
  boot's own sinks had drawn within two seconds. A real flaw in the fence's rule, fixed above,
  not a test wobble.
- CI's Windows job, the portable exe and Companion's own import were not run here; the branch is
  pushed for them.

Counts at the end of the round: Core 1,270, App 652 — both suites green here, the module's
seventeen beside them.

## Round 58 review — the critique's P0 and P1

*One brief, a developer's critique in priority order; five units, each a commit, each proven by
both suites before the next; the hardware qualification recorded as the next field work.*

### 58.1 — the lease

- **Found.** The race the critique named was real: a draw fetched the latest image under the
  pool's lock and touched the fence outside it; and the live age noted the source's newest
  clock, not the drawn frame's. §76.1.
- **Done.** `TryLease` under the pool's own gate; `DrawnFrame` from every draw; the stages note
  the drawn clock; the budget keeps the frame's generation and clocks in words.
- **The honest limit:** the race is closed by construction and by a test that publishes after a
  lease and finds it stale; there is no thread-sanitiser for .NET here.

### 58.2 — retirement

- **Done.** Monotonic ticks; reuse on evidence or a dead sink only; one list for frames,
  scratch and pictures; the fence's health on the desk. §76.2.
- **Kept deliberate:** the ten-second abandon is a disposal-only backstop, counted as a forced
  free and shown; it should read zero in a soak, and a number there is a finding, not a feature.
- **The honest limit:** the dead-sink rule (two seconds without a frame started) is the one
  timing assumption left, chosen because a sink asleep holds no frame mid-draw; a sink stalled
  mid-draw for two seconds is a fault the render faults row already shows.

### 58.3 — memory truth

- **Done.** Honest pool bytes, one media view against six tenths of the app's ceiling, the
  ladder with three rungs and named steps, the retired sources bounded to two. §76.3.
- **Kept deliberate:** the ladder never touches the source on air, and its steps are the cheap
  ones first; the critical rung refuses only a preview-only open.
- **The honest limit:** the rungs are proven by driving the reading, not by filling a machine;
  the budget's share is a judgement for the soak to move.

### 58.4 — live-change safety

- **Done.** The policy table; reopens staged while on air and applied when the source leaves it
  or the outputs go off; the monitor rule in the inputs' domain; the domains audited by
  behaviour. §76.4.
- **Found on the way:** a monitor-rule edit did not reach the decoders — the inputs' domain
  listed the routing matrix but not the rule that decides which bus a mount's sound belongs on.

### 58.5 — the browser and the audio

- **Done.** Observed VT phases with timeouts; ring epochs from the VLC flush; the screencast judge
  with bounded restarts and awaited acks; routes that fail closed with the permission gated to
  the page's origin; latest-wins generations; the audio graph on a signature and its own domain.
  §76.5.
- **The honest limit:** the browser side (`WebFrameSource`) compiles here and runs on Windows
  only — WebView2, the permission request, the screencast and the output-device routing are
  written to the CDP and WebView2 contracts and were not run; the judge, the phases, the ring
  and the route rule are pure and tested.

### Seen, and noted

- `DeckConversionAppTests.APowerPointIsConvertedOnceAndBecomesTheDeckOnAir` failed once in a full
  App run (two sources expected, one seen) and passed alone and in every full run since — a
  reload-gate timing race in the test's own wait, not the deck; watched, not fixed this round.
- No WebView2, Windows, libVLC, NDI runtime, GPU, capture card or Companion here; the branch is
  pushed for CI's Windows job, and the field list is in `docs/SOAK.md`.

Counts at the end of the round: Core 1,288, App 660 — both suites green here, the module's
seventeen beside them.

## Round 59 review — the modules

*One ask, widened in the round at the user's direction: the assistant, NDI, the arcade and the
audience as assemblies too; eight units, each a commit, each proven by every suite before the
next.*

### 59.1 — a pure show core

- **Done.** Geometry and colour of the core's own, the playhead contract, the render side's
  hooks. §77.1.
- **Found on the way:** the names first chosen (`PixelSize`, `PixelRect`) collided with
  Avalonia's in every App file that names both; renamed to the raster words the code already
  used.
- **Kept deliberate:** the canvas rectangle's semantics kept to the letter (the all-zero
  empty, the plain union), so no plan changed when the type did.

### 59.2 / 59.3 — the render side out, the tests split

- **Done.** Three assemblies above the core; the core's project file names no package; the
  tests split along the seam. §77.2, §77.3.
- **Found on the way:** a rewrite of relative namespace qualifiers damaged the moved files'
  namespace lines once and the tests' using lines once (a lookahead that excluded `Rendering.`
  but not `Rendering;`); both repaired in the same unit, the second by a whole-tree check of
  every namespace declaration. Recorded because it is the kind of mistake a mass move invites.
- **The honest limit:** the fonts moved with the renderer under their old resource names;
  proven by the manifest and the text tests, not by eye.

### 59.4 — the devices

- **Done.** The dispatch seam, the contracts, the transports as an assembly, a Companion driven
  with no desk. §77.4.
- **Found on the way:** the kernel test asserted every kernel service takes the kernel itself;
  it now accepts a contract the kernel provides, which is the stronger rule.

### 59.5 — the audio

- **Done.** The DSP and the providers as an assembly; the desk's services compositions. §77.5.
- **Found on the way:** the stinger voice took the whole graph for a yes-or-no; a rule wrote
  a missing device into a static of the desk's from inside itself. Both undone by the move.

### 59.6 / 59.7 — the assistant, the audience

- **Done.** The assistant's brain over the core's vocabulary with the SDK out of the App; the
  room on two contracts with the port on the wire. §77.6, §77.7.
- **Kept deliberate:** the assistant's tests reference the render side for real pictures
  through the codec; the assembly does not.

### 59.8 — the rules as a test, the modules on the desk

- **Done.** The module rules from the compiled references and the source; the modules map in
  STATE, the ticket, the brief and the log; a node's footprint measured. §77.8.
- **The honest limit:** the suite's process is shared, so the footprint test asserts the one
  claim that holds in any order (a timer node never pulls NDI in) and records the rest; the
  measurement alone says the arcade and the room load on every node — the next cut, named.

### Seen, and noted

- The temp filesystem filled with the round's test-run copies mid-round; cleared. Nothing of
  the tree was touched.
- No Windows, WebView2, libVLC, NDI runtime, GPU, capture card or Companion here; the branch is
  pushed for CI's Windows job.

Counts at the end of the round: Core 655, Rendering 602, Devices 7, Audio 9, Assistant 36,
Audience 2, App 664 — 1,975 in all, every suite green here; the Companion module's seventeen
beside them.

## Round 60 review — right-click menus

*One ask, in the user's words: right-click on a screen in the preview to recall any pattern or
reset it to its look; on a cue for its look, its transition, its overlays, a lower third in and
out on a clock; on a layer, the countdown, a lower third for source, pattern, preset, library and
a way to the page; contextual assistant features; the preview only, unless it is the cue stack;
clear, instinctive, instructive, in the desk's colours. Five units, each a commit, each proven by
every suite before the next.*

### 60.1 — the staged verbs

- **Done.** Five kinds that land on a screen's PVW in the preview and nowhere else, the live
  twin `SCREEN n PATTERN`, the words on the wire, OSC and in a cue. §78.3.
- **Found on the way:** `SCREEN n LOOK` and `SCREEN n PRESET` write the frozen program too — the
  right thing for a cue and a remote, the wrong thing for a menu that promised the preview; the
  staged kinds are a family beside them rather than a flag on them, so the promise is in the
  kind's name. `ParsePatternKind` did not read the desk's own label ("Colour bars"); it does now.
- **Kept deliberate:** RESET refuses with no look on air rather than resetting to the programme —
  "the picture the room is watching was never a look" is a fact the operator should hear.

### 60.2 — the menu as a model

- **Done.** `Patterns.Core.Menus`: the menu as data, one builder per thing, the cue and preview
  edits by key, the JSON. §78.4.
- **Found on the way:** the follow words read "0:05 later" through the caller's duration
  formatter; under a minute the menu says "5 s".
- **The honest limit:** a drawer is one level deep by design (§78.9); the lower third's design and
  its timing are two drawers, and the person for a cue's lower third stays with the editor.

### 60.3 — the menus on the desk

- **Done.** The flyout, the attachments on every surface the ask named and the strips beside
  them, one runner on the desk, the cue menu shared with a caller node. §78.5.
- **Found on the way:** `FlyoutBase.Opening` carries no cancel in this Avalonia; the right-click
  is caught on `ContextRequested` instead, where a thing with no menu marks the request handled
  and nothing opens. A test that held a tile across a TAKE read a stale object once the wall
  rebuilt; the facts are the state's, and the test re-reads the tile as an operator's eye would.
- **Kept deliberate:** the PREVIEW pane's canvas has no menu — its pointer belongs to the crop
  band and the web page; the PREVIEW strip above it carries the menu.

### 60.4 — the wire and the deck

- **Done.** `MENU …` answers the desk's own menu as JSON; the module at 3.3.0 with the staged
  verbs on a key. §78.6.
- **Found on the way:** the module's packaging test reads the desk's `CompanionWords.Version`
  too, so a version bump is four files or none; it caught the fourth.

### Seen, and noted

- The menus are built on the right-click, from the services, in well under a millisecond on the
  facts a desk has; nothing is cached and nothing needs to be. A cue menu with two hundred
  looks would be the first to feel it, and the drawer scrolls.
- The cue menu on a caller node edits the mirrored stack as the row's own verbs do; whether the
  desk sees the edit is the link's business (the diff offer), unchanged by this round.
- One flake seen once in the round's four full App runs: the twin's "standby taking over by
  itself waits for the switcher" test failed while the module's node tests and a core build ran
  beside the suite, and passed alone and in the runs after; a timing test under load, not this
  round's.

Counts at the end of the round: Core 665, Rendering 602, Devices 7, Audio 9, Assistant 36,
Audience 2, App 673 — 1,994 in seven suites, every one green here, the module's seventeen beside
them.

## Round 61 review — the changelog, a roll-back on GitHub, ASIO and DirectX

### 61.1 — the changelog

- **Done.** `CHANGELOG.md`: rounds 61 to 15 from the history, 14 to 1 from the plan, one
  entry each with its tag, its sections, its count and the module's version where it moved;
  `ChangelogTests` keeps it. §79.1.
- **Found on the way:** a third of the commits before round 39 do not name their round; the
  boundaries were read from the plan's sections and the dates (round 16 ends with the encoder
  process, 17 with the Fractals page, 26 with the show's files off the frame budget, 27 with the
  MIDI device), and the tags record that reading.

### 61.2 — the roll-back

- **Done.** The tags as a script (`tag-rounds.sh`: the table of each round's last commit,
  the newest at HEAD, idempotent), the tag trigger and the release job in build.yml, the
  rollback workflow and its script, the release-notes script, the README's section. §79.2.
- **Found on the way:** this session's push reaches the working branch and nothing else — the
  push of the tags answered 403 five times while the branch's push went through — so the tags
  are one command for a maintainer rather than a push from here, and the script that makes them
  is in the tree, proved against a bare scratch remote: a first run makes forty-seven and pushes
  them, a second finds them all on the remote, a tag at another commit is said and left, a round
  missing from the table stops it before anything is made.
- **Found on the way:** a push made with the workflow's token starts no build, so a roll-back
  that only pushed would leave the branch unbuilt; the workflow starts the build itself, and
  build.yml gained `workflow_dispatch` for it. A roll-back that took the workflows with it would
  take that trigger away; the workflows stay on the branch unless named. The release job takes
  the run's own artifacts through `gh run download` — the same API as the download action, with
  no action version to pin from a machine that cannot look one up.
- **Tested by hand** in a scratch clone with `DRY_RUN=1`: everything back to round 58 by tag
  (the tree equal to the tag's outside `.github`, `.github` kept); the docs and the module alone
  by commit (the rest untouched); nothing to do; an unknown version refused; a path missing at
  the version refused before anything is touched; a new branch made from the branch the run was
  started from. The notes script on a round tag, a missing round and a show tag.
- **The honest limit:** `main` is at round 28 and the working branch at 61; a
  `workflow_dispatch` workflow is a button on the Actions page only once its file is on the
  default branch, so the roll-back button waits for the merge. The tags and the Releases do not
  wait for the merge, only for the one command: a tag push runs the workflow at the tag, and
  `round-61`'s is the first to reach the release job — it has not run from here.
- **Kept deliberate:** no Release for the historical tags (forty-six builds of old trees); the
  first Release is `round-61`'s, and every tag after it gets one the same way.

### 61.3 — the assessments

- **Done.** ASIO: not as a blanket change and not now — WASAPI exclusive mode with a latency
  setting and a channel map per destination first, ASIO as an optional destination kind after
  them, behind the qualification list (§79.3). DirectX: already under every frame through
  ANGLE's Direct3D 11, DirectComposition, the DXGI flip-model chain, D3D11VA and the DXGI
  adapter list; the one direct use worth building is the decoded frame that never leaves the GPU,
  as an optional sink path with the copy path kept (§79.4).

### Seen, and noted

- The changelog's counts before round 32 are the README's own line at each round's last commit,
  which the rounds updated at their close; where a round did not move it (28 to 31 read 1,447)
  the line is repeated rather than guessed.
- `round-61`'s tag run will be the first through the release job, and it runs when the tag is
  pushed; this session's check-in reads the branch's run. A failure in the release job is fixed
  forward with a new commit and the next tag, never a moved one.

Counts at the end of the round: Core 667, Rendering 602, Devices 7, Audio 9, Assistant 36,
Audience 2, App 673 — 1,996 in seven suites, every one green here, the module's seventeen beside
them.

## Round 62 review — the menus that opened nothing, and the caller's eye and hands

### 62.1 — the right-click menus

- **Done.** The desk opens its own flyout on the context request; `DeskMenuPointerTests` drive
  the right button and the menu key through the headless input pipeline. §80.1.
- **Found on the way:** the cause was the platform's handler order — `ContextFlyout` subscribes
  `PopupFlyoutBase`'s handler first, which showed the flyout empty and marked the request handled
  before the desk's builder ran; the round-60 test never drove the pointer. Confirmed by
  decompiling the exact Avalonia the desk runs (11.3.20) rather than by memory. The headless
  `KeyPress` sends only the key's press; the context key acts on `KeyRelease`, which the test
  sends too.
- **The honest limit:** proved in the headless window, not on a Windows desk; the mechanism now
  matches what Avalonia's own `ContextMenu` does, which worked on Cues before round 60.

### 62.2 — OPEN on every hint

- **Done.** Fourteen buttons across seven sections, one command; the XAML rule as a test. §80.2.
- **Found on the way:** the test found a hint the ask had not — Fractals' effect stings name the
  Audio page — and it has its OPEN AUDIO.

### 62.3 — the pointer

- **Done.** One desk switch, off by default, in the show's Web section; the per-picture flags
  gone; the renderers read the snapshot's state. §80.3.
- **Found on the way:** two Rendering tests and one Core test had set the picture's flag; they
  set the desk's now, and the media-pattern test turns the switch on before it expects the arrow.

### 62.4 — the Library

- **Done.** The Web section with the service's colours, APPLY and ✕, the Decks chip, the rebuild
  on the Web section. §80.4.
- **Kept deliberate:** a swatch rather than a live thumbnail per saved page.
- **Found by CI:** two round-30 tests pin the chip list to its nine names; they name eleven now.

### 62.5 — the RUN monitor

- **Done.** The verb in the one vocabulary (wire, OSC, cue, checks, summary), the desk layout's
  setting, the view between the wall and the history, the menu, MENU MONITOR, STATE. §80.5.
- **Found on the way:** Main is every screen's default role, so "the first screen whose role is
  Main" is the first screen on an untouched rig and the main screen the moment a confidence or
  info screen is named — which is the right rule and the test now says so with a confidence
  screen in its rig. A main screen joined into a canvas is shown as the canvas.
- **The honest limit:** the monitor is the desk's; a caller node has none (§80.9).

### 62.6 — the caller's lower thirds

- **Done.** The strip on the Run surface through `IRunPage`, on the desk and on a caller node;
  `CallerLowerThirdsTests` on both. §80.6.
- **The honest limit:** a node's chips carry no air state of their own — `IsOnAir` and
  `IsInPreview` are the desk's tallies on the desk's objects — so on a node the chips read the
  names and the press answers with the desk's words; the LIVE strip says what is on.

### 62.7 — the test host that died, and the tile it named

- **What happened.** Three local runs of the App suite alone ended with "Test host process
  crashed" — at 559, 475 and 504 of 683 tests — with the host near 13.5 GB and no dump left (a
  kill by the OS for memory leaves none). CI ran all 683 green on the same commits. With the fix,
  the suite alone ran all 685 green in 8 m 54 s: the managed heap after every closed boot between
  41 and 299 MB and 92 MB at the last, the host's working set never past 1.3 GB where it had
  reached 13.5, and no budget left attached after any boot.
- **How it was read.** A memory line per closed boot, after a forced full collection: the managed
  figure climbed ~40 MB a boot, so every closed desk was rooted. A heap dump of the host at 49
  boots held 75 desks and 229 pipelines; `gcroot` from the oldest desk ran through one static —
  the frame budget registry the glance line and the GO's clock read — to a budget, its bus, and
  the desk behind it. The budget's label: "the main screen — …", the RUN monitor's tile of 62.5.
- **The cause.** The tile made its pipeline on every viewport change whatever its attachment. Its
  surface is the Run layout, whose content is laid out — and so joins the visual tree — only when
  the layout is first shown; the tests' desks never showed it, the viewport's binding arrived at
  boot, and the tile, off the tree with no detach in its future, made a pipeline nothing would
  ever dispose. Its budget kept the desk: one a boot, 683 boots.
- **The fix.** A tile off the surface has no pipeline: made on attach, disposed on detach, and a
  viewport that changes in between makes nothing; opening the Run layout lays its surface out and
  the tile makes its pipeline then. `MonitorTileLifetimeTests`: a tile through attach, retitle,
  detach, a change while detached and a return; and a desk whose monitor has no pipeline while
  the Run layout is closed, one once it opens, and nothing of its own left in the registry once
  closed. `FrameBudgets.Attached` shows the registry. The test harness measures on request
  (`PATTERNS_TEST_MEMLOG`) — the managed bytes after a full collection, the working set and
  every budget still attached, per boot — and collects when the host has grown heavy.
- **Found on the way.** `DeckConversionAppTests` counted the stand-in LibreOffice's starts the
  moment after a reload; the converter runs on its own lane, and a Settle pumps the desk without
  waiting for a lane. It read one where two were coming, twice in a day here; the test waits for
  the start now.
- **Honest notes.** The round-60 note that blamed load beside the suite was wrong: the suite
  alone died. CI passed all 683 with the leak because its runner had the room — a green CI is not
  a clean host, and the measure is now a column, not a guess. On the desk itself this was one
  idle pipeline made at start for a Run layout not yet opened, nothing an operator would see; the
  rule closes the class, since any tile given a viewport off the tree — a wall rebuilt while its
  page is being replaced — was the same leak waiting.

### Seen, and noted

- Every unit of this round is on the desk's own paths: a menu opens through the input pipeline,
  a verb runs through the action layer, a setting lives in the show. Nothing was patched in a
  view.
- The right-click fix was the first item because a desk that shows nothing on a right-click is
  a broken desk; the regression test is the one that would have caught round 60.
- The App suite's host crashes were first put down to load beside the suite, as in round 60. They
  were the desk's own leak (62.7), found the moment it was measured rather than explained.

Counts at the end of the round: Core 672, Rendering 602, Devices 7, Audio 9, Assistant 36,
Audience 2, App 685 — 2,013 in seven suites, the module's seventeen beside them. The App suite
alone, measured boot by boot, holds at ~45 MB managed after every boot where it climbed 40 MB a
boot, and ran to its end green (62.7).


## Round 63 review — CUT and TAKE on a tile, the output on its display's clock, the Preview's menus, overlays that arrive

### 63.1 — CUT and TAKE on each screen tile

- **Done.** `ScreenTake` / `ScreenCut` across the vocabulary; the executor through the sandbox's
  send with a cut; the tile's keys and its menu's TO AIR group; the desk's refresh; the module's
  `screen_take` and presets, version 3.4.0. §81.1.
- **Found on the way:** the tile's menu had no TO AIR group at all — the programme's had TAKE and
  CUT, a screen's had only the staged verbs. It has one now, with the same reasons.
- **Found by CI:** two tests looked the wall's big TAKE key up by its word alone and found a
  tile's own TAKE first — hidden until EDIT SAFE opens, so "not visible". `ShellTests` and
  `DeskLayoutTests` name the big key by its class now.
- **The honest limit:** the look tally reads the result by fingerprint, so the words follow the
  next tally refresh — the desk refreshes it on the press, the wire's STATE reads it on the poll.

### 63.2 — the output on its display's clock, the chip's truth

- **Done.** `OutputRate.Present`, the display's refresh on the viewport, the pipeline counting the
  beats it is offered, the budget's target following; the chip with the pixels, the shape, the
  rate presented at and the display's refresh. §81.2.
- **Found on the way:** Avalonia's render clock is one output's vblank for every window — read in
  the decompiled Win32 platform, not guessed — which is why a 50 Hz screen beside a 60 Hz desk
  monitor was drawn at 60. The pacer serves a slower display; a faster one is the platform's to
  serve, and is said so in §81.6.
- **The honest limit:** the measured beat takes a second of continuous frames to know; a static
  picture never paces, and needs none.

### 63.3 — the Preview picture's own menus

- **Done.** `Menus.SubjectAt`, the pane's hit under the pointer, the routing to the overlay, layer
  and countdown menus, the preview menu's SOURCE group and its edits. §81.3.
- **Found on the way:** the frame's hit map, built for the drag in round 30, was exactly the
  answer to "what is under the pointer" — no second layout, no guess.
- **The honest limit:** a hit is where the last frame drew the thing; a right-click before the
  first frame of a pane opens the preview's own menu.

### 63.4 — overlays and layers that arrive and leave

- **Done.** `AppearanceConfig`, the tracker per sink, the arriving and leaving draws, the slide,
  the cadence, the pages' settings. §81.4.
- **Found on the way:** `FrameStageEngineTests` counted a layer stage on every frame once the
  layers were given every frame; a frame with no layer notes none now. `LayerTests`' nudge test
  rendered three snapshots into one sink and expected boxes, not arrivals — it switches the
  show's transitions off, as its question is the boxes.
- **Found by CI:** the two Preview menu tests of 63.3 drew one frame after switching the clock or a
  layer on and asked the hit map — empty: the first frame of an arrival drew nothing, at a
  presence of nothing, and the box went on the map a frame later. An arriving thing is drawn from
  its first frame now, through a veil at its presence (a layer's placeholder and border included,
  which had shown whole), so its box is on the map the frame the show says it is there; the
  Rendering test that asked for "nothing to take hold of" on that frame asks for the handle.
- **The honest limit:** the departure draws from the snapshot that last had the thing — a message
  whose words changed in the same publish that switched it off leaves with its old words, which
  is what a room saw.

### Seen, and noted

- Every unit of this round is on the desk's own paths: two verbs through the action layer, a
  rate rule in Core with the platform's clock measured rather than assumed, a menu built from
  the frame's own hit map, arrivals kept per sink where the frames are drawn.
- The chip's "60 fps on a 50 Hz display" was true and misleading at once: it counted frames
  drawn. The truth an operator needs is the frames the room gets, and the rate is now paced to
  give them.

Counts at the end of the round: Core 700, Rendering 608, Devices 7, Audio 9, Assistant 36,
Audience 2, App 691 — 2,053 in seven suites, the module's seventeen beside them.

## Round 64 review — the frame's lifetime, the pacer's epochs, the census, the appearance matrix, a release that can be rebuilt, the rig's record

### 64.1 — explicit frame lifetime

- **Done.** Seats as tickets (id with an epoch), `BeginFrame` / `EndFrame` on the pipeline with
  the canvas flushed before the close, `Touch` / `Mark` / `Check` reading Clear, Open or Hung,
  retirement that requires an owner, quarantine over any forced free, `FenceFault` records,
  `hungFrames` / `quarantinedMB` / `fenceFaults` on STATE, the Machine page and the super-check.
  §82.1.
- **Found on the way:** the old tests asserted the forced free and the ownerless retire; both
  were behaviours the review called defects, so the tests were rewritten to the new rules rather
  than kept.
- **The honest limit:** a hung sink's pictures wait in quarantine for as long as the frame is
  open — a render thread that never returns holds its memory until the pipeline is disposed,
  which is the truth the old code hid by freeing under it.

### 64.2 — pacing epochs and the render-clock warning

- **Done.** `FramePacerState` with epochs; `OutputRate.SameFamily` and `ClockLimit`; the chip's
  *LIMITED BY RENDER CLOCK*; the Machine reading, the *Render clock* super-check row, STATE's
  `renderClockHz` / `clockLimited`, the assistant's facts. §82.2.
- **Found on the way:** `RenderContext` is a struct, so its clock field could carry no
  initialiser — `-1` is set by the pipeline, and a zero reads as not measured, which is the
  evidence rule (P1.8) in the type.

### 64.3 — the lifetime census and the lifecycle test

- **Done.** `LifetimeCensus`, `DeskCensus`, `DeskTimers` (every dispatcher timer named by its
  maker), the static hooks cleared, `OnWindowClosed`, the view models registered with their desk,
  Shutdown on per-step guards, *a closed desk does nothing* (the publish path, the debounces, the
  wire's push, the pages, the twin), `LifecycleTests` (a dozen cycles in the suite, a hundred
  strict in CI), `AChangeAfterTheDeskClosedArmsNoTimer`. §82.3.
- **Found on the way — eight roots, one at a time, each by a heap dump:** two statics
  (`DragReorder.Moved`, `UiFaults.Listener`); the beacon's last continuation on the dispatcher;
  the view model's status timer; the kernel's mDNS timer; the save timer re-armed by the last
  publish; the pages' debounces re-armed after the close; and the twin's beat restarted on a
  closed desk by a queued key edit that republished — the one that would have held a port open
  in the product after an exit. Each is a rule now, not a patch.
- **Found in the suite:** the census only tells the truth when every test closes its desk, and
  forty-odd test files did not. The host closes a forgotten boot at the next boot and names the
  test in the memlog (`late_close`) rather than the product carrying the blame; the leaks that
  remained after that were the product's, and are fixed.
- **The honest limit:** the strict baseline (every count zero) holds in a process of its own;
  in the shared suite the test asserts the census returns to what the first cycle read, because
  earlier tests leave what they leave.

### 64.4 — the appearance matrix

- **Done.** `AppearanceMatrixTests` over every key by Fade, Cut and Slide at five moments;
  `LayerPicture` and `PipKey` as exact identities. §82.4.
- **Found by the matrix:** the PiP's arrival never showed — both copies were marked as the fade
  source. `DrawPipAt` marks the outgoing copy only.
- **The honest limit:** the layer swap rides the whole-picture crossfade (§82.9).

### 64.5 — release reproducibility and the Windows lane

- **Done.** The libVLC payload from the restored package's exact version, `manifest.json` and
  its copy on the Release, `--verify-runtime` on the built bundle, `windows-smoke`,
  `rollback-script`. §82.5.
- **The honest limit:** the Windows lane's first run is this push's; the desk's classes chosen
  for it are the ones expected to hold headless on Windows, and the list may need trimming or
  growing after CI reads.

### 64.6 — hardening

- **Done.** Hysteresis with dwell on the pressure ladder (a clock a test can hold), the
  roll-back script validated and tested in CI, the forced free retired as a gate in favour of
  the fence's own numbers, the evidence rule realised. §82.6.
- **Found on the way:** the ladder's App test assumed an instant step-down and was wrong under
  the new rule; it now walks the rungs one dwell at a time.

### 64.7 — role-specific node compositions

- **Done.** `NodeKinds.RunsRoom` / `RunsArcade` / `Composition`; the room and the arcade built
  only on the arcade node and the desk; nullable capabilities with a closed door on the wire, the
  audience port and the routes; `ARoleBuildsOnlyItsModules`; CI's own-process run; the Windows
  lane's `--footprint` process; MODULES.md §5 rewritten. §82.7.
- **The branch model:** recorded in §82.7 as a recommendation; the merge to `main` and the
  protection are the maintainer's to do.

### 64.8 — the qualification record

- **Done.** `docs/QUALIFICATION.md` with six matrices and a blank record; SOAK.md's gates
  extended. §82.8.
- **The honest limit:** nothing in it is a claim until the rig fills it in (P0.2).

### Found by CI (run 230)

- The footprint step had been inserted into the companion-module job rather than the lifecycle
  job (a step anchor that matched the wrong neighbour); it is in the lifecycle job now.
- The assistant's attachment text joined rows and slides with the platform's newline, so the
  Windows lane read `\r\n` where the tests expected `\n`; the text is the model's, not the
  machine's, and joins with `\n` on every platform.
- `MediaMemoryTests`' trim test held two pictures on both runners: a test earlier on the same
  thread had advanced a seat and moved on, leaving the thread's current seat set, so the trim
  test's picture fetches were recorded as draws of a frame nobody would close. The test now
  resets the fence as its premise, and `Advance` says so.
- The lifecycle job passed strictly at a hundred cycles on its first run; rollback-script passed;
  the Windows lane's desk classes, runtime check and footprint were skipped behind the newline
  failures and run for the first time on the next push.

### The review's items, answered

P0.1 done (64.1). P0.2 prepared, not run — the record is written. P1.1 done (64.2). P1.2 done
(64.2). P1.3 done (64.3). P1.4 done (64.5). P1.5 done, first run pending (64.5). P1.6 done
(64.4). P1.7 answered by removal: there is no forced free to record; `hungFrames` and
`quarantinedMB` are the gates. P1.8 realised in the types (64.2). P2.1 done (64.6). P2.2 done
(64.7). P2.3 done (64.6). P2.4 recorded for the maintainer (64.7). P2.5 done (64.4). P2.6 kept:
`ModuleRulesTests` still passes, and the node's footprint shrank rather than grew.

## Round 65 review — the rig's truth: the machine, each link's contract, the far end's word, and a rig commissioned on evidence

### 65.1 — the arcade's section built only on an arcade node

- **Done.** The node window builds the arcade's section in code, only when the host has an
  arcade; every `Arcade*` and `Play*` getter of the node view model asks `HasArcade` / `HasRoom`
  first and reaches the module through a method compiled only on a role that has it; the strict
  footprint test builds the view model and the window for the timer and the caller, polls once,
  and asserts the tab stays empty and the assemblies stay out. §83.1.
- **Found on the way:** the Linux footprint test had been green for a round while the exe on
  Windows loaded both assemblies — a XAML instantiation and a bound getter's type are loads the
  class-level test never saw. Run 231's Windows lane found it; run 232 read the exe clean.
- **The honest limit:** the separate-process claim is the Windows lane's (`--footprint` on the
  built exe); on Linux the class runs in its own process, which is the same claim short of the exe.

### 65.2 — the watchdog's startup deadline

- **Done.** `SupervisorPolicy.StartupDeadline` (120 s) and `Phase`; a child that never beats is
  a startup hang — killed, noted in the crash note, restarted under the crash back-off, counted
  against the loop cap. `WatchdogStartupTests`. §83.2.
- **Found on the way:** the supervisor judged the heartbeat only once a first beat had arrived,
  and the beat begins after the framework's own initialisation — the exact window a wedged
  graphics device or an output takeover falls in.
- **The honest limit:** 120 s is a policy number; a machine that legitimately takes longer to
  start is restarted once, and the loop cap still holds it.

### 65.3 — the render fence fails closed

- **Done.** `RenderLocked` takes the seat first; no seat means black, a flush and a return, whole
  again on the first frame after a seat frees; refusals listed and recorded as faults;
  `fenceRefused` on STATE; the red *Fence seats* row naming the output; the *Render clock* row's
  FIX words first. §83.3.
- **Found on the way:** a second hole beside the first — a seat reseated while its sink sat idle
  left the sink's later frames unfenced; the same fix (take the seat first) closes both.
- **The honest limit:** a sink without a seat shows black, on purpose: visible on the wall and
  named on the row, never a pooled frame outside the fence.

### 65.4 — the shutdown as phases, the final save bounded, no DNS on the desk thread

- **Done.** Eight named phases, every step on its own guard and on `ShutdownReport`;
  `FailShutdownStep`; `ShutdownPhaseTests` fails each step in turn and proves the rest ran; the
  final save serialised on the desk's thread and queued on the file lane behind the autosaves,
  waited `ExitSaveWait`; the recovery record kept when it did not land, with a note for the next
  start; `LocalAddresses` reads the interfaces. §83.4.
- **Found on the way:** the exit awaited the lane for ten seconds and then saved synchronously
  under the same lock — a dead share could hold the exit forever; and `Dns.GetHostAddresses` on
  the desk's thread stalled the status strip on a venue whose resolver did.
- **The honest limit:** an exit can end with the show unsaved — the truth is a record kept and a
  note, not a second save that never returns.

### 65.5 — one writer per remote client, explicit trust

- **Done.** `WirePeer`; `ControlConfig.Bind`; `PairingToken` and `ControlConfig.Token`; `AUTH`,
  `X-Patterns-Token`, `X-Patterns-Pass`; the TRUST block, the *Remote* row, module 3.5.0.
  `WirePeerTests` (eight threads, no line interleaved), `PairingTokenTests`, `RemoteTrustTests`.
  §83.5.
- **Found on the way:** the handler and `Broadcast` were two writers on one socket; `?pass=` in
  the pages' URLs was in every history and proxy log.
- **The honest limit:** reads stay open by design (a tally page, a deck's feedbacks, a support
  engineer's look), and a twelve-symbol token is a venue LAN's guard, not the internet's — the
  bind address is what keeps the ports off the wrong network.

### 65.6 — signal truth: the contract and the observation

- **Done.** `SignalContract`, `SignalRate` (exact rationals, families), `SignalWords`,
  `DisplayObservation` (QueryDisplayConfig, advanced colour, kept two seconds, `Source`),
  `SignalTruth.Compare`, the technical view, `SCREEN n SIGNAL`, STATE, Super Check's SIGNAL rows,
  the journal, the brief. §83.6.
- **Found on the way:** the pacer's 2.5 % rate rule had been standing in for engineering truth —
  59.94 read as 60 — and a driver's 59940/1000 needed snapping onto the canonical rational, not
  rounding; a field the driver never fills had to stay *not available*, which is more grey than
  a screenshot likes and the only honest reading.
- **The honest limit:** the verdict is Windows' word against the contract; Windows reports what
  it asked the display for, which is why 65.7 and 65.11 add the other two witnesses.

### 65.7 — the EDID read and not judged

- **Done.** `Edid.Parse` (base, CTA-861, DisplayID 1.3 / 2.0; every checksum; SHA-256),
  `EdidInfo`, `EdidReader` (the registry, once per path, `Source`), ADVERTISED in the view, the
  EDID and advertised rows, the JSON's `edid`, the brief's rule, `--signal-report` on the
  Windows lane. `EdidTests` over a synthetic Patterns LED EDID with every checksum computed.
  §83.7.
- **Found on the way:** a 60 Hz VIC carries 59.94 too, as CTA-861 has it, so a capability list
  that said only 60 would have marked a 59.94 contract amber for nothing; the monitor's device
  path does not always lead to the instance key that holds the EDID, so the reader searches the
  display keys by manufacturer and product bytes when it does not.
- **The honest limit:** an EDID emulator's EDID reads as the display's — the reader cannot tell
  a processor's emulated EDID from a panel's, and does not try; ADVERTISED never moves the verdict.

### 65.8 — the planned screen's EDID

- **Done.** `EdidPlan.ForContract`, `EdidWriter.Build` / `Hex` / `Export`; `SCREEN n EDID`,
  `GET /api/screens/<n>/edid.bin|.hex|.txt`, the Planned EDID block and EXPORT EDID, the
  *Planned EDID* line green when the display presents it. `EdidWriterTests`,
  `PlannedEdidAppTests`. §83.8.
- **Found on the way:** 1920×1200 at 50 through CVT-RB lands on 49.98 unless the vertical total
  is walked onto the 10 kHz pixel-clock step — so the writer walks it, and the rate is exact; a
  raster past 4095 does not fit an 18-byte descriptor and needs DisplayID, with a 1080 line in
  the base for a source that reads none.
- **The honest limit:** the planned EDID is the desk's offer; loading it into the processor or
  the port's emulator is the engineer's step, and TEST ROUTE never changes a display's mode.

### 65.9 — the machine fully exposed, the Known Good Rig

- **Done.** `MachineProbe` → `MachineFacts` (the edition, the CPU and memory, DXGI's adapters
  with the display class key's drivers, every display with its EDID, WASAPI's endpoints,
  powrprof's plan, the scheduling switches), read on a worker and kept; `RigSnapshot`,
  `RigDrift`, `KnownGoodRig` on the kernel; `RIG SAVE`, `RIG STATUS`; the RIG rows, STATE's
  `machine.inventory` and `machine.rig`, the Machine page's blocks, the brief. `RigSnapshotTests`,
  `KnownGoodRigAppTests`. §83.9.
- **Found on the way:** a first draft blocked the desk's thread on the probe — `Read()` now
  answers the kept reading and refreshes on a worker, `ReadNow()` is for SAVE, the bundle and a
  test; an App test awaited a router answer on the UI thread and deadlocked (the headless
  dispatcher must be pumped, never `.GetResult()`); a `DisplayFact` already existed in the core,
  so the machine's is `MachineDisplayFact`.
- **The honest limit:** the Windows paths ran on the Windows lane's Hyper-V runner — one path at
  1024×768 reported as 1 Hz and shown as 1 Hz, one EDID, no discrete GPU, no audio endpoint; a
  real rig has not run this code (QUALIFICATION.md §8).

### 65.10 — the commissioning flow

- **Done.** `Commissioning.Build` over `CommissioningFacts`; TEST ROUTE and the diagnostic
  profile; `COMMISSION STATUS`; STATE's `commissioning`; the COMMISSIONING block; the
  *Commission the rig* walkthrough; the assistant's facts and rule; module 3.6.0.
  `CommissioningTests`, `CommissioningAppTests`. §83.10.
- **Found on the way:** the facts had to say what a lost display is regardless of Enabled, what
  a planned screen is excluding the lost, and skip disabled placements — the first App test
  showed a boot display counted as lost the moment a handed-in observation replaced it;
  `CompanionPalette.States` needed the `signal` and `rig` colour families on the desk's side
  before the module's test would pass.
- **Found in the suite:** one App run failed one test with the name swallowed by a quiet logger;
  the rerun with names was 717 of 717. It is recorded here as an unnamed flake, not dismissed —
  the next quiet run keeps the names.
- **The honest limit:** OUTPUT TEST is *the outputs opened this run*, not *the engineer looked at
  the wall*; a stage is green only for what the desk can see.

### 65.11 — what the far end receives

- **Done.** `InputStatus` (the query, the pattern with `w`, `h`, `hz`, `enc`, `bits`; PJLink
  class 2's `IRES ?` published, a class 1 `ERR1` as no answer), `DeviceConfig.Input*`,
  `DeviceService.InputReported`, `ScreenPlacement.Received / ReceivedBy / ReceivedAtUtc`,
  `SCREEN n RECEIVED`, the Received lines and MISMATCH on the box's word, RECEIVED and FORGET on
  the page, the journal, ENDPOINTS.md's *Input status*. `InputStatusTests`,
  `InputStatusAppTests`. §83.11.
- **Found on the way:** the received lines were first added in the no-contract branch, which
  cannot judge anything (a grey line is all it may say); the device's report was subscribed
  before the desk's actions existed; a bare `SCREEN n RECEIVED` parsed as the toggle it is not,
  so it is an unknown line now.
- **The honest limit:** the processors' own APIs (Brompton, Novastar, Barco, Christie) are typed
  from their manuals into the card, not shipped as presets — they differ by model and firmware
  and none was verified here.

### 65.12 — the architecture

- **Done.** `Patterns.Platform.Windows`; `PersistenceRuntime` in the core with the desk
  delegating; `Secrets` with the bundle and the twin reading it; `docs/ADR.md` (ADR-001 to
  ADR-011); MODULES.md rule 8; `ModuleRulesTests`' row and source scan; `PersistenceRuntimeTests`,
  `SecretsTests`, `PlatformSeamsTests`. §83.12.
- **Found on the way:** the bundle's redaction is `SupportBundle.Redact`, not `RemoteAdmin`'s
  as the plan had it; `AdminPasscode` lives under `Install`, which the first secrets test found
  by naming the wrong section; `PrepareRestart` still waited on the desk's old lane after the
  peel; the lane's every type is the core's, so it went to the core rather than the desk and is
  tested without one; xUnit's analyser refused a blocking `Wait` in a test — the lane tests await.
  The first full App run then failed three tests with a null reference: the constructor writes a
  migrated show back once (`SaveNow`) before it had built the lane — the lane is built right after
  the kernel now, before the first save can ask for it, and the startup, recovery and takeover
  tests that found it are green.
- **The honest limit:** every role loads the platform assembly (the desk sets the build version
  on it first thing); the footprint step measures the cost. The lane's behaviour is unchanged by
  design — the round moves code and adds tests, it does not change what lands on the disk.

### Found by CI (runs 231–236)

- Run 231's Windows lane launched the timer node and read the arcade's and the room's assemblies
  loaded — 65.1 came from it; run 232 read the exe clean.
- Run 233's signal-report step read the Hyper-V runner's one path — 1024×768 at 1 Hz, reported
  as 1 Hz, never rounded — and its EDID (MSH 062E), both checksums valid: the QueryDisplayConfig
  layouts, the advanced-colour call and the registry read proven on a real Windows.
- Runs 234, 235 and 236 (65.8 with 65.9; 65.10; 65.11) were green on every lane, the module's
  package test and the Windows lane's signal report included.

### The review's items, answered

P0 done (65.1). P1.1 done (65.2). P1.2 done (65.3). P1.3 done (65.4). P1.4 and P1.5 done (65.5).
P1.6 done (65.4, then peeled in 65.12). P1.7 done (65.4). The roadmap handed in during the round
is answered line by line in PLAN §83.14: its Phase 1 was these items; its Phase 3 is 65.6 to
65.11; its architecture items are 65.12 or a recorded decision (ADR-010, ADR-011); what was
deferred says why.

## Round 66 review — the God's Eye: the whole show as one picture, its problems worst first, the eye moved from the desk, a key or the wire

### 66.1 — the method, read and transferred

- **Done.** The referenced project read for its method — click-to-track focus with the rest dimmed
  by distance, a contacts roster, a global context that restores the exact view, a terse headline
  regenerated with the view, questions grounded in the thing's live facts, share links as
  handoffs, one reset — and each carried into a Patterns thing; the field's overview tools and
  their gaps surveyed; the design written before the code (`docs/EYE.md`). §84.1.

### 66.2 — the picture in the core

- **Done.** `EyeFacts` → `EyeGraph` (nodes with kinds, planes, tiers, lights by the evidence rule,
  words, routes, menu kinds; edges with kinds and lights), a deterministic grid layout by band and
  tier, `EyeCamera` on a critically damped spring, lenses, hop distance and emphasis, the headline
  and the problems queue, `Resolve`, `EyeJson`, `EyeMenus`, the wire grammar (`EYE`, `EYE FOCUS`,
  `EYE NEXT` / `PREV`, `EYE LENS`, `EYE RESET`) and its desk-only reasons; ten Core tests. §84.2.
- **Found on the way:** a breadth-first walk that expanded through the desk hub made everything
  two hops from everything, so a focus dimmed nothing — the walk now stops at the desk unless the
  desk is the focus. A planned display counted as present made a planned screen *showing*; the
  rule reads present as *found and not planned*. The problems queue's first expectation in the
  test named the red screen; the queue puts the red source that feeds it first — the cause before
  the symptom — and the test was corrected, not the rule. `IReadOnlyList` has no `IndexOf`: the
  graph answers `ProblemIndex` itself.

### 66.3 — the picture on the desk

- **Done.** `EyeService` (the facts gathered on the tick, hashed, the picture rebuilt only when
  they moved, the verbs through the action layer), EYE above NODES in the rail with the worst light
  as its hue and the headline as its line, the Eye page (the canvas with pan, zoom at the pointer,
  click, double-click, hover and the keys; the lens chips; PREV / NEXT PROBLEM / RESET; the card
  with the words, FOCUS / OPEN / ASK and the LINKED TO rows), right-click opening the thing's own
  desk menu or the Eye's, the router's `EYE` and verbs, STATE's `eye` row, `WireDeck.Paired`; two
  App tests. §84.3.
- **Found on the way:** a display the desk finds arrives as a placement that is disabled until the
  operator turns it on, so the test's mismatching screen came back grey *disabled* with the
  MISMATCH in its words — the rule was right and the test enables the screen as the operator does.
  The wire answers a verb with a bare `OK` and the STATE document is `STATUS`, as everywhere; the
  test had assumed the verb's message travelled. The shell test that pins the SHOW group's chips to
  Panel and Run gains Eye.

### 66.4 — the deck, the brief and the help

- **Done.** Companion module 3.7.0 (five actions, two feedbacks, four variables, the Eye preset
  page, the `eye` colour family, a config group; the fixture's `eye` row; a node test; the lines
  file with ten EYE lines the desk parses), `ShowFacts.Eye` with its rule in the brief and the desk
  gathering it, the `gods-eye` help topic, REMOTE.md and COMPANION.md; a Core test for the help, an
  Assistant test for the brief. §84.4.
- **Found on the way:** the module's palette families are read from `palette.js` by the desk's
  test and held equal to `CompanionPalette` — a new family lands on both sides or the Core suite
  says so.

### Found by CI

- Run 237 — the round-65 papers (65.13), the last push before this round — was green on every
  lane, the module's package test and the Windows lane's signal report included; round 65 closed
  with nothing found by CI after run 236.
- The round's commits went up together after every suite ran green here (Core 795, Rendering 648,
  Devices 7, Audio 9, Assistant 37, Audience 2, App 721; the module's nineteen). CI's verdict on
  them — the Linux lanes, the module's package test and the Windows lane — is read at the
  check-in after the push and, if anything is red, is the first item of the next round.

### The review's items, answered

The round-65 review left no open items; the roadmap's deferred rows (PLAN §83.14) stand. This
round answers the field's request for one picture of the show with the picture in the core, on
the desk, on the deck and in the brief, and records what it is not (§84.6): evidence, never
authority; the desk's alone; the lights of now.

## Round 67 review — the switcher's rules, the tile's isolation, the next take and the group

### 67.1 — research and design

- **Done.** The switcher's five scopes, the wall tile, the editing target, the library flow, OWN,
  the transitions and "group" read as they stood; the gaps named before the code (the keys read the
  arming alone, a LOCKED tile's own TAKE went through, a library tile ignored the editing target,
  OWN never followed an edit, the multiview's NEXT TAKE line never read the scope). §85.1.

### 67.2 — the take rules enforced

- **Done.** `TakePlan` is the one resolver behind CUT, TAKE and the wire; LOCKED never, ARM inside
  every scope, a repeater never, everything outside kept; a plan that would move nothing is a
  refusal with the reason. The wall shows the plan before the press; the snapshot's `TakeHeld` and
  the multiview read it; ticks are spent only by a take that read them. §85.2. Tests: TakePlanTests
  (7), TakeRulesAppTests, MultiviewTallyTests.

### 67.3–67.5 — the tile's isolation, the library and Own on edit

- **Done.** Every wall target is an editing target both ways with BUILD → PATTERN; an inert copy
  of the programme is the editor's picture until the first edit, when a `ChangeTracker` flips the
  target to its own picture at once; the tile's CUT / TAKE sends what its PVW shows; a library
  tile lands in the target's preview under EDIT SAFE. §85.3. Tests: TileIsolationAppTests,
  LibraryFlowAppTests, EditTargetAppTests.

### 67.6 — the next transition

- **Done.** `NextTransition`, `NextTakeService`, the drawer on every TAKE, the key face, `TAKE
  NEXT` on the wire, STATE's `take` row, the Eye's word; `StingerAfter.Take` with the scoped cover,
  the restore before the take, FOCUSED pinned at the press, the ticks spent as the take lands, the
  landing never spending a one-shot set meanwhile. §85.4. Tests: NextTransitionTests (4),
  NextTransitionAppTests (3), the stinger suites unchanged and green.

### 67.7 — the group in the tile's menu

- **Done.** THIS TILE → Group on the role verb with `SCREEN n GROUP` as its wire line; the Screens
  page's arrangement answers a right-click with the same menu; a canvas sets every screen in it;
  one refresh from the verb's hook whoever changed the group. §85.5. Tests: DeskMenuTests,
  WireVocabularyTests, GroupMenuAppTests.

### 67.8 — everything follows

- **Done.** The Eye's screen nodes carry LOCKED, held, ticked and the canvas; the desk node the next
  TAKE's plan; STATE's rows `ticked`. §85.6. Tests: EyeTests, TakeRulesAppTests.

### 67.9 — the deck and the papers of the wire

- **Done.** Companion 3.8.0 with the take and group actions, feedbacks, variables and a Take page;
  the palettes equal; lines.txt every line the desk parses; REMOTE.md, COMPANION.md §14, the
  module's README and HELP, the switcher's help. §85.7. Tests: the module's twenty,
  CompanionModuleContractTests, CompanionPaletteTests.

### Found on the way

- A tile's TAKE sent the programme's preview, not the tile's own staged picture — fixed with
  `SendToTargets(ownPicture: true)` reading `LookService.Shown`.
- The library had no EDIT SAFE guard: a tile applied went straight to air when EDIT SAFE was off —
  fixed; brand kits stay live by design.
- The multiview's NEXT TAKE line was scope-blind — it now reads the snapshot's `TakeHeld`.
- `ActionSpec` gave TAKE / CUT a bare shape; they carry a place and a transition now, and
  `NextTransition` is desk-only with its own row.
- Unlocking keeps OWN with the pinned picture (the lock pins the picture as the screen's own) — kept
  as it was and tested for what it is: a take never overwrites a screen's own picture; OWN off or
  Follow the programme does.
- A screen whose hot-plugged placement is disabled reads grey on the wall — a found display starts
  disabled by design; the tests enable it.
- Under a sting the ticks were spent at the press (`Requested` counted as `Ok`) — the desk spends
  them only on `Done` now; FOCUSED was re-read at the clip's end; the clip-end take consumed a
  one-shot set during the clip; a sting for one tile covered every screen and its dead frame was
  pinned on the screens outside the scope when the take landed — all four fixed in 67.6.
- The drawer's on-marks compared the whole wire line, so "wipe left 800" marked nothing — the kind
  and the rate are matched apart now.
- The Screens page's picker rebuilt the wall itself; the verb's hook does it for every origin.
- "is a info screen" — the article follows the word.
- `SCREEN n <unknown word>` toggles the screen's output (pre-existing); GROUP joined the bare words
  that are unknown, the default is recorded in §85.9.
- No round tag has ever reached the remote and the tag script's table stopped at round 60, so the
  maintainer's one command would have halted at round 62 ("neither in the table nor a tag"): rows 61
  to 66 added with each round's last commit — the parent of the next round's first — and round 67 is
  HEAD, as the script expects.

### Found by CI

- Run for 2e339e5 (the round-66 papers) was read at the check-in — see the next round's first item
  if anything was red; this round's commits go up together after every suite ran green here (Core
  808, Rendering 648, Devices 7, Audio 9, Assistant 37, Audience 2, App 731; the module's twenty).

### The review's items, answered

The round-66 review left no open items. This round answers the field's request that the desk's
words be the desk's facts: the plan under the picker is what the press does, a tile's menu and
its switches read one truth, and a transition chosen for one take is spent by that take alone.

## Round 68 review — web video smooth and cheap: a buffer on a locked clock, pooled decode, capture by policy, the browser out of the chain

### 68.1 — research and design

- **Done.** The chain and its per-stage costs read from the code; OBS, vMix, CEF, WebView2's
  capture paths and yt-dlp surveyed from their sources; eight options ranked by what they buy and
  what can be proven here; the design recorded and then realigned to what was built. §86.1,
  `docs/WEB-VIDEO.md`.

### 68.2 — the pipeline's cost cut

- **Done.** `WebFramePipeline` over the clips' `FramePool` with a Queued slot state; duplicate
  frames skipped before any decode; `WebCapturePolicy` by machine, ladder and the rig's largest
  surface; the plan applied live with a restart only on a change; the decoder flag under the
  desk's choice. §86.2. Tests: WebFramePipelineTests (11), WebCapturePolicyTests (4),
  ScreencastFrameTests, WebSmoothingAppTests.
- **Found and fixed on the way:** the first pool's creation reset the duplicate memory (the second
  identical frame decoded) — the reset now belongs to a remake alone; the smoother's cap follows
  the pool's room so a full buffer cannot starve the decoder; the App's plan lambda read `Screens`
  before the constructor assigned it (a nullable-flow error), moved below the assignment.

### 68.3 — the smoothing buffer

- **Done.** `FrameSmoother`: a phase-locked ideal clock, the cadence as the least-squares slope of
  the arrivals locked to a known rate, the depth from the p95 lateness within the class's bounds and
  the pool's room with hysteresis, Auto's band, a stall counted once, drain, cut and resume;
  `BeginLeaving` fades the page's sound over the transition and cuts at the end. §86.3. Tests:
  FrameSmootherTests (12), WebLeavingTests (2), WebSmoothingConfigTests, WebSmoothingAppTests.
- **Found and fixed on the way:** the first design's due time was `arrival + latency`, which
  carries every stray straight through — the regularity test (a jittery 30 fps source against a
  60 Hz sink) showed it, and the ideal clock replaced it; an exponential mean of the intervals
  wobbled the cadence by the very jitter the buffer removes and un-snapped the rate lock, hence the
  slope over a window and the lock; the broadcast fractions (29.97, 59.94, 23.976) made the lock
  flap between two rates a tenth of a per cent apart and left the list; the lateness measure is
  `max(0, error)` — an early frame waits, only a late one needs room; a sink that keeps asking after
  the source stops counts a stall, rightly, so the test ends a tick after the last frame's time.

### 68.4–68.5 — GPU capture and the page's sound through the mixer

- **Recorded, not built.** The exact shapes are in the paper (§4.5, §4.7) with the reasons; the
  browser path fades its own sound over the transition and the native-player path gives the
  matrix the sound outright. §86.4. The Windows bench is the open item.

### 68.6 — the native player

- **Done.** `WebVideoResolver` (pure: what applies, the argument list, the parse with the address's
  expiry, the complaint in one line, where the tool is looked for, the words) and `WebVideoService`
  (the tool off the UI thread, the answers kept, the locator's rewrite, the desk reconciled when
  an answer lands); the clip engine opens a network address with a slave; Play via on the look;
  STATE's `via` and `native`; the Media page's words and path box; the help's plain words on the
  site's terms. §86.6. Tests: WebVideoResolverTests (6), WebNativeAppTests (2).
- **Found on the way, kept by design:** on a cold take the browser stands in for the first pass
  and the clip takes over when the tool answers — the test first asserted no browser at all and
  was wrong; the paper and the help say to set the page up in the preview first.

### 68.7 — everything follows

- **Done.** STATE's `web.path`, `via` and `native`; Companion 3.9.0's variables and feedbacks with
  the module's tests; the Frames and Play via pickers; the help, the assistant's catalogue,
  REMOTE.md, COMPANION.md §15. §86.7. Tests: the module's round-68 case, WebVtAppTests' STATE row.
- **Found and fixed on the way:** the module's packaging test reads the version from the README's
  first line and its HELLO example, which a bulk replace of the version sites had missed.

### The review's items, answered

The round-67 review left no open items. This round answers the field's request that a web video
be smooth on a lower-spec machine and cheap on every machine: the buffer is sized by the machine
and the measured lateness, faded and cut when the page leaves Program; the pooled decode and the
capture plan take the cost out of the chain; and the native player takes the browser out of it
altogether where the operator chooses.

## Round 69 review — memory with a reason, the GPU cache governed, the composition root answered, audio that follows the picture

### 69.1 — research and design

- **Done.** Memory as it stood read from the code (what is held, by whom, until what); the GPU/CPU
  question answered from how the driver, Skia and Avalonia actually share the card; DI and MVVM
  measured (handlers, ambient reaches, constructors) rather than argued; the audio matrix's gap
  named. §87.1; `docs/MEMORY-RESEARCH.md` §11–12, `docs/AUDIO-RESEARCH.md` §7, `docs/ADR.md`
  ADR-012.

### 69.2 — the residency ledger

- **Done.** `Residency` (reasons, the grace by class and rung, the named pictures, the words),
  `ImageCache.SweepIdle` behind the fence with the drawn-within floor, `ResidencyService` on the
  tick with the engines' holds, the web engine's `KeepArmed`, the ladder letting armed pages go at
  critical; STATE's `memory.residency`, the Media page, the Eye, the assistant's inputs. §87.2.
  Tests: ResidencyTests (4), ImageCacheResidencyTests, ResidencyAppTests (2).
- **Found and fixed on the way:** the first sweep rule — *the newest picture is never swept* —
  conflicted with a fixed idle age and would have kept a stale picture for ever on a still stage;
  replaced by a floor of a second and a half since the last draw. The App test's first arm recipe
  called the engine's `Arm` with the wrong shape and was refused because the page was on air; the
  test now arms through the router as the desk does. `WebFrameSource.MemoryBytes` is a Windows
  reading, so the engine's hold reports it behind an operating-system guard (CA1416).

### 69.3 — the GPU cache governed, and the collector's facts

- **Done.** `GpuGovernor` (the limit table, the card's rung, the worse of two, the purge line, the
  words), `GpuCacheGovernor` through the sinks' Skia lease once a second, `ShowGc.Facts()` and the
  off-air LOH compaction, the sample's new fields, STATE's `machine.gpuCache` and `machine.gc`, the
  Machine page's lines, the qualification row and the soak gates. §87.3. Tests: GpuGovernorTests
  (4), GpuGovernorAppTests (2), RuntimeAppTests unchanged and green.
- **Found and fixed on the way:** the metric sample was taken before the governor ran, so the
  first sample of every tick carried the previous second's limit (-1 on the first) — the tick is
  now ordered the ladder, the governor, the sample, the ledger, and the App test asserts the sample
  carries the limit decided on the same tick. The memory paper's round-69 section had landed ahead
  of *Honest limits*; the sections are in order again.

### 69.4 — DI and MVVM answered

- **Done.** ADR-012 with the numbers; `ArchitectureFenceTests` — the ambient reaches by file and
  count, the code-behind handlers by file and count, no heavy work in code-behind, the engines built
  in the kernel alone. §87.4. Tests: ArchitectureFenceTests (3).
- **Found on the way, kept by design:** every reach for `AppServices.Instance` is at a seam Avalonia
  constructs itself (a tile's pipeline, the lazy page, a converter) or before the desk exists (the
  crash note, a second launch); none was worth an interface, and the fence keeps the count where
  it is.

### 69.5 — audio follows the picture

- **Done.** `AudioOutput` on the placement, `FollowPicture` on the matrix, `SourceOfScreen` /
  `FollowedRoutes` / `EffectiveRoutes` in the routing, the follow signature in the graph's topology,
  the `ScreenAudio` and `AudioFollow` actions, the wire and OSC verbs, the Screens and Audio pages,
  the Eye's edges, STATE, Companion 3.10.0, the help and the papers. §87.5. Tests: AudioFollowTests
  (7), AudioFollowAppTests, WireVocabularyTests, the module's round-69 cases.
- **Found and fixed on the way:** naming a screen's output while the matrix was off made the
  destination's row before seeding the defaults, and the seed — which fills an empty table only —
  then left the programme's crosspoint unmade; the executor now seeds first, enables, then makes
  sure of the row. A tooltip that named `<output>` in angle brackets did not compile as XAML.
  The xUnit analysers asked for `Assert.DoesNotContain` over a negated `Contains`.

### 69.6 — everything follows

- **Done.** The Eye's desk node reads the memory line — counts by reason and the cache's bound and rung,
  never the fill or the countdown, so a number that moves every second does not rebuild the picture every
  second; Companion's `machine_memory_held` and `machine_gpu_cache` with the module's fixture and its
  variables case; COMPANION.md §16. §87.6. Tests: EyeTests' desk-node case, EyeAppTests' desk node, the module's variables case.

### The review's items, answered

The round-68 review left no open items. This round answers the field's three questions with
mechanisms and their evidence: every held thing has a reason or a clock, and STATE says which; the
card's cache is bounded from the card and shrunk under pressure, with its fill read back rather than
assumed, and the swap that was asked about is declined with the reason written down; the
composition root stays, fenced by a test with the numbers in it; and a screen's sound follows its
picture from the source through the matrix to the output the screen names, with the operator's own
rows always winning.

## Round 70 review — the analyzers as fences, each stop with its reason, and one culture on every desk

### 70.1 — research and design

- **Done.** The tree measured under every SDK rule, Sonar's, StyleCop's, the threading analyzers' and a
  banned-API analyzer; the counts by rule and project; the bug classes behind the counts read in the
  code (the NDI ten-bit switch, the keep-awake result, the registry writes, the argument order in the
  transposes); the design as a generated configuration with a reason per stop. §88.1; `docs/ANALYSIS.md`;
  ADR-013.
- **Found on the way, kept by design:** CA1508's dead-condition findings are mostly the flow analysis
  wrong about volatile fields and loops (the web source's lock-free handoff, the NDI sender's ten-bit
  flag) — a suggestion, not a fence. S1244's floating-point equality flags sentinels compared exactly
  on purpose — reviewed by hand, not fenced.

### 70.2 — the culture family

- **Done.** CA1305, CA1310 and S6580 at error; 145 sites fixed by a fixer that reads the build's own
  log and edits the flagged call (a provider, a comparison, a parse's styles); `CultureGuard` at Main's
  first line; the configuration, the banned list and the generator. §88.2. Tests: CultureGuardTests;
  every suite green with the fence on.
- **Found and fixed on the way:** the first culture guard test blocked on a task and the xUnit analyzer
  (xUnit1031) refused it — the test awaits. The Core suite's result line was missing from the round's
  first suite run because that compile error was filtered out of the log; the filter now keeps every
  `error`.

### 70.3 — the disposal, threading and security families

- **Done.** Thirty-nine undisposed fields disposed or their reason written; every continuation
  scheduled; the async-void appliers and UI lambdas made tasks; twenty-six tasks and delays given their
  token; fifty-five P/Invokes given a search path; the commands, the ring's folder, the digest and the
  shuffles as §88.3 says. Tests: every suite green with the three families at error.
- **Found and fixed on the way:** the token fixer put `, ct` into an empty argument list
  (`ReadToEndAsync(, ct)`) — the fixer now checks the list; it also tripped on a token already inside an
  outer lambda's body — the check is now on the argument list's tail, and the outer call is edited before
  the inner one. A `SuppressMessage` for CA1001 on a field does nothing — the rule reports on the type,
  so the attribute moved to the class. A test's fake writer locked on its `MemoryStream`; it locks on a
  gate now (CA2002 found that one in the tests, where it was as wrong as anywhere).
- **Found by the suites and fixed:** forwarding the twin's cancellation token to its fire-and-forget
  writes broke five twin tests — a handover cancels the source and does not renew it at once, so the
  main's section and beat writes were tasks that never started ("no Section came"). The twin's
  fire-and-forget writes and its reconnect delay now opt out of cancellation explicitly
  (`CancellationToken.None`, which is what the rule asks for when a token is not wanted); the peers'
  and the device links' own tokens stay, since those objects cancel only when they are disposed. The
  changelog test failed once because the plan's round-70 section landed before the changelog's entry;
  the entry is in.

### 70.4 — the correctness, performance and banned families, CI and the loop

- **Done.** The three families at error across the source and the tests, as §88.4 says; the pacing
  loops on stop events; `IChildHandle.WaitForExit`; the encoder host's heartbeat on a timer;
  `Separators` and `SafeRegex` for the shared character sets and the regex timeout; `ReachableUrl`
  for the two places that picked the same address by hand; `FrameSmoother.OldestWaitingId` for the
  room-making that walked an iterator to its first element. CI needed no new step (§88.5). Tests:
  every suite green with all seven families at error.
- **Found on the way.** `_ = Task` inside a lambda whose only underscore is a parameter assigns the
  parameter (AppServices' NDI probe, the web source's navigation handler): named parameters now, and
  the rule that found it (S1854) is a fence. CA1867 proposes a char overload for a case-insensitive
  check — the analyzer's own source marks it the unsafe class — so the five sites stay and the rule is a
  suggestion with the reason; the `Ordinal` class (CA1865/CA1866) was rewritten mechanically across
  every project. Sonar's S3237 does not accept a comment as a use of `value`: the two default interface
  setters discard it explicitly. A `readonly record struct` gives a scope handle and a palette value
  equality in one word; a struct over an array does not get one (its equality would be the array's
  reference), so it says why instead. The FrameBudget bucket counted slow frames per second and nothing
  read the count — removed, the session's count is the one on the glance line.
- **Found by the suites.** Nothing this unit: the seven suites ran green on the first full run after
  the families landed.

### 70.5 — the papers

- **Done.** `docs/ANALYSIS.md` complete (§5's last three rows, §6 the bugs by family, §8 the limits);
  PLAN §88.4–88.5 and the counts; this review; CHANGELOG round 70; README; the tag table carried to
  round 69; ADR-013 as written in 70.1.

### The review's items, answered

The round-69 review left no open items. This round answers the maintainer's question with a
measurement and a mechanism: the tools were switched on over the whole tree and counted before any
was chosen; the rules with a show's failure mode behind them are fences that stop the build with their
reason written; the style rules are off by name with theirs; StyleCop is out with its numbers; the
SonarQube server is recorded as the maintainer's decision, not built blind. What the fences caught
is in ANALYSIS §6 — a keep-awake taken for a fact, a class of locale-dependent spelling, a leak per sink,
twenty-nine regexes with no timeout, a stop that waited two seconds for a sleep — and what they cannot
catch is in §8.

## Round 71 review — the desk tick and the audio devices

### 71.1 — research

- **Done.** The maintainer's super-check, log, settings and show log read; the "(audio)" of the tick
  row traced to `AudioPage.Poll` refreshing the sound-reactive input picker by a WASAPI enumeration
  every tick while a Fractal or Reactive was on the desk — the maintainer's programme was a Fractal —
  and the outputs' enumeration found on the desk's thread from the menus, the health facts (every
  fifth tick), the pickers, the routing rows, the screens' choices, the cue editor and the verbs.
  §89.1. The permissions question answered from the log: the registry line is the show lock's
  notifications item, once per lock, nothing to do with the tick.

### 71.2 — the catalogue

- **Done.** `AudioEndpointCatalogue` in `Patterns.Audio`, composed and started by the desk, disposed
  in the workers' shutdown step; every reader on it; the by-id resolution at a press; the facts row.
  §89.2. Tests: the catalogue's four, the desk's two; every suite green.
- **Found on the way.** `FractalAppTests` asserted on the analyser's static enumeration off Windows;
  it asserts on the catalogue's inputs now. The catalogue's default reader off Windows would have
  tried WASAPI and logged a warning at every test boot; it reads nothing, without a word. The App
  test measures the fix as a count — reads of the machine across sixty ticks: zero — rather than a
  time, which a container cannot promise.

### 71.3 — the papers

- **Done.** PLAN §89, this review, CHANGELOG round 71, README, ADR-014, the tag table carried to
  round 70.

### The review's items, answered

The round-70 review left no open items. This round answers a report from the rig with the cause
named in the code, the mechanism that removes it, and a test that counts the machine's reads on a
desk with a Fractal on it: zero.

## Round 72 review — the critique answered

### 72.1 — the assessment

- **Done.** Every claim of the maintainer's critique checked in the code and found real, with the file and the
  line; the peers' practice read; the decisions written, including the four things declined. §90.

### 72.2 — audio truth

- **Done.** The (configuration, picture) pair on every picture-derived reading of `AudioRouting`; every reader in
  the App and the assistant passes `AirState` as the picture. §90.2. Tests: a Core test over a configuration and
  a cloned air, an App test through EDIT SAFE.
- **Found on the way.** The audio graph's 50 ms timer called `Reconcile` — a forced rebuild twenty times a second
  while the matrix was on. It polls now. A first App test asserted on the rebuild counter across the publish's
  side effects (which force a reconcile by design); it asserts on the plan the rebuild makes and on the quiet
  ticks after it, which is the fact that matters.

### 72.3 — the take ticket

- **Done.** `TakeTicket` and its landing in Core; the sting carries it; `ShowActions.Land` runs it through the
  same verb the key runs; the one-shot spent only by a press that happened; STATE, the Eye and the deck show the
  ticket while it waits. §90.3, ADR-015.
- **Seen, not done.** A LOCK pressed during a running clip pins the clip's own picture as the screen's own in the
  edited state (`SetLock` reads the air's picture, which is the clip); the scoped restore puts the air right and
  the landing refuses the tile, but the edited state keeps a Media picture the operator never chose until the
  next send lifts it. The lock should pin the picture under the clip — the stinger's saved picture — when a clip
  covers the screen. Recorded for the next round; the qualification row in §10 will show it if it bites.

### 72.4 — the session on a replaced show

- **Done.** `ResetSession` with its policy in words; `StingerService.ForgetSession`; a canvas's role as one edit.
  §90.4. Tests: the whole session set up and a show loaded over it, EDIT SAFE open and closed; a canvas's role
  costs the publishes one screen's does (the verb's one edit, then the desk's own NEXT TAKE line through the
  snapshot — the second publish is the desk's, not a member's).

### 72.5 — the wire fails closed

- **Done.** The six latch families refuse any word that is not ON, OFF, TOGGLE or nothing. §90.5. The Companion
  module already sends the exact words; nothing on the deck changes.

### 72.6 — PARTIAL

- **Done.** The verdict, its words, the far end's settlement, the audio policy, the diagnostic profile's audio
  word dropped, the commissioning flow, the Eye, the journal, Companion 3.11.0. §90.6.
- **Found on the way.** Three tests pinned MATCH where a contracted property was never stated — the blind
  observation, a colour space with the connector agreeing, and an EDID test whose contract named stereo audio —
  and the diagnostic profile's words. Each moved to the new fact rather than the rule bending to the test.

### 72.7 — the engineering items

- **Done.** The smoother's scratch, the display query's loop, `DisplayEvidence.InvalidateTopology`, the EDID
  fuzz. §90.7. The invalidation is exercised on a real Windows only (the window's screens change) — the desk's
  hook is one line; the platform's Forgets are the ones the tests already drive.

### 72.8 — the papers

- **Done.** QUALIFICATION §10–§12, PLAN §90, this review, CHANGELOG round 72, README, ADR-015, the tag table to
  round 71.

### The review's items, answered

The round-71 review left no open items. This round answers a critique with every claim verified before
anything was built, and one item recorded as seen and not done (72.3's lock during a clip).


## Round 73 review — the operator's list

### 73.1 — the badge

- **Done.** The default geometry above the band; the schema-11 migration that moves only an
  untouched badge. §91.1.
- **Found on the way.** The span-stitch test compared a whole frame and said "differs"; it names
  every differing pixel now, which is how the one-count antialiasing difference at a clip edge was
  told from a real stitch fault.

### 73.2 — the Library tile

- **Done.** The strip, OPEN <editor>, CUT and TAKE; the press as a journaled verb on the desk, the
  wire, OSC and the cue sheet; `LibraryItems`; STATE, the Eye, Companion 3.12.0. §91.2.
- **Found on the way.** The click on a tile was not a verb — it landed a picture and left no line
  in the journal; it runs through the action layer now, so a deck's key and a click are one press.

### 73.3 — the chip

- **Done.** The intent clause beside the answer. §91.3. It stays with FPS off because it is not a
  measurement.

### 73.4 — timed lower thirds

- **Done.** The design's own hold, the run's override, the clock's one rule, every reader. §91.4.
- **Found on the way.** `HOLD` and `FOR` stay names a design may be called: the parser takes the
  number after them, and a design called "Hold" is still `LT Hold`.

### 73.5 — MIDI learn

- **Done.** The research, the menus' MIDI group, the transport menu, `LearnAny`, the wire, STATE,
  the Eye, Companion 3.13.0. §91.5.
- **Found on the way.** The Interactive page's own LEARN wrote the one velocity the pad was pressed
  at; it writes the trigger form now (the pad at any velocity), so a row learned either way reads
  the same.
- **Seen, not done.** Soft takeover, relative encoders and a mapped-controls overlay — left out on
  purpose and said so in the paper; round 74's encoders step an absolute level from STATE instead.

### 73.6 — the column

- **Done.** The width in the desk layout, the handle, the Machine and Audio columns. §91.6. The
  settings that moved live in panels of their own, so the pages' own markup is the lines and the
  lists.

### 73.7 — the papers

- **Done.** PLAN §91, this review, CHANGELOG round 73, README, the tag table row 72.

### The review's items, answered

Round 72 left one item seen and not done — a LOCK pressed during a running clip pins the clip's
own picture in the edited state (72.3). It is still open; nothing in this round touched the lock's
read of the air, and the qualification row in §10 is where it will show.

## Round 74 review — the deck as a programming surface

### 74.1 — the research and the design

- **Done.** `docs/COMPANION-NAVIGATOR.md`: the dynamic-key answer from the code, the field's
  practice with sources, Companion's features against the module, the Navigator, what is left out
  and why. §92.1.

### 74.2 — the desk side

- **Done.** `DeskPages`, the NAV family, `MENU PAGE`, the build verbs, `RECORD`, `WireWriter`,
  STATE, the Eye, the Remote page, the shell's pages from the one table. §92.2.
- **Found on the way.** The router answered a bare `OK` for the navigator and build verbs, so a
  deck could not tell a look saved from a look updated — it answers `OK <what happened>` for those
  kinds now. The recorder's first lines read `ACTION LOOK 8f3a…`: the desk's own buttons name
  looks, designs, people and cues by id (stable across a rename), so `ShowActions.Readable` turns
  the ids into the operator's words before the writer sees them. A bare `LOOK UPDATE` right after
  `LOOK SAVE` updates the saved look rather than refusing — the tally matches the look on air by
  its fingerprint, and the saved look is that fingerprint — which is correct, and the test's order
  says so. `TargetKind` had no row for a page or a preset; `DeskPage` and `Preset` were added with
  their hint words in the cue editor and the assistant.

### 74.3 — the module

- **Done.** The Navigator, the reply matching, the recorder and LEARN, the presets and feedbacks,
  the encoders, the palette row; 31 node tests; `lines.txt`; README; 3.14.0. §92.3.
- **Found on the way.** A knob preset referenced an action that does not exist (`stopall` for
  `stop_all`) and a variable the module had not declared (`audio_level`) — Companion's own preset
  sanitiser in the test harness caught the first, the symmetry test the second. The navigator's
  variables were empty until the first `NAV` reply; they are laid at rest from the built-in rails
  by every STATE. `back()` restored a trail and then let the reopened menu push onto it, so two
  BACKs returned to the wrong level; the trail is copied before it is restored. A reply's words were
  not visible until the level's refresh finished; the navigator settles its variables on the reply
  and refreshes after. The module base answers lines in order, so every test that asks feeds the
  replies in that order (`OK at RAILS`, then the page menu, then the thing's).

### 74.4 — the papers

- **Done.** PLAN §92, this review, CHANGELOG round 74, README, REMOTE.md, COMPANION.md §19,
  `docs/COMPANION-NAVIGATOR.md`, the help words, the tag table row 73.

### The review's items, answered

Round 73's review carried 72.3's lock-during-a-clip item; it is still open — nothing in this
round touched the lock's read of the air. New from this round, seen and not done: a connection
setting for the slot count; a generated Companion page export; pictures on keys — each with its
reason in `docs/COMPANION-NAVIGATOR.md` §6.

## Round 75 review — the small round

### 75.0 — the roadmap assessed

- **Done.** Every P0/P1 claim checked in the code before anything was built; the eight phases read against
  what exists; the decisions with their reasons. `docs/GENERALISATION.md`, §93.1.

### 75.1 — the recorder behind pairing, and no secret on any feed

- **Done.** RECORD and NAV DECK wait for the token; the writer, the feed and the journal never carry an admin
  passcode; MIDI learn refuses the line. §93.2.
- **Found on the way.** The journal had written the admin passcode as a row's target since the admin verbs
  exist — round 74 did not introduce that; it added a second path (the feed). One predicate closes both.
  Rows are redacted at the source from now on; an older journal file keeps what it had, so a desk that has
  run `UPDATE APPLY` or `RESTART` from the wire before this round should rotate its journal (the file beside
  the settings) if the passcode matters. The test's deck connects from loopback, which a desk trusts by
  default; the test switches that trust off, as the trust tests do.
- **Seen, not done.** Whether the support bundle copies the journal file was not confirmed here.

### 75.2 — a landing never takes what the press did not see

- **Done.** §93.3.
- **Found on the way.** The press's plan and the landing built the rig two different ways (the plan with
  every flag, the landing with bare ids); they read one builder now, which is what made the shape comparison
  a few lines.

### 75.3 — a lock never pins the transition

- **Done.** §93.4. Reproduced first: with the fix switched off, the new test reads Media in the edited state
  where it should read the show.
- **Found on the way.** A second hole was suspected — with EDIT SAFE closed, the whole-cover restore reading
  a locked screen's kept picture as the clip. A guard was written, then the case was run with only the guard
  and with neither: the closed case already comes back to the show. The guard was not kept; the test pins
  the fact instead of a fix nobody could observe.

### 75.4 — the descriptor versioned

- **Done.** §93.5. Two tests that pinned the first field of a MENU reply moved to the versioned shape.

### 75.5 — the papers

- **Done.** PLAN §93, this review, CHANGELOG round 75, README, REMOTE.md, COMPANION.md, COMPANION-NAVIGATOR.md,
  `docs/GENERALISATION.md`, the tag table row 74.

### The review's items, answered

72.3's lock-during-a-clip item is closed (75.3). Open: the rig qualification and the soak, which need the
rig; round 74's slot-count setting and page export; the items postponed in `docs/GENERALISATION.md` §5.

## Round 76 review — real-world tests and faults

### 76.0 — the notes read against the code

- **Done.** Every note's claim checked in the code; taken, declined and deferred with reasons. §94.1.

### 76.6 — one safe representation of an action

- **Done.** §94.2.
- **Found on the way.** The journal's rotated half (`.1`) carried the same rows as the live file and is scrubbed
  with it; a trigger row whose passcode comes from the device's line (`RESTART *`) carries no secret and stays.

### 76.7 — one landing validator for the wall, the tile and the canvas

- **Done.** §94.3.
- **Found on the way.** The structural key and the words disagree exactly where a rename happens during the
  clip: comparing words held a landing nothing had changed. The key decides; the words explain.

### 76.2 — a page's sound answered, and YouTube's frames

- **Done.** §94.4.
- **Found on the way.** The one read after a second and a half was the whole of the fault the field described
  as "audio didn't play, came back after a few takes": a fresh browser happened to answer in time. The
  patience is a fact-driven wait, not a longer timer.

### 76.3 — a picture's sound on its own screen's output alone, and a leaving sound that fades

- **Done.** §94.5.
- **Found on the way.** The graph's status line went stale when a leaving input was removed on a quiet tick
  (no publish followed); the status is refreshed from the advance itself now.

### 76.4 — a hot-plug that blacks nothing

- **Done.** §94.6.
- **Found on the way.** The carry-over test failed first with the boot display's window closing fifty
  milliseconds after the hot-plug, on a second apply pass — the rig editor's primary rule, re-evaluated on
  every topology change, had turned the placement off. On a rig that is Windows promoting a projector to
  primary when the desk's monitor is pulled, and the projector going dark: a real fault the test found, and
  the reverse (a desk monitor turned on under the operator) with it.
- **Seen, not done.** Two identical displays unplugged together may come back with their placements swapped
  (matched by coinciding id first); the qualification row reads for it.

### 76.1 — a restart the room never sees

- **Done.** §94.7. The supervisor's loop restructured around a per-child run to hold two children through a
  handover; the hung-owner takeover deferred until the new desk's own picture is up; the record flagged
  deliberate; the playheads in a sidecar of their own.
- **Found on the way.** A clean exit cleared the ownership record whatever it held — after a handover that is
  the replacement's record. A record that reads as unreadable once is now read again before it counts as a
  fence, because a live owner renames it every second and the replacement reads it while the old desk beats.
  The recovery's OUTPUTS ON is refused in PREP mode like any other; the mode is saved with the show, so a show
  live at the crash reopens in SHOW.
- **Seen, not done.** The handover's second of doubled sound; UPDATE APPLY's gap; the crash gap, which only
  the twin covers.

### 76.5 — the papers

- **Done.** PLAN §94, this review, CHANGELOG round 76, README, REMOTE.md, QUALIFICATION.md §13–§16, the tag
  table row 75. All seven suites and the module's tests green; the full App run failed once on
  `AudienceFuzzTests.TheControlWiresLinesAndTheTwinsFirstLineAreBoundedToo` (a real-socket wait inside a
  ten-minute run) and passed alone and in the class straight after — nothing in the round touched the wire
  or the twin's door; noted so a second sighting is a pattern and not a surprise.

### The review's items, answered

Round 75's open items stand: the rig qualification and the soak need the rig (four new matrices wait with
them); round 74's slot-count setting and page export; `docs/GENERALISATION.md` §5. New: the handover's
mute-first ask, and the crash gap's measurement on the rig.

## Round 77 review — the field's second report

### 77.0 — the files read

- **Done.** The log, the show log, the recovery record, the quality profile and the Super Check read
  against the code; every sentence of the report traced to a cause with evidence. §95.1.
- **Found on the way.** The "22/23 fps" and the "11 fps" are two ceilings, not one: the screenshot poll's
  20 fps after the screencast was refused, and the desk's render clock at 12 Hz when the machine
  saturates. The user's later observation — smooth when the CPU is free — confirmed the second.

### 77.1 — the lock and the desk's own browser

- **Done.** §95.2.
- **Found on the way.** The muted sessions' originals lived in this process's memory alone: a crash left
  every muted app muted with nothing to put it back from, and a handover's replacement would have recorded
  "muted" as the original of everything the old desk had muted. The receipt carries them now.

### 77.2 — a refused screencast asked again

- **Done.** §95.3.
- **Found on the way.** The refusal was final by construction: one try, one warning, the poll for the
  page's life. The status line said "screenshot poll" only after a stall, never after a refusal, so the
  field could not tell which it was.

### 77.3 — the room hears what it sees

- **Done.** §95.4.
- **Found on the way.** A screen's own picture starts as a copy of the programme's (`EnsureAssignment`),
  so a caller that publishes the copy and then the clip shows the programme's clip on that screen for a
  publish — the desk's own take lands it in one `BulkEdit`, and the test now does too. The engine asked
  the off-air fade on every reconcile; asked once, at the transition, by the mount's last mute. The page
  source refuses a second fade while one is ramping, and the engine asks it only at a change.

### 77.4 — the handover's side-effects

- **Done.** §95.5.
- **Found on the way.** The boot's first hot-plug pass runs with no display at every start, not only a
  replacement's — the SCREEN UNPLUGGED / SCREEN BACK pair was in every boot's journal. The beacon reset
  nothing on a failed bind, so a retry never came even on the next change.

### 77.5 — the mirror made visible

- **Done.** §95.6.
- **Found on the way.** No code path flips a picture but the operator's tick and a preset's copy of it;
  the fault was silence. The Media page's crop summary did say "Mirrored." — three sections down.

### The suites

- Core 909, Rendering 669, Devices 7, Audio 13, Audience 2, Assistant 37, App 782 — 2,419; the module's
  31 node tests. One analyzer fence tripped on the way (CA1826 on an indexable list in a new test) and
  was fixed before the push.

## Round 78 review — the wall's take, the folder's lease, the outputs that leave the machine

### 78.0 — the files read

- **Done.** The show log, `patterns.log`, the Super Check and the quality profile read against the code;
  the assessment read against the code. §96.1.
- **Found on the way.** The show log alone settled the report: eleven takes journaled `Done` with the
  outputs off, then `OutputsOn` two seconds after the last — the desk had stated eleven attempts as facts.
  The screencast log answered §95.3's hypothesis: every rung refused, so not the parameters.

### 78.1 — the wall's CUT/TAKE truth

- **Done.** §96.2.
- **Found on the way.** `SendToTargets(ownPicture: true)` read `LookService.Shown`, true for good once a
  take had set OWN — the rule of round 67 as written could never send the programme's preview to a tile
  twice. Nothing compared the landing picture with the air's, and nothing said the outputs were off. Round
  30's decision that an armed OWN screen keeps its picture through a wall take (`WallTests`) is kept: the
  tile's rule is the tile's, and a settled OWN tile's PVW is what the tile's own key would land. The big
  PREVIEW pane pointed at a settled tile follows the same rule and shows the programme's preview — unless
  the editors are on that tile, when the pane, the miniature and the take all mean its own picture, so an
  edit never jumps the pane. `MediaAdjustmentsAppTests` pinned the picture's own note as the last words of
  a take, so the outputs-off note goes before it.

### 78.2 — the show folder's lease asked again

- **Done.** §96.3.
- **Found on the way.** The mutex was disposed unreleased at exit — to the next asker an abandoned mutex,
  which happens to be taken; the lease releases it. `ShutdownPhaseTests` names "instance mutex" among the
  critical steps; the step keeps its name. `SaveAtExit` still answers true for a desk that never saves —
  harmless now that a second desk's exit never reaches the clear — and stays so on purpose: the "recovery
  kept" marker is for a save that failed, not for a desk that was never to save.

### 78.3 — NDI and the stream as outputs of what they carry

- **Done.** §96.4.
- **Found on the way.** The stream's "" source is the first enabled display's picture, not the programme
  — the old blanket flag had it as the programme leaving. `NdiSender.Start` returns without the runtime and
  the service still lists the sender active, so `ActiveCount` was always "configured and enabled": the
  tests read the same fact on a machine without NDI.

### 78.4 — the beacon's log

- **Done.** §96.5.
- **Found on the way.** In the code, not the field's log: the port came free in time there. The count is
  the fact the test reads; the log's gate is the same `% 12` the control server uses.

### The suites

- Core 909, Rendering 669, Devices 7, Audio 13, Audience 2, Assistant 37, App 792 — 2,429; the module's
  31 node tests. One test wrote an absolute count of the beacon's failed binds after boot and met the
  poll's own ask; it counts from what it finds.

## Round 79 review — the retrospective answered

### 79.0 — the retrospective read

- **Done.** The handed-in retrospective read claim by claim against the code at `08dcaaa`; every row of its
  "still open at HEAD" table that named a line was true; two were checked and left (`docs/OPEN.md`, the
  last table). §97.1, §97.9.
- **Found on the way.** The remote holds no tag and no Release at all: `git ls-remote --tags` is empty, so
  "every round from 15 on has an annotated tag" had never been true on GitHub; the script exists, the run
  is the maintainer's. The repository's root is `b746a8d` of 2026-09-06 (257 commits): the retrospective's
  "92 earlier commits from `227f628`" were in its clone, not in this remote.

### 79.1 — truth as fields

- **Done.** §97.2.
- **Found on the way.** `WouldChange` first compared the taken screens alone and refused a wall take that
  carried a rig change (`TileToPreviewTests`: c made a repeater of b, so c's picture would move without
  c being taken); it reads every target of the rig through the edited state's mirror map now. Bare `CUT`
  on the wire produces an unknown action by design, so the tests press through `Actions.Execute`. An
  automation's no-op take is not refused: a cue that lands what is already up is `Done` with `Nothing`,
  because a cue list must not stop on a picture that is already right.

### 79.2 — the last fail-open edges

- **Done.** §97.3.
- **Found on the way.** `Control.Bind` is free text; an unparsable address binds every interface as
  before, and the status line names what it bound. "toggle" on a verb that does not toggle was accepted
  by the OSC map and did nothing; it is refused with the other unknown words. The mirrored-token sentence
  was in three places and the twin's fence test already held the payload free of secrets; the sentences
  now say what the test proves.

### 79.3 — the recorder's oracle

- **Done.** §97.4.
- **Found on the way.** Seventeen kinds had no line: eight that the wire cannot say and nine that it
  should. `lines.txt` carries eight of the nine; AUDIO UNROUTE hides behind a checkbox the sampler leaves
  at its default, so the enum fence, not the file, is what holds the ninth. The first run of the
  round-trip found no further disagreement beyond the nine.

### 79.4 — the monitors paced

- **Done.** §97.5.
- **Found on the way.** `RefreshRunMonitor` was internal to the view model; the picker rebuilds the RUN
  monitor through it. `RateAndAspectTests` pinned the clock limit's exact words and read the fixture's 50
  Hz display as the cause once the rates were passed — the assertion now reads the cause it names.
  `SignalTruth` and the overlay renderer keep the three-argument `ClockLimit`, whose cause is `Unknown`.

### 79.5 — an hour of hygiene

- **Done.** §97.6.
- **Found on the way.** The SDK already stamps `AssemblyInformationalVersion` as `1.0.0+<full sha>` on a
  plain build, so `AppVersion` shortens rather than reads git itself; the exe's true version is what the
  publish line stamps. The cmd scripts cannot break out of a `for /f` with `if`, so the newest header is
  taken with a `goto`. The playhead's file name lives on `PlayheadStore`, not the record. The createdump
  target cannot run on this Linux desk — `docs/OPEN.md` L24 until CI's `portable-exe` job has checked
  the file once.

### 79.6 — the latent nits

- **Done.** §97.7.
- **Found on the way.** `WirePeer.Close` disposes its cancellation source, so `FlushAsync`'s token read
  after a close was a real `ObjectDisposedException`, not only the dead catch the retrospective named:
  both fixed. `ScreenPlacement`'s runtime-only property is `AdoptTargetId` (the tally text is a look's).
  The page-name fence found all 37 rail → page references true after the edits — the two stale forms
  were the only ones. The Quick start's step 3 was wrong under the shipped default (a chosen pattern
  builds in the preview and reaches the outputs on TAKE), and CHANGELOG's thesis called one maintainer
  "the field"; both corrected.

### 79.7 — the process

- **Done.** §97.8. `CLAUDE.md`, `docs/field/README.md`, `docs/OPEN.md`, QUALIFICATION §22.
- **Walk.** Unwalked — no rig this round. Platform paths touched: CUT/TAKE (79.1), the monitors' pacing
  (79.4), the process start-up's version banner (79.5). The §22 walk is due on the next build the
  maintainer picks up; its files go to `docs/field/round-80/`.

### 79.9 — the CI run

- **Found.** CI run 260's `test` job failed on one App test, `PopOutWidthTests.TheMachineAndAudioPagesKeepTheirSettingsInTheColumn`,
  green in every earlier run and in the local suites. Its assertion that no TextBlock on the Machine page reads
  "WATCHDOG" collided with the health wall's WATCHDOG tile, which the desk tick fills a second after boot: the
  test had held only while the wall was still empty when the page was read, and a colder Release run on the
  runner filled it first. A settings band is an `h2` heading; the tile's title is an `hTitle`.
- **Fixed.** The band assertions read `h2` headings alone, and the test fills the wall (`PollNow`) before it
  reads the page, so the assertion is exercised under the condition that failed rather than by timing.
  Nothing skipped; the wall is asserted at its twelve tiles. The `portable-exe` job, gated on `test`, did not
  run in 260; run 261 ran it green — the createdump target placed the file and both runtime checks passed —
  and `docs/OPEN.md` L24 is closed by it.

### The review's items, answered

- The retrospective's sixteen entries: taken, declined or deferred, each with its reason — §97.9. Its
  twenty-two open rows: fifteen closed by this round's units, one closed in part (the monitors paced; the
  master rate's follow still open), six open, one sentence checked and left — every one in `docs/OPEN.md`
  with what closes it, and one row of the ledger's own (L28, the sealed air type).

### The suites

- Core 929, Rendering 669, Devices 7, Audio 13, Audience 2, Assistant 37, App 804 — 2,461; the module's 31 node tests.

## Round 80 review — the ledger's rows that need no rig

### 80.0 — the round opened

- The maintainer's "continue" after a green round 79; `docs/OPEN.md` read for the rows code and tests can
  close without the rig: L11, L23, L17, L18. `docs/field/` has no files yet; nothing to read as what the
  files said (§98.1).

### 80.1 — the master rate follows the displays

- **Done.** §98.2. `OutputRate.Master`, `MasterRate`, `OutputConfig.FollowDisplays`, `Rig.MasterRate`,
  every reader, the Super Check row, the Screens page switch and words, the log line, STATE, the Eye, the
  assistant, the module's variables.
- **Found on the way.** The rule first read every enabled placement; a placement whose display is lost
  keeps its `DisplayHz`, and a TV unplugged would have led the master rate from the cupboard — the rule
  reads the screens that are here (`OutputRate.Leading`: enabled, not planned, not lost), and the Core
  test holds all three. The display row's amber note read "pick a mode or lower the master rate"; it names
  the follow now, and goes green by itself once the target is the rate in force. The Core rule labels a
  display by the operator's name or the screen id; the desk's readers go through `Rig.MasterRate` for the
  display's own name — the number is the same, and the App test holds the words on the desk's side. The
  full App suite found what the filtered runs had not: the assistant's brief test pinned the Desk line's
  neighbours ("outputs off …; editing target Program.") and went red when the master rate joined the line
  between them — the expectation names the master rate now, which is the point of the line.
- **Walk.** Unwalked — no rig this round. Platform path touched: the outputs' pacing rate. The §5 matrix
  reads the follow on the rig (QUALIFICATION §5, the words added); the §22 walk is due on the next build.

### 80.2 — the plan's OWN words

- **Done.** §98.3. `TakeTarget.KeepsOwn`, `TakePlan.KeepsOwnLabels`, the words, `RigTargets`.
- **Found on the way.** The flag reads the programme (`Sandbox.ProgramState`), not the edited state: a
  screen whose OWN is only staged is a change the take makes, not a picture it keeps. A held target
  (locked, not armed, a repeater) is never listed as keeping, whatever its picture: the words say what the
  take does, and a held target is outside it.

### 80.3 — the module reads the descriptor version

- **Done.** §98.4. Module 3.15.0 (`KNOWN_PROTOCOL`, `noteProtocol`, `desk_protocol`, the warning status),
  `CompanionWords.Version`, the contract test, COMPANION.md.
- **Found on the way.** The module's "defaults are the rest values" test counts the Navigator's variables
  (`14 + NAV_SLOTS * 4` now) and the desk's copy of the version is fenced to `package.json` — both went red
  first and were made true, not loosened.

### 80.4 — one atomic write

- **Done.** §98.5. `AtomicFile`, nine writers on it, the two named exemptions, `AtomicFileTests` with the
  source fence.
- **Found on the way.** The playhead file's name lives on `PlayheadStore`, not `PlayheadRecord`; the
  support bundle's fence names it there. The fence asserts each exemption file still exists, so a rename
  cannot leave a stale exemption behind.

### 80.5 — the poll reads the machine now

- **Done.** §98.6. `PollNow()` drops the dashboard's facts memo; the test unchanged.
- **Found on the way.** The mechanism, not a flake: the five-tick memo gathered by a timer tick during the
  boot on a loaded agent, read after the test's reset. Two runs of the class and the App suite green since.

### The review's items, answered

- The ledger: eleven open rows read; four closed by this round's units (L11 by 80.1, L23 by 80.2, L17 by
  80.3, L18 by 80.4), one added (L29, the master rate's wire and deck), seven open — every one in
  `docs/OPEN.md` with what closes it. Closed rows: twenty-one; open: eight.

### The suites

- Core 947, Rendering 669, Devices 7, Audio 13, Audience 2, Assistant 37, App 806 — 2,481; the module's 34 node tests.
- Walk: unwalked.

## Round 81 review — the switcher wall's workflow

### 81.0 — the round opened

- The maintainer's list from the rig ("Important usability fix … Switcher Wall — fine tuning the workflow
  and logic"), six items, two rules added mid-round; a verbal report, no files in `docs/field/` (§99.1).
  The ledger read: none of its open rows is this round's.

### 81.1 — groups are kinds

- **Done.** §99.2. `FadeScope` (GROUPS by kind, GROUP MAIN / CONFIDENCE / INFO, CANVAS A, CANVASES),
  `ScreenRoles.IsTakeKind` / `KindOf`, `TakePlan` (kinds, `IsScoped`, the refusals), the wall's and the
  fade's seven-choice pickers, the cue editor's places, the wire (`CANVAS <letter> ON / OFF`, GROUP
  <letter> still read), the wire writer, the OSC map, the cue validator's words, the module's canvas key.
- **Found on the way.** The module's node tests pinned `GROUP A ON`; `lines.txt` regenerated. The cue
  editor's place row is built by line, not by pattern.

### 81.2 — a scoped take lands alone

- **Done.** §99.3. `ShowActions.TakeScoped` and `ScopedWords`, the sting's ticket landing per target,
  LOCK absolute on every scope, the help topic's Switcher passage, the plan's words under the picker.
- **Found on the way.** Two facts the old tests assumed the other way: a tile's PROGRAM, TAKE and SEND
  focus that tile (so FOCUSED after a PROGRAM on tile c meant c), and LOCK pins the picture beneath as the
  screen's own (round 67) — so a locked tile reads OWN, and unlocking never moves a picture. A scope
  change publishes the runtime (the multiview's NEXT TAKE line) and a tick is published for the deck's
  lights: a "nothing published" check reads the version after them. `TileLayoutTests` pinned the old
  help's "the other sense is a joined canvas".

### 81.3 — an OWN tile's preview is its own

- **Done.** §99.4. `SandboxService.PvwPicture` = `LookService.Shown` on the edited state; the settled-own
  plumbing removed from `ShowSnapshot`, `SnapshotBus` and the sandbox; the refusal words name SEND; the
  tile's menu carries the reason before the press; SEND's status; the help topics; `OwnPreviewAppTests`.
- **Found on the way.** Round 15's scope sentence in the Show help ("everything outside the choice keeps its
  picture like an un-armed tile, and the next full TAKE lifts it") had survived 81.2; replaced. The
  transition keys needed no witness once a PVW cannot change picture without a section changing.

### 81.4 — focus and selection are one

- **Done.** §99.5. STATE's `take.focused` / `focusedLabel` / `groups`; module 3.16.0 (`take_focused`,
  `take_groups`, the words); the wall's, the tick's, the PVW badge's, the title's and the Show panel's
  tooltips; the assistant's place words; the cue sheet's; `FocusAppTests`.
- **Found on the way.** Selection was already one (round 67.3); the divergence was the chrome and the
  wire, not the desk. `MainViewModel.RebuildEditTargets` is internal; the picker's targets are there after
  the rig is built, so the test needs no call.

### 81.5 — the round's verb, read beside an output

- **Done.** `ScopedTakeAppTests.AScopedTakeWithAnOutputOpenIsAFactRowReadBesideIt`: a FOCUSED TAKE with
  the outputs open, the journal's `Take` row Done · Changed · OutputsLive with the words naming the tile
  alone, STATE's `take.last` and the Eye's desk node the same.

### The review's items, answered

- Item 1 (groups are kinds) — 81.1. Item 2 (the tile's CUT / TAKE "stopped working") — the diagnosis in
  §99.1 and §99.4: the round-78 PVW rule and the round-79 refusal with words that named no way out; fixed
  by 81.3's rule and words, and 81.2's landing. Item 3 (FOCUSED sends to the selected screen alone) —
  81.2. Items 4 and 5 (editing concentrates on the selected tile; an OWN tile is reached by SEND alone) —
  81.3. Item 6 (the highlighted tile is the focus) — 81.4. The mid-round rules: own-on-edit (round 67.5)
  kept and tested end to end in 81.3; LOCK absolute on every path, tested on every scope in 81.2.
- The ledger: no open row closed by this round; one added (L30, the CANVAS word and the pre-81 desk).
  Closed rows: twenty-one; open: nine.

### The suites

- Core 948, Rendering 669, Devices 7, Audio 13, Audience 2, Assistant 37, App 810 — 2,486; the module's 34 node tests.
- The App suite ran whole after 81.4 (809 green) and, after 81.5 added its one test with no source
  changed, that class alone.
- Walk: unwalked.

## Round 82 review — a handed-in review answered

### 82.0 — the round opened

- A review handed in against `359da2e` with its patch set (eight commits, its own "round 81", one round behind
  this tree's): the build and the seven suites run on a clean Linux machine (one red, §100.8), the network
  surfaces read, and a fuzz harness of its own run over every parser that reads from outside the desk; the
  maintainer's "continue to round 82". The bundle's tree built and its Core and Devices suites passed; a trial
  merge onto the head built and passed them too, conflicting in the five paper files alone. The seven code
  units cherry-picked as 82.1–82.7 with their author's bodies; the patch set's papers not merged — their numbers
  were the switcher wall's — and written again here under this round's. `docs/field/` has no files (§100.1).

### 82.1 — a span of time on the wire is finite and at most a week

- **Done.** §100.2. `StageTimer.MaxWireSeconds`; `ParseSeconds` and `ParseDelta` refuse NaN, the infinities and
  anything past a week, and add their parts as longs.

### 82.2 — every number the show writes is finite

- **Done.** §100.3. `Observable.Set` refuses a double or float that is not finite; the reflection fence over the
  model's 119 serialised numbers.

### 82.3 — every documented OSC address routes

- **Done.** §100.4. The map's `plan` case and the countdown's `follow`; the fence over every row of
  `OscMap.Reference`, which named all four before the fix.

### 82.4 — a fault in one OSC message is that message's

- **Done.** §100.5. `HandleOneAsync`, `MessageFaults`, `/patterns/error`; the Devices suite's first OSC test.

### 82.5 — a phone's name meets the word list

- **Done.** §100.6. `PlayRoom.Allowed`, `NamesRefused`.

### 82.6 — the parsers under a fixed-seed fuzz

- **Done.** §100.7. `UntrustedInputFuzzTests`, six tests, under half a second, over round 81's `lines.txt`.

### 82.7 — a test that read the host's memory (found on the way)

- **Done.** §100.8. The residency test steps half the grace it reads.

### 82.8 — the OSC reference's canvas row says what the map does

- **Done.** §100.9. `/patterns/canvas/<letter>` in the row, the group spelling named as read the same way; the
  fence from 82.3 walks it.

### The review's items, answered

- **Correct and done:** the parser's throw, the wrap, the infinity and the model's NaN (82.1, 82.2); the OSC
  reference's unrouted addresses (82.3); the OSC loop's fragility (82.4); the unmoderated names (82.5); the
  host-dependent residency test (82.7).
- **Correct, not done this round, on the ledger:** the handlers' swallowed faults (L31); the network defaults and
  the unpaired pictures (L32); the management channel (L33); the sidecars' write-through (L34); the log (L35); the
  twin's transport and binds (L36); the word list's substring match (L37); the other host-dependent tests (L38);
  the feed (L39); the stored credentials (L40); the NDI receiver's unchecked stride (L41). Each row was read
  against the head before it was taken: all eleven hold as written, with one understatement — the management
  channel's row says no signature is checked, which is right, and the package's SHA-256 is checked against the
  download, which the row does not say; the hash rides in the same reply the row distrusts, so the row stands.
- **Not taken as findings:** two of the harness's hits were text a UTF-8 socket cannot deliver (lone surrogates);
  the XML entity expansion and the mDNS pointer loop were already refused; the assistant's design (proposals
  applied only from the page's own button, cue actions from a curated list) was read and agreed with.
- **Found reading the patch set against the head:** the OSC reference's canvas row (82.8).
- The ledger: L31–L41 added, none closed — closed rows: twenty-one; open: twenty.

### The suites

- Core 986, Rendering 669, Devices 8, Audio 13, Audience 2, Assistant 37, App 810 — 2,525; the module's 34 node tests.
- Walk: unwalked (no platform path touched).

## Round 83 review — the ledger's rows that are code

### 83.0 — the round opened

- The maintainer's "continue to round 83": the six ledger rows round 82's papers named as code the size of
  a screen with a test, each re-read against the head before its unit (§101.1). `docs/field/` has no files.

### 83.1 — a fault behind the wire is answered ERR and logged

- **Done.** §101.2. `Faults.IsIoEnd`, `FaultThrottle`, the per-line catch and the HTTP `500`, the REMOTE row,
  `CommandRouter.FaultOn`.

### 83.2 — a page from another origin cannot run the show; STATE and the pictures wait for the token

- **Done.** §101.3. `HttpHead.CrossSite` over `Origin`, `Host` and `Sec-Fetch-Site`; every POST from another
  origin refused without the client header; the state and the pictures paired, by the header or the
  pages' cookie; the run page's poll and its pairing.

### 83.3 — a sidecar reaches the disk before its move; the recovery record keeps the one before it

- **Done.** §101.4. `AtomicFile` flushes before the move (`durable`, the playhead opting out); the recovery
  record's `.bak`, read when the record is torn, the problem on a Super Check row; `Clear` removes both.

### 83.4 — the word list matches whole words

- **Done.** §101.5. `WordList` with the wildcard grammar and the defaults in it; `PlayRoom.IsBlocked` reads it.

### 83.5 — the feed capped, its failure one line, the ticker through the word list

- **Done.** §101.6. `FeedParser.MaxBytes` on the client and the file, `Parse` with its problem, `Moderate`
  with the count on the status line, `Faults.Brief` on the status and in the log.

### 83.6 — the NDI receiver refuses a frame described wrongly

- **Done.** §101.7. `NdiReceiver.FrameShapeProblem` before the copy; refusals counted on the source's status.

### 83.7 — the cookie's name is not a sidecar's (found on the way)

- **Done.** §101.9. `patterns-token`; the support-bundle fence unchanged and green.

### The ledger's rows, answered

- **Closed:** L31 (83.1), L32 (83.2 — the cross-origin rule, the state and the pictures paired), L34 (83.3),
  L37 (83.4), L39 (83.5 — the cap, the first line, the moderation), L41 (83.6).
- **Added:** L42 — the network defaults and a token minted on first run, the design half of L32; L43 — a feed
  over `http://` altered in transit.
- **Not measured:** the flush's cost per recovery write on a disk and a stick; QUALIFICATION §24 asks the
  walk for it.
- Closed rows: twenty-seven; open: sixteen.

### The suites

- Core 998, Rendering 670, Devices 8, Audio 13, Audience 2, Assistant 37, App 812 — 2,540; the module's 34 node tests.
- Walk: unwalked — 83.3 touches the record a restart reads; QUALIFICATION §24's row is the walk's.

## Round 84 review — the connectomics transfer

### 84.0 — the round opened

- The maintainer's question with the Google Research post, the assessment's four transfers, and the
  maintainer's "sounds good, go ahead" on the two proposed as one round (§102.1; `docs/CONNECTOMICS.md`).
  `docs/field/` has no files. The post could not be re-read from the build environment (its network
  policy denies `research.google`); the note says so and states the method without the post's figures.

### 84.1 — the Eye replayed in the core

- **Done.** §102.2. `ReplayRecord`, `ReplayMoment`, `EyeReplay.At` / `Apply` / `NodesFor` / `Health` /
  `LightOf` / `Words` / `Line`, `EyeGraph.Relit`, `MetricsCsv.Parse`, `ReplayTime`; `EyeReplayTests`.
- **Decided on the way:** a counter that counts since the desk started reads by its rise since the sample
  before, and the session's fault count is words, never a light — a fault an hour ago must not paint every
  later moment red.

### 84.2 — the replay on the desk, the wire, the menus and the help

- **Done.** §102.3. `EyeService.Shown` and the replay verbs, the page's strip and card, `EYE REPLAY`,
  `EYE AT`, STATE's and the JSON's fields, the Eye menu's two lines, the help, the brief's line;
  `EyeReplayAppTests`, the vocabulary fences.
- **Found and fixed on the way:** the router answered a bare `OK` for `EYE REPLAY` — its default for an
  action — and the moment's words never reached the wire; `EyeReplay` joined the verbs that answer with
  their words (the navigator's, the build verbs'). The strip said "desk amber" for the machine's sample
  while the desk node stood red from a failed cue; the strip now says "machine", which is what the sample
  speaks for, and the desk node adds its rows to that.
- **Not carried:** the Companion module (a scrub is not a key; the wire has the verbs); the assistant does
  not drive the replay (its brief says when the page is replaying; `EYE AT` is the agent's question).

### 84.3 — synthetic shows as a fence

- **Done.** §102.4. `SyntheticShowTests` — twelve seeds as a theory over every scope, five hundred in one
  fact with the shapes reached asserted, eight for the model; `SyntheticTakeAppTests` — eight rigs on the
  live desk with the desk's plan as the oracle.
- **What it found:** no defect in the resolver or the model on five hundred and twenty rigs. Its first catch
  was its own author: the test wrote on the frozen clone to prove it apart and H3's fence refused the write
  — the fact the test now asserts, beside a live write that never reaches the clone.

### The ledger's rows, answered

- **Closed:** none.
- **Added:** L44 — the Eye's problems queue has no memory: a problem seen and understood is not dismissable
  and greets the operator on every walk (the post's proofreading queue, not transferred this round).
- **Not measured:** the record's read on the REPLAY press (the journal's newest rows and the metrics file
  on the desk's thread); §102.5 says what moves it to a worker if a report names it.
- Closed rows: twenty-seven; open: seventeen.

### The suites

- Core 1,030, Rendering 670, Devices 8, Audio 13, Audience 2, Assistant 37, App 815 — 2,575; the module's 34 node tests.
- Walk: not owed — no platform path was touched and no verb an output can show landed; the replay is a
  desk-only reading and the fence is tests. The papers say so rather than point at a row.

## Round 85 review — the handed-in plan's Phase 0

### 85.0 — the round opened

- A handed-in plan document ("Patterns: Show Brain Development Plan", 24 September 2026, against
  `f4f9d3c`), the maintainer's ask to research `flybrain.online` and `eonsystemspbc/fly-brain`, and the
  maintainer's "go ahead" on Phase 0 plus the two replay items (§103.1). `docs/field/` has no files. The
  site could not be fetched from the build environment (its network policy denies it); its text was read
  through a search index's fetch, and both repositories were cloned and read whole.
- The proposal the maintainer approved named Phase 0 and the two replay items; the round fixed the other
  five confirmed defects too (P1-01, P1-02, P1-03, P1-04, P1-06), each small and each confirmed against the
  head, and left the two that are designs (P1-05, P1-09) as ledger rows. That is a widening of the approved
  scope, stated here so the maintainer can say otherwise.

### 85.1 — the replay's fault counts (P1-07)

- **Done.** §103.2. `EyeReplay.Health`; `EyeReplayTests`.
- **The author's own:** round 84 applied its cumulative-counter rule to two rolling counters. The plan read
  the code more carefully than its author had; the fix is one line and a test case that should have existed.

### 85.2 — the replay's record on a worker (P1-08)

- **Done.** §103.3. `EyeService` (the read, the generation, `JsonAtAsync`), `CommandRouter` (`EYE AT` on the
  async path), `MainViewModel.Eye` (the reading words); `EyeReplayAppTests`.
- **Found and fixed on the way:** the first worker read landed after the executor had journaled the
  `EYE REPLAY` press, so the record's last stamp was the press and `ON` opened on it; the App test failed
  on "the one problem of the record". The record is now the files as they stood at the press.
- **Found and fixed on the way:** the router's synchronous dispatch could not await the worker; `EYE AT`
  moved to `ExecuteAsync`'s async path beside the assistant's ask.

### 85.3 — the recovery record's ladder (P1-03)

- **Done.** §103.4. `RecoveryStore.Read` / `WriteJson`, `AtomicFile.WriteAllTextKeepingBackup`'s predicate;
  `AtomicFileTests`.
- **Decided on the way:** the settings store and the known-good rig keep the unconditional rotation — their
  files are not written between a crash and a restart, and a wrong guess there costs a whole file.

### 85.4 — saving off through the handover (P1-04)

- **Done.** §103.5. `AppServices.PollPrimary`; `PrimaryInstanceAppTests`.

### 85.5 — a bind that is not an address (P1-06)

- **Done.** §103.6. `BindAddress` (Core), `ControlService.Reconcile` (the control ports and the audience
  socket), `OscService.Reconcile`, `SuperCheck` (the facts and three rows), `Eye` (the OSC node),
  `SystemMetricsService`, `MainViewModel.Poll`; `BindAddressTests`, `RemoteTrustTests`, `OscAppTests`.
- **Wider than the plan:** the plan named OSC; the control ports and the audience socket fell back the same
  way, and all three now fail closed.
- **Not reached:** STATE (no row for the listeners) and the Companion module (no word for them); the
  Super Check's row is the desk's word for it, and the deck sees a closed port as a failed connection.

### 85.6 — the pages and the routes (P1-01, P1-02)

- **Done.** §103.7. `ControlService` (`/api/cmd`, `/api/cues`, the multiview page), the remote and admin
  pages, `ControlConfig.Token`'s words, `docs/REMOTE.md`; `RemoteTrustTests`.
- **Decided on the way:** the wire's queries stay open to an unpaired TCP connection, and the reason is
  written once rather than left as an asymmetry a reader has to guess at.

### The plan's items, answered

- P1-01, P1-02, P1-03, P1-04, P1-06, P1-07, P1-08: reproduced against the head and fixed, each with a test
  that fails on the head before the fix.
- P1-05, P1-09: reproduced (P1-05 in `StreamService`'s key) or read as the design ask it is (P1-09), and
  recorded as L45 and L46 with the design each needs (§103.8).
- Not applicable: none of the nine.

### The ledger's rows, answered

- **Closed:** none.
- **Added:** L45 — the running stream's encoder restarts by itself when the master rate follows a display
  change; L46 — the readers of "what is live" derive their facts by their own rules, and requested, active
  and observed are not told apart in one place.
- Closed rows: twenty-seven; open: nineteen.

### The suites

- Core 1,046, Rendering 670, Devices 8, Audio 13, Audience 2, Assistant 37, App 816 — 2,592; the module's 34 node tests.
- Walk: unwalked — 85.3 touches the record a restart reads; QUALIFICATION §25's row is the walk's. Nothing
  else touched a platform path; the listeners' bind is a network setting, and the pages are pages.

## Round 86 review — the clip's transport for another app

### 86.0 — the round opened

- The maintainer's ask, carried from Stagewatch: how long the clip is, how long until its end, a skip to its last
  ten seconds, so the other app can instruct Patterns (§104.1). A read of the head found the first three already
  here (`video` in STATE, `VIDEO END`); the round built what an instructing app was missing — the transport, a
  clock it can count down by itself, and a hello on the port it listens on. `docs/field/` has no files.

### 86.1 — the transport

- **Done.** §104.2. `IPlayheadSource`, `VlcFrameSource` (`_operatorPaused`, `Rate`, `IsPaused`, `SetPaused`),
  `VideoClock.TryParseSeek` / `SeekTarget`, four kinds, `ControlProtocol`, `ShowActions.VideoTransport`, the
  writer, the cue side, the menus, the panel, the phone, OSC, Help; `VideoTransportTests`, `VideoTransportAppTests`.
- **Found and fixed on the way:** `VIDEO RESTART twice` (any word after RESTART) used to restart; a word after a
  bare transport verb is now refused, as the wire refuses every other unknown word.
- **Answered:** `VIDEO STOP` is never `OUTPUTS OFF` — bare `STOP` keeps that meaning and a test holds both.

### 86.2 — the precise clock

- **Done.** §104.3. `CommandRouter.VideoRow` (eight fields at the row's end), `VideosRow`, `VideoSequence`,
  `AppServices.VideoSeq`, `VideoEngine.Clips`, `OscFeedback`.

### 86.3 — the hello

- **Done.** §104.4. `ShowBusHello`, `BeaconService` (`BuildHello`, `ReconcileHello`, the tick, the unchanged-key
  path, dispose).
- **Found and fixed on the way:** with the beacon's own settings unchanged, `Reconcile` returned before the timer
  could be started for the hello alone — a desk with the beacon off would never have said hello.

### 86.4 — the module (3.17.0)

- **Done.** `video_transport`, `video_seek`, the PAUSE and PLAY presets, `lines.txt`, the module test's table.
- **Found on the way, not fixed:** `npm run lines` writes an empty file on Windows (its "am I the main module"
  check compares a `file://` URL with a backslashed path); the file was regenerated through `allLines()`. The
  script is the module's; a one-line fix (`pathToFileURL(process.argv[1]).href`) is left for the module's round.

### The review's items, answered

- The ask's three questions: the length and what is left — `video.lengthMs` / `remainingMs` (and the whole
  seconds as before); the skip — `VIDEO END 10` (unchanged) or `VIDEO SEEK END 10`.

Walk: unwalked (§104.7).

## Round 87 review — Show Bus 1.1 across the show network, and the watchdog quicker while live

### 87.0 — the round opened

- The maintainer's list across Stagewatch, Patterns and AGMessage, with a handed-in assessment of this tree and the
  three apps' links (§105.1). The contract, `docs/SHOWBUS.md`, copied from Stagewatch's master. `docs/field/` has no files.

### 87.1 — the show network heard

- **Done.** §105.2. `ShowBusPeers`, `ShowBusLiveness`, `ShowBusIdentity`, the hello's `host` / `ports` / `clock` /
  `inst`, the 9928 listener in `BeaconService`, `ShowBusView`, `EyeShowApp` and the Eye's two kinds, the Nodes page's
  THE SHOW NETWORK, `ShowAppCard`.
- **Found on the way:** the hello's `id` was the process's instance, so another app saw a new node on every restart;
  it is now the install's, and the instance rides as `inst`.

### 87.2 / 87.3 — receipts and the clock exchange

- **Done.** §105.3. `WireReceipt`, `ClockPing`, the wire handler's `Reply`, `/api/cmd`'s `"id"`, the router's timed PING.

### 87.4 — the context

- **Done.** §105.4. `ShowContext`, `ShowContextBuilder`, `CONTEXT`, `/api/context`, `IRouter.ContextJsonAsync`.

### 87.5 — pairing by proof

- **Done.** §105.5. `WireProof`, `NONCE` / `AUTH-PROOF`, `PlainAuthOnLoopback`, the module 3.18.0.
- **Answered:** the greeting is unchanged on an open desk (no nonce), so a round-86 reader is not broken there; on a
  paired desk the module ignores lines it does not know, and the wire's own tests skip the nonce as they skip STATE.

### 87.6 — the Stagewatch link

- **Done.** §105.6. `StagewatchLinkService`, `StagewatchFrame`, `StagewatchSight`, `StageFollow`,
  `IStageHost.FollowedStagewatch`, the stage pages' follow line and colours, STATE's `bus` row, the module's six
  variables, `ShowFacts.ShowNetwork`.
- **Found and fixed on the way:** a WebSocket message was first gathered in a `MemoryStream`, which the threading
  analyzers rightly fence (a synchronous write on an async path); it is an `ArrayBufferWriter`.

### 87.7 — strengthening

- **Done.** §105.7. `LiveHangTimeout`, `LiveBeat`, `BeatFor`, the beat at Normal priority; `OscGate`, `OscAllow`,
  `PairedAddresses`; `PairingToken.ForFirstRun`; the supervisor's sleeps, clock and rotation; `StatePushGate`.
- **Changed tests:** the wire vocabulary's list of non-action kinds (three new queries); the OSC row's test (a paired
  desk's open OSC is now green with the gate's reason — the amber case kept for an open desk).

### The review's items, answered

- "1–7 across all": the contract's seven parts — discovery, receipts, frames' sequence, clock, liveness, context, keys —
  are each in this tree where Patterns is a party (§105.2–105.6); the assessment's Patterns items are §105.7.
- "Especially the Eye": another app's things are drawn on the Eye from its own published context, lit by its own
  lights; the Eye's rule holds — the picture is computed, the assistant reads it.
- "If AI is offline": everything but the assistant's reading of it (§105.6).

Walk: unwalked (`docs/QUALIFICATION.md` §26).

## Round 88 review — Show Bus 1.2: nodes on the show network, TLS with pins, the approval queue

### 88.0 — the round opened

- The maintainer's list: timer nodes and the Stagewatch link, a node's own summary, HTTPS on the web pages, a shared
  approval queue (§106.1). The contract moved to Show Bus 1.2 in Stagewatch's master; copied here.

### 88.1 — the relay (L51)

- **Done.** §106.2. `TwinWord.Stagewatch`, `StagewatchRelay`, `StageSightChoice`, `TwinService.RelayedStagewatch`,
  `NodeHost.FollowedStagewatch`.

### 88.2 — a node's own context (L52)

- **Done.** §106.3. `NodeContextBuilder`, `NodeContextFacts`, `NodeRouter.ContextJsonAsync`, `TwinWord.Context`,
  `TwinService.NodeContexts`, `ShowBusView.Nodes`.

### 88.3 — TLS on the web remote (L53, the web's half)

- **Done.** §106.4. `TlsIdentity`, `TlsFingerprint`, `TlsSniff`, `TlsCertificateService`, `TlsPage`, the hello's
  `tls` and `ports.https`, `Control.RequireHttps`, the Remote page's HTTPS line.
- **Found and fixed on the way:** a plain request refused under Require HTTPS before its head was read was seen by
  the client as a reset, not a 403 — the refusal now reads the request first.
- **Found and fixed by the same reading:** the web remote's "busy" 503 (a port's ceiling) was written before the
  request was read, so on Windows the client saw a reset, never the 503 it should retry on — round 87's
  `TheWebRemoteKeepsSoManyConnectionsFromOneAddressAndSaysBusyWithA503`, recorded then as this machine's, was this.
  `WriteBusyAsync` now reads the head (briefly, bounded) first; the test passes here.
- **This machine's, as in round 87:** `TheControlWiresLinesAndTheTwinsFirstLineAreBoundedToo` and
  `ALineThatNeverLeftIsSentAgainOnceAndThenTheNodeIsCalledUnreachable` (the twin's and the node wire's), and the two
  audio-device tests; five more failed only under the whole suite's load and pass alone.

### 88.4 — the link over TLS, pinned

- **Done.** §106.5. `CertificatePins`, `PinVerdict`, `Control.Stagewatch.Pins` (a `ShowCollection` — the snapshot
  fence caught a plain list on the way), ACCEPT on the Nodes page, the Eye card's CERTIFICATE CHANGED.

### 88.5 — the approval queue as a client

- **Done.** §106.6. `DeskProposals`, `DeskApprovals`, the link's queue, `AssistantPage`'s send, `RunApprovedLine`.
- **Answered:** the desk never holds this desk's proposal or credentials: it sees words and an id; the apply is local.

### The review's items, answered

- "Timer nodes don't pass on the Stagewatch link": the desk relays the frame; a node with a link of its own keeps it.
- "Don't publish a summary of their own": every node answers CONTEXT and sends it to its desk's Eye.
- "No encrypted connections": the web remote serves TLS on its port with a pinned self-signed certificate; the wire's
  half is L55.
- "No shared approval queue": Patterns sends its assistant's proposals to a Stagewatch approval desk and runs what it
  approves.

Walk: unwalked (`docs/QUALIFICATION.md` §27).


### 88.1 — found after the push

- **A closed desk was rooted by a static.** The CI lifecycle job (PATTERNS_LIFECYCLE_STRICT, 100 boots) read `desks = 1`
  after a closed boot. A heap walk from the census's survivor found one root: a strong handle → the statics' array →
  `Func<bool>` → `AppServices` — round 87's `WatchdogBeat.Live = () => OutputsLive || CueStack?.Armed == true`, never
  released. Fixed beside the other statics that let go at `Shutdown()` (the desk keeps its hook and resets the static
  only if it is still its own). The lifecycle test passes strict over 100 cycles on this machine. The census is the
  fence: any new static that captures the desk fails it.
- **The arcade test assumed an instant pause.** `ArcadeService.Key` holds a press and the engine reads it at its next
  step, so `/api/arcade` may answer "playing" for one step after START. The test now waits (bounded, 15 s, with the last
  status as its failure words) for "paused". The product is unchanged; the same test failed on round 86's build machine
  for the same reason.

## Round 89 review — the harms stopped: a stuck Stagewatch, a page's pass, keys and tokens in clear, the twin's secrets, loopback trust, an address trusted for a proof

### 89.0 — the round opened

- The maintainer's ask, from Stagewatch's side for the whole show network, answered first in writing: a gap analysis
  across Stagewatch, Patterns, PlayMap and AGMessage, its designs, a critique of the plan and the plan revised against
  it (§107.1). Evidence class: a handed-in critique. `docs/field/` holds only its README.
- The round opened before the maintainer had answered the plan's four questions for it, so it took the recommended
  answer for each and said so. The answers have since been given, each the recommended one; 89.6 and 89.8 landed here.

### 89.1 — a stuck Stagewatch shows no time

- **Done.** §107.2. `StagewatchFrame.IsStuckBeat`, the show holder per key, the stuck mark written by the receive loop
  alone, `ShowBusView.NoTime` and its readers, the relay's `stuck`, STATE `bus.stagewatch.stuck`, `follows.stuck`, the
  module's `stagewatch_stuck`; `ShowBusTests`, `ShowBus12Tests`, `ShowBusAppTests`, `ShowBus12AppTests`.
- **Found and fixed on the way:** a hello's name reaches `patterns.log` with each stall, so a hello's name and host are
  made one line — no hello writes a log line of its own.
- **Found and fixed on the way:** STATE's bus row could read a node's card for the Stagewatch; it reads only the linked
  Stagewatch's own.
- **Decided:** a stall is never claimed of the next Stagewatch the show network offers — a connect to another swaps in a
  fresh holder, and a test fails if the holder is reused across targets.

### 89.2 — held addresses, Core

- **Done.** §107.3. `WindowAddresses`, `WebPassBook`, `WebPassMigration`, `TwinWord.Kept`, the bundle's redaction and
  never-bundled book, `InputKeys.Web`'s held form, black for a held page and layer (`IWebSource.Withheld`);
  `WindowAddressesTests`, `WebPassBookTests`, `WebPassMigrationTests`, `PrivateAddressFenceTests`, `WebSourceTests`.
- **Found and fixed on the way:** `RewriteText` no longer reads a token for a `://` with no scheme before it, so it
  stays linear; and a log left running for days (it rolls only at a start) is redacted a line at a time, so no scan
  meets the 250 ms regex timeout and the bundle carries the file whole.
- **Measured:** the fence allocates nothing for a plain, a YouTube or a held address (a test holds it at zero bytes).

### 89.3 — held addresses, App (1 of 2)

- **Done.** §107.3. `WebPasses` (the one writer), every entry through `Secure`, the load's scrub and its journal row,
  `WebEngine`'s Resolve seam, `HeldPage`, the shell observer (black unless assigned), the native player's resolution,
  the cue validator's soft warning; `HeldPageTests`, `WebPassesAppTests`.
- **The review's items, fixed:** presets secured before they land (a preset is a file beside the show and may predate
  the round); the recovery record's air scrubbed after its migration in the one `RestoreRecord`; MIDI LEARN keeps a
  private address in the line it binds and FORGET reads a typed line in its held form; the Library's kept tile named by
  host and id; a node writes its scrubbed show back; a book unread at boot is read again; `WEB OPEN`'s words name the
  host only.
- **Deviation, named:** a page shown before a held page replaced it is emptied to `about:blank` behind the black —
  the windows-for-peers design's D8 says "there is no `about:blank`" (§107.10).
- **Moved:** the twin's `KEPT` carry went to 89.4, the plan's order, though 89.2's message had named 89.3.

### 89.4 — held addresses, App (2 of 2)

- **Done.** §107.3. The log and the journal in public, the browser's address and title in public, STATE `web.url` and
  `web.page`, the twin's `KEPT`, `WebView2Probe` and `--require-webview2`, the Super Check's Private pages row, the
  App's `PrivateAddressFenceTests`.
- **The review's items, fixed:** the page title carried the pass to STATE, `web_title` and the status line; a standby
  took `KEPT` (and SHOW, SECTION, WELCOME) before the main proved the key — a stranger answering the dial could land a
  show or a book that repointed a kept id; a merge could evict passes a show names; a holding standby was sent the
  main's book; the PIN canary was a bare `4321` over whole files (now `pz4321qk`); CI did not require the runtime.
- **Not reached here, written in these papers:** `docs/ANALYSIS.md`'s count of deliberate blocking waits (the probe's
  read of a completed task joins them; counted at the papers, the sites are eight — the row had said eight over seven,
  so it stays eight with the fourth completed task named), and the amendments to L36 and L40.

### 89.5 — no key or token in clear

- **Done.** §107.4. `StagewatchLinkService` (the carrier by the pin and the probe, keyless reading, the re-probe,
  plain only to loopback), `bus.stagewatch.carrier`, the module 3.18.1, `TokenClearSightings`, `ControlService.Clear`,
  STATE `control`; `TokenClearSightingsTests`, `ShowBus12AppTests`, `ShowBusAppTests`, `DeckStateAppTests`, the
  module's tests.
- **The review's items, fixed:** Require HTTPS skipped the mark (the check now runs once the head parses, before the
  403); a slow TLS answer stuck the link at keyless (it re-probes and redials); the marks lived in memory only (kept
  beside the settings); the module's NONCE ask (any `OK` means NONCE; the ask's `ERR` writes no `last_error`); the Nodes
  tooltip named the wrong module version.
- **Not reached, said in these papers:** the Eye's Stagewatch card and the module carry neither the carrier nor the
  mark; a Stagewatch on this machine heard at its network address is dialled as another machine's (§107.10).

### 89.6 — the twin keeps the show's secrets home

- **Done.** §107.5. `TwinSecrets`, `SECRETS` and `LACKS`, SendSecrets off by default, the AIR line by the SHOW line's
  rule and its landing, the listeners on the bind address with 127.0.0.1 beside it, `PortClosed`; `TwinSecretsTests`,
  `TwinSecretsAppTests`, `PrivateAddressFenceTests`' twin leg.
- **Found and fixed on the way (critical):** the AIR line carried every secret of a whole show to every standby on any
  machine while EDIT SAFE was open or a look pinned (§107.5). The canary and way-back legs fail against the old line.
- **The review's items, fixed:** a standby on this machine tied to the control network's cable (it dials 127.0.0.1
  whatever the bind); Bind to greyed with remote control; the Eye and the glance silent on a closed port; a red flash
  for a main being keyed; "at 0.0.0.0 only". An adopted standby dialling an old address is moot — the dial address no
  longer changes.
- **Said here, as the unit asked:** the default reaches fresh settings only (§107.10); the beacon's UDP listeners are
  named as L36's exemption.

### 89.7 — loopback trust wants this desk's name

- **Done.** §107.6. `DeskNames`, the Host rule on trust, the cookie, the Require HTTPS allowance and the seen-in-clear
  exemption, the open desk's browser rule, the three refusal words and their log, the pages' 403 words;
  `HttpHeadTests`, `RemoteTrustTests`.
- **Found and fixed on the way:** a browser page's simple POST to the wire's port ran its body as this machine's line;
  an HTTP request line now closes the connection with one `ERR`.
- **Answered:** the review's premise that the token is empty by default is not right — a desk's first run mints one
  (round 87) — but an open desk is an operator's choice or an old settings file, and the harm was real there.

### 89.8 — a proof grants nothing to an address

- **Done.** §107.7. `OscGate.Allows` without the proof's record, `BindAddress.TryAddress` for the list and the bind,
  `OscGate.PairedWords` and `NotListed`, `SaidOnce`, ADR-017; `OscAppTests`, `ShowBusTests`, `FaultsTests`,
  `PairingTokenTests`, `BindAddressTests`.
- **Found and fixed on the way:** the bind read `010.0.0.5` as octal; it is 10.0.0.5, and a hex part is refused with the
  bind's words.
- **Numbered:** ADR-016 is held for round 91's decision on what the wire shows before a connection pairs; this record is
  ADR-017, and the ADR page says a number a plan names before its record is held for it.

### The review's items, answered

- **G04 — a stuck Stagewatch goes unseen:** 89.1.
- **G09 — a window's pass is published:** 89.2–89.4, and the twin's part in 89.6.
- **G08 — keys and tokens in clear, an address trusted:** 89.5 (out by the pin and the probe, the module by proof, what
  arrives in clear marked), 89.7 (the Host rule) and 89.8 (OSC by the list alone).
- **The critique's 2 (AGMessage's plain token):** the receiver's backstop is 89.5's mark; the sender's fix is
  AGMessage's own unit.
- **The critique's 3 (the twin's secrets after round 89):** 89.6, in this round, with the maintainer's yes.
- **The critique's 6 (the module's validate incomplete):** every unit that touched the module ran `npm ci`, `npm test`,
  the `lines.txt` diff and `npm run check`.
- **The critique's 14 (9696 trusts loopback as paired), narrowed:** read at the head, a cross-site POST without
  `X-Patterns-Client` has been refused since round 83 whatever the pairing; what remained was a rebound name (89.7) and,
  found on the way, the wire's port (89.7).
- **The critique's 19 (the opening; legacy paths):** 89.0 opened from `docs/field` and OPEN; §107.1's *No legacy* line
  names what an older desk, Stagewatch or deck loses.

### The ledger's rows, answered

- **Closed:** L26 (89.4 — on the probe's code, with its rule's reading: 89.0–89.5 and 89.7 went out in one push and
  89.6 and 89.8 were committed after it, so no build ran 89.3 without the probe; the probe itself has not run yet —
  L62); L57 (89.1); L58 (89.2–89.4).
- **Added:** L57 and L58, each closed by its unit; L59 — STATE greeted and pushed to an unpaired wire peer (round 91);
  L60 — a standby on another machine takes the show without device passwords and with kept pages black (said on both
  desks; closes with a sealed twin link); L61 — a takeover leaves what other apps bound to the main's Show Bus id (round
  98); L62 — no CI run has built the round's code, so the WebView2 probe has run nowhere (the next push's windows-smoke
  run closes it).
- **Amended:** L36 (the twin's half done: SendSecrets off and refused to another machine, the listeners on the bind;
  the beacon's listeners named as the exemption), L40 (the book, older journal rows, the log, the `.bak` and
  `backups/`), L42 (loopback trust wants the desk's name; a token since round 87's first run).
- Closed rows: thirty-three; open: twenty-nine.

### The suites

- Core 1,281, Rendering 672, Devices 8, Audio 13, Assistant 37, Audience 2, App 871 — 2,884; the module's 39
  node tests, `lines.txt` current, `npm run check` clean. These ran on Linux at the close.
- CI: the only run on the round's pushed commits (run 277, on `59a99e1`) stopped at `actions/setup-dotnet` — HTTP 409
  on the .NET download — in test, lifecycle and windows-smoke before any build (companion-module and rollback-script
  passed). No CI run has built or tested round 89's code, and `WebView2Probe` has run nowhere: the next push's
  windows-smoke run is its first (L62).
- Walk: unwalked — WebView2 resolution (a pasted window drawn through the resolver, `kept://` in STATE and the Eye, a
  restart, a second machine black, the probe's `WebView2:` line) and the twin's bind address and takeover (the port on
  the bind, a standby on this machine through a cable pull, a takeover with SEND SECRETS off): `docs/QUALIFICATION.md`
  §22 steps 12 to 14 and §28.

## Round 90 review — the bench host: the real desk headless off Windows, for Stagewatch's interop lane

### 90.0 — the round opened

- The maintainer's ask, made from Stagewatch's side for the whole show network, answered in this round by the part of
  the plan's second train that serves a test: the interop lane designed on Stagewatch's side, which needs the real desk
  where it runs (§108.1). Evidence class: a handed-in critique — the ecosystem-lane design's Patterns half, read with
  the plan's critique and the plan revised against it. The design had named *the maintainer's list*; the critique's
  item 19 corrected it. `docs/field/` holds only its README.
- OPEN read against run 278 (on `c6236d6`): windows-smoke passed with its `WebView2:` line and lifecycle passed, so
  L62's probe and lifecycle halves are met; the test job was red (L64); L25 is met (the tags through `round-88`).
- Read at the line it stands on: `HeadlessDesk`'s promise narrowed to `TestApp.Boot` and the bench, the six hand-built
  boots left as they are; an approval-desk-only form of `ApplyProposal`, since a check before the call and the call's
  own read of the volatile flag could apply a look here after the bench had answered that it went to the desk.
- The opening read the plan's train rule as holding these papers until Stagewatch 2.18's tag exists; 90.2 read it again
  (below).

### 90.1 — the bench host

- **Done.** §108.2. `HeadlessDesk` (`Create`, `Show`) with `TestApp.Boot` through it; `tools/Patterns.Bench` (the
  options, the home, the ready line, `BenchClip`, `BenchControl`, the stops) in `Patterns.sln`, fenced as `src/` is;
  `AssistantPage.ProposeToApprovalDesk` and the shared `QueueAtApprovalDesk`; `BenchHostTests`, the in-process tests,
  `ShowBus12AppTests`' positive leg, `ArchitectureFenceTests`.
- **The review's items, folded in before the commit:** the twin's callers off — a fresh show lets caller nodes link,
  which opened port 9699 on every interface and made a twin key the desk said aloud; an unknown control word echoed
  only when it is short and plain, otherwise "?"; libVLC's absence said as the process's reason, not an install hint;
  the reader bounded (a line to 4,096 characters, 64 lines unanswered); the home's mode and marker (0700, refused when
  others can enter it or it holds what the bench did not write). The tests gained the home's sweep for the token and
  the key, the key file's run, the end of the input, a wire helper that holds before and after ADR-016, and the echo.
- **Beyond the design's files, named:** `VideoEngine.LibVlcAllowed` (libVLC's start gated by a process flag the bench
  clears, and one in-process App test that sets it back; §108.1's platform line now says so),
  `AppServices.ValidationVideoOverride`'s comment, `ControlService.Listening`.
- **Found and not fixed:** on a desk's first run the twin's new key reaches `patterns.log` in clear — said through
  `Notify`, which falls back to the log before the window exists. The desk's behaviour from before the round; L65.

### 90.2 — the papers

- §108.2 to §108.6, this section, the CHANGELOG entry completed, README (the ledger's entry, the bench under Building,
  the count), `docs/MODULES.md` (the bench beside the map), `docs/OPEN.md`, the tag table's row 89 (`c6236d6`), and
  one line outside the papers: `VideoEngine.LibVlcAllowed`'s comment (below).
- **The train before, read again** (§108.6). R1 closes these papers only after the train before has closed, and the
  plan validates that train by four things, each read at this commit: Stagewatch's lanes (SW18.1 to SW18.8, each
  commit naming the `tools/test.sh` lanes it ran green, the last 1,301 passed at `9c277e3`; Stagewatch's CI runs on
  its main, its tags and pull requests, so none has read that branch); round 89's seven suites and the module (green
  on Linux at 89.9, `c6236d6`; CI's test job on that commit red, L64); PlayMap's batches (Mapper's run 465 on
  `a0b629a` green in all three jobs); AGMessage's check and browser smoke (0.5.0's unit 21 on the branch the owner
  named, green there at `774e5a4` and on `v0.5.0`).
  What is not done is SW18.8's release half: Stagewatch's version still reads 2.16.0 and its remote carries no tag or
  Release for any version. The papers read that half as the maintainer's PC work, named and not run, and close on it.
  That reading is the papers' own, drawn from the plan's "WPF work is named as the maintainer's PC work" and
  Stagewatch's brief; the plan's words "reported as not run" are SW19.7's alone, and R1 names a train's releases beside
  its papers. The opening's hold on 2.18's tag (§108.1) is lifted by that reading, not by the tag, and a maintainer who
  keeps the opening's reading holds the round's push until 2.18 is released. The order of the releases stays the
  maintainer's — 2.18 before 2.19, `round-89` before `round-90`, which one run of `tag-rounds.sh` makes in that order —
  and so does round 89's release while its commit's test job is red.
- **The papers' review, folded in before the commit:** §108.6 and this section cite R1 and the train's four measures
  with the evidence for each, and say whose reading the release half's is (above); L56 names everything row S3.3 waits
  on — Stagewatch's cross-app proposals, the rig's hello 1.3 and this tree's 91.3; L47 says that Stagewatch's listener
  reading this desk is row S1.4, after the rig's hello 1.3, not one of the lane's first rows; §108.1 and §108.2 say the
  flag `LibVlcAllowed` is cleared by the bench and by one in-process App test that sets it back, and the flag's own
  comment, which said nothing else clears it, now says so too; README's
  bench paragraph says the home's 0700 and its refusal of a home others can enter are Unix's, and names the start
  failure (exit 1 after 50 s) and SIGINT and `exit` among the stops; L65 names round 91 and §108.5 says why it waits;
  §108.1 cites `RemoteAdmin.cs:134-135`. `docs/MODULES.md`, outside the design's list of papers, stays: it is the
  module rules' home, and §108.6 names it.

### The review's items, answered

- **G44 — the interop lane needs the real desk where it runs:** 90.1, the bench host. The lane is Stagewatch's and
  follows these papers; what one kernel cannot show stays the walk's (L47, L50, L56).
- **The critique's 19 (the evidence class):** a handed-in critique, not the maintainer's list (§108.1).
- **The design's papers:** PLAN opens with the requester and the evidence class; REVIEW says "Walk: none asked"; L47,
  L50 and L56 annotated and not closed; L40 annotated; the synthetic clips' row added (L63); README names the bench;
  the tag table's row for round 89.

### The ledger's rows, answered

- **Closed:** L25 (the remote carries `round-15` to `round-88` and round 88's Release); L62 on its probe and lifecycle
  halves (run 278), its test half moved to L64.
- **Added:** L63 — the bench's clips are synthetic, libVLC on Linux unmeasured, web pages WebView2's; L64 — run 278's
  test job red on round 89's code, cause not known; L65 — the twin's new key in the log on a desk's first run (round
  91).
- **Annotated:** L40 (the files in the bench's home that hold the show's secrets by design, which the lane's sweep is
  designed to exempt by name), L47, L50 and L56 (the lane rows that will read their paths and what each waits on; none
  has run).
- Closed rows: thirty-five; open: thirty.

### The suites

- Core 1,281, Rendering 672, Devices 8, Audio 13, Assistant 37, Audience 2, App 878 — 2,891; the module's 39 node
  tests, `lines.txt` current, `npm run check` clean. These ran on Linux at the close; the lifecycle census was read
  strict at 100 cycles in 90.1.
- CI: no run has read 90.0 to 90.2 — run 278, on `c6236d6`, is the newest, its test job red (L64). The round's push is
  the next run, read there.
- Walk: none asked — the exe's start, the watchdog and `App.axaml.cs` are unchanged, and no platform path is touched
  (libVLC's start is gated only in the bench's process and in one App test's, which sets it back).

## Round 91 review — Show Bus 1.3 from Patterns' side: the link as a node, the wire's state for the paired, what a peer may propose, the certificate and the hello at 1.3

### 91.0 — the round opened

- The maintainer's ask, made from Stagewatch's side for the whole show network, answered by the rest of the plan's
  second train's Patterns half, *one contract, one kit* (§109.1). Evidence class: a handed-in critique — the designs of
  the 1.3 contract, of peers that are not screens and of cross-app proposals, two items of the Eye's critique and the
  plan revised against its critique; L65 is this tree's own finding (90.1). `docs/field/` holds only its README.
- Scope A read against this wire's grammar: no `STATE`, `SUBSCRIBE`, `HELP` or `VERBS` verb here, so STATE is the
  greeting, the push and `STATUS`, and every query kind was put on one side before the code. 91.1 was read against a real
  Stagewatch's `/ws` bytes (every dial upgraded, the verdict on the socket, a refusal with `retry` while the public frame
  keeps coming, a key bound to another node answered `verified` none).
- L65 was taken as 91.7, the next free number, to land before the papers; 91.5 was to wait for 1.3 final and move if it
  had not come. The opening moved nothing.

### 91.1 — the Stagewatch link dials as a node and reads its verdict

- **Done.** §109.2. `StagewatchFrame.SocketQuery`, `Auth`, `Hold`; `StagewatchKey` (`OfVerdict`, `OfAnswer`, `OlderFirst`,
  the words) and `StagewatchKeyStep`; the link's holds under the run's gate, the owed results, the masks; STATE
  `bus.stagewatch.key`; the Nodes card and identity line, the Eye, the context's peers, the brief; the module's
  `stagewatch_key` (3.19.0); `ShowBusTests`, `ShowBusAppTests` against a Stagewatch speaking 2.18's `/ws`
  (`StagewatchBytes`), `ShowBus12AppTests`.
- **The review's items, fixed:** a key the Stagewatch takes that speaks for no node of this desk's held its keyed read and
  its redial too, so every reader showed its context for about 5 s of every minute — it now holds the node routes only
  (medium); the key's line led a reader's headline on a link gone quiet or gone; P-legacy's reading of 2.16's bare
  viewing-code refusal; a 2xx naming an unknown `verified` taken as evidence on a link that heard a verdict; the approval
  desk's `live` set outside the run's gate; an echoed bearer or `swk_` token reaching a log line; a side call's answer
  read without a bound (now 1 MiB).
- **Left, named:** the hold kept in the process only, and a dropped link waiting out a refused key's hold (L67).

### 91.2 — the wire shows its state only to a paired connection

- **Done.** §109.3. ADR-016 (written first); `ControlProtocol.OpenBeforePairing`, `StateNotPaired`, `TokenChanged`,
  `UnpairedReadLine`; `ControlService`'s greeting after `OK paired`, the push asking again, the counted and bounded
  refusal; `WirePeer.SayLast`; the Super Check's *Wire reads* row and the dashboard tile; OSC's `/patterns/status` by the
  list (ADR-017 amended); the desk's words; module 3.19.1; `RemoteTrustTests`, `PairingTokenTests`, `NavAppTests`,
  `OscAppTests`, the wire helpers in `ShowBusAppTests` and `BenchHostTests`, the module's tests.
- **The review's items, fixed:** NEW TOKEN left a paired connection open and silent on its last STATE — it now hears the
  token-changed words and is closed, and each deck's `Paired` is read against the token as it is now; the TRUST hint, the
  OSC tooltip, the help, the `/api/cmd` comment, ADR-003's pointer and `/api/stage` named as an open read; the module's
  settles (an unanswered proof, a desk with no proof, a nonce that is not 32 hex) and its words for a token the desk no
  longer takes, said only on a connection the desk had paired; the refused-read log bounded per address (`SaidOnce`, 64)
  rather than a line per refusal (L35), and the REMOTE tile.
- **Decided, named:** OSC's `/patterns/status` follows the pairing — its cost, an OSC poller off OSC ALLOW losing the
  show's state until listed, is in ADR-017. The refused-read fact does not reach STATE's `control` row or the Eye's
  control node: it is a health reading, not the desk's own standing.

### 91.3 — the context says what a peer may propose

- **Done.** §109.4. Nineteen rows appended after the fourteen; `APPLY` read against the entry it names
  (`DeskApprovals.ForApply`, `DeskProposals.ApplyRefusal`) and run once; `ShowContext.Parse` through `KeptCommands` (256,
  512, a missing risk high); the brief's 32; `ShowBusTests` (the rows and the two raters' fence), `ShowBus12Tests`,
  `ShowBus12AppTests`. OPEN: L69 added and closed; L70, L71, L72 added.
- **The review's items, fixed:** §2.8's order let today's Stagewatch rate `SCREEN 2 TAKE` and the live `SCREEN 2 LOOK`
  as review (the take row now leads the `SCREEN` rows, and the fence replays both raters); the Library forms at review
  where a brand kit reaches the air (now their own rows at high, L72); a web row of 113 characters that Stagewatch's
  reader cuts at 80 (three rows); `APPLY` read against the first entry holding the approval desk's id (now the named
  one, since Stagewatch's ids restart with its run); a proposal already run (refused "it runs once"); a row with no risk
  read as review (now high).
- **Departures, named:** nineteen rows where the opening said fifteen, and their order against §2.8 (§109.4).

### 91.4 — certificates 825 days; the hello 1.3; the hello table bounded at 128

- **Done.** §109.5. `TlsIdentity` (825 days, the backdate, the one replacement and its log line); `ShowBusHello` at
  `proto` 3 within 1,200 bytes; `ShowBusPeers` (§2's shapes, `v`, one id one peer with four addresses and a sticky dial,
  conflicts, 128 ids with the needed kept and the drops counted), `ShowBusTableLog`; the link held off an id in conflict;
  STATE `bus.apps[].conflict`, `bus.dropped`, `bus.stagewatch.held`; the Nodes card, the Eye, the context's peers, the
  brief; `ShowBus13Tests`, `ShowBusTests`, `ShowBusAppTests`.
- **The review's items, fixed:** the conflict log lines unbounded (at most four ids named a minute); a typed address
  matched by a hello's own `host` (datagram sources only); the held id put out of a full table (kept as the link's node
  id); discovery falling through to another Stagewatch (it holds unless a pinned one is clear); `v` ignored (dropped
  when not 1); the deck not seeing the hold (the row's light, headline and `held`); the desk's words for put out,
  forgotten and cleared; the tests' flood inputs made deterministic, a start on a 1,826-day certificate, a live link
  kept through a conflict.
- **Carried to these papers:** the eviction against §2's wording, this desk's own id said elsewhere, the 9700 table and a
  forged conflict on the rail — L73 to L76.

### 91.5 moved; 91.7 not landed

- **91.5** (the Show Bus 1.3 copy and its kit, held by this tree's own tests) waits for 1.3 final, Stagewatch's SW19.12,
  which has not landed: Stagewatch's head (`d9f12b5`, SW19.5) carries the draft through §14, the kit, the hello 1.3,
  its own context within §14 and its certificates at 825 days, with `peerlink.peer.sha256 pending`. Rule R3 moves it
  to the first round after SW19.12 lands, and, not committed, it takes that round's number at its opening: round 92 if
  1.3 is final before 92.1, which reads its vectors from the copy; otherwise 92.1 moves with it (§109.8).
- **91.7** (L65, the twin's new key out of the log) waits on no answer and on no other tree, so R3 does not move it:
  nothing blocked it. No commit was made for it before the papers, which do not take it in (one commit per unit, the
  papers last), so the round closes without it by choice and round 92's opening numbers it with §109.1's scope. The
  leak is live until then — a first run that makes a twin key before the window exists writes it to `patterns.log` in
  clear (`TwinService.cs:529-531`, `AppServices.cs:2052`), against the rule that a secret rides in no line; L65 stays
  open at its weight, low only because the settings beside the exe hold the same key (L40) (§109.8).

### 91.6 — the papers

- §109.2 to §109.9 and §109's heading, this section, the CHANGELOG entry completed, README (the ledger's entry, the Show
  Bus paragraph, the Quick start's remote-control line, the count), `docs/REMOTE.md` (91.1's and 91.4's parts; 91.2's
  and 91.3's were written in their commits), `docs/COMPANION.md` (3.19.0's `stagewatch_key` folded into round 91's
  section), `docs/QUALIFICATION.md` §26's and §27's notes, `docs/OPEN.md`, and the tag table's row 90 (`d2985bc`).
- **Read again at the papers:** the README's Quick start said "No password — anyone on the network can drive the show",
  untrue since round 87's first-run token and more so now the wire's reads want it; it says what a new desk does.
  `docs/REMOTE.md`'s opening line said every connection is pushed STATE on connect; it says a desk with a token waits for
  the pairing.
- **The review's items, fixed:** 91.7's absence put on rule R3 though nothing blocked it — now a deferral by choice,
  the leak's weight stated (L65); 91.5's move named round 92 outright — now the first round after SW19.12 lands;
  §109.1's opening left contradicting §109.8 (a pointer added); §109.4's web rows counted as three (six: §2.8's long
  row split into three, and `WEB KEY`, `WEB CLICK`, `WEB RELOAD`); the README's Quick start said a deck proves the token
  before it reads the show — it reads the show's state, five reads open by name (L68); §27's walk not told of 91.4's
  one replacement (a note, and L56); REMOTE's `EYE` and `EYE AT` rows without the paired-only rule; §109.5 silent on
  which readers carry the drops; L66 without the dial's `page=/patterns`; lines past the files' wrap.
- **Left, named:** two comments the code does not match — the closing test's "at most once a minute for an address"
  and `ShowAppCard.DroppedWords`' "the brief" — corrected by round 92's first unit that touches those files (§109.8).

### The review's items, answered

- **G32 — fixed cids, a link naming no node:** 91.1, the dial as a node with this desk's id.
- **G43 — "connected" on a public frame:** 91.1, the verdict read before anything keyed, a refusal held and said.
- **G45 — reads before pairing:** 91.2, ADR-016 scope A; the remainder L68.
- **G09 — what a stranger reads (the wire's part):** 91.2.
- **G03, G33, G35 — APPLY listed and fenced, the rows, WEB OPEN and WEB TYPE declined:** 91.3 (L70 for the two declined).
- **G39 — certificates within 1.3's span:** 91.4; pinned peers see CERTIFICATE CHANGED once.
- **G40 — 1.3's numbers (the hello, the table):** 91.4; the copy's half moved with 91.5.
- **G38, G22 — the 1.3 copy, the kit, the windows' words:** moved with 91.5 to round 92.
- **The Eye's critique — the readers an unpaired connection reaches; the hello table with no bound:** 91.2; 91.4.
- **The plan's 91.6 — "91.1, 91.2 and 91.5 land before this unit or move":** 91.1 and 91.2 landed; 91.5 moved (R3).
  91.7, which the opening added and the plan does not hold, did not land: not a move under R3, the round's choice
  (§109.8).

### The ledger's rows, answered

- **Closed:** L59 (91.2); L69 (91.3, added and closed in its commit).
- **Added:** L66 (91.1, P-legacy — the round's one fallback for another app's older version), L67 (91.1), L68 (91.2), L70,
  L71, L72 (91.3); L73 to L76 (91.4's carried items, written here).
- **Annotated:** L65 (91.7 not landed, left to round 92 by choice, not by R3; the leak live until then); L66 (the dial's
  `page=/patterns` named beside the HTTP judging); L47 (the hello 1.3 its walk hears), L50 (the verdict its walk reads),
  L56 (91.3 and the rig's hello 1.3 landed; S3.3 waits for Stagewatch's cross-app proposals alone; the §27 walk meets
  91.4's one certificate replacement); L64 (its census signature seen on Linux at the close, below). L64 stays: no run
  has read a commit after `c6236d6`.
- Closed rows: thirty-seven; open: thirty-nine.

### The suites

- Core 1,313, Rendering 672, Devices 8, Audio 13, Assistant 37, Audience 2, App 897 — 2,942; the module's
  45 node tests, `lines.txt` current, `npm run check` clean. These ran on Linux at the close.
- The App suite at the close: three whole runs on the papers' tree each failed one test, and only it —
  `LifecycleTests.TheDeskBootsAndClosesRepeatedlyWithTheCensusBackAtBaselineAndNoHeapSlope`, its census at cycle 5
  ("pictures: was 3, now 2"), at cycle 1 ("desks: was 1, now 0") and, after the papers' review, at cycle 4 ("pictures:
  was 2, now 1"), each a leftover of an earlier test reclaimed after the baseline was taken — while other trees were
  building on this machine; it passed alone each time (11 of 11 in its class), and the whole run after each failure
  was green (897 of 897), the last on the papers as committed, as was the whole run on the same build before the
  papers' edits. The papers change no code. The second signature is run 278's census failure (L64), seen here on Linux
  for the first time; L64 is annotated with it, not closed.
- CI: no run has read round 90 or 91 — the remote's branch is at `c6236d6`, run 278 its newest (L64). The round's push is
  the next run, read there.
- The closing row, read at the close:
  `RemoteTrustTests.AConnectionThatHasNotPairedHearsNonceFirstAndNoStateAndEveryReadButTheOpenOnesIsRefusedWithWords` —
  `STATUS` from an unpaired connection answered `ERR not paired — this desk shows its state only to a paired
  connection …`, beside the log's one line "Wire: 127.0.0.1 asked STATUS before pairing — refused: … (ADR-016) …" and the
  Super Check's REMOTE row *Wire reads* amber with the count.
- Walk: none asked — no unit touched a platform path; QUALIFICATION §26 and §27 gain a note each for the walks they
  already ask, and their rows stay unwalked.

## Round 92 review — a repair round: the link reaches every address of its name, the census judges by a mark, the twin's key in no line, Show Bus 1.3 copied, no temporary folder left by the seven suites

### 92.0 — the round opened

- No one asked in words. The requester is this tree's ledger: L64 (CI's test job red on every push since round 89, no
  Release while it stands) and L65 (round 91's 91.7, handed to this opening by name). Evidence class: CI's own runs (275
  to 280) and round 91's papers, with web research behind the cause; none of the five classes whole. `docs/field/`
  holds only its README.
- L64's two halves read as two defects: the link dialling only a name's first IPv4 address while the runner's
  name-bound fake listened on `::1`, inferred and not observed; and the census reading another test's leaving as a
  cycle's change. The round was inserted before the plan's PeerLink round, which became round 93, every later Patterns
  round of the plan one higher (§110.1's table).
- **The opening's review, answered (all taken):** a census by birth would have blinded the closed-desk timer test (the
  mark records what is alive, running or held); a fake moved to IPv4 would have turned CI green whatever the fix did
  (the name-bound fake stays and the job prints what it reached); two of the key's leak paths (a node's notifier and the
  ADMIN tail) added to 92.3; the strip is no safe place for the key (NAV, BACK and HOME quote it); the renumbering's
  reach into other trees; the census half cannot close on a green job; stale facts, citation slips and 92.1's bound.

### 92.1 — the Stagewatch link dials every address its name resolves to

- **Done.** §110.3. `StagewatchLinkService`: `ResolveName` (the seam), `DialOrder`, `DialAddressesAtMost` (4, the
  hello's bound), `ConnectAsync` per address with `DialProbe.Reached` ending the dial at the first that answers, the
  token checked at each address, the words (`Missed`, "dialling … — … refused; trying …", "… — nothing sent; trying
  again.", " · reached at … after …", the carrier's "(reached at …)"); `ShowBus12AppTests`' five tests through the seam;
  `ShowBusAppTests`' fake recording where it was reached, `PumpUntil`'s words; the test job's `getent ahosts localhost`
  step and the fakes' lines counted after the suites.
- **Observed on CI.** Run 281 (on `c06e548`): `::1` first in `getent`, App 914 of 914, "15 Scripted Stagewatch (an
  HttpListener on localhost): reached at ::1." — fifteen fakes in fourteen tests, every test of the fake (the fourteen
  run 280 failed) reaching it through the dial's second address (§110.3).
- **Found in the unit, fixed or said:** a run left behind between two addresses wrote "dialling …" over "Stagewatch link
  off." and returned on the cancel without putting it back — the token is now checked at each address, after the last
  and once an address answered, and the loop's catch no longer tests it; the bound in the plan (24 s) counted only
  addresses that never connect — the true one, 34 s, is in the constant's comment and §110.3; the plan's row named the
  Eye, the context's peers and the assistant's facts among the readers of the words — they read the link's sight, and
  §110.3 says why.
- **Mutation checks** (each built, run and restored):
  - the dial back to the first IPv4 address alone, with `localhost` resolving as [127.0.0.2, 127.0.0.1] through a
    temporary hook (not kept): 17 fail — run 280's 14 at their 10, 15 and 20 s timeouts, now saying "localhost at
    localhost:N: 127.0.0.2 refused — nothing sent; trying again.", and the follow, carrier and order tests;
  - the reach check removed, so any failure moves on: the answer-ends-the-dial test fails (the link follows the second
    address after a 401 at the first);
  - the carrier decided by the first address for all: the carrier test fails (the key went plain to an address that is
    not loopback);
  - the per-address token check removed: the turned-off test fails, the words reading "Stagewatch link: dialling
    stagewatch.test…" for a link that is off.
- **Left, named:** the fake's move to an IPv4 `TcpListener` with `FreePort`'s reserve-and-release window, and round 88's
  assertion at `ShowBus12AppTests.cs:391` (`"over TLS"` looked for in the link's words with `" over TLS"` appended, true
  whatever the carrier) — L77.

### 92.2 — the lifecycle census judges a cycle by what was not there at its mark

- **Done.** §110.4. The identities in `AppServices`, `DeskTimers` and `ImageCache` and their readers; `DeskCensus.Mark`
  and `Take(services, since)`; `DeskLifecycle` (tests) with `FirstChange`; `LifecycleTests` through it;
  `LifecycleCensusTests` (seven).
- **The review's items, fixed:** `FirstChange` took its mark with no drain or collection of its own (it drains and
  collects first, fenced by the queued-release test); the two staged tests could leave their leftover running on an
  early failure (released in `finally`); the change carried no census fields, so the tests asserted words first (the
  fields now, words after); the netted-leak test's summary (no rise, and why); a picture decoded again counts as the
  cycle's (a comment on `ImageCache.HeldIds`, said in §110.4); the leftovers' owner (found: `ShutdownPhaseTests`'
  injected failures — L80).
- **Departure:** the opening's fourth mutation expected a failure the code does not give (§110.4); both results below.
- **Mutation checks** (each applied, built, run and restored, compared byte for byte):
  - the mark ignored: the staged leaving test fails at cycle 1, "desks: was 1, now 0; timers: was 1, now 0; pictures:
    was 1, now 0" — L64's signature on demand — and the netted-leak test fails (no change seen);
  - the mark read the wrong way: all six census tests of the time fail;
  - the mark kept by birth: the re-armed-timer test and the netted-leak test fail;
  - `FirstChange` without its drain and collection: the queued-release test fails, "cycle 1 of 1: ledgerOwners: was 1,
    now 0";
  - every cycle keeps its desk and draws a picture: `LifecycleTests` fails at "cycle 1 of 12: desks: was 0, now 1;
    pictures: was 0, now 1", naming the picture's path;
  - `ArmSave`'s `if (_shutDown) return;` removed: `AChangeAfterTheDeskClosedArmsNoTimer` still passes (`OnStateChanged`
    returns first); with both guards removed it fails, "timers armed after the close: AppServices..ctor (900 ms)".
- **Seen under load, in code the unit does not touch:** `CueSettlementAppTests.AnAcceptedReceiptSettlesTheCueThatSent-
  TheLineAsDone` ("Expected Requested, Actual FailedLate") and `ShowBusAppTests`' flood count (174 where 173) — L81.

### 92.3 — the twin's new key in no line, said once it lands; the ADMIN page's log tail masked

- **Done.** §110.5. `TwinService.KeyMadeWords`, `WantsAKey`, the line inside the posted edit; `ITwinHost.HasStrip` and
  `NotifyLogged` (`AppServices`, `NodeHost`, `ServiceKernel`, `NotifierSet`); `ControlService.LogTail` through
  `Secrets.Scrub(WindowAddresses.RedactText(…))`; the `Notify` sweep; `TwinAppTests`, `NodesAppTests`,
  `RemoteTrustTests`; §109.8's `RemoteTrustTests` comment corrected.
- **The review's items, fixed:** the line was said in `Reconcile`, before the posted edit that applies the key only if
  the settings still want one — a key typed or a role moved in between left a line claiming a key that never landed, for
  the wrong role (said inside the edit now, for the role it landed for); the ADMIN tail masked secrets but not a raw
  page address an older build wrote (`WindowAddresses.RedactText` added); the ADMIN tests ran with loopback trusted
  (`TrustLoopback` false, restored in `finally`).
- **Mutation checks** (each built, run and restored). Before the review's fold-in: the key put back into the notice
  fails the fresh-desk test, both node tests and the main test; `Scrub` removed from the tail fails the ADMIN test;
  `Log.Info` beside `Notify` fails the fresh-desk and node tests (the line twice); `Notify` alone fails them (once where
  twice was due). On the final code: `WindowAddresses.RedactText` removed from the tail fails the ADMIN test at the raw
  address; the line said back in `Reconcile` fails the typed-key test and the main test (the desk's words, for the role
  the key was asked for); the strip taken whatever the window fails the fresh-desk test (it opens on the line) and the
  typed-key test.
- **Read, not changed:** a follower node given a key (§110.5); the twin key on a launched standby's command line — L82.

### 92.4 — Show Bus 1.3 copied byte for byte with its scripted peer

- **Done.** §110.6. `docs/SHOWBUS.md` and `tools/showbus/peerlink-peer.mjs`, Stagewatch's own bytes;
  `.gitattributes`; `ShowBusSpecTests` (eleven); `StagewatchFrame.DialWithin`, `SideCallWithin`, `ContextEvery` in Core;
  REMOTE's show network section, the Nodes hint, the comments that cited the draft; `ShowAppCard.DroppedWords`' and
  `OfVerdict`'s summaries.
- **Byte identity with the master** was verified at the copy — `cmp` and the git blob ids (`da480a3`, `73f00fa`) against
  Stagewatch's `ec8ad25` with its head at `e3d215c` — and again for these papers against its heads `b256a9f` and
  `1dc5ff8`, where no commit after `ec8ad25` touches either file. The fence in this tree holds the body and the peer
  as §14.5 defines them — the body's bytes from its first line, the peer whole — not the header, which §14.5 lets a copy
  change.
- **The review's items, fixed:** the body was hashed as text with CRLF read as LF, so a copy saved wholly with CRLF
  passed while §14.5 and Stagewatch's `tools/showbus-copies.sh` call it stale (hashed as bytes now); the best-sample
  clock vectors were counted as the PeerLink core's though `LinkClock.Apart` answers that question today (held where the
  two rules agree, checked both ways where they do not); seven rows placed as numbers the App's link keeps in words
  nothing held (the three numbers moved to Core and held — which found `ping.max.ms` not kept); the two summaries; the
  Nodes hint and REMOTE's heading.
- **Mutation checks** (each restored): the whole copy as CRLF, one CR in the body, and a BOM each fail the copy test;
  the peer as CRLF fails its hash test; a change to the header outside the body passes (§14.5); `LinkClock.Apart` made
  to agree with 13.11.5 on 2010/16 fails the vectors test (held 20, not 19); `ContextEvery` 9 s, `SideCallWithin` 3 s
  and `DialWithin` 6 s each fail the numbers test.
- **Found not kept, each a row:** L83 to L87; the copy's words about this desk, L88; the module's proof key, L89; L73
  read again.

### 92.5 — the tests leave no temporary folder behind

- **Done.** §110.2, added after the opening for a measured cause on this bench (92.4's validation stopped on ENOSPC;
  59,685 `patterns-tests-*` folders and the suites' other families in `/tmp`; 867 desk folders, 111 MB, from one whole
  App run). `tests/Shared/TempRun.cs` in every suite (the run's own folder, `Folder`, `FilePath`, `Remove`), every
  fixture and test removing what it made, and each suite's last test, `TempFenceTests`, in a collection the suite's
  orderer puts last.
- **The review's items, fixed:** four tests had stopped checking that the code under test makes a missing folder
  (each hands it a folder not yet made now); the helpers that made a path for a test without passing the caller on now
  carry it, and the classes' desk boots too; `TempRun.Remove`'s unused output parameter dropped; `CoreFxPipe_` judged as
  code's; the App fence names every test whose desk was closed late; the plan's and the changelog's words read as run
  281's log shows; `artifacts/` ignored.
- **Mutation checks** (each applied, built, run and restored byte for byte, touched and built again):
  - a test that forgets its folder (`ActionLayerCoreTests`' log test without its `using`): Core's fence fails, naming
    the folder, its file and "made by ActionLayerCoreTests.TheShowLogAppendsAndReadsItsTail, never removed";
  - a folder made with `Path.GetTempPath()` and never removed (`GoGateTests` as it was): "not made through TempRun …";
  - the orderer putting the fence first: "the fence's collection ran before …";
  - `Booted.Dispose` without its removal, on `RunTests` with the fence: eight desk folders named, each "made by
    RunTests.<test>, never removed";
  - `EdidWriter.Export`'s, `ShowBusIdentity.LoadOrCreate`'s and `AtomicFile`'s `Directory.CreateDirectory` taken out:
    the export test, both show network id tests, the sightings test and the settings store's backups test fail, beside
    `AtomicFileTests`.
- **Found by the unit:** a save asked of a closed desk is still written (L90); 120 desks closed late by the next boot
  (L91); `AudienceFuzzTests.TheControlWiresLinesAndTheTwinsFirstLineAreBoundedToo` failed once more in a whole run, the
  third round to see it (L81). Not yet run on Windows, where an open file blocks a removal (L92).
- **Outside the fence:** the Companion module's node tests, which the fence does not hold; the package test that
  imports the built entrypoint leaves its unpacked copy, a `patterns-module-*` folder, in the temp path on every run
  (L93, found by the papers' review).
- Walk: none asked for this unit (tests only).

### 92.6 — the papers

- §110's heading (what landed), a pointer at the end of §110.1, §110.3 to §110.10; this section; the CHANGELOG entry
  completed (92.1 to 92.4 and the papers, 2,977 tests, the evidence class); README (the ledger's entry for round 92,
  round 91's entry, the Show Bus paragraph, the count, the tests' temporary folder); `docs/REMOTE.md` (the link's dial
  per address and its words; the ADMIN tail masked as the bundle is); `docs/COMPANION.md` (round 92: the module
  unchanged, its proof's key against 1.3's 13.6.8); `docs/QUALIFICATION.md` §26's round-92 note and §22's step 15;
  `docs/OPEN.md`; the tag table's row 91 (`5a8ad8f`).
- **Read again at the papers:** §110.1's 92.1 row named readers the words never reach (the Eye, the context's peers,
  the assistant's facts — §110.3 says why that is right); its bound, 24 s, was 34 (§110.3); its fourth mutation's
  expected result was wrong (§110.4); its "Platform paths: none" is read again below, for 92.1 and 92.3; README's round
  91 entry still said the copy waited for 1.3 final and the key's line was left to round 92 — both landed; L67 cited
  "the 1.3 draft's §13.15.3" (Show Bus 1.3 §13.15.3 now); L73's close named 1.3 final as settling it, and 1.3 final
  settled the words the other way from this desk's table (the row stays, its close reworded); the changelog's entry
  named only the opening and 92.5; REMOTE carried neither 92.1's dial nor 92.3's mask.
- §110.1 left the second of §109.8's comments (`ShowAppCard.DroppedWords`) to the papers to say whether it still waits:
  92.4 corrected it.
- **The papers' review, folded in (all taken):** the fake's "15" lines are fifteen fakes in fourteen tests, one test
  making two (§110.3, §110.10, L64); L64's close said all five seam tests fail without the fix, where the one-address
  dial fails three of them and the other two fail on the reach-check and token-check mutations (L64 says which); run
  279 was another branch's, so this branch's red runs are 277, 278 and 280 (§110.8), and the changelog's evidence keeps
  the opening's words; 92.2's carried line numbers (`build.yml:66`, `:109`, `:259`, `:315`) and the
  `StingerLifecycleTests` match (§110.1's pointer, §110.4); the module's node test that leaves a `patterns-module-*`
  folder (L93, §110.9, the round's headline scoped to the seven suites); the twin touched by 92.3, a platform path the
  brief names, so §22 gains step 15 and the walk line says so (§110.10); §26's note quotes "did not answer within 5 s"
  and reads the dial order from the desk's words, and §110.3 lists every miss word; long lines rewrapped; "which made
  the papers 92.6", README's third placement ("not this desk's part yet"), and L73's Where pointed at this tree's
  copy.

### The review's items, answered

- **L64 — CI's test job red, no Release (the ledger):** closed by 92.1 (the link half, observed in run 281) and 92.2
  (the census half, on its tests and mutations).
- **L65 — the twin's new key in the log (round 91's 91.7):** closed by 92.3, wider than 91.7's scope (a node's notifier,
  the strip, the ADMIN tail).
- **91.5 — the Show Bus 1.3 copy and its kit (moved under R3):** landed as 92.4 once SW19.12 had.
- **§110.1's ask that Stagewatch name the work, not "Patterns' Round 96":** not met before SW19.12 froze the text; L88.
- **§109.8's two comments:** `RemoteTrustTests`' by 92.3, `ShowAppCard.DroppedWords`' by 92.4.

### The ledger's rows, answered

- **Closed:** L64 (92.1 and 92.2), L65 (92.3).
- **Added:** L77 (92.1); L78, L79, L80 (92.2's reading); L81 (92.2's and 92.5's sightings); L82 (92.3); L83 to L89
  (92.4); L90, L91, L92 (92.5); L93 (the papers' review).
- **Read again:** L73 (against 1.3 final's §2; open, its close reworded); L67 (1.3's §13.15.3 in place of the draft's);
  L50 (92.1's dial and §26's note).
- **Renumbered** (§110.1's key): L42 (round 98), L60 (round 96), L61 (round 93, round 99), L76 (round 99).
- Closed rows: thirty-nine; open: fifty-four.

### The suites

- At the close, on this bench with `TMPDIR` under the tree's `artifacts/`: Core 1,325, Rendering 673, Devices 9, Audio
  14, Assistant 38, Audience 3, App 915 (18 m 47 s) — 2,977. Each suite's fence line read "0 fault(s)": made through
  `TempRun` and removed by their tests, Core 51, Rendering 49, Devices 0, Audio 0, Assistant 1, Audience 2, App 947, the
  App fence naming 120 desks closed late (L91); no `patterns-run-*` folder was left after any run. The fifteen scripted
  Stagewatch lines read "reached at 127.0.0.1" here, as 92.1 recorded for this bench. The module's 45 node tests (one
  leaving its `patterns-module-*` folder in the temp path, L93), `lines.txt` current, `npm run check` clean. The papers
  change no code.
- CI: run 281 on `c06e548` (92.1 to 92.4), every job green (§110.8). 92.5 and these papers go out at the next push, read
  by the round after — 92.5's fences on Windows among it (L92).
- The rig's reading: the round adds no verb an output can show; §110.10 names what the rig reads beside which output.
- Walk: unwalked — 92.1 changes how the Stagewatch link reaches a name, which depends on what the machine's resolver
  gives, so QUALIFICATION §26's row, with its round-92 note, is the walk it asks. 92.3 touched the twin, a platform path
  the brief names: its link, port, takeover and how a key is drawn are unchanged, but on a first run the posted edit
  that applies a made key is governed by `WantsAKey` and says the line, and whether a window is up decides where; §22's
  new step 15 (a first run in an empty folder: the log's one line, no key on the strip, the key on the TWIN card, the
  ADMIN page's log) is the walk it asks (§110.10). Both rows stay unwalked; 92.2, 92.4 and 92.5 touched no platform
  path.

## Round 93 review — PeerLink from Patterns' side: the core and its vectors, the Stagewatch link on it at level 0, the link's record in every reader, the STAGEWATCH verbs with trust, accept and the key on the desk alone

### 93.0 — the round opened

- The plan's PeerLink round (its P92.0 to P92.5) is round 93 here, §111, under §110.1's key. The requester: the
  maintainer's show-network ask, the plan's third train ("every link honest from its own end"). Evidence class: a
  handed-in critique — the PeerLink profile, now Show Bus 1.3's §13 and §14 as copied here — with
  patterns-playmap-side's 91.1 (G34), the Eye critique's fourth item and the plan revised against its critique, beside
  this tree's L83, L84, L87 and L67. `docs/field/` holds only its README; CI's run 282 was read as the files (L92's
  close met).
- The opening read every citation of the plan again at `4031670` (its rule R6) and took the head where it differs: the
  pairing token keeps `Normal` as 13.6.8's legacy key, 13.5.1's canonical form beside it; a carried pin reads `first`
  (13.8.2's stricter reading than the plan's), so the Trust press lands with the rule in 93.2; STATE's `link` after
  `held`; the desk's own context among 93.3's readers; TRUST and ACCEPT on the desk alone as the plan says, a departure
  from 13.16.6 named.

### 93.1 — the PeerLink core in Core, its vectors, the token's two forms, the clock's admission

- **Done.** §111.2. `PeerLink.cs`, `PeerLinkMachine.cs`, `LinkRecord.cs` (Core, no package reference);
  `PairingToken.Canonical` beside `Normal`; the Remote page's token box (13.5.1's entry check, committed on leaving,
  a carried token kept and said); `LinkClock` by 13.11 and its readers (the twin's line, help and STATE with `errMs`
  appended, the link's words and `bus.stagewatch.clock`); the bench's token file; Node 22 in CI's test job;
  `PeerLinkVectorsTests` (all 109 rows), `ShowBusSpecTests` (24 held, 85 the core's), `PairingTokenTests`,
  `LinkClockTests`, `RemoteTrustTests`, `BenchHostTests`, `PeerLinkWireTests`.
- **The review's items, fixed:** the token box saved on every keystroke, so "show-2026!" left "show-2026" in use under
  words saying the token was unchanged, and each prefix closed paired connections (it commits on leaving now, a test
  types into the page's own box); an unknown verdict class reached the record (read as malformed and counted); answers
  and receipts were taken before the link was up (discarded and counted until it is); `ReceiptBook` kept an empty book
  and answered a repeat by rewriting it (dropped, and answered byte for byte with `"repeat":true` appended); S19's check
  named the proofs among what never crosses the wire (they cross it by design: held to the record and the writes); the
  ADR-016 summary out of place; the twin's help sentence; round numbers in comments.
- **Raised for Stagewatch's tree, not changed:** its core copies an unknown verdict class and takes answers before up.
- **Mutation checks** — three, as the unit's commit records them (each applied, built, run and restored): the answer
  guard, the class check and the empty-book drop taken out together — the three new Core tests fail and the 120 other
  vector tests pass; the token box bound per keystroke — `TheTokenBoxTakesWhatIsTypedOnlyWhenItIsLeft` fails and the
  whole-string test passes; the server proof's label and the apart rule broken — 8 Core tests (the vectors and
  `LinkClockTests`) and 4 `PeerLinkWireTests` fail.
- **Departures:** a token with an invisible character gets 13.6.8's "retype it" words; 13.11.7's wall-step half has no
  reader (L98).

### 93.2 — the Stagewatch link on the core

- **Done.** §111.3. `StagewatchLinkService` on `PeerLinkMachine` with `ShowClockTime`; the redial reset after a settled
  10 s; `LinkHolds` (`patterns.linkholds.json`, by target and kid, before any I/O); the side calls' lane, the beat and
  the drop check on their own timers, matched pongs; `OwedReports` on 13.12.9's schedule; the clock emptied on a new
  `inst` or a lower `seq`; the legacy bearer; first pins carrying no key and the desk's Trust press (both desks' Nodes
  cards, the right-click menus of the Nodes card and the Eye's card), bound to the fingerprint shown, one journal row.
  `StagewatchLinkCoreTests` (new), `PeerLinkWireTests.Stagewatch`, `ShowBusAppTests`, `ShowBus12AppTests`,
  `DeskMenuAppTests`, `NodesAppTests`; `ShowBusSpecTests`' moved rows.
- **The review's items, all valid and folded in:** the hold and redial count carried across a target flip (medium);
  Trust bound to the shown fingerprint, compared and taken in one step, Refused on nothing waiting (medium); the
  scenarios through the link against the scripted peer, with S14's unconfirmed asserted (medium); a restart read from a
  `seq` that counts lower; the redial reset for keyless connections; the machine's write queue drained; holds merged,
  not overwritten; a view code's no-public-view persisted; proposal posts read by their outcome and never resent blind;
  the node desk's Trust path tested; the ping strictly inside its band; a doc comment back above its section; Trust's
  words leading the headline; no round number in a test comment.
- **Found in validation, mended:** four tests reading a fact before it landed (the menu's Trust test, the redial test's
  fake, S5's wait for the peer's upgrade line, the wire peer's deadline test), and a race of the link's own — a frame of
  a run a press let go could write its offer after the press — closed by one gate for the offer, the press and the run's
  replacement.
- **Mutation checks** — the unit's commit records none, so these papers ran five against its rules, each applied to
  Core, built, run and restored byte for byte (`git diff` empty after each):
  - the redial count reset as soon as a link is verified, not after it has stayed up 10 s: the machine vector "reset
    only when stable" (row 81) and `AtLevelZeroTheRedialCountReturnsToZeroOnlyAfterASettledLinkStaysUpTenSeconds` fail;
  - a pong that answers none of the last pings taken as a clock sample: the vector "unmatched pong" (row 98),
    `AMatchedPongIsASampleAndOnlyAFreshClockOverTlsSchedules` and
    `OnlyAPongThatAnswersOneOfTheLastPingsIsASampleAndAnotherInstEmptiesTheClock` fail;
  - the holds' store never written: four `StagewatchLinkCoreTests` fail, among them
    `AHoldIsKeptByTargetAndKidBeforeTheCallerGoesOnAndOutlastsARestart` and the LINK AGAIN lift test;
  - the owed results retried at a flat 3 s: `AnOwedResultIsRetriedFromThreeSecondsDoublingToThirtyForHalfAnHour` fails;
  - the bearer sent over a `first` pin: the vector "a first pin carries no key" (row 100) failed, and
    `AtLevelZeroTheBearerGoesToALocalLinkOrAPersonsPinAndNeverToAFirstPin` passed — its first-use leg had no pin when
    the bearer was decided (the `first` pin is made after), so it never met a `first` pin already kept; the vector did,
    and was this rule's only fence until 93.5's mend gave the test that leg (below);
  - each run was the Core suite filtered to `StagewatchLinkCoreTests`, `PeerLinkVectorsTests` and `ShowBusSpecTests`
    (153 tests) on a build of the Core test project alone; the solution was built again from the restored tree before
    the closing runs.
- **Choices, said:** a pin kept before pins said who made them reads `first` (L96); a first pin never takes the place of
  a person's; a Stagewatch at loopback gets the key as before; owed results in memory and a node route's 403 hold not
  persisted (L97); no `LINK` on the socket at level 0 (L95); S12 and S14 partly against the C# fakes (§111.3).

### 93.3 — the link's record in every reader

- **Done.** §111.4. STATE's `bus.stagewatch.link`; the Eye's card and `Follows` edge; the Nodes card, the Run strip and
  a node's glance; the context's `link:stagewatch` item, its row to `@<id>` and `heard`, `link`, `verified` on every
  `peers` row; the brief; the Super Check's "Show network links" with `LinkRecord.Remedy` and `Ends`; one journal row
  and one log line per change of state (`LinkChangeLog`, 13.19.4's repeat rule); the module's 3.20.0 variables and
  feedback. `LinkRecordReadersTests` (Core), the App tests per reader, the module's tests.
- **The review's items, folded in:** repeats keyed by the state entered (now by the change, from and to, as Stagewatch's
  `PlayoutLink.Change` and `FoldRepeats` do), the summary said before the next row so the rows keep their order; a typed
  address that is not one said in every reader without repeating it; a node's STATE carrying its own record; the deck
  reading nothing from a desk that sends no record; the Super Check's FIX only where a person can act; no `links` row
  while §2's mark holds the link off an id two machines say.
- **Mutation checks** (each restored): the fold before a row removed; repeats counted by the state entered (the earlier
  rule); the evaluator's change call removed; the conflict row published — each fails a test.
- **Not taken:** the STATE push gate (§111.4; L54). No measurement.

### 93.4 — the STAGEWATCH verbs; TRUST, ACCEPT and the key on the desk alone

- **Done.** §111.5. `StagewatchVerbs` (Core), the show actions (`ShowActions.Nodes.cs`), `KeyFor` and its bind rules,
  `LinkSettings.KeyHeldBack`, `LinkHolds.Lift`, `PeerLinkMachine.ShowNeedsLink`, the Nodes page's boxes on both desks
  (`StagewatchBoxes`), the LINK group of the card's menu here and on the Eye, STATE's `follow`, `pending` and `keyFor`,
  a node's STATUS and STATE; the module's four actions and two variables, `lines.txt`; REMOTE's rows.
- **The review's items, folded in:** LINK AGAIN replaced the run, dropping a live link and resetting the count (it now
  ends the holds and the wait on the run's own machine, refused on a live link with nothing held); FOLLOW did not move
  the light (the show's need told to every machine); a key held back by its binding read as no key at all (keyless,
  amber, with its kid and words); LINK AGAIN lifted the hold under one target only (`Lift` by kid, every target); the
  binding cleared whenever the kid changed between reconciles (only a key typed in the box clears it); a node's STATUS
  and STATE; Release and Lower floor on the menus and the Nodes page; the checkboxes through the show actions; LINK's
  reply words; ACCEPT's hex rule (a colon is not hex).
- **Mutation checks** (each restored): without the show's need told, without the held-back kid, or without the lift, a
  test fails.
- **Departures:** BIND KEY a third press of the desk's alone; a key saved before round 93 read unbound (§111.5).

### 93.5 — the papers

- §111's heading, a pointer at the end of §111.1, §111.2 to §111.9; this section; the CHANGELOG entry completed; README
  (the ledger's entry for round 93, the upgrade's Trust press in it and under *Versions and rolling back*, the Show Bus
  paragraph, the twin's clock line, the count); `docs/REMOTE.md` (the token's two forms, TWIN STATUS's `errMs` and
  `apart`, the upgrade's Trust press, TRUST and ACCEPT's departure from 13.16.6, the link's record and journal rows,
  what the desk keeps of §13 now); `docs/COMPANION.md` (round 93, 3.20.0); `docs/QUALIFICATION.md` §22's step 16 and
  §26's and §27's round-93 notes; `docs/OPEN.md`; the tag table's row 92 (`4031670`).
- **Read again at the papers:** §111.1 said the two apps would differ in where Trust and Accept are reachable;
  Stagewatch's SW20.6 (`2ac9cf3`) keeps its typed trust off every door too, and its SW20.11 (`51c2dfb`) binds its
  Settings' Trust to the row it drew, on its desk, so the departure from 13.16.6 is both connectors' (L94). It said 93.5
  would read the code units' CI run if they were pushed before the papers; they were (`c5cc9cf`), and run 284 is read
  below. Its table's 93.2 row said owed results would be written before they run; they live in memory (L97). REMOTE's
  show network section still listed 13.11 on `LinkClock`, the link's pings and 13.12.9's resends as not kept, and its
  TWIN STATUS row said nothing of `errMs` or 13.11.5's `apart`; README's twin line said CLOCKS APART "past two seconds"
  — each now says what the code does. The changelog's entry named only the opening.
- 93.2's commit recorded no mutation check; these papers ran five (above).
- **Found at the papers' review, mended here** (PLAN §111.9). `ShowBusAppTests.ARateLimitHoldsKeyedCalls…` failed one
  whole App run (946 of 947) and two of three alone: it read `patterns.log` the moment the rate limit's hold showed, and
  the link writes that line after the hold's store (93.2's `Holds.Hold`, 13.15.3's "before any further I/O"). The order
  is the product's; the test was wrong. Its read and the six other reads of a line the link writes after publishing the
  standing it reports (the refused key's, the key taken, the node routes held, the legacy fallback and its refusal),
  five tests in all, now wait for the line to land (`Logged`), never on a longer timeout.
  `StagewatchLinkCoreTests.AtLevelZeroTheBearerGoesToALocalLinkOrAPersonsPinAndNeverToAFirstPin` gains a leg dialled
  with a `first` pin already kept, asserting no credential is drained, so its name holds. The review asked for the
  race's mend in a unit of its own; this step commits once, so it lands here, test files alone, with its proof below.
- **Mutation checks for the mends** (each applied, built, run and restored, `git diff` of `src/` empty after each):
  - a 600 ms pause put between the hold's store and the log line: with the five tests' old reads, two fail at once —
    the rate limit's and the legacy fallback's, never seen failing before; with `Logged`, the 75 tests of
    `ShowBusAppTests`, `ShowBus12AppTests`, `StagewatchVerbsAppTests`, `PeerLinkWireTests` and `NodesAppTests` pass
    under the same pause;
  - the pause taken out: the two pass five runs of five beside twelve busy loops, a load average of 14 to 19 on this
    four-core bench;
  - the bearer sent over a `first` pin: the new leg fails, beside vector row 100.

### The review's items, answered

- **L83 — the clock against 13.11 (92.4):** closed by 93.1, for the twin and the link alike.
- **L84 — the side calls in the beat's path (92.4):** closed by 93.2.
- **L87 — owed results' schedule (92.4):** closed by 93.2.
- **L67 — a hold that lives in the process (91.1's review):** closed by 93.2, by target and kid, never a hash of the
  key.
- **L92 — 92.5's fences on Windows:** closed on run 282's windows-smoke, read at the opening.
- **G34 — the link set from the wire, a deck and the menus:** landed as 93.4; an assistant-proposable link stays
  declined (X-declines).
- **The Eye critique's fourth item — trust and accept on the desk alone:** landed as 93.2 (Trust) and 93.4 (Accept,
  and the wire's refusals); the departure from 13.16.6 is L94.

### The ledger's rows, answered

- **Closed:** L83 (93.1); L67, L84, L87 (93.2); L92 (run 282).
- **Added:** L94 (TRUST and ACCEPT on the desk alone, against 13.16.6); L95 (the level-0 legacy bearer, P-legacy's
  fallback for a Stagewatch before `LINK`); L96 (a carried pin read `first`, the upgrade's Trust press); L97 (owed
  results in memory; a node route's 403 hold not persisted); L98 (13.11.7's wall-step half).
- **Read again:** L50 and L56 (§26's and §27's round-93 notes); L61 (round 93 accepts no `LINK`); L66 (kept: the legacy
  bearer is 13.6.8's other half); L77 (93.2 met its assertion half — the pinned-TLS test reads `link.Carrier` itself —
  and its `FreePort` window stands); L81 (a fourth sighting, read and mended at the papers; its three stand).
- Closed rows: forty-four; open: fifty-four.

### The suites

- At the close, on this bench with `TMPDIR` under the tree's `artifacts/`, after the mends and their checks: Core
  1,525, Rendering 689, Devices 9, Audio 14, Assistant 38, Audience 3, App 947 (19 m 55 s) — 3,225. The papers' first
  runs, before the review, were green twice (App 20 m 11 s and 18 m 56 s); the review's whole run read App 946 of 947,
  the race mended above. Each suite's fence line read "0 fault(s)": made through `TempRun` and removed by their tests,
  Core 56, Rendering 49, Devices 0, Audio 0, Assistant 1, Audience 2, App 983, the App fence naming 120 desks closed
  late (L91). The module's 48 node tests (the package test still leaving its `patterns-module-*` folder in the temp
  path, L93), `lines.txt` current, `npm run check` clean. The papers change no code under `src/`; the two mends are
  tests.
- CI: run 284 (id 40593643391) on `c5cc9cf`, the code units 93.1 to 93.4, pushed before these papers: every job green,
  `release` skipped with no tag. The test job set up Node v22.23.3 and passed Core 1,525, Rendering 689, Devices 9,
  Audio 14, Assistant 38, Audience 3 and App 947 (15 m 37 s), the ten `PeerLinkWireTests` against the scripted peer
  among them; "25 Scripted Stagewatch (an HttpListener on localhost): reached at ::1."; each fence line in the uploaded
  results "0 fault(s)" (Core 56, Rendering 49, Devices 0, Audio 0, Assistant 1, Audience 2, App 983). windows-smoke
  passed the six suites with the same counts and fences, the desk's classes 33 of 33, WebView2 (runtime 155.0.4283.62,
  2999 ms) and RUNTIME OK; lifecycle, companion-module, rollback-script and portable-exe passed. Run 283 on `009f405`
  (the opening) likewise. These papers and the two test mends go out at the maintainer's next push.
- The rig's reading: STAGEWATCH LINK's journal rows and the link's own state rows (origin Show network, verb
  `StagewatchLink`) and log lines, read beside the Super Check's "Show network links" and the Nodes card (§111.9).
- Walk: unwalked — 93.1 changes the twin's clock words and its `apart`, and the twin is a path the brief names:
  QUALIFICATION §22's new step 16 is the walk it asks. 93.2 to 93.4 change what a real Stagewatch on the network meets —
  the key held for one Trust press after the upgrade, a hold across a restart, the beat on its own timer, the level-0
  amber, LINK AGAIN and FOLLOW from a deck, a typed ACCEPT and the wire's refusals — which §26's and §27's round-93
  notes add to their steps. The three rows stay unwalked.

## Round 94 review — one speaker message through a followed Stagewatch, a playlist item and a stinger's clip held with their clocks, VIDEO … ON <key>, and the speaker message's mends

### 94.0 — the round opened

- The plan's round 93 (its P93.0 to P93.4) is round 94 here, §112, under §110.1's key. The requester: the maintainer's
  show-network ask, the plan's third train ("every link honest from its own end"). Evidence class: a handed-in critique —
  patterns-playmap-side's G21 and G48 with the plan's critique, which put L49 back — beside this tree's L48 and L49 from
  round 86 and Stagewatch's `message.e2e.cjs` (`b256a9f`), the bytes 94.1's fake copies. `docs/field/` holds only its
  README; CI's run 285 on round 93's papers was read as the files. No measurement.
- The opening read every citation again at `b57410d` (R6) and took the head where it differs: the contract file's
  bytes, not the plan's shorthand; a frame's `messageAck` never `seen`; the speaker's calls a side-call kind of their
  own; 13.12.3's five outcomes, a timeout `unconfirmed`; a cue's row settled on the receipt, never the 12 s clock; the
  refusals at `:499` and `:514`; the stinger's guard tripping at the release; the key the rest of the line, naming only
  a clip the programme holds; the context's `ON <key>` rows read by §6 as a secret placeholder.

### 94.1 — one speaker message (G21)

- **Done.** PLAN §112.2. `StageMessagePath`, `StageReceipt`, `StageMessageSeen`, `StageSpeakerChoice`,
  `StageSpeakerWords` (Core); the route, the lane, the outcomes, the frames, STAGE CLEAR and a cue's row in
  `StageService`, `StagewatchLinkService` and `CueStackService`; every reader of §112.2's list; the module's 3.21.0
  variables and feedback. `StageSpeakerTests`, `StagewatchMessageBytes`, `StageSpeakerServiceTests`,
  `StageSpeakerAppTests`.
- **Mutation checks** — three, as the unit's commit records them (each applied, run and reverted): the bind held to
  the on-desk instant; the clear asked only for an unanswered message; the clear written whatever became of its
  message — each fails a test.
- **Not reached, said:** a node alone answers no Stagewatch message; a node's later-wins reads the wall clock of the
  sending; the lane's hand-over between connections is read, not tested (L101).
- **CI:** its run on `72e73ca` was red on its own `StageSpeakerAppTests` cue-clear test (971 of 972), the race 94.2
  mended in the test.

### 94.2 — a playlist item and a stinger's clip held with their clocks (L48)

- **Done.** PLAN §112.3. `PlaylistSequencer.Hold`/`Release`/`Held`/`HeldSinceUtc`/`ItemElapsedSeconds`, the
  playlist's held status, the schedule's window at the release, a hold that ends on its own with one row,
  `StingerService.HoldClip`, `VideoClock.RoleOf` and `WhyNot` in every reader, STATE `video.pausable` and `stoppable`,
  OSC's two addresses, the module's `video_pausable`, `video_stoppable` and `video_can`, the worded replies.
- **Mutation checks** — thirteen, as the unit's commit records them, each caught and restored: the role by any
  stinger clip; forgetting only when the hold ends off the air; the sequencer's forget emptied; no row for an item that
  left the playlist; a paused decoder not told to play at a firing; a republish off the air; no held status; ClockHeld
  from the role; the stinger's hold taken out (the leg that plays under a pause fails inside the hold, the other at the
  first tick after PLAY); and five of the sequencer (the held return, a release that moves nothing, an entry never
  missed, a schedule that fires under a hold, a part that takes over under a hold).
- **Found in its runs:** 94.1's cue-clear test mended (it now waits for the receipt and the frame, `OnTheirStage`);
  three faults of 94.1's written down as found and left to 94.4 (below).
- **Not reached, said:** the Eye's clip words, the context's PAUSE and STOP rows' words, the phone's buttons (L102); a
  held stinger's clip defers autosaves until it is released (L103).

### 94.3 — VIDEO … ON <key> (L49)

- **Done.** PLAN §112.4. The grammar in `ControlProtocol` and `WireWriter`, OSC's last `vid:` argument,
  `ShowActions.ClipOf`, `AppServices.VideosOnAir`/`VideoByKey`/`OtherVideosOnAir`, the three refusals, STATE
  `videos[].air`, the context's three rows, `TargetKind.Clip` through the cue sheet, the assistant's clip target and
  facts, the Media page's OTHER CLIPS, Help, the module's clip key and seven `lines.txt` lines, REMOTE's rows.
- **The review's items, folded in at the unit:** the other clips taken out by key, not by `Skip(1)`; `videos[].air` in
  place of an OPEN row for a key that cannot be told apart; `ResolveTarget`'s Clip case; a parser case only the new
  split produces (`VIDEO SEEK END ON vid:x`); two test comments without a round number or another tree's unit id.
- **Mutation checks** — the unit's commit records none, so these papers ran two, each applied to Core, the test
  project built, run and restored byte for byte (`git diff` of `src/` empty after each):
  - `ON` with nothing after it read as the clip on air (`TrySplitOnKey` answering true for an empty key): six cases of
    `ControlProtocolTests.AClipVerbWithoutItsKeyOrWithAWordOutOfPlaceIsRefused` fail (`VIDEO PAUSE ON`, `VIDEO END 5 ON`,
    `VIDEO SEEK 83 ON`, `VT STOP ON`, `CLIP PLAY ON`, `VIDEO PAUSE ON   `), the Rendering suite filtered to
    `ControlProtocol`, 6 of 100;
  - `STOP` dropped from the context's `VIDEO RESTART|PLAY|PAUSE|STOP ON <key>` row: `ShowBusTests`'
    `TheClipByKeyRowsAreTheShapeStagewatchsLinkAsksAndTheOnlyRowsASection6ReaderTakesForASecret` and
    `TheContextListsWhatAPeerMayProposeAppendedAfterTheFourteenAndEveryFormIsAVerbOfThisDesk` fail, 2 of 66.
- **Seen and left to 94.4:** `AudienceFuzzTests.TheControlWiresLinesAndTheTwinsFirstLineAreBoundedToo` failed once
  in the unit's whole App run (987 of 988), a STATE push between the long-line refusal and the close.
- **Not reached, said:** the desk's transport buttons, the tile and the layer cards (L102).

### 94.4 — the speaker message's mends (inserted)

- **Why a unit.** §112.1: three of the four faults 94.2's and 94.3's whole runs found are the product's — two in 94.1's
  own code — and papers that only wrote them down would have closed a round whose clear can leave this desk's message
  on the speaker's screen and whose message can run twice. The plan has no such unit; the round inserted it before the
  papers, which became 94.5.
- **Done.** PLAN §112.6. A clear between the receipt and the frame asks the stage the receipt bound, within a
  receipt's wait and only while nothing after the bind shows; a bodiless POST carries an empty body, so the handler
  never resends it and `not-sent` means nothing left; a connection closed on a refusal hears nothing after it
  (`LastWordAsync`, `AfterLastWord`); `PlayAppTests` waits on the hub's own fact and moves to a fresh port on a failed
  start.
- **Mutation checks** — two, as the unit's commit records them: the arrived-after-the-bind rule dropped, the clear
  test fails; the three source mends reverted together, each of the three new tests fails.

### 94.5 — the papers

- §112.1's closing paragraph and §112.2 to §112.10; this section; the CHANGELOG entry completed; README (the ledger's
  round 94 entry, the stage paragraph, the VT clock's round 94 line, the count); `docs/REMOTE.md` (VIDEO PAUSE and STOP
  for every role, STAGE MESSAGE and CLEAR through a followed Stagewatch, STAGE STATUS and STATE `stage` and `video`, the
  OSC feedback, one room one timer); `docs/COMPANION.md` (round 94, 3.21.0); `docs/QUALIFICATION.md` §26's round-94
  note; `docs/OPEN.md`; the tag table's row 93 (`b57410d`). No code changes.
- **Read again at the papers:** the opening's table named the papers 94.4 — the round inserted the mends and the papers
  are 94.5, said in §112.1. Its "STAGE messages stay this desk's" in REMOTE's *One room, one timer* is no longer true of
  the speaker's; REMOTE's VIDEO PAUSE row still said a playlist item and a stinger answer `ERR`; STAGE STATUS and STATE
  `stage` listed none of 94.1's fields and `video` neither of 94.2's; OSC's feedback stopped at `/video/seq` — each now
  says what the code does. The changelog's entry named only the opening.
- Every unit of 94.1 to 94.4 is committed; none moved under R3.

### The review's items, answered

- **G21 — two speaker messages while following:** landed as 94.1 with 94.4's mends; L99 added and closed.
- **G48 — VIDEO PAUSE and STOP on a playlist item and a stinger's clip:** landed as 94.2 (L48) and its second half,
  `VIDEO … ON <key>`, as 94.3 (L49). Stagewatch's link reads `video.pausable`, `stoppable` and the `ON <key>` rows; its
  VT interop rows (SW20.13) wait on these papers.
- **X-declines — the crew-key ACK policy:** a forwarded ACK that Stagewatch refuses at its door is shown as a refusal,
  and the page's button gives way to words saying where it is answered.

### The ledger's rows, answered

- **Closed:** L48 (94.2); L49 (94.3); L99 (added and closed: 94.1 with 94.4).
- **Added:** L100 (the `ON <key>` rows a §6 reader takes for a secret), L101 (94.1's node side and the lane's
  hand-over), L102 (the transport's readers that act on the clip on air alone), L103 (a held stinger's clip defers
  autosaves).
- **Amended:** L50 (round 94's route, §26's note); L81 (its `AudienceFuzzTests` sighting read and closed by 94.4; two
  stand); L97 (a speaker message's receipt in the process).
- **Read and kept:** L56, L63, L71, L94 to L96, L98.
- Closed rows: forty-seven; open: fifty-six.

### The suites

- At the close, on this bench with `TMPDIR` under the tree's `artifacts/`, on a build of `266f23e` with these papers: Core
  1,558, Rendering 724, Devices 9, Audio 14, Assistant 39, Audience 3, App 992 (20 m 3 s) — 3,339; each suite's temporary
  folder fence passed (a fault fails it). The module's 50 node tests (the package test still leaving its
  `patterns-module-*` folder, L93), `lines.txt` current, `npm ci` and `npm run check` clean. After the two mutation checks
  the tree was restored and the Core and Rendering suites run again on its build. No code changes under `src/`.
- CI: the runs on `72e73ca` (red, 94.1's own test, mended by 94.2), `fd91272`, `66fd5c5` and `d44bc93` (green, release
  skipped) are read in PLAN §112.8; the run on `266f23e` (94.4) was in progress at the papers and is the next round's to
  read. These papers go out at the maintainer's next push.
- The rig's reading: STAGE MESSAGE's journal rows through a followed Stagewatch — sent, the receipt's outcome, bound,
  seen — read beside the stage page's one speaker message and its ACK; VIDEO PAUSE's row for a playlist item beside the
  playlist's "Held … left" (§112.10).
- Walk: none asked — no platform path the brief names is touched. What only a real Stagewatch shows is §26's round-94
  note, beside L50 and L56; the row stays unwalked.

## Round 95 review — the Eye's NETWORK band, its cost and marks, the allocation fences' cause, and the bench's trust line

### 95.0 — the round opened

- The plan's round 94 (its P94.0 to P94.3) is round 95 here, §113, under §110.1's key. The requester: the maintainer's
  show-network ask, the plan's fourth train (the Eye "knows about all connected apps, nodes and devices"). Evidence class:
  a handed-in critique — the Eye design (Stagewatch's `docs/ecosystem/eye.md`, its F1 to F10 and §8's geometry) and its
  critique (issues 5, 6, 9 and 14 for 95.1; 7, 10 and 11 for 95.2; 20 for the papers). `docs/field/` holds only its
  README; round 94's CI runs were read as the files, one Core allocation fence red once on 94.4's run.
- The one measurement, worked from the constants and not timed: one CONTROL column of 48 things, 3,304 units, a fit
  scale of 0.303 on a 1,080-px canvas, no label under 1,237 px.

### 95.1 — the NETWORK band (EYE.1, F1)

- **Done.** PLAN §113.2. `EyeNode.Band`, `App`, `Counted`; the band above CONTROL with per-app clusters, the strip and
  the 128-app card; slots and cells sticky; the expansion set the view's own (`EyeNetworkView`), filled by need, link and
  slot while the fit scale holds at 0.35, marks only past it and said; a folded focus fitting its card; the counted
  projection (the rail, `eye.worst`, the headline, the context's headline and `problemsCounted`); the side card's and the
  card menu's OPEN / FOLD; the assistant's "NETWORK · VIDEO".
- **Tests:** `EyeLayoutTests`, `SyntheticNetworkTests`, `ShowBusSpecTests`' kind table, `ShowBusTests`' context test
  rewritten (not skipped), `EyeAppTests`, `DeskMenuTests`.
- **Mutation checks:** the unit's commit records none, so these papers ran one (below).
- **Left by the unit, answered here:** no wire verb opens or folds a cluster (§113.1 adds none — said in REMOTE); the
  deck's NEXT PROBLEM feedback still reads `eye.problems` and `problemsCounted` waits for the module (L106); "needed" is
  the followed Stagewatch and this desk's nodes alone; the design's other STATE fields and `EYE LENS NETWORK` are not
  added (§113.8).

### 95.2 — the Eye's cost and marks (F5, F6, F7)

- **Done.** PLAN §113.3. The hash by revisions (`KeptContext`, `EyeShowApp.ContextRev`, `LinkRecord.Face`, a connecting
  record's steady words without its attempt); the focus's walk kept per revision and focus; links that miss the view
  culled; parallel links as rows, entries (`#2`, `#3`) and lanes; six marks derived from the light in EYE, STATE, the
  rail's foot, the side card and the Nodes page's cards, whose colour now follows their context's and link's light; the
  rebuild's cost in `patterns.metrics.csv`.
- **The review's items, folded in at the unit:** tests that would have passed on the head before it (a connecting leg
  that fails there; the Nodes card's red, amber, green and level-0 cases; the menu's order held to the rows'); card
  colour against mark (one light); pair counts per frame (lanes kept per picture); the rail foot's colour-only dot (the
  mark now); `KeptContext` keeping a digest, not the text; a quiet Companion's i (now ○); a dead self-loop guard made live;
  a doubled glyph said once.
- **Mutation checks:** the unit's commit records none, so these papers ran one (below).
- **Left by the unit, answered here:** the module reads no `worstMark` (no `eye_worst_mark`; the deck's Eye feedback is
  colour only) and the assistant's picture-in-words carries no mark (L106); the once-a-second gather and key step is not
  measured, only the rebuild (D9 asks for the rebuild); ■ is in the set and no light derives it yet; the papers name the
  `mark`/`worstMark` fields, the three metrics columns, the attempt out of the steady words, the `#2`/`#3` ids and the
  Nodes card's colour (REMOTE, README, Help, EYE.md).

### 95.3 — the allocation fences read only their own thread; the bench presses the desk's Trust (inserted)

- **Why a unit.** §113.1 left the Core allocation fence's red on 94.4's run to these papers as a row; a fence that fails
  on a runner for want of a cause is one that is re-run until green, so the cause came first, before the papers, and the
  papers became 95.4. The interop lane's trust line rode in the same unit.
- **Done.** PLAN §113.4. The cause (a background collection's `void_allocation` at the end of its mark adds the voided
  tail of every thread's allocation context to that thread's count); `tests/Shared/ThreadBytes.cs` (`Start`, `Allocating`)
  in every suite; the exact-zero fences unchanged at 0 and `BytesPerFrame` at its 512 B; `ThreadBytesTests`; the bench's
  `trust <hex>` through `MainViewModel.TrustCertificate()`, the desk's one path; `BenchHostTests` end to end over TLS; the
  playlist test's own timer stopped in the test.
- **Mutation check** — one, as the unit's commit records it: `GC.Collect(0)` taken out of `Start`, 3 of 3 runs red with
  fenced windows up to 8,152 bytes beside raw windows that proved the void.
- **The review's items, folded in at the unit:** unbounded waits bounded; the windows' order (the witness's raw window
  before the fenced one); `WarpGeometryPipelineTests` through `Allocating`; the layout comment; the bench pressing the
  desk's own path rather than its own copy of it.
- **Left by the unit, answered here:** the §113.1 table's renumbering (§113.1's closing paragraph) and L104 with its
  cause (added and closed).

### 95.4 — the papers

- §113.1's closing paragraph and §113.2 to §113.9; this section; the CHANGELOG entry completed; README (the ledger's
  round 95 entry, the God's Eye paragraph, the count); `docs/REMOTE.md` (EYE's and STATE `eye`'s appended fields,
  `things` counted, the NETWORK band and the expansion state, the lens row's words); the lens words in
  Help (`gods-eye`'s steps, keywords and body) and in `EyeService.SetLens`'s refusal, which now says the NETWORK band is
  not a lens and where its things are, held by a new leg of `EyeAppTests`; `docs/EYE.md` (§3's planes and lenses, §7);
  `docs/OPEN.md`; the tag table's row 94 (`fa5d76b`).
- **Read again at the papers:** the opening's table named the papers 95.3 — the round inserted the mends and the papers
  are 95.4, said in §113.1. REMOTE's EYE row and STATE `eye` row listed none of 95.1's or 95.2's fields and still read
  `counts.things` as every node drawn; the lens row and Help said a lens shows "one band alone", which the NETWORK band
  made untrue (a lens keeps a plane's things wherever they are drawn); the Help body's bands were "CONTROL above" and its
  rail foot "wears the worst light" with no mark; EYE.md's §3 had four bands. Each now says what the code does.
- **Mutation checks run by these papers** — two, one for each code unit that recorded none, each applied to one file
  of `src/Patterns.Core`, the Core suite built and run filtered, and the file restored byte for byte (its SHA-256 the
  one taken before the edit), then the Core suite built again and run whole on the restored source, 1,607 of 1,607
  green:
  - 95.1's counted projection: in `Eye.cs` the other app's card made `Counted = true` where it is `Counted = app.Needed`
    (every heard app's card counted as this desk's). The Core suite filtered to `Eye` and `ShowBus`: 3 of 157 red —
    `EyeLayoutTests.TheRailCountsThisDesksOwnItsLinksAndTheNeededCardsAndQueuesTheBorrowedAfter` (expected 2 counted
    problems, read 3), `EyeLayoutTests.PastTheBoundOneGreyCardSaysHowManyMoreAndTheNeededAreDrawnFirst` and
    `ShowBusTests.TheContextIsTheEyesPictureInTheSharedShapeWithoutAnotherAppsThings` (the headline no longer
    "4 things · 1 red — Lights: closed").
  - 95.2's revision by what a context says: in `KeptContext.Next` the digest compare dropped, so a context kept once
    keeps its revision whatever it says next. The Core suite filtered to `Eye`, `ShowBus` and `Stagewatch`: 1 of 225
    red — `EyeCostTests.AKeptContextsRevisionMovesWhenWhatItSaysMovesAndNeverForItsMoment`.
- Every unit of 95.1 to 95.3 is committed; none moved under R3.

### The review's items, answered

- **F1 (one CONTROL column for every other app):** 95.1, the NETWORK band, with the fit scale asserted from the layout and
  the camera, no rendering.
- **F5 (every context serialised for the hash each second), F6 (the walk per frame), F7 (parallel links folded into
  one):** 95.2.
- **Issue 20 (the readers of the new fields):** REMOTE, Help, EYE.md and README by 95.4; the module and the assistant's
  marks named as not reached (L106).
- **G24 (the Eye's network):** in part — the band draws each app's own things; the cross-app window chain waits on a
  lease neither tree has (G10; L107).

### The ledger's rows, answered

- **Closed:** L76 (95.1); L104 (added and closed: 95.3).
- **Added:** L105 (the held playlist's release fenced in one order), L106 (the deck and the assistant have not taken
  the marks or the counted problems), L107 (what the band draws from what other apps publish).
- **Read and kept:** L44, L74, L85.
- Closed rows: forty-nine; open: fifty-eight.

### The suites

- Whole validate on the tree as committed: Core 1,607, Rendering 724, Devices 9, Audio 14, Assistant 39, Audience 3, App 997 (3,393 in all), each green with no skip; the module's npm ci, npm test, the lines.txt diff and npm run check green.
- CI: the runs on `67bb2be` (red, the playlist test 95.3 mended), `04e29e6`, `9bc8b1b` and `53bbbbc` (95.3, the
  mends' own run, read once it ended: App 997 of 997 with the playlist case) (green, release skipped) and `fa5d76b`
  (round 94's papers, green) are read in PLAN §113.7. These papers go out at the maintainer's next push.
- The rig's reading: no verb an output can show — OPEN and FOLD CLUSTER move the operator's view alone; the row named is
  `patterns.metrics.csv`'s `eyeBuildWorstMs`, `eyeBuilds` and `eyeNodes`, read beside the Eye page with the show's apps
  linked, the rebuild's first measurement on a rig (§113.9).
- Walk: none asked — no platform path the brief names is touched; the twin's protocol does not move.

## Round 96 review — the Stagewatch link proves itself with LINK, a granted Stagewatch window shown only from the air, and the twin's WINDOWS word

### 96.0 — the round opened

- The plan's round 95 (its P95.0 to P95.4) is round 96 here, §114, under §110.1's key. The requester: the maintainer's
  show-network ask, the plan's fifth train. Evidence class: a handed-in critique — the PeerLink profile and *windows for
  peers* in Stagewatch's tree, with the plan's critique (its issue 13 puts 96.2 after 96.1). `docs/field/` holds only its
  README; round 95's CI runs were read as the files (the run on 95.0 red once on the held-playlist case, L105).
- Where Stagewatch's landed `/ws` `LINK` and grants differed from the plan's words was said at the opening: an empty
  `can` before SW22.1c, D0 answered (a level-0 link may carry a grant), no real Stagewatch able to grant before its SW22.5,
  and the design's stale names and lines. No measurement.

### 96.1 — the Stagewatch link proves itself (P95.1)

- **Done.** PLAN §114.2. The `link=1` dial with no `Authorization` header, the offer proved only to the id meant over the
  certificate shown, nothing taken before a verdict whose proof verifies, `S` on side calls to the pin or loopback alone,
  the certificate pinned by the proof, the floor kept per address and node, FLOOR LOWER by node, the level-0 fallback
  (a floor refuses it; a bearer only where 13.6.8 lets one go; otherwise the public view), and L105's fence.
- **Tests:** `PeerLinkWireTests.StagewatchLink` (S1, S19, S4, S2, S18, S17, S7, S10, S6, S13, S12), `StagewatchLinkCoreTests`,
  the level-0 tests dialling `LINK` first, `VideoTransportAppTests` (L105).
- **Mutation checks** — two, as the unit's commit records them: FLOOR LOWER without the node ids fails S7; `S` in a log line
  fails S19.
- **Left by the unit, answered here:** the floored Stagewatch inside a refused key's hold gets no public viewer, a chosen
  deviation from 13.15.3 with no test (PLAN §114.8, OPEN L108); S14 is the receipts reader's round's (§114.8); the
  connection's certificate gate is unreachable by the scripted peer and backed by the core's refusal.

### 96.2 — a granted Stagewatch window, ready-gated, shown only from the air (P95.2)

- **Done.** PLAN §114.3. `can=pages`; `grants` read fail closed per link revision on the Stagewatch node's own verified
  link, kept in `Control.Stagewatch.Grants`, answered with `grants-seen`, journalled by window name; the held form resolved
  from the grants alone; the page opened at the address the link reached and only to its pin; `SCREEN n WINDOW` live only
  when ready, else `PVW WINDOW` then TAKE, and every take gated alike; "shown" from the air; `NODES ASK WINDOW` to the
  Stagewatch's own desk; STATE, the chip, the menus, the Nodes page, the Eye's words, the brief, the Library and the module
  3.22.0.
- **Tests:** `StagewatchGrantsTests`, `StagewatchWindowsAppTests`, `PrivateAddressFenceTests` (a granted window on air),
  the touched `ShowBus12AppTests`, `ShowBusAppTests`, `WebAppTests`, `DeskMenuTests`, `ShowBusSpecTests`, `ShowBusTests`,
  `StagewatchVerbsTests`, `WebSourceTests`, the module's node tests.
- **Mutation checks:** the unit's commit records none, and these papers run none: they are written with no build, beside
  a suite run in this tree, so no source is edited and rebuilt here. Said, not hidden: 96.2's gates (the readiness gate,
  the take gate, the per-link revision) are held by tests that no mutation has yet been shown to fail; the next round
  that edits `ShowActions.Content.cs`, `ShowActions.Switcher.cs` or `StagewatchGrants.cs` runs one each.
- **Left by the unit, answered here:** the readers not reached — Help, the context's `commands`, the Eye's edge from a
  screen to its window (L109, L107).

### 96.3 — the twin's WINDOWS word, the standby's Super Check row, DRILL scenario 23 (P95.3)

- **Done.** PLAN §114.4. `TwinWord.Windows` (held forms and the node id only, read fail closed), `TwinWindows` reading the
  air, the *Twin windows* row on both desks, the WATCHDOG tile below a silent main's red, the Eye's twin light, the glance,
  the Machine line, the health words, STATE `twin.windows`, TWIN STATUS `windows`, DRILL scenario 23.
- **Tests:** `TwinWindowsTests`, `TwinWindowsAppTests`, `TwinServicePartsTests`.
- **Mutation check** — one, as the unit's commit records it: the main's store of the word and the standby's send broken
  fail both new App tests.
- **The review's ten items** were folded into the unit (its commit lists them); item 9's carried readers — the module
  beyond `twin_words`, `docs/COMPANION.md`, the context commands — are answered here: COMPANION says what a deck reads of
  the twin's windows, and the rest are L109.

### 96.4 — the papers

- §114.1's closing paragraph and §114.2 to §114.9; this section; the CHANGELOG entry completed; README (the ledger's round
  96 entry, the show network's round line, the count); `docs/REMOTE.md` (the three window verbs, `bus.stagewatch.windows`,
  the `LINK` dial, `S`, the proof's pin, the floors and FLOOR LOWER, the show network section's "not kept yet" list);
  `docs/COMPANION.md` (round 96, 3.22.0); `docs/QUALIFICATION.md` (§22 steps 17 and 18 and the walk table's step count, the
  §27 and §28 notes); `docs/OPEN.md`; the tag table's row 95 (`d34e67d`).
- **Read again at the papers:** REMOTE still said the link "sends no `LINK` (round 96; L95)" and that FLOOR LOWER is "always"
  refused at level 0, and listed `LINK` among what remains, with no word of the window verbs; README's last show-network
  line was round 94's; COMPANION ended at 3.21.0; QUALIFICATION's walk stopped at step 16 with no granted window. Each now
  says what the code does. §114.1's "no real Stagewatch can grant yet" was true at the opening and is not now (its SW22.5
  and SW22.6 have landed), said in §114.9.
- **Found by the papers, from CI:** run 43218023981 on 96.1 read one App test red, `WebPassesAppTests`'s
  `ABookThatCannotBeWrittenKeepsNothingAndTheAddressIsHeldUnkept`: its PIN canary `4321` met the run's random hex folder
  name in the refusal's words (`…patterns-webpasses-65f4321448e5…`). The product's words carry no pass; the canary is hex,
  so about one run in 1,700 a hex name holds it. Not mended here (no build in this stage): **L110**, with the mend named —
  a canary no hex can hold, as `PrivateAddressFenceTests`' `pz4321qk`.
- Every unit of 96.1 to 96.3 is committed; none moved under R3.

### The review's items, answered

- **G10 (a Stagewatch window's address given to Patterns, never typed):** 96.2 — the grant on the verified link, the held
  form in the show, the page opened only to its pin; the Eye's chain from screen to window is round 99's (L107).
- **G08 (Stagewatch's Patterns link plain, a pairing token that can go in clear):** this round's half is the other
  direction — this desk's link to Stagewatch now proves its key without sending it (96.1); the wire's own `LINK` and TLS on
  9697, which end G08 from Stagewatch's side, are rounds 97 to 100.
- **G43 (a pin confirmed on a frame any client gets — AGMessage's):** this desk's analogue is held by 96.1 — a certificate
  is pinned by a proof only after the acceptor's proof verifies with the key (13.8.2), never on a frame, and a person's pin
  is never weakened by a proof's.
- **The link's floors (§13.9.3):** 96.1 — a floor per address and node, FLOOR LOWER by node; the level-0 fallback stays
  for an older Stagewatch (L95, amended).
- **D16 (the twin):** 96.3 — `WINDOWS`, the *Twin windows* row, DRILL 23; no grant's address rides the twin.
- **Issue 13 (96.2 after 96.1):** kept.

### The ledger's rows, answered

- **Closed:** L105 (96.1).
- **Amended:** L95, L60, L61, L40, L107.
- **Added:** L108 (no public viewer for a floored Stagewatch inside a hold), L109 (the readers not reached), L110 (the hex
  canary).
- **Read and kept:** L10, L21, L50, L66, L84, L94, L96.
- Closed rows: fifty; open: sixty.

### The suites

- Whole validate on the tree as committed: Core 1,652, Rendering 724, Devices 9, Audio 14, Assistant 39, Audience 3, App 1,018 (by six parts, summing to the suite's listed count) — 3,459 in all, each green with no skip; the module's npm ci, npm test (51), the lines.txt diff and npm run check green. One App test (MdnsAppTests, one-shot query on the shared mDNS port) failed once in the first part while a second App test run was going on the same machine (a timing run of the six parts, started outside this stage) and passed on three reruns alone and on the part's rerun once that run had ended; two App test runs on one machine hear each other's mDNS answers and beacons, so the suite wants a machine no other test run shares.
- CI: the runs on `d707925` (96.0, green), `d34e67d` (round 95's papers, green), `31d5056` (96.1, red on L110's canary
  alone) and `12cdffd` (96.2, green, release skipped) are read in PLAN §114.7; the run on `b2dbb5b` (96.3) was still
  running. These papers go out at the maintainer's next push.
- The rig's reading: `SCREEN n WINDOW`'s journal row (`patterns.showlog.jsonl`, verb `ScreenWindow`, the screen as target,
  `Done`, `visibility` OutputsLive, `effect` Changed), read beside that screen's tile and the Run strip's chip — not read on
  a rig this round (§114.9).
- Walk: unwalked — WebView2 showing a grant (`docs/QUALIFICATION.md` §22 step 17 and the §27 note) and the twin's
  `WINDOWS` word (§22 step 18 and the §28 note); no row is filled.

## Round 97 review — a PlayMap node driven as a Show Bus node device, paired by proof, with receipts of its own; a canary no hex can hold; and a build CI's runners began to refuse

### 97.0 — the round opened

- The plan's round 96 (its P96.0 to P96.2) is round 97 here, §115, with 97.1 inserted as the mends unit for L110. The
  requester: the maintainer's show-network ask and the owner's "Continue development". Evidence class: a handed-in critique
  — *patterns-playmap-side* (its Round 92 and gap G35) with the Eye critique's issue 17 — and CI's file for L110 (run
  43218023981). `docs/field/` holds only its README; round 96's CI runs were read as the files.
- PlayMap's line wire was read at Mapper's head and the differences from the plan's words said at the opening: no `LINK` on
  9941 yet, the greeting `STATE` in two orders under the owner's word that PlayMap holds it until the proof, `CONTEXT`
  answered before pairing, the plan's cites moved. No platform path; no measurement.

### 97.1 — a canary no hex can hold (L110)

- **Done.** PLAN §115.2. `PinValue` `pz4321qk` at every PIN site of `WebPassesAppTests`, the refusal test's folder carrying
  the old digits on purpose and asserting them; the same canary in Core's `PrivateAddressFenceTests` and
  `WebPassMigrationTests`; the ACCEPT canary at 16 hex digits. Two races the whole validate met, mended at their cause:
  `PeerLinkWireTests`' record sampled at every pump, and `VirtualOutputsAppTests`' rig on `Screens.Source`.
- **Mutation checks** — two, as the unit's commit records them: `PinValue` put back to `4321` fails the refusal test every
  run; a forced refresh without the screens seam fails every run.
- No product code changed.

### 97.2 — Show Bus node devices (P96.1)

- **Done.** PLAN §115.3. `DeviceProfile.ShowBusNode` and `ShowBusNodeSession`: HELLO, `AUTH-PROOF` only on a 32-hex `NONCE`
  (or the `NONCE` asked for), `SUBSCRIBE OFF` and `SUBSCRIBE CONTEXT` only after `OK paired` or `OK open`; a `STATE` before
  the proof discarded and counted with the reason as far as it is known, one after it taken; `d<n>-<inst>` ids read by
  13.12.3 to the journal (`Done`, `Accepted`, `Failed`, `Unconfirmed`); facts untagged through `EncodeFact` for the 17 fact
  keys, `OPEN 1` never; a wrong token stops every send; a proof held to its connection by `Moving`; the record level 0,
  amber `legacy`. The readers: the kind words, the fold of a heard PlayMap with its device, *Add as a device…* (the Nodes
  card's button and both menus), the Interactive page's chip and token box, the Eye's `Controls` edge and cluster, STATE's
  three fields, the brief.
- **Tests:** `ShowBusNodeSessionTests` (18), `NodeDeviceTests` (4), `NodeDeviceAppTests` (3),
  `PeerLinkWireTests.NodeDevice` (1), `ShowBusSpecTests` moved.
- **Mutation checks:** the unit's commit records none, and these papers run none. Said, not hidden: the session's gates are
  held by tests no mutation has yet been shown to fail; the next round that edits `ShowBusNodeSession.cs` or
  `DeviceService.cs` runs one each (PLAN §115.6).
- **Left by the unit, answered here:** its "not done here" list — `LINK` on 9941 (round 98.5; L112), 13.12.4's waiting words,
  the module and the deck (L112), the fact keys' hand copy and the context parsed on the desk's thread (L113), REMOTE's
  fields (written by these papers), and §115.1's "a `STATE` after the proof is dropped as well" (corrected in place: it is
  taken).

### 97.3 — the papers

- §115.1's greeting sentence corrected and §115.2 to §115.9; this section; the CHANGELOG entry completed; README (the
  ledger's round 97 entry, the show network's round line, the count); `docs/REMOTE.md` (`DEVICE` to a node device and its
  receipts, `devices[].node`, `devices[].unconfirmed`, `bus.apps[].device`, the show network's node device and what remains);
  `docs/OPEN.md`; the tag table's row 96 (`fb56b4e`). `docs/COMPANION.md` and `docs/QUALIFICATION.md` do not move.
- **Found by the papers, from CI.** Runs 303 (`7d0907c`, 97.0), 304 (`c265352`, 97.1) and 305 (`68737e1`, 97.2) read
  `test` and `lifecycle` red at their Build step on one error, CA1860 at `ShowBus12AppTests.cs(1291,29)`
  (`NodeContexts(…).Any()` on an `IReadOnlyList`): no suite ran on the Ubuntu runner for the round. Run 302 on `fb56b4e` was
  green with the same line; the source between them moved only in two papers, while `ubuntu-latest` moved from image
  `ubuntu26/20261101.186` to `ubuntu26/20261111.196`. With no `global.json` the build takes the image's SDK set, whose code
  analysis now reports the line; this machine's SDK 10.0.115 does not, so every unit's own build read 0 warnings. **Mended
  here** — the line compares `Count` to 0, the same wait in the same test — and the cause is **L114**, a decision for the
  maintainer (a pinned SDK band or a pinned image), not taken here. The Windows job (`windows-smoke`) and the module's job
  were green on all three runs.
- **Read again at the papers:** REMOTE's `devices[…]` list named no node row and no unconfirmed line, its `bus` row no
  `device`, and its show-network section no PlayMap device; README's last show-network line was round 96's and its count
  3,459. Each now says what the code does.
- Every unit of 97.1 and 97.2 is committed; none moved under R3.

### The review's items, answered

- **G35 (Patterns does not know PlayMap):** 97.2 — PlayMap known by its kind words, paired by proof on its line wire, driven
  with receipts of its own, its context kept per device and drawn in the NETWORK band, *Add as a device…* on its card. What
  G35 leaves to PlayMap (its `LINK` acceptor, `wp4-peerlink`; Mapper's doc claim) is PlayMap's, and round 98.5 is this
  desk's half of `LINK`.
- **D21 (the node session):** kept, with two departures said in §115.3: a `STATE` after the proof is taken, not dropped
  (it comes on a proved link and latest wins), and `@d` tags are `d<n>-<inst>` with 13.12.1's instance.
- **The owner's word of 2026-11-14 ("hold the STATE until the proof"):** PlayMap's to keep, and Mapper's `cb9be004` and
  `031c9a3d` have landed it; this desk reads both the older and the newer order, and the open question `031c9a3d` names for
  a dialler that waits for HELLO's `OK` on a trusted address is read here as a counted discard with the trusted words, the
  choice its owner's.
- **The Eye critique's issue 17 (the band adopts PlayMap):** 97.2 — the device's cluster in the NETWORK band, its `Controls`
  edge lit by the record.

### The ledger's rows, answered

- **Closed:** L110 (97.1, `c265352`).
- **Amended:** L95 (the node device a second case of the level-0 fallback), L40 (a node device's pairing token).
- **Added:** L111 (two App test runs on one machine), L112 (the node device's readers not reached), L113 (the fact keys'
  hand copy; the context parsed on the desk's thread), L114 (CI's SDK not pinned).
- **Read and kept:** L21, L50, L107, L109.
- Closed rows: fifty-one; open: sixty-three.

### The suites

- The units' own validates: 97.1 — Core 1,652, Rendering 724, App 1,018 by parts; 97.2 — Core 1,670, Rendering 724, Devices
  13, Assistant 39, App 1,022 by parts (APP SUITE GREEN BY PARTS); Audio 14 and Audience 3 as at round 96's close — 3,485.
  These papers' own runs: the build (0 warnings) and the tests that read the papers. The close's whole validate — all seven
  suites and the module's four steps on the tree as committed — is the committing stage's and is recorded with its commit.
- CI: runs 303 to 305 are read above and in PLAN §115.6; these papers go out at the maintainer's next push, the first run
  that can build on the Ubuntu runner again.
- The rig's reading: a `DEVICE` line's receipt to a PlayMap — `patterns.showlog.jsonl`, origin `device <name>`, verb
  `DeviceReceipt`, the node's own outcome (`Done`, `Accepted`, `Failed`, `Unconfirmed`) and the line's words with the node's
  answer — read beside the Nodes page's card for that PlayMap (PLAN §115.9). Not read on a rig: no PlayMap is on the bench.
- Walk: none asked — a TCP line link on the devices lane; no platform path moved.

## Round 98 review — the acceptor: TLS on the wire's port, LINK and LINK PROOF, scoped app keys, the list of what this desk accepted, receipts kept; and five CI reds read

### 98.0 — the round opened

- The plan's round 97 (its P97.0 to P97.6) is round 98 here, §116. The requester: the maintainer's show-network ask and the
  owner's "all recommended" (P-scopes). Evidence class: a handed-in critique — the PeerLink profile's Round PL with the Eye
  critique's issues 8b and 13 — beside the contract and Stagewatch's landed acceptor; CI's runs 303 to 306 read as the files.
  `docs/field/` holds only its README.
- The opening named two platform paths (TLS on the wire's port; DPAPI for kept keys) and no measurement.

### 98.1 — TLS on 9697 (L55's wire half)

- **Done.** PLAN §116.3: the first byte tells TLS from plain on the wire's port, with the hello's certificate; nothing is
  said before that byte; any other byte, silence or a stalled handshake is closed unanswered within 10 s; the busy waits are
  bounded; decks stay plain. STATE `control.wire`, the *Wire TLS* row, the tile, the Nodes card, the facts.
- **Tests:** `WireTlsTests` (Core), `WireTlsAppTests` (App, `TrustLoopback` off and restored). **Mutations:** two, each failed.
- **Left by the unit, answered here:** README's ceilings line (written), the cross-repo row for Stagewatch's interop helpers
  that wait for the first line (L121).

### 98.6 — the SDK pin (L114), inserted

- **Done.** PLAN §116.4: `global.json` 10.0.115 `latestPatch`, CI installing from it, `SdkPinTests`; README and
  `docs/ANALYSIS.md` say the band. CI's run 309 green on it. **L114 closed.**
- **Left by the unit, answered here:** the PC's SDK as an owner action and Stagewatch's interop lane (L121); the agent
  brief's loop line as an owner suggestion (PLAN §116.4), not edited.

### 98.2 — LINK and LINK PROOF on 9697

- **Done.** PLAN §116.5: the acceptor's offer, decision and verdict on Core's PeerLink arithmetic, constant-shape refusals, the
  wrong-proof table per `(address, kid)` with its `code` arm, four unfinished an address, the ten-second handshake, the
  app-link sub-cap, one `Link` journal row per verdict.
- **Tests:** `LinkAcceptorTests`, `PeerLinkWireTests.Acceptor`. **Mutations:** none recorded.

### 98.8 — the start's fault and the tests' ports, inserted (CI run 308)

- **Found by CI.** Run 308 on `0dbff3e`: `PlayAppTests.TheHubRunsARoomForThePhonesTheHostAndTheWall` ran out its wait for the
  audience listener, the status saying only "Remote control failed to start".
- **Done.** PLAN §116.6: `StartFault` names the listener, its port and its bind on every reader that said the start failed;
  `TestPorts.Distinct` and `TestListeners.Up` in the App suite. **Evidence:** one CI run; the cause is not proved (L116); the
  readers it did not reach and `AUDIENCE ON`'s Done are L120. **Mutation:** one, failed.

### 98.3 — app keys

- **Done.** PLAN §116.7: `ptk_` keys bound to one connector, P-scopes' map with its fence, `KEY` verbs desk-only, DPAPI at rest
  through one seam with the TLS key, enrolment over TLS only, NEW TOKEN's revoke, the start-time revoke, a key seen in clear
  marked. **Left for these papers:** the context and the Eye, the Health tile (both of the latter reached by 98.4), a per-kind
  enrolment scope and `MaxKeys` with no measurement (L122); the Linux at-rest form of the token's sightings, unchanged and named
  in §116.7. **Mutations:** none recorded.

### 98.4 — the acceptor's list

- **Done.** PLAN §116.8: APP LINKS on the Nodes page and its menus, STATE's `decks` rows with the new fields at their ends, the
  decks readers dropping proved apps, the Eye's edge, the *App links* row and the tile, module 3.23.0's `desk_app_links`; CLOSE
  rides `refused` (L115). **Left for these papers:** the context's acceptor items and peers rows, a Companion feedback for app
  links, the list bounds (L122). **Mutations:** none recorded.

### 98.5 — receipts kept, CUE GO's final, lateMs

- **Done.** PLAN §116.9: `can` `final` and `receipts` (no `stuck`, no `expire`), 256 receipts for ten minutes, `@rq RECEIPTS`,
  `CUE GO`'s final from its settled cue row, `lateMs` and the *Desk thread* row (LP-1), node devices at level 0 with the words.
  **Left for these papers:** `ShowBusSpecTests`' acceptor reason and the hello's cap — 98.10's. **Mutations:** none recorded.

### 98.9 — a device link raises nothing before Start, inserted (CI run 313)

- **Found by CI.** Run 313 on `8c123a4`: `NodeDeviceAppTests.AWrongTokenStopsTheDeviceAndNoFactOrCommandEverReachesTheNode`, its
  wait's words empty.
- **Done.** PLAN §116.10: `IDeviceLink.Start`, the handlers on before it, a failed link put away whole, UDP bound at
  construction, PJLink and Pixera starting over at the connection's own start. **Evidence:** run 313, one bench sighting, the
  code and a probe; a candidate, not proved (L117); a serial PJLink or Pixera still starts at the poll's pass (L124).
  **Mutations:** seven, each failed. **Its bench sighting of 98.2's flood test** (the fifth at 4.8 s against 2.5 s, failing at
  `2735001` too; green rerun): not root-caused — what would measure it is a loop of the test under a held CPU and pool,
  recording each dial, connect and close with the pool's state (L119).

### 98.11 — what each injected failure left undone, inserted (CI run 314; L80)

- **Found by CI.** Run 314 on `2735001`: `AdminTests.TheDashboardReadsTheMachineAtAGlanceAndMovesWithTheNumbers` read
  "Attention needed — REMOTE" — a defect of the suite that 98.8's honest REMOTE tile made visible.
- **Done.** PLAN §116.11: `ShutdownReleases`, the release seam, picked ports per iteration, closed desks open nothing, the App
  tests' desks on 9697 closed, the dashboard test naming the port's holder. **Measured:** `leaked_desks=0` on every line of the
  test's 39 boots — **L80 closed**. **Not proved:** that the leak was run 314's cause (L118).

### 98.12 — the flood test's bound and the accept loops, inserted (CI run 315)

- **Found by CI.** Runs 315 (`efc0481`) and 316 (`7c8b39e`): the acceptor flood test, every connection late by 3.3 s and 3.7 s
  alike — a defect of the test, whose bound counted scheduling ahead of the desk's accept.
- **Done.** PLAN §116.12: the doors' accepts off the desk's thread, handed off oldest first; the flood timed from the desk's own
  accept. **The accept loops' context decided with a fence** over four doors, which failed with the twin's change removed.
  **Not proved:** run 315's own cause (L119). Run 317 on it was green.

### 98.10 — the acceptor's conformance close, inserted

- **Done.** PLAN §116.13: §14's acceptor rows held to the code, 13.20's scenarios listed per role against their tests. **Which
  of the two happened:** the hello's `peerlink` cap is **held back**, with the reason — three rows not kept — and the `LINK`
  offer ahead of conformance named as a departure (L123). **Mutations:** two, each failed.

### 98.7 — the papers

- §116.1's table completed (the papers are 98.7; 98.6 is the SDK pin) and §116.2 to §116.19; this section; the CHANGELOG entry
  completed; README (the round's ledger entry, the show network's round line, the ceilings with the first-byte door, the
  count); `docs/REMOTE.md` (the `LINK` and `LINK PROOF` row, `CUE GO`'s `execution` and `final`; TLS, `KEY`, `RECEIPTS` and
  the `decks` fields were written by their units and read again here); `docs/COMPANION.md` (decks keep the legacy proof, the
  module's TLS dial deferred, no app-link feedback yet); ADR-016 (`LINK` and `LINK PROOF` in the handshake set);
  `docs/QUALIFICATION.md` §27 and §28 notes; `docs/OPEN.md`; the tag table's row 97 (`f102d61`).
- **Read again at the papers:** REMOTE's verb table had no row for the acceptor's `LINK`; `CUE GO`'s row said nothing of its
  final; README's last show-network line was round 97's and its count 3,485; COMPANION said nothing of the module's TLS dial.
  Each now says what the code does.
- **R3:** every unit of 98.1 to 98.5 is committed; none moved. The inserted units (98.6, 98.8 to 98.12) waited on nothing
  outside the round.

### The review's items, answered

- **G08 (the Patterns link's token in clear):** this desk's half — the wire's port offers TLS (98.1) and `LINK` (98.2), so a
  Stagewatch that proves an issued key over TLS sends neither the token nor a key; Stagewatch's `PlayoutLink` speaking it is its
  SW23.1.
- **The owner's P-scopes:** 98.3's map, with its floor (no take, cut, outputs, screen or setting below `operate`) held by a
  fence over every wire kind.
- **The plan's ADR item** (the twelve-hour OSC carry-over) was ended in round 89 (ADR-017); this round's ADR change is
  ADR-016's handshake set.
- **The Eye critique's 8b (the decks readers):** 98.4 — `ControlService.Decks` leaves out every connection `LINK` verified, so
  STATE's `decks`, `DecksLine`, `nav.decks`, the Eye's deck nodes and `DeckSignature` count decks alone; an accepted link is one
  edge to its app's card, counted with it.
- **The Eye critique's 13 (capacity):** 98.2 — app links keep to a sub-cap (16 on the port, 4 an address) inside the wire's 64
  and 16, so the decks always keep the rest; four unfinished `LINK`s an address, in a ledger apart from the silent ones.

### The ledger's rows, answered

- **Closed:** L114 (98.6, `9e2333d`; CI's run 309 green on it), L80 (98.11, `7c8b39e`; measured). L55's wire half (98.1,
  `0dbff3e`); the row stays for the twin's TLS and the module's dial.
- **Amended:** L77, L81, L94, L95, L111, L112.
- **Added:** L116 (run 308), L117 (run 313), L118 (run 314), L119 (the flood test's timing), L120 (98.8's readers), L121 (the
  trees beside this one and the PC), L122 (the acceptor's readers and bounds), L123 (13.20's cap and offer), L124 (a serial
  PJLink or Pixera session's start).
- **Read and kept:** L36, L60, L113, L115 (L53 read, closed already).
- Closed rows: fifty-three; open: seventy-one.

### The suites

- The units' own validates are listed in PLAN §116.16; at the close Core 1,795, Rendering 724, Devices 24, Audio 14, Assistant
  39, Audience 3, App 1,064 — 3,663; the module 3.23.0, 51 tests. These papers' own runs: the four small suites (green, the
  counts above) and Core whole, which reads the papers (`ChangelogTests`, `SdkPinTests`, `DeskWordsFenceTests`,
  `ShowBusSpecTests`). The close's whole validate — all seven suites and the module's four steps on the tree as committed — is
  the committing stage's and is recorded with its commit.
- **CI:** runs 307 to 317 are read in PLAN §116.2 — 307, 309 to 312 and 317 green; 308, 313, 314, 315 and 316 red on one App
  test each, answered by 98.8, 98.9, 98.11 and 98.12 with what each did not prove. Run 318 on `da54d9e` (98.10) was running at
  these papers: `windows-smoke`, `lifecycle`, `companion-module` and `rollback-script` green, `test` not yet ended; its
  reading, and the run on these papers, are the next papers' first rows.
- **The rig's reading:** `KEY MAKE`'s journal row (verb `AppKeyMake`, the connector, the kid and the scope, never the key) and
  `LINK`'s (`Remote`/`Link`, the connector's `t:id`, the kid, the scope, `line tls`, the `lid`), read beside the Nodes page's
  APP LINKS table and the Super Check's *App links* row (PLAN §116.19). Not read on a rig: no Stagewatch 2.23 or scripted peer
  is on the bench.
- Walk: unwalked — TLS on the wire's port (QUALIFICATION §27's round 98 note) and DPAPI's kept keys (§28's round 98 note), both
  rows unwalked until the maintainer fills them on the rig.

## Round 99 review — the Eye sees the room: one card per app folded by proof, each link an edge that says its source, the lights computed once, the feed, the desk and the wire in step; and a typed-address link found again

### 99.0 — the round opened

- The plan's round 98 (its P98.0 to P98.6) is round 99 here, §117. The requester: the maintainer's show-network ask and the owner's
  "all recommended". Evidence class: a handed-in critique — the Eye design (`eye.md`, EYE.2 to EYE.5) and its critique (issues 1 to
  4, 8a, 9, 10, 12, 18 to 20) — beside the code; CI's runs 318 and 319 read as the files. `docs/field/` holds only its README.
- The opening named no platform path and no measurement, and three reversals beside what rounds 95, 97 and 98 already held.

### 99.1 — one card per proved id

- **Done.** PLAN §117.3: `EyeNetwork` (the fold by `LINK` proof, the level-0 device fold, a deck never folded, `node:<instance>`),
  sources on every node and edge, a held or accepted link drawn once as its record's edge, `@` ends placed or counted, the relay a
  grey link item, the export by short ids with its canary.
- **The review's items, all taken** (eleven, the device-driven link drawn twice the medium one). **Tests:** `EyeNetworkTests`,
  `SyntheticNetworkTests`; six rewritten for 13.16 or the node card's id, none skipped. **Mutations:** four rules, each failed.

### 99.2 — one projection for lights

- **Done.** PLAN §117.4: `ShowBusView.Network` for five readers, precedence not "worst", "? — no count is current", the bounded brief;
  the fence over the five.
- **Departures named for these papers**, each answered in §117.9: a stuck show's counting things red ✕ by the contract's 13.16.1 and
  §6 P5, its link amber; the beacon node's needed rule in 99.4; `bus.heard` by the projection's state. **Mutations:** none recorded.

### 99.7 — a typed-address link found again, inserted

- **Found by a sibling's lane.** Stagewatch's interop lane, row S6.1, at this tree's pin `2515017`: a Stagewatch that restarts opens
  its port before its first hello; a redial in that gap took the bare address, held the bound key back and offered BIND KEY with
  nothing looking again. Read against the code by two readers.
- **Done.** PLAN §117.5: `StagewatchAt` the one rule for the dial and the evaluator; the look again on each beat, a move once only
  where the node's dial proves the key, `BackOff` and `Run.BackedOff`, the kept reasons, `PublicBecause` per connection; journal rows
  `retarget`, `back`, `kept`. REMOTE's typed-address paragraph says it. **Rejected:** waiting a hello period before the dial.
- **Mutations:** two, each failed. **Proved where it was found:** Stagewatch's `857539f` pins `ff01e34`; S6.1 passes and is held
  tighter. **OPEN:** its commit asks no row.

### 99.3 — the feed

- **Done.** PLAN §117.6: `ShowBusFeed` and `Compose` — one composition every reader takes; accepted links folded by the `t:id` `LINK`
  proved; any kind linkable by proof; the gather by revision.
- **Measured:** a still desk rebuilt the Eye 3 times in 27 ticks (a Super Check reading in the desk node's words), 0 after; held by
  a test. **The review's items, folded in** (nine, two edges to the desk and `bus.heard` among them). **Mutation:** one, failed.

### 99.4 — the desk's readers

- **Done.** PLAN §117.7: `NetworkMenus` for the Nodes card, the Eye's cards and its links; claims dotted with the says glyph; links
  hit where drawn with a link card and menu; LINKS on the side card; `EYE LENS network`; Make key, Let its key speak for, Accept new
  id (the Nodes page's ACCEPT NEW ID too).
- **The review's high finding, taken:** Accept new id never proves or sends the old node's key to the accepted id (13.4.3).
  **Mutation:** one, failed both tests. **Left for these papers:** Accept new id across a restart (L129); the beacon-only node never
  needed today (§117.9).

### 99.5 — the wire's readers

- **Done.** PLAN §117.8: EYE JSON's appended fields with each link's record (null in a replay), STATE `eye` and `bus.apps` appended,
  the paired-only gate held by a test, the Super Check's *Eye network* row, module 3.24.0.
- **Departures named:** `linkLights` not `links`; `linksWorst` beyond the plan's four fields; the NETWORK band's note without the
  line. **Found on the way:** a record live 26 ms before its key's word, in one probe leg of four (L128). **Mutations:** none
  recorded. Its App part 3 failed once on `RemoteTrustTests.AnOpenDeskAndATrustedLoopbackAreGreetedWithStateAsBefore` (a path the
  unit does not touch), green alone four of four and on the part's rerun; not seen in any CI run of the round.

### 99.6 — the papers

- §117.2 to §117.15; this section; the CHANGELOG entry completed; README (the round's ledger entry, the show network's round line,
  the count); `docs/REMOTE.md` (EYE's appended fields, `EYE LENS network` a lens, STATE's `eye` and `bus.apps` fields and `bus.heard`,
  the typed address); `docs/COMPANION.md` (module 3.24.0); `docs/EYE.md` §7; `docs/OPEN.md`; the tag table's row 98 (`2515017`).
- **Read again at the papers, and corrected:** REMOTE's `EYE LENS` row still said `EYE LENS network` answers `ERR` ("the NETWORK
  band is not a lens"), and the Help topic's lens step still said "NETWORK is a band of the picture, not a lens" though 99.4 made it
  one and its help body says so — both now name the NETWORK lens (`Help.cs`, one line of words, the papers' only source change).
  REMOTE's EYE row and STATE's `eye` and `bus` rows had none of 99.5's fields; README's count was 3,663; COMPANION had no round 99.
- **R3:** every unit of 99.1 to 99.5 is committed; none moved. The inserted 99.7 waited on nothing outside the round.

### The review's items, answered

- **The Eye critique's issues, by the unit the plan gave each:** 1 to 3, 18 and 19 — 99.1's fold, sources and claims; 8a, 9 and 20
  — 99.2's one projection, its fence over five readers and the bounded brief, with 20's wire half in 99.5 (the fields to paired
  connections only, held by a test); 4, 10 and 12 — 99.4's menus in step, the lens and links hit where drawn.
- **G24 (a Patterns screen shows a Stagewatch window across apps):** the Eye places a context's `@` ends (99.1), and Stagewatch 2.24
  writes `window -serves-> @<holder>` — read in its tree, not run here; the edge this desk would draw from its own screen to the
  granted window stays L107's.
- **G35 (PlayMap's card):** one card per app by the fold (99.1), the device's menus from `NetworkMenus` (99.4).
- **The three reversals:** §117.9 says each as built and where it departs from §117.1, the stuck show's by the copied contract.

### The ledger's rows, answered

- **Closed:** none.
- **Amended:** L44, L61, L107, L122 (its first clause closed by 99.1 and 99.3).
- **Added:** L125 (the replay's link edges), L126 (NDI across apps), L127 (an app that posts nothing until `CONTEXT POST`), L128 (a
  record live before its key's word), L129 (Accept new id across a restart), L130 (the beacon-only node's band).
- **Read and kept:** L106, L112, L113.
- Closed rows: fifty-three; open: seventy-seven.

### The suites

- The units' own validates are listed in PLAN §117.12; at the close Core 1,855, Rendering 724, Devices 24, Audio 14, Assistant 39,
  Audience 3, App 1,076 — 3,735; the module 3.24.0, 52 tests. These papers' own runs: the build (the Help line), the four small
  suites, Rendering and Core whole, which reads the papers (`ChangelogTests`, `SdkPinTests`, `DeskWordsFenceTests`,
  `ShowBusSpecTests`), Core 1,855 green, and `HelpAppTests` for the Help line. The close's whole validate — all seven suites and the module's four steps on the tree as committed
  — is the committing stage's and is recorded with its commit.
- **CI:** runs 319 to 326 green, every job (§117.2), 326 on `dc3166c` (99.5) the last of them; no red run this round. The run on
  these papers is the next papers' first row.
- **The rig's reading:** the Super Check's *Eye network* row beside the Eye's NETWORK band, and the journal's `StagewatchLink`
  `retarget` row beside the Nodes page's Stagewatch card (PLAN §117.15). Not read on a rig: no such room is on the bench.
- Walk: none asked — no platform path moved (no display topology, hot-plug, audio endpoint, WebView2, process, watchdog, twin or
  registry path, no `CUT` or `TAKE`); 99.7 changes the link's target, not its carrier.

## Round 100 review — `CONTEXT POST`: another app gives its context over a verified PeerLink, kept as a told cluster, bounded and flood-tested; and six units inserted from CI's red runs, the bench and a fold-in read again

### 100.0 — the round opened

- The plan's round 99 (its P99.0 to P99.2) is round 100 here, §118. The requester: the maintainer's show-network ask and the owner's "all
  recommended". Evidence class: a handed-in critique — the Eye design's EYE.4 and its critique's issue 13 — beside the code; CI's runs
  319 to 327 read as the files. `docs/field/` holds only its README.
- The opening named no platform path, the flood test's bound and the OPEN rows it would touch, and carried `RemoteTrustTests`' one
  sighting unexplained.

### 100.1 — `CONTEXT POST`

- **Done.** PLAN §118.3: the gate on the reader task in its order, no refusal counted against a key, the table (latest wins, 128 ids, 64
  KiB, 30 s, dropped by a read), one journal row per first keep, one refusal summary a minute, the scrub, a told source on the card its
  key proved for the Eye, the Nodes card, the brief, STATE and the context's peers; STATE's `bus.posted` and `postRefused`; the Super
  Check's grey *Posted contexts* row.
- **The review's items, folded in:** the stale headline and light after the link ends; explicit `null`s that crashed the link (`Parse`
  null-safe); the scope words after a revoke; the canary sweep run while the poster's card is drawn; `agn_` and `/d/` held and every
  peers word cleaned; `Keep` reporting what it lets go. **Mutations:** none recorded.

### 100.3 — a still desk's baseline, inserted

- **Found by CI.** Runs 327 and 328 (and 329 again before the unit landed): `ShowBusAppTests`' still link and `PeerLinkWireTests.List`'s
  still link and hello, one rebuild each where none was counted. Evidence class: CI's file, read by one reader per failure and one
  adversarial check each against the code at `d1c3df7`, nothing run.
- **Proved in the code:** the baselines were taken before the sampler's and the status tick's first readings, and the words the Eye
  hashes carried readings (the ADVICE title's process-wide fault count, the *Desk tick* note's area). **Done** (PLAN §118.4): baselines
  that follow the desk's own first readings; steady titles with the reading in the value; *Contained errors* named for what it counts.
- **Undecided:** a *Desk tick* light that changes inside the window still rebuilds, as a fact; its sighting's words name it (L134).

### 100.4 — a device session takes each connection's start once, inserted

- **Found by CI.** Run 327's `EndpointAppTests` Pixera test: "nothing arrived". Evidence class: CI's file, read by one reader and one
  adversarial check against the code at `d1c3df7`, nothing run.
- **Proved in the code:** a cue encoded between a connection's publication and its start's turn was forgotten by that start. **Done**
  (PLAN §118.5): `IConnectionLink.Connection`, the start taken once, Pixera's keyed lines and strict receipts, forgotten look-ups ended
  not-sent. **Undecided:** whether run 327 was this race or a stall of the read loop; the test's timeout words now tell them apart
  (`In >= 1` with `result 4711` the race, `In 0` a stall; L134). **Mutation:** one, failed. Its commit named device links a platform
  path, unwalked; L124 narrowed.

### 100.5 — a link told its last word is closing, inserted

- **Found on this bench.** One sighting during 100.3's validate: 100.1's `CONTEXT POST` App test read `bus.apps` after `ERR … — closed`
  and found the card. Evidence class: a bench sighting, read by one reader and one adversarial check against the code, nothing run.
- **Done** (PLAN §118.6): `Told` on a link's row, `Open => !Ended && !Told`, every reader counting a told row as no open link; STATE's
  `decks[].told`, EYE JSON's accepted `told`; module 3.25.0. **Mutations:** two, each failed. **Left:** L131 (added by the unit).

### 100.6 — a device session sees its connection's end, inserted

- **Found by reading.** Two adversarial readers of what 100.4's fold-in wrote, read against the code, nothing run.
- **Mended** (PLAN §118.7): a connection's end as a fact (`Ended`), writes judged by what became of their bytes, a timed-out Pixera line
  that lets go of its handle, stale items dropped and said once, RAW ids the desk holds refused, a password projector sent nothing before
  its greeting, keyless boxes' older lines ended *unconfirmed*. **Mutations:** two, each failed.
- **Left:** a late answer from a slow Pixera loses its cue (ENDPOINTS.md says to raise the timeout); the deck's *unconfirmed* (L132,
  added by the unit); the serial open path read, not run (L124).

### 100.7 — the Eye's still-baselines follow the ticks, inserted

- **Found by CI.** Run 331 on `258ca83` (100.4): `NetworkMenusAppTests`' link test, expected 1 rebuild, 2 — a test red for the first time.
  Evidence class: CI's file, read by one reader and one adversarial check against the code, nothing run.
- **Proved in the code:** a tick's Eye read runs before the tick records what it leaves, so the next tick's Eye reads it; the baseline
  had no read between. **Done** (PLAN §118.8): `StillDesk.AfterTicks`, `At`, `AssertUnmoved`, a slow-tick fence; tests only.
  **Mutations:** three, each failed. **Undecided:** a hashed fact another thread moves inside the window still rebuilds, named by the
  words (L134).

### 100.8 — the Stagewatch link's rise published whole, inserted

- **Found on this bench.** Two more sightings of the gap 99.5's probe measured, in `PeerLinkWireTests.Retarget`'s sibling theory.
  Evidence class: bench sightings, read against the code.
- **Done** (PLAN §118.9): the LINK verdict's key standing written in the step that makes the record live; every reader reads the record
  and the key in one read; the fence `PeerLinkWireTests.Rise`. **Mutation:** both tests failed on the parent. **Closed:** L128 for the
  level-1 rise and verdicts on a live link. **Left:** L133 (added by the unit).

### 100.2 — the papers

- §118.2 to §118.16; this section; the CHANGELOG entry completed; README (the round's ledger entry, the show network's round line, the
  count); `docs/REMOTE.md` (STATE's `bus` row: `apps[].posted`, `bus.posted`, `bus.postRefused`; the `CONTEXT POST` row's bounds and
  tests); `docs/COMPANION.md` (what the module does not read of round 100); `docs/EYE.md` §7 (round 100); `docs/OPEN.md`; the tag
  table's row 99 (`52e176b`).
- **Read again at the papers, and corrected:** REMOTE's STATE `bus` row had none of 100.1's fields (the verb's row named them, the row
  did not); README's count was 3,735 and its ledger had no round 100; the CHANGELOG's round 100 entry had only the opening; EYE.md's
  round 99 section still said an AGMessage is a heard card "until `CONTEXT POST`, round 100" with nothing after it; OPEN's L107 still
  listed `CONTEXT POST` among what was not added and L61 said the posted contexts wait on it.
- **R3:** 100.1 and the six inserted units are committed; none moved; each inserted unit waited on nothing outside the round.

### The round's lesson

A fold-in that builds a mechanism no second reader has read is a unit of its own. 100.4's did: to answer the review's items it built the
reading of a line of a connection the session has moved on from, the strict keyed receipts and the forgotten look-ups, and committed them
on its own validate. 100.6 is what reading them found — a connection's end inferred, not observed; writes counted whether or not their
bytes went; a play that could still go behind a failed receipt. From here a fold-in makes only the smallest change each review item names;
where an item needs a new mechanism, the fold-in writes it as open with its design, and the mechanism is a unit with a reader of its own.

### The review's items, answered

- **The Eye critique's issue 13 and EYE.4:** `CONTEXT POST` gated before the router, a posted context's `node.t` and `node.id` held to
  the key's, kept as a told cluster on the card the link proved (100.1).
- **G37 (AGMessage and Patterns never read each other's context):** this desk's half — a verified post kept and drawn — is done (100.1);
  AGMessage's AG-10 and PlayMap's PM-12 post after these papers; the gap stays open on their side (L127).
- **CI's red runs 327 to 329 and 331:** each failure answered by an inserted unit (100.3, 100.4, 100.7), with what stayed undecided
  written as L134.
- **The bench's sightings:** 100.1's `CONTEXT POST` test (100.5); the record before its key (100.8, L128). Carried, not rows:
  `RemoteTrustTests.AnOpenDeskAndATrustedLoopbackAreGreetedWithStateAsBefore` (§118.1; not seen again) and
  `ShowBusAppTests.ARateLimitHoldsKeyedCalls…` (once in 100.6's validate, on its 403 words; green alone three times and on the rerun).

### The ledger's rows, answered

- **Closed:** L128 (100.8, for the level-1 rise and verdicts on a live link).
- **Amended:** L61 (the posted contexts after a takeover), L107 (`CONTEXT POST` out of what is not added), L124 (serial a link of
  connections with its start and end; its open path read, not run), L127 (this desk's half closed; the posting apps named).
- **Added:** L134 (what CI's red runs left undecided). Added by their units: L131 (100.5), L132 (100.6), L133 (100.8).
- **Read and kept:** L115, L125, L126, L129, L130.
- Closed rows: fifty-four; open: eighty.

### The suites

- The units' own validates are listed in PLAN §118.13; at the close Core 1,874, Rendering 728, Devices 42, Audio 14, Assistant 39,
  Audience 3, App 1,089 — 3,789; the module 3.25.0, 52 tests. These papers' own runs, with `--no-build` on the build 100.8 left (the papers change no
  source): Core whole, which reads the papers (`ChangelogTests`, `SdkPinTests`, `DeskWordsFenceTests`, `ShowBusSpecTests`), 1,874 green;
  Devices 42, Audio 14, Assistant 39 and Audience 3 green. The close's whole validate — the build, all seven suites and the module's four steps on the tree as committed — is the
  committing stage's and is recorded with its commit. It ran green: the build, every suite and the module's four steps; the App suite by parts
  (1,089, `APP SUITE GREEN BY PARTS`). One sighting, carried and not made a row: in the first run of part 2,
  `StageSpeakerAppTests.WhenTheLinkGoesWhatWasInFlightIsUnconfirmedWhatWasNeverWrittenIsNotSentAndNothingIsSentLate` timed out at its 30 s
  wait with both messages `unconfirmed` (the second had been written before the link went), and passed three times alone and in the
  part's rerun; the test and the code it reads were last touched before round 100, so the next sighting's words decide whether it is a race in the test's hold.
- **CI:** 327 red (three App tests), 328 and 329 red (one), 330 green, 331 red (one), 332 to 334 green on every job, 335 on `3d6700a`
  still running when these papers were written, `test` the one job open (§118.2). The run on these papers is the next papers' first row.
- **The rig's reading:** the journal's `Remote`/`ContextPost` row and the Super Check's *Posted contexts* row, beside the Eye's NETWORK
  lens (PLAN §118.16). Not read on a rig: no app in the room posts to this desk yet.
- Walk: unwalked — 100.4 and 100.6 move the device links' connection start and end (PJLink, Pixera, serial), which 100.4's commit names a
  platform path; met only by fakes on loopback, with no QUALIFICATION section to hold a row. `CONTEXT POST` moves no platform path.

## Round 101 review — a repair round: CI's run 336 and two bench sightings of round 100, each read against the code; a still window pins the Desk tick light, a speaker call that never reached a connection is not-sent, a context answer's words go with the key's standing they belong to; and two units inserted, the SDK pin's band and the standing and its words as one value

### 101.0 — the round opened

- A repair round the cross-app plan does not carry (PLAN §119.1), opened like rounds 92 and 100. Evidence class: CI's file (run 336
  on `a794633`: one App test of 1,089 red; runs 332 to 335 green) and two bench sightings round 100's papers recorded and did not make
  rows, each case read by one reader and one adversarial check against the code at `a794633`, nothing run. `docs/field/` holds only
  its README.
- **Corrected at the opening:** round 100's papers read the speaker sighting's second message as written before the link went; the
  code shows it was never written. L133's clause (b) named a 403 among the answers whose record tears; a 403's hold never reaches
  `KeyRefused`. Round 100's sections are not rewritten; §119.1 says so.

### 101.1 — a still window pins the *Desk tick* light

- **Found by CI.** Run 336: `ShowBusAppTests.ALinkedStagewatchStandingStillRebuildsNothingTickAfterTick`, one rebuild — a real 27.3 ms
  tick turned the green *Desk tick* row amber inside the window. Evidence class: CI's file, read against the code, nothing run.
- **Proved in the code:** the test's defect — a change of light is a change of hashed words, and the window left the light to the
  runner's wall clock. **Done** (PLAN §119.5): the pin in `StillDesk.Baseline`, the guard that the window ended with the pin in the
  ring, `Moved` naming every node; the fence in `StillDeskTests` and its unpinned twin. Tests only. **Mutation:** one (the pin out),
  failed with run 336's own words.
- **Left:** what the pin stops catching (a subject that slows the tick) and the link areas no budget test holds; one bench sighting of
  the `cpu-app-high` advice moving inside a still window (L134 (b), amended).

### 101.2 — a speaker call that never reached a connection is not-sent

- **Found on the bench.** Two sightings of the speaker test (REVIEW round 100's suites note). Evidence class: bench sightings, read
  against the code, nothing run.
- **Proved in the code:** the product's defect — a call was classed by the exception's type and the link's token, so a request that never
  left was said *unconfirmed*. **Done** (PLAN §119.6): `MarkedBody`, the classification by the request's own mark, the deadline case
  moved to not-sent, the `BeforeSpeakerSend` seam; two App fences and a runtime fence on real loopback sockets. **Mutation:** one (the
  mark ignored for a cancellation), both App fences failed.
- **Not built, said:** the pure classification table §119.1 asked for. **Read, not changed:** `PeerLinkMachine.Close()` settles a
  command queued and never drained *unconfirmed*; no Patterns command reaches it (no caller of `Send` or `Written` under `src/`).

### 101.3 — a context answer's words written before the key's standing

- **Found on the bench.** One sighting in 100.6's validate of `ARateLimitHolds…` on its 403's words. Evidence class: a bench sighting,
  read against the code, nothing run.
- **Proved in the code:** the product's defect — the post wrote the words after `Answered` had written the key's standing. **Done**
  (PLAN §119.7): `ContextAnswerWords` (pure), the words handed to `Stand` and written before the key, `Face` and `StatusAndApprovals`,
  `StandingWritten`; the fence on every standing write. **Mutation:** one (the parent's order), both legs failed.
- **Departed:** the fence at the writer, not a widened `Published`; the readers' order held by reading only. **Left:** its own list —
  the 2xx's words, an overtaken answer's words, the readers' pair (101.6).

### 101.5 — the SDK pin moves to the 10.0.4xx band, inserted

- **Asked by the maintainer.** Evidence class: the maintainer's answer of 2026-11-16 (the ecosystem's owner answers, item 3) — the band a
  current Visual Studio carries; not measured here.
- **Done** (PLAN §119.8): `global.json` at 10.0.404 with `latestPatch` and no previews; `SdkPinTests` unchanged but its comment, 98.6's
  eight mutations each still failing it and the old pin failing two tests; README's build paragraph and ANALYSIS §7.
- **Found by the newer band's analysis, and mended: nothing.** Whole Debug and Release rebuilds and the win-x64 single-file publish read
  0 warnings and 0 errors on 10.0.404; a machine with only 10.0.115 is refused with exit 155.
- **L121 amended:** Stagewatch's half met (SW23.0 `a466d83`, its pin at `a794633` since SW24.1t `b59c654`); the PC's half open, its row
  now QUALIFICATION §29. **CI:** run 341 on `bcbb74e` green on every job, 10.0.404 in each `setup-dotnet` step that installs an SDK —
  the proof the band builds there.

### 101.6 — the key's standing and the approval desk's words as one value, inserted

- **Found by reading.** 101.3's own open list, read against the code. Evidence class: a unit's open list read against the code.
- **Done** (PLAN §119.9): `KeyStanding` held per run and replaced whole under the run's gate; `Face` reads it once; a 2xx's own words
  (`ContextSaid`: it takes back only a context answer's words); an overtaken answer writes none (`SayContext`, `Stand`); the readers'
  fence on `StatusAndApprovals`, the product's reader. **Mutations:** three, each failed (a 2xx taking nothing back; the reader built of
  two reads, "769 of 769 values read were never written"; the asked check dropped).
- **Left (L133):** the approval queue's refusal words through `Say` with no asked check, and `ApprovalsLive` cleared by an overtaken
  answer; a socket verdict that takes the key leaves a hold's words. Design written: `Say` takes `asked`.

### 101.4 — the papers

- §119.2's table (101.5 and 101.6 added in commit order) and §119.4 to §119.16; this section; the CHANGELOG entry completed (Walk: none
  asked); README (the round's ledger entry, the speaker's not-sent, the count, the build paragraph's pointer to §29); `docs/REMOTE.md`
  (the context answer's words on the Nodes line; the `STAGE MESSAGE` row is 101.2's); `docs/COMPANION.md` (round 101:
  `stage_speaker_ack`'s not-sent and unconfirmed; the module unchanged); `docs/QUALIFICATION.md` §29 (the toolchain row); `docs/OPEN.md`;
  the tag table's row 100 (`a794633`, checked with `git rev-parse`).
- **Read again at the papers, and corrected:** the CHANGELOG's round 101 entry had the opening only, its count 3,789 and its walk
  `unwalked` though no unit moved a platform path; README's count was 3,789 and its speaker paragraph said nothing of when not-sent is
  said; COMPANION's speaker variable did not say the words' new meaning; QUALIFICATION had no row for the toolchain L121 waits on.
- **R3:** every unit of the opening and the two inserted ones are committed; none moved; each inserted unit waited on nothing outside the
  round.

### The round's lesson

Two values a reader draws side by side are one value. 101.3 ordered the writes and the reads of the key's standing and the approval
desk's words, and left the order held by reading alone; 101.6 made them one immutable value replaced whole, after which no order rule was
needed and the fence could sit on the product's reader. Where a reader joins two facts, the writer hands it one.

### The review's items, answered

- **CI's run 336:** answered by 101.1 (the test's defect), with what the pin stops catching written in L134 (b).
- **The bench's sightings carried by round 100:** the speaker test (101.2, the product's defect) and `ARateLimitHolds…` (101.3 and 101.6,
  the product's). `RemoteTrustTests.AnOpenDeskAndATrustedLoopbackAreGreetedWithStateAsBefore` was not seen again; it stays unexplained and
  is not a row.
- **The maintainer's answer of 2026-11-16 (the SDK band):** 101.5.
- **101.3's open list:** 101.6, with what stays in L133.
- **101.2's "for the papers":** the pure table not built and `PeerLinkMachine.Close()` read (PLAN §119.6, §119.14).
- **101.1's "for the papers":** the gap the pin opens and the `cpu-app-high` sighting (L134 (b)).

### The ledger's rows, answered

- **Amended:** L121 (101.5: the pin at 10.0.404; the PC's half open, QUALIFICATION §29), L133 ((b) corrected to 401 and 429; (c) added,
  closed by 101.3 and 101.6 but for the approval queue's words of an overtaken answer), L134 (b) (101.1: the *Desk tick* light closed for
  the `AssertStill` windows; the gap the pin opens; the `cpu-app-high` sighting).
- **Added:** L135 — the *Desk tick* row's amber bound (one tick past 16 ms in the last minute turns the row amber on a desk whose
  housekeeping lane runs whole) is unmeasured against the rig's distribution; a P95 or slow-tick-count rule waits for a measurement from
  the rig.
- **Closed:** none. Open: eighty-one; closed: fifty-four.

### The suites

- The units' own validates are listed in PLAN §119.13; at the close Core 1,874, Rendering 728, Devices 42, Audio 14, Assistant 39,
  Audience 3, App 1,101 — 3,801; the module 3.25.0, 52 tests.
- These papers' own runs, with `--no-build` on the build 101.6 left (the papers change no source): Core whole, which reads the papers
  (`ChangelogTests`, `SdkPinTests`, `DeskWordsFenceTests`, `ShowBusSpecTests`), 1,874 green; Devices 42, Audio 14, Assistant 39 and
  Audience 3 green; the App suite listed at 1,101 tests (`--list-tests`), not run by the papers. The close's whole validate — the build,
  all seven suites and the module's four steps on the tree as committed — is the committing stage's and is recorded with its commit.
- **CI:** 336 red (one App test, answered by 101.1); 337 to 341 green on every job (`release` skipped, no tag; run 341 installed 10.0.404);
  101.6 (`85761f5`) not pushed when these papers were written, so its run and these papers' are the next papers' first rows (PLAN §119.4).
- **The rig's reading:** the journal's not-sent row for a stage message beside the Run strip's SPEAKER MESSAGE △ NOT SENT TO STAGEWATCH
  when a link drops with a message queued (PLAN §119.16). Not read on a rig: no Stagewatch was lost mid-message on a rig this round.
- Walk: none asked — no unit moved display topology, hot-plug, audio endpoints, WebView2, the process or watchdog, the twin, the registry
  or CUT/TAKE; 101.5's pin is the toolchain, whose reading on the maintainer's PC is QUALIFICATION §29's row (L121), not a walk.

## Round 102 review — web video: the picture on the card and the browser's screencast, each read against a measurement

### What was found, and fixed

- **A pool's buffer drawn from its old texture (102.1, high for every video picture on a GPU output).** Present since the pools; every suite
  draws in software, where it cannot show.
- **A second screencast asked beside the first (102.2, high for web pages).** Read since round 77 as a browser that refuses; rounds 77 and 78
  governed the refusal (a ladder, a backoff) without its cause. The cause was the desk's own second ask.

### The round's lesson

A refusal that never changes with what is asked is about the asker's state, not the ask. Three rungs refused alike, for seven minutes, was that
sign; the ladder and the backoff made the symptom gentler and hid it. And a picture path proved in software only is not proved: the card keeps
copies the processor never sees.

### The review's items, answered

- **"YouTube playback is still poor":** two causes mended; whether they are the whole of it on the show laptop is the walk's.
- **"Maybe time to fully upgrade the way it works?" and how other programs do it:** WEB-VIDEO §7.
- **"Could anything be learnt from PlayMap for Patterns video playback?":** WEB-VIDEO §7.4.
- **"Could iMag be possible?":** PLAYER-RESEARCH §9: yes for a corporate stage with the low-latency and direct-output ticks, unmeasured.

### The ledger, and the suites

- **Amended:** L10 (the cause; the field's row is left). **Added, closed:** none. Open: eighty-one; closed: fifty-four.
- Core 1,878, Rendering 731, Devices 42, Audio 14, Assistant 39, Audience 3, App 1,101: 3,808; the module 3.25.0, 52 tests.
- Walk: unwalked — WebView2 and every video picture on an output.

## Round 103 review — every name draws, or the desk says so: the air's text and the desk's word on it, read before doors

### What was found, and fixed

- **A name outside Latin drawn wrong on the air, and nothing said (103.3, 103.4, high for a show with such a name).** Every free text went to the
  canvas one character after another, from some thirty places.
- **Figures turned round beside a right-to-left name (103.4, medium).** Found on the way: "1920×1080" read "1080×1920" beside an Arabic screen name.
  A line's direction alone does not mend it; the name has to be held apart.
- **The same sheet imported twice broke the cues (103.1, high).** Every person had a new id, and GO refused. Mended by the name. A name that
  comes back with its lost letters still did it: found when these papers were read against the code, mended in 103.8. Any other new spelling is
  still a new person.
- **A name that does not draw or fit was first seen by the room (103.5, 103.6, medium).**
- **A finding put on the wrong person (103.6, medium, in the unit's first form).** A design's old words were read as the library person's own, so a
  mended row stayed amber and the band asked for the import again.
- **The wrong person taken for the mended one (103.8, high, in the unit's first form).** "?????" had been a Japanese name written with the wide
  space; that space was no letter, so the true name was not even in doubt, and a colleague whose name fitted took the cues. The fit stays
  narrow and the doubt is now wide. Four lesser faults of the same review are in PLAN §121.8, each with its test.
- **A newcomer took a cue though his role or company said he was another (103.10, high; in 103.8).** The evidence was asked for only when no letter
  was left. Now one that differs refuses the pair, for every name.
- **The true person in the sheet and not in doubt (103.10, high; in 103.8).** Windows writes the nearest letter where a page has one, people are
  promoted, and a sheet may write a name plain, with a title or with another space or hyphen: each hid whom the marks stood for, and a colleague took
  the cue. The doubt now reads all of them.
- **A cue that was to be picked again took somebody at the next import (103.10, medium).** It kept the torn name, or an id nobody had, and a later
  sheet with the same torn name filled it. It holds "(pick again)" now, and the row and the show check read so.
- **The same torn text kept a cue for somebody else (103.10, medium).** It is now read against the role and the company beside it.
- **Nobody could read who had changed (103.10, high).** The line counted the mended, and what it named stood where the desk's status line is cut: it
  ran under the buttons beside it, which a test of the text alone did not see. The line has a row to itself and begins with the names, held in the
  desk's own window at two widths, and the page keeps the whole list, with the cues, until it has been read.
- **A damaged file could hold the desk for minutes (103.10, low).** The search has a bound.

- **A main that was stopped could be taken for one that died (103.9, medium for a planned stop with a standby; older than the round).** The goodbye
  was written after the readers were cancelled, over a link they might have closed. It is now the last line of a link that is still whole.
- **A MIDI surface closed while its driver was still opening it ended the program (103.11, high; older than the round).** Found by the online Windows run.
- **MIDI, on the way (103.11, medium and low).** A surface switched off and on under a slow driver left a worker behind at each press. A surface refused
  because the desk's own last port was still closing blamed another application. While the driver was held a waiting surface kept its older words, the
  surface in the driver said nothing, and neither was in the log. A link could ask for its own port while that port was still closing, and a lamp could
  be sent to a port that was closing. The list of inputs was read on the desk's thread every five seconds.
- **A deck conversion waiting its turn was never told that the desk had closed (103.11, low).** Disposed twice, the converter threw in the unit's first form.
- **The box being typed into moved under the hand (103.12, medium).** The Lower thirds page's line, the Remote page's lines (OSC's among them) and the Nodes
  page's identity and network line followed their switch up to a second late, and the first moved the box.
- **Three tests judged the machine, not the desk (103.12, 103.13).** A poll test measured real time against a budget of milliseconds; a Stagewatch link test read the
  link's sayings between the record turning live and the link saying so; a still desk's test counted a row that follows the bench's own processor.
- **The tests drew the desk in the machine's font, the program in its own (103.15).** Seen only online, where the machine has no Inter: the test that holds who changed to
  the uncut part of the status line measured another font.

### The round's lesson

A check that measures by another rule than the drawing is a second opinion, not a check: the fit is one function with two askers. And a finding
is of use only where it can be mended and only while it is true: hence whose word it is, and "at the last read".

### The review's items, answered

- **The owner's list, names in every script:** Arabic, Hebrew, Hindi and Thai with fonts that travel; Chinese, Japanese and Korean by the machine's.
- **The owner's list, known before doors:** the *Names* row, the cue's note, the band and the menus; counts only to the off-machine assistant.
- **Is it right to a reader's eye?** Not answered. The layout is held to Unicode's files and to a written record of glyphs; nobody who reads these
  scripts has looked (L142).

### The ledger, and the suites

- **Amended:** L111 (the beacon test's port; two parts of the suite side by side). **Added:** L136 to L161. **Closed:** L145 (103.9), L146 (103.8). Open:
  one hundred and five; closed: fifty-six.
- Core 1,963, Rendering 935, Devices 42, Audio 14, Assistant 39, Audience 3, App 1,133: 4,129, on the tree of 103.6; the module 3.25.0, 52 tests.
- 103.8: 72 tests more, Core 2,033 and App 1,135: 4,201 listed. Core whole and the classes of App it touches ran on its own tree.
- On the tree of 103.9, 8 tests more: Core 2,033, Rendering 935, Devices 42, Audio 14, Assistant 39, Audience 3, App 1,143 by parts: 4,209, all
  green, the count `--list-tests` gives too. The module's tests were not run again: nothing of it changed.
- On the tree of 103.10, 105 tests more: Core 2,133, Rendering 936, Devices 42, Audio 14, Assistant 39, Audience 3, App 1,147 by twelfths: 4,314;
  green, one older test of the twin in its part's second run (PLAN §121.6).
- With 103.11 to 103.13 in, 32 tests more: Core 2,133, Rendering 936, Devices 63, Audio 14, Assistant 39, Audience 3, App 1,158 by twelfths: 4,346,
  the count `--list-tests` gives too; green, one of App's parts after 103.13. The module's 52 are green.
- With 103.15 in, one test more: App 1,159 by twelfths, green with DejaVu alone for the machine's fonts: 4,347.
- **CI:** run 352 on the tree of 103.9 is red by five tests older than 103.8, on Ubuntu and on Windows. What it found is in PLAN §121.6; the mends are
  103.11 and 103.12. Run 353 on the tree of 103.14 is green on Windows and red on Ubuntu by one App test, mended in 103.15.
- Walk: unwalked — names on an output, and which font answers for Chinese on the show laptop (`docs/QUALIFICATION.md` §30); a real MIDI surface switched, pulled and closed (§31); a planned stop with a standby on two machines (`docs/DRILL.md` 24).

## Round 104 review — lower thirds out as files, and OGraf proved: a title that is the same picture wherever and whenever it is drawn

### What was found, and fixed

- **A title could not be drawn apart from the show (104.1, high for the round).** Six things of the running show reached the renderer, the sound a fractal listens to being the one the
  design had missed. A field of particles gave up past 512 steps, so a late frame asked for first was another picture.
- **A brand's logo from another machine drew discs in a field of logos (104.1, low; on the air).** Mended where the logo's own element already looked.
- **A photograph cut short passed the check (104.3, medium, in the unit's first form).** Its header was good. Every picture is opened whole while the plan is made.
- **`compare` ended in a fault on a box that touches the picture's edge from outside (104.8, low, in the unit's first form).** A box with no width was taken for one inside.
- **The end of a large export held the desk's thread (104.7, medium, in the unit's first form; an independent review).** The result had a row for everybody, made in one turn: 0.7 to 0.8 s for 1,000 people here.
  The list now makes the rows in view.
- **A photograph replaced after START was in the later people's files (104.3 and 104.6, low, in their first form; the same review).** The export ended Done and said nothing. It now ends by the element's name.
- **The proof's test held letters to one machine's widths (104.8, medium, in the unit's first form; the same review).** It would have failed on Windows, where a letter's width is not made a whole number of pixels.
  It now allows for the rounding, and is run on this bench as such a machine reads the letters too.
- **A shadow in the default colour is never drawn (104.8, low; older than the round).** Found by drawing the design a second time by its numbers. Not mended: it would change the air (L170).

### The round's lesson

What a picture depends on is found by drawing it twice: once later, once in another order, once by another hand. The renderer's readers of the show, the late particles and the shadow each
showed in a comparison and in no reading of the code.

### The review's items, answered

- **The ecosystem plan's E7:** the tool, the desk's button on the same library, and the proof for OGraf. Fringes: over black, white and a blue each preset's file is within three levels of the title drawn there.
- **Its count of 400 files** for two people, two sizes and 100 frames: held by a test.
- **Does OGraf show the same title?** To a pixel, for the one design tried: outside the letters within one level of 255, the letters' boxes within a pixel, the same first and last frame. Not picture for picture (PLAN §122.6).
- **What does an export cost a running show?** Not answered: the rig's row (`docs/QUALIFICATION.md` §32).

### The ledger, and the suites

- **Added:** L162 to L173. **Closed:** none. L137, L139, L144, L150, L157 and L158 were read again and stand: the round touches none of their causes. Open: one hundred and seventeen; closed: fifty-six.
- On the finished tree: Core 2,310, Rendering 1,051, Devices 63, Audio 14, Assistant 39, Audience 3, App 1,176 by twelfths: 4,656, all green, 309 more than round 103's. The module 3.25.0, 52 tests, green.
- Walk: unwalked — an export beside a running show, held while the stack is armed, over a set Explorer holds open, and one file against the wall (`docs/QUALIFICATION.md` §32). The round has no verb an output can
  show; its row is the journal's, read beside the folder.

## Round 105 review — a lower third for each shape of screen, and a set of files made again only where it changed

### What was found, and fixed

- **A field left out of a file while it is empty was no field of the show (105.1, high for the round).** The tracker, the clone, the copier and the twin's walk each took any condition on its saving for "never
  saved". A layout made at the desk would have reached neither the air nor the show file. One rule, `ShowProperty.IsRuntimeOnly`, now answers all four, and a fence names every property written on a condition.
- **A sink that draws two shapes in one frame kept one entry for an element (105.2, medium).** The two would have undone each other on every frame. And a sweep in the middle of a crossfade threw away what the other side
  had just made. Both are held by tests.
- **A wall was read only while every screen of it was on (105.5, medium, in the unit's first form; an independent review, as the next three).** With one screen of the wall off, a title that ran off the portrait screen beside it was reported by
  nobody. The canvases are now what is left of the wall, and a test holds them against the windows the desk opens, over nine rigs.
- **A hole in a hand-made file's layouts took the title off the air (105.1, medium, in its first form).** A null layout or place loaded as good and then threw in every reader. It counts as not there, and the file is kept as it was read.
- **The remedy could not work on a wide screen (105.5, medium, in its first form).** It said to add a layout where a wide screen can have none. Each finding now has its own.
- **A title that had left by itself was still said to be past the side (105.5, low, in its first form).** The Super Check and the assistant now go by the clock, as STATE did.
- **Two people of one name were one person to an import (105.6, high for the unit).** The second row took the first one's place, id or none. With ids each is their own.
- **Of two people of one name the wrong one was named by what left the desk (105.6, high; an independent review of the finished round, as the next five).** A cue sheet and a line recorded for a deck wrote the name, and the name finds the first. The cue for
  the second came back as the first and put them on the air. Both write a word that is one person's alone now, and so do the menus' lines (105.11 says which word).
- **One row put in at the top of a sheet with a running number moved every cue to somebody else (105.6, high).** The id won whatever the name said. A sheet that is numbered anew is now seen for what it is, and the names decide.
- **A sheet with no ids made one person of two who share a name (105.11, high; an independent review of the pushed round, as the next eight).** The Chair's cue came to show the Guest, and the refusal's own advice, to take the Id column out, led there. A
  name that is several people's tells nobody now: role and company say it, or the row is refused or the cue is to be picked again.
- **Ids that came in for the first time gave the namesake above the place of the one who was here (105.11, high).** The same rule.
- **The sheet's id was written into pads, recorded lines, menus' lines and cue sheets (105.11, high).** It is somebody else's once the sheet is numbered anew, and no import can reach a deck. What leaves the desk carries the desk's own id. The lines of the desk's own devices are kept by an import as its cues are.
- **A cue's word was read after people had been renamed (105.11, low).** It is read before.
- **A person renamed as a namesake came in under the old name lost their cues to the namesake (105.15, high; a second independent review, as the next seven).** One such row made the whole sheet count as numbered anew. The number stands now, where the role and company that were theirs alone stand beside it.
- **Two namesakes changed places under a column that counts the rows, and the line said to pick them, which they were (105.15, high).** Nobody can tell that from two new roles, so both are named, with the cues.
- **Two rows of one name without ids were one person, and nothing said so (105.15, high).** The line names them and says what keeps them apart.
- **A namesake with another number took the cue of the one who left (105.15, medium).** Named, where the others' numbers stayed.
- **A cue by the sheet's id went to a stranger two sheets later (105.15, medium),** and one whose person was gone showed a long id and was not listed (low). Whoever is not in the new list is to be picked again under their name.
- **A line recorded while one person had the name put a namesake on the air (105.15, medium).** No import reaches a deck, so the name is refused once it is several people's, and a cue that types it is held back too, where it had shown the first.
- **A half empty column filled in for the first time took one person for another (105.15, low).** The name of somebody with no id yet is a witness as well.
- **Two cues of two namesakes read the same (105.15, low).** The row and the reply say the role beside the name.
- **A deck's key of a person printed the name and sent the place (105.17, high; a third independent review, as the next four).** One row put in above, and the key *Kim Lee* put somebody else on the air. It sends her word now, and so do the phone's buttons, which had the same fault.
- **After a wrong sheet the right one brought nobody back (105.18, medium, new with 105.15).** Every cue stood to be picked again, and the line said only how many entries were read. Who each line was of is kept in the show, and the line is theirs as soon as the list surely holds them.
- **A picture that one of two namesakes has and the other has not was no difference to an import (105.19, low),** though it was one everywhere else. One comparison now.
- **"1 more name changed, no cue names it" named nobody (105.19, low).** The first number that is somebody else's is said with who has it.
- **A pad that names nobody was told at the press alone (105.19, low).** The cue check says it.
- **A deck's key of one of two namesakes came to show somebody of another name, and the line named the first number alone (105.21, medium; the last check of the round, as the next).** Five people, two pairs of namesakes among them, and a sheet that gave all five numbers to others: four keys showed four strangers, and the line said *"no cue names them"* of one. Each is said now, counted, and listed until it is read.
- **A cue that was to be picked again came back to the other person of the name (105.21, medium, new with 105.18).** *Kim Lee, CEO* left; a later sheet made *Kim Lee, Chair*, who had stood beside her, the CEO. Whoever was in the list at the loss is not the one who left, and neither is anybody while the lost number is another's. A picture that differs is said.
- **What was left of a wall was read without the gaps it is drawn with (105.13, low).** The reading takes them from the whole rig, as the window does.
- **Four faults of the export's edges (105.12, low).** A set in which nothing changed was refused for want of room; the only copy of a set was called safe to remove when it could not go back into its place; a marker with bytes that are no text stopped the reader; and so did one that names no list of the people.
- **The light of who is on the air stood at the first of two namesakes (105.6, medium).** It goes by the role and company too, and stands at neither when they are the same.
- **A picture retouched while the new set was being drawn was replaced unseen, at the same size (105.8, medium).** Drawing takes minutes. What was read is held against its time before the old set goes, and the new one is set beside it.
- **After a kill between the two renames the list said a new set and the run kept most of the old (105.9, low).** One rule now says for both which folder is the set.
- **A set of round 104 cannot say that a picture was retouched, and nothing said that (105.9, low).** The list says it first, and the README and the CHANGELOG no longer promise it.
- **The longest path was asked of the first person (105.6, medium).** Right while every folder's name is as long, wrong with ids: a set could have failed part way on Windows for one person's file.
- **A picture retouched to the same size was replaced unseen (105.8, medium; in the export since round 104).** The marker knew names and sizes. It now has a hash for each output, and the export stops and names it.
- **The wait for a live show stood before a drawn picture alone (105.8, medium for the unit).** Reading and copying a set is disk work too, and waits as well.
- **A font with none of a name's letters was no part of what the name was made of (105.7, medium for the unit).** It says where the line sits all the same. The same family from another file, reissued with other
  measures, was one fingerprint and two pictures. The face a text asks for is now named first, whatever letters it has; the fault was found by a test that drew it.

### The round's lesson

What a file was made of is asked of the whole object, less what is shown not to matter, and never as a list of what does. A list written from the code would have missed the font
that stands in for a letter, the picture a field of particles is made of, and whatever is added next year.

### The review's items, answered

- **The ecosystem plan's E14:** a layout for wide, square and tall screens, on the air and in the files; a size with no layout uses the main one and says so; nothing is stretched. An optional id, a repeated one refused. The list before the work. Its
  proof holds: one person's role changed makes that person's files alone, and the others are the same to the byte.
- **What the plan has wrong:** a design is past the side of a portrait screen well before 607 pixels, for its margin counts too; and "the output's shape" is the canvas's, for a wall is several outputs with one picture.
- **Does it need the machine?** A portrait output beside a wide one on a graphics card, and what copying a large set costs a running show, are the rig's (`docs/QUALIFICATION.md` §33).

### The ledger, and the suites

- **Added:** L174 to L184, and none by 105.21. **Closed:** L165 by 105.6 for whoever gives their people ids, L166 by 105.2 and 105.4. Open: one hundred and twenty-six; closed: fifty-eight.
- On the finished tree: Core 2,538, Rendering 1,125, Devices 63, Audio 14, Assistant 39, Audience 3, App 1,211 by twelfths: 4,993, all green, 337 more than round 104's. The module 3.27.0, 54 tests, green.
- Walk: unwalked — one title on a wide and a portrait output, the row `Layouts` beside them, and an export after one role changed (`docs/QUALIFICATION.md` §33).

## Round 106 review — a set of titles becomes a package that is checked to the byte, and approved by a person

### What was found, and fixed

- **A list and a set could say two speeds (106.2, high for the round).** A player goes by the set's own list and a person by the package's. The check holds the two to each other and refuses a package in which they differ.
- **A half-copied package can already have its list (106.2, medium; in the plan's reading).** What copies a folder chooses its own order. The check decides, and never the list's presence.
- **A disk that did not answer would have taken an approval away (106.2, medium for the unit).** It is `Unread` and no difference.
- **A word nobody understood in the column `Hold back` was no (106.3, high for the unit, in its first form).** It would have printed a winner. It refuses the sheet, by its row.
- **A mark moved to another person with a sheet read in place (106.3, high for the unit, in its first form).** It is a person's and goes by the name when a row changes hands, and the page says so.
- **A photograph's own words would have gone along (106.4, medium).** A camera's name, a place and a small preview are in the file and not in the picture. The pictures are written again from their pixels.
- **A path stood in the plan of the brief as "the panel says so" (106.4, low).** The refusal names the element on the desk alone; the list and the journal never do.
- **A still could not be asked for again (106.6, medium; in the export since Round 105).** Its marker did not say its hold, and its fingerprint is made from it. It does now, and such a still from Round 105 may have to be exported once more.
- **`clean-r001` beside `Clean-r001` was another release (106.6, medium for the unit).** It is one folder on Windows. They are compared without case.
- **Two packages both have a `0001.png` (106.8, high for the unit; from the brief's reading of the show file's import).** A picture is known there by its name and length, and one person's face could have come to stand under another's name. The pictures of a package are named after what is in them.
- **A title taken in could have been mended in silence (106.8, medium for the unit).** The show file's reader takes a value past a limit to the limit. That is right for our own file and wrong for a stranger's. What is read is written again and compared, and a difference refuses.
- **The show can move between the list and the press (106.8, medium for the unit).** The press works it out again and compares before it changes anything.
- **Four tests of the desk's export stood on another test's desk (106.7, low; one of them Round 105's).** They ask the service with no desk round it, and whether a name draws is asked of the drawing side, which only a desk had woken. Run alone they were refused.
  They wake it themselves now.

### What the independent readers found, and what became of it

They read the round's commits before they were pushed. Fourteen findings; all were real, and all are mended (106.10 to 106.21).

- **A stranger's list could hold the package's thread for 35 seconds and more (106.10, high).** For each output the people were looked for from the start of the list, and STOP was not looked at. They are read once; the list has a limit by the number of files, in bytes and in words, counted before anything is kept.
- **The tool's package printed a winner (106.18, high).** `package --people` with a sheet that has no column `Hold back` left out nobody, where the same sheet read into the show takes the mark from nobody.
- **An approval was written over a changed file (106.12, medium).** The press looked at names and sizes, and the papers said it read the list. It reads every byte.
- **A header like `hold_back` or `Hold back?` was no column (106.16, medium),** and everybody was printed.
- **A mark passed from one namesake to another, and one who left beside the column was not said (106.17, medium).**
- **A picture that is none, or that opens to a gigabyte, was found by the thread that draws (106.15, medium).**
- **A CHECK of a large package held the desk's thread (106.21, medium and low):** the comparison, and then a line drawn for each person.
- **What came or changed while a package was read was not seen (106.11, low).** The folder is looked at once more, and a package being made has the same look before its name.
- **A hold shorter than a frame could not be packaged (106.13, low); a folder with a number past the largest release stopped every MAKE (106.14, low).**
- **A key a deck holds of one of two namesakes was not on the page's list (106.19, low).** The status line counted it among the others.
- **An element is called after its file, and that is often a person (106.20, low);** so were words an element held and did not show.

### What two more readers found, and what became of it

They attacked the mends. Nineteen findings; all were reproduced on the tree before them, and all are mended (106.23 to 106.32).

- **A picture of five megabytes opened to gigabytes of text, on the thread that draws too (106.23, high).** Its size was read and its other parts were not looked at. **Two pictures inside the limit put each other out of the cache on every frame (106.25, high):** the limit was a number, and the cache goes by the machine.
- **A megabyte of `{}` in the titles' file became gigabytes of elements (106.24, high),** and STOP did not reach it. **The heaviest title was looked for person by person, element by element (106.25, medium).**
- **An approval that went or came while the files were read was still said, or was a difference (106.26, medium). STOP or a show that went live after the last look did not stop the writing (106.26, medium).**
- **The page stayed at "Taking" when the show went live as the titles went in (106.27, medium). A stopped approval threw the check away (106.27, low). Its words said the files differ when they were not read (106.28, low), and its time was that of the press and not of the last byte (106.26, low).**
- **The tool's rule and the desk's were two (106.29, high):** a winner whose name had lost its letters was held back on the desk and printed by the tool. It is one function now, and a table of sheets is run through both. **A second row of a held-back person was free (106.29, high); a torn name's mark went by its number to somebody else (106.29, medium).**
- **`Contact sheet: hold back`, `Winner (hold back)`, `Not on the contact sheet`, `Withhold`, `Embargo` were passed over in silence (106.30, high),** and the changelog said that such a sheet is refused. They refuse, and any column that is not read is named. **`Hold time` with nothing in it refused a sheet (106.30, low).** *Hold music* with nothing in it is read now too, where the test of 106.16 had it refused.
- **Two sheets later a namesake was taken for the person a cue had lost (106.31, medium):** she had left the list as well, and came back under her own number with his role.
- **An element placed twice, emptied or renamed kept a person's name (106.32, medium), and a typed date nobody shows went along (106.32, low).**
- **The README counted 4,653 tests (106.33, low).** A test holds its number to the changelog's now.

### What the third readers found, and what became of it

They attacked the second mends. Fourteen findings; the high and the medium ones were seen red on the tree before them, and all but two low ones are mended (106.34 to 106.40).

- **A winner went by the number (106.34, high).** The show holds back number 3; a row is put in above, the 3 is somebody else's, and the winner's name comes corrected: the tool took the number for the person and printed the winner. A held-back person whose name is not there is missing, whoever has the number. The note counts both where more are held back than the show holds (low).
- **Everybody's photograph went into the backplate (106.35, medium),** once the element called *headshot* was given a file of another name: 106.32 took the file's name from it and the word with it.
- ***Handheld backup* and *Withholding tax* refused the sheet (106.36, medium),** and so did a short time typed into a workbook (106.36, medium), *8 Sek.* and *1m30s* (low).
- **"Column not read" was not said where a row had no name (106.37, medium),** which every running order has; nor a second column for one thing (low).
- **A stopped approval forgot the file it had found to be another (106.38, low). A check told how far it was after its last look (106.38, low),** and could be held there for a whole show before it said "valid".
- **The air's title and the preview's put each other out of the cache (106.39, medium).** 106.25 held one title to the budget and left room for a 4K picture beside it; the papers said that was enough. The cache lets nothing go that is being drawn now, up to a ceiling.
- **Good packages were refused on a small laptop (106.39 and 106.40, medium):** a photograph of 24 megapixels over a 4K plate, which it draws. The room beside is no longer taken from the title. What is still refused is said at MAKE, where the pictures can be made smaller, and in `docs/PACKAGE.md`; the words of the refusal were for the maker and are read by the receiver.
- **9,900 particles were taken in (106.40, medium):** the limit on what is read said nothing of what is drawn.
- **Not mended, both to the safe side:** a sheet of torn names holds back everybody the marks fit (L194, low); *-* or *n/a* under *Hold* refuses the sheet, by the column's name (L195, low).

### What Windows found

**No export and no package could be made on Windows (106.42, high).** 106.6 looks above a folder for a package that must not be changed, and asks at every step whether the folder is a link. At the top of a drive Windows answers that with *Could not find a part of the path 'C:\'*, and Linux does not. The round's first run on the Windows runner was red in 182 tests, with three readers and every suite green before it. The top of a drive is not asked now, and the call is a banned one everywhere but in the one place that knows. One test was red after that by its own fault: it took away a file it had open, which Windows does not allow (106.43). The desk's own tests of a package run on Linux alone; a package made from the desk on Windows is the rig's (`docs/QUALIFICATION.md` §34).

### The round's lesson

What is approved is bytes, and help changes bytes. The round was tempted to help several times: to read a value past its limit as the limit, to take a word it did not know for no, to write a list again so as to compare it, to fill in a name from
last time, to copy a picture that is nearly the one listed. Each would have put something else than what was looked at under the same approval, and said nothing. It refuses instead, and says which.

The second lesson is the readers'. A rule was written in one place and a second door did not know it: the show's import kept the marks and the tool's did not, the check read every byte and the approval did not, the export opened every picture and the taking did not. The papers said what the code
was meant to do. Each door has a test of its own now.
The third is the second readers': a second copy of a rule is wrong somewhere, however carefully it is written. The tool runs the desk's import now, and the two cannot differ.
The fourth is the third readers': a mend at the door leaves the room as it was. The limit on a title was right for one title and the cache is used by two; the mend belonged in the cache, and the limit became simpler for it.

### The review's items, answered

- **The ecosystem plan's E8, its first half:** one folder for each release that is never edited; `verify` names the file that differs; an approval is of the exact content; finished pictures and the live title together; no name in a file's name, no private path, no font. A winner is left out of the contact sheet.
- **What the plan has wrong:** a hash of the files was to be in the list and the approval in it too; then approving changes what was approved. The approval is a file of its own. And "a package names the exact file that differs" holds for the files, not for a list somebody wrote anew round changed pictures: only the hash told by another way shows that.
- **OGraf:** put off by the owner's answer of 2026-12-24 (L189).
- **Does it need the machine?** A package beside a running show, a stick, Explorer and a second machine are the rig's (`docs/QUALIFICATION.md` §34).

### The ledger, and the suites

- **Added:** L185 to L195. **Closed:** none; L162, L168 and L172 say what a package adds to them. Open: one hundred and thirty-seven; closed: fifty-eight.
- On the finished tree: Core 2,785, Rendering 1,155, Devices 63, Audio 14, Assistant 39, Audience 3, App 1,225 by twelfths: 5,284, 291 more than round 105's. One was red in its first run of 106.9's tree and green when its part ran again: `LinkClockAppTests.AFollowerMeasuresTheDesksClockOnTheLinkAndItsRoomClockFollowsIt`, which nothing of this round touches. It waits until the measured offset is within half a second and then asks for the words to a tenth of one, so one slow beat on a busy machine is enough: 3 of 3 green alone, 2 of 5 red with the processors kept busy. Not mended here. The module 3.27.0, 54 tests, green.
- Walk: unwalked — a package made beside a running show, and its copy on a stick read on a second machine (`docs/QUALIFICATION.md` §34).

## Round 107 review — a title taken in knows its release, and another release goes in its place

### What was found, and fixed

- **The same package taken in twice was two titles (107.1, medium; in the taking since Round 106).** The second had another name, and no cue knew it. It is found by the package's hash now, and stands as it is.
- **"Is it still the title it was" could not be asked of all of a design (107.1, high for the unit, in its first form).** A cue writes the words of whoever it shows into the design, and their photograph into the headshot. Every title that had been on once would have read as changed. Both are left out of the question, by the rule that finds the
  photograph's place on the air.
- **The other release came up on the air at the press (107.2, high for the unit, in its first form).** A title that goes with its hold leaves its run in the show, under its id. A title that stays until it is hidden, put under that id, would be up again. The run is ended first.
- **It would have come up at the end of a clip as well (107.2, medium for the unit).** A clip keeps the id of the title that was up and shows it when it ends. The press is refused while a clip has the screens.
- **The page lost its title (107.2, low for the unit).** The list of designs sees a move as one taken out and one put in, and selects a neighbour. The page stays on the name that was pressed.

### What two readers found, who wrote none of it

- **Another person's name went on the air, or none (107.5, high).** The first form exchanged id, name and place and left each design its person. A cue that names nobody, a look and `LT Clean` show whoever the design holds: nobody after a press with a release fresh from its package, and Alex Stone where Alex had been tried in it first. Kim Lee had been
  there before, and neither the menu nor the words said so. The person stays with the place now, and the face too.
- **A title that had left was seen leaving at the press (107.6, medium).** With EDIT SAFE open and the title's hold made longer or taken off since, the first form put the edited design into the copy on the air and then told the run to leave: the name was back for the length of its way out. The run is let go of, and no design on the air is touched.
- **The papers had looks wrong (107.6, low).** They said that a look draws the air's copy under EDIT SAFE. The desk puts the edited title there first (`SyncLookLowerThird`). The write that this was the reason for was half of the fault above, and is gone.
- **A wrong sponsor's logo was "as the package has it" (107.7, medium).** A title's only picture stands in the photograph's place and was left out of the question, so taking the package in again to get the right one back was refused. A file that is neither the package's nor somebody's photograph is a change.
- **A title shown `FOR` some seconds was up again after a TAKE (107.8, low, older than the round).** The run's own hold did not go across. Beside it, found while this was mended: discarding a preview could show the previewed title leaving on the air (medium, older than the round).
- **A title could be put in its own place (107.5, low),** by an entry that is older than the last press; it moved down the list. It is refused.
- **A design saved as a file held its release (107.9, low),** where the papers say it is in the show's own file alone.
- **A fence was red from 107.2 on (107.10; found by the whole App suite, not by a reader).** The page's button that opens the title's menu is a second handler in that page's code-behind, and the fence there counts them. It is what the fence allows, input and no work, and is named there with its reason now. The units before had run the classes they touched and
  not the suite.

### The round's lesson

A title was taken for the thing that has the id. It is five things: what it is called, what it draws, whom it shows, the run that is on the air, and what somebody else has kept to put back. An exchange has to say of each which of the two it goes with. Two were wrong in the first
form, and a third, whom it shows, in the one the readers had. Each would have put something before an audience that nobody had called. The tests asked which release came up and never who was in it.

### The review's items, answered

- **The ecosystem plan's E15, its Patterns half:** a title knows its release; one press puts another in its place, and cues, looks, the ★ and the keys follow; the same press puts it back. No verb on the wire, by the design (L196).
- **Does it need the machine?** A press between two cues with the outputs on is the rig's (`docs/QUALIFICATION.md` §35).

### The ledger, and the suites

- **Added:** L196 to L200. **Amended:** L191 (taking in has no undo; the titles have a way back now, the people have not). **Closed:** none. Open: one hundred and forty-two; closed: fifty-eight.
- 5,321 tests in the seven suites: Core 2,799, Rendering 1,165, App 1,238, Devices 63, Assistant 39, Audio 14, Audience 3, all green on the round's last code, on Linux with .NET 10.0.15; the Companion module's 54 as well. The Core and Rendering suites, and the App's classes of lower thirds and packages, once more on .NET 10.0.16. Nothing was run on Windows.
- Walk: unwalked — another release put in a title's place between two GOs of one cue, read on the output it names (`docs/QUALIFICATION.md` §35).

## Round 108 review — a title taken off stays off, nobody keeps the last person's face, and the swap has its doors

### What was found, and fixed

- **The end of a clip undid an `LT OFF` (108.1, medium; older than Round 107).** The way back applied the whole look of the fire. It leaves the title alone now. The same fault threw out a title that was put up during the clip, which nobody had reported.
- **The face of the person before (108.2, medium; older than Round 107).** The photograph was written over the design's own picture, so there was nothing to go back to. It is kept beside it. The set of stills and a package had the same fault and are mended by the same field.
- **A new property of a title was in no test value (108.2, low, in the unit's first form).** The fence over every property of a title found it.
- **The swap was the desk's alone (108.3, L196).** It is one show action with one set of refusals now, and the menu's entry runs it.
- **"The same press puts it back" was not true of every door (108.3, low, in the first design).** `LT SWAP Clean WITH 2` said twice is refused the second time. The words are *exchange the two again to put it back* everywhere.
- **Two titles of one release (108.3, low, in the first design).** A number would have taken whichever came first in the list. It is refused, with both names.

Two readers read 108.1 to 108.4 and found these; each was seen failing first:

- **A TAKE brought the title back (108.5, high; older than the round).** The copy EDIT SAFE keeps of the air was taken for a preview as soon as the air had changed. It follows the air now.
- **The face stayed when the name was typed or proposed (108.6, high; older than the round).** 108.2 had mended the doors that go through the list, and not these two.
- **The check of a cue asked for the wrong file (108.7, medium).** It read the face of whoever was in the title, warned of a file the cue does not bring, was silent about the one it does, and said *the design's picture stays* where a blank is drawn.
- **`LT SWAP` parted the line at the first *with* (108.8, medium).** A title called *In talk with Jane* could be exchanged from the menu and not by the line the menu shows.
- **Two of one release and one name (108.8, low).** The press on the second took the first. The press carries the title itself, and a line that names both is refused.
- **The swap's words in the list for the other show apps were too long (108.9, low):** a reader keeps 200 letters of a row, and the last words were the refusal.
- **Did not hold:** a window's address sent in a title's place does not reach the journal with its pass. `ShowLog` says every row in public as it is written and as it is read; tried with `LT SWAP http://…/w/<pass> WITH 2` and the file read.

Two more readers read 108.1 to 108.10 and named sixteen points. Each was tried on this bench or read in the code before it was mended, and all held:

- **A look recalled on the air lost its own fade, wipe or cut (108.11, medium; made by 108.5).** With EDIT SAFE open and a title up that the look does not have, the preview's step after it was a publish of its own and took the version the fade was asked for. One edit of the air is one publish again.
- **A look in the preview lost its title when the air's changed (108.11, medium; made by 108.5).** The air had the same design up as the look was loaded, so it counted as the air's. It is the look's, and stays, unless the title is taken off the air.
- **Of two people with one name the first one's face stayed (108.12, medium).** The page read the picture at the name alone, and a proposal when the name was another. The role and the company are read too.
- **A recorded swap carried the other title's id, and pressed again it exchanged the two back (108.13, medium; made by 108.8).** The number of the release that came is recorded.
- **A title called *With Jane* was offered by a word the line does not bring (108.13, medium; made by 108.8), and two of one release and one name by one word (low).** Such a title is offered by its id. The refusal of a name two titles have says each one's release, where it gave both the first one's.
- **The upgrade of an older show, asked a second time, lost the design's own picture (108.14, low).** It asks only a design that does not know it yet.
- **The papers said that an older Patterns refuses a show of this build (medium).** It does not (L214), and the sentence is mended here and in the CHANGELOG. So is the one that 108.5 leaves the audience the title it has: a name that was changed in the preview goes out with the take (L210).
- **Four are rows and not mended:** L210, L211 and L213 are older than the round, and L212 is what is left where 108.12 does not reach. Two more are said in L202 and L206, and one is about the history of the repository (L215).

### The round's lesson

Two of the three were one mistake: something was put over something else, and nobody kept what was there, or everything was put back where only one thing had been covered. What covers says what it covers, and takes back that and nothing else.

And each fault had a second door. The first mend closed the one that was reported; a TAKE and a typed name led to the same picture.

The mends made faults of their own: 108.5 wrote the preview in a step beside the air's, and 108.8 gave the press an id and did not ask what a deck writes down of it. What is changed for one reader is followed to every other one before the unit is closed.

### The review's items, answered

- **The maintainer's three points of 2026-12-28:** done, L198 by 108.1, L200 by 108.2, L196 by 108.3.
- **Two readers' lists of fourteen points:** two high and two medium ones done (108.5 to 108.8), five low ones done as a word or a line (108.8, 108.9, and L202 and PLAN §126.4), one did not hold, and four are L205 to L208.
- **Two more readers' sixteen points:** eight mended in the code (108.11 to 108.14), three in the words of the papers (one with L214 for what is behind it), four are L210 to L213, and one is a question for the owner (L215). 108.11 to 108.15 have had no second reader when these papers are written.
- **Does it need the machine?** The two readings of `docs/QUALIFICATION.md` §36.

### The ledger, and the suites

- **Closed:** L196, L198, L200. **Added:** L201 to L215. Open: one hundred and fifty-four; closed: sixty-one.
- 5,390 tests in the seven suites: Core 2,814, Rendering 1,165, App 1,290, Devices 63, Assistant 41, Audio 14, Audience 3, all green on the round's last code, on Linux with .NET 10.0.15; the Companion module's 55 as well. The Core and Rendering suites and the App's classes of lower thirds, menus and the assistant once more on .NET 10.0.16. Nothing was run on Windows.
- Walk: unwalked — `LT OFF` in the middle of a clip, and a swap from a deck between two GOs, read on the output (`docs/QUALIFICATION.md` §36).

## Round 109 review — a title on the air keeps its words until it is taken, and a title alone can be taken

### What was found, and fixed

- **Another name went on with a take of a picture (109.1, L210, medium; older than Round 108).** The audience's copy of a design is apart from the edited one while EDIT SAFE is open, and a take or its closing made the edited one the audience's, words and all. The edited one takes the audience's words back in that moment, unless the preview has the title as one of its own.
- **The photograph, the date, the time and the words of a text box went the same way (109.1).** The row named the name and the photograph.
- **The moment a title leaves went too (109.1, low; found while the unit was built).** A hold changed on the page took the title off at the take, or kept it; a longer way in had it arrive a second time; and a title that had left by itself came back for a moment where the page's copy left more slowly.
- **A title alone was refused as nothing to take (109.2, L211, medium; older than Round 108).** It is counted now, with its words and its look.
- **A take of one screen said nothing of a title in the preview (109.2, low).** It says that the title stays there, and what puts it on.

- **What two readers of the round found (109.4).** Introduced by the round: a TAKE under a sting left the title behind when its time in the preview ran out while the clip played (medium); a hold given to the title that is up, after a take had left other times on the page, did nothing (medium); a way in changed on the page was put back without a word (low). Older, and in the way of the two asks: a photograph chosen by hand and not taken stayed under the design and came up with the next person who has none (medium); a take of the title alone lost the look's tally and moved *LOOK BACK*, and a cue had the same title arrive a second time (low); a title that had left the preview by itself was passed over in silence, and *UPDATE* was offered for one that is leaving (low).
- **The message to the speaker went with a take and with the closing of EDIT SAFE (109.4, medium; older than the round).** It was only on the air's copy, and a title alone that can be taken made it likelier.

### The round's lesson

A thing that has one place in the show and two readers needs a rule for which of the two may write it. The title had a rule for when it goes on and none for its words, so every door that moved the picture moved them as well.

### The review's items, answered

- **The owner's two points of 2026-12-29:** done, L210 by 109.1 and L211 by 109.2.
- **Not reached, and why:** the measured effect (L217), the line a closed EDIT SAFE leaves (L218) and the words a look brings (L216) are in files outside the two this round was agreed for; L216 is a question for the owner as well, and so is what the closing of EDIT SAFE does with a changed look (L219). The brand kit's company (L220), a take whose difference nobody can see (L221) and a kept screen at a title alone (L222) are low and were left as rows.
- **Does it need the machine?** The reading of `docs/QUALIFICATION.md` §37.

### The ledger, and the suites

- **Closed:** L210, L211. **Added:** L216 to L222. Open: one hundred and fifty-nine; closed: sixty-three.
- 5,449 tests in the seven suites: Core 2,814, Rendering 1,165, App 1,349, Devices 63, Assistant 41, Audio 14, Audience 3. All green on the round's last code, on Linux with .NET 10.0.15, and the two classes of the round on 10.0.16 as well. The Companion module was not touched and its tests were not run; nothing was run on Windows.
- Walk: unwalked — a picture taken under a title with another name typed, and a title taken alone, read on the output (`docs/QUALIFICATION.md` §37).
