# The OGraf proof

The Clean lower third as an [OGraf](https://ograf.ebu.io/) graphic (EBU Graphics Specification v1), stepped frame by frame in a browser, to
measure what such a graphic shows against the files Patterns exports. Not a product, not in a publish, not a CI gate; run by hand.

- `node step.mjs --self-check`: the interface and the order of the frames, with no browser.
- `node step.mjs --out <folder> <browser> [its arguments]`: Chromium, headless; its version is said first.
- `clean.data.json` holds the design and the letters' outlines: `OgrafProofTests` holds it to Patterns, and writes it with `PATTERNS_WRITE_OGRAF_PROOF=1`.
- The other side: export Clean for Alex Morgan, Chief Example Officer, 1920x1080 at 50, an 8 second hold, then
  `Patterns.LowerThirds compare <the set> <folder> --box 104,848,880,86 --box 104,938,880,52`. The numbers are in `docs/PLAN.md` §122.
