# The delivery package

What Patterns hands on when a set of lower thirds is finished: a folder that says what is in it, down to the byte, and that a person can approve. This is for whoever writes a program that takes one
in. What is on the desk's page is in the README; why it is built this way is in `docs/PLAN.md` §124. The code is `src/Patterns.Core/LowerThirds/Package`, and a test holds the names, the codes and the
limits on this page to it (`PackagePaperTests`).

## 1. The folder

```
clean-r003/
  patterns-package.json        the list of everything else; its bytes are the package's identity
  patterns-approval.json       only when somebody approved it; in no list
  read-me.txt                  for somebody who has neither Patterns nor PlayMap
  media/                       the exported set, byte for byte: patterns-export.json, people.csv, id-1042/1920x1080/…png
  sheet/sheet-001.png          the contact sheet, 24 pictures a page
  desk/titles.json             the live title, its brand and its people, for another Patterns
  desk/pictures/0001.png       the pictures they show, as pixels alone
```

- **A folder with this name is whole.** Patterns makes it beside its place under another name, reads every byte back and only then gives it its own. A copy of it has no such promise: a folder that is still being
  copied may already have its list. The check decides, never the list's presence.
- **It is never changed.** A change is the next release, and an approval is of one release.
- **It is confidential.** `media/`, `desk/` and `people.csv` hold the names and faces of real people, those held back among them. Only `sheet/` is for showing round.

## 2. The list, `patterns-package.json`

```json
{
  "kind": "patterns title package",
  "version": 1,
  "name": "clean",
  "release": 3,
  "media": {
    "folder": "media",
    "list": "media/patterns-export.json",
    "as": "sequence",
    "rate": { "num": 60000, "den": 1001 },
    "frames": 3,
    "hold": { "first": 1, "out": 2 },
    "picture": { "format": "png", "bits": 8, "alpha": "straight", "clear": "black", "colour": "srgb", "scan": "progressive" },
    "outputs": [
      { "folder": "media/id-1042/1920x1080", "person": "id-1042", "width": 1920, "height": 1080, "shape": "wide" }
    ]
  },
  "sheet": {
    "pages": ["sheet/sheet-001.png"],
    "shown": 1,
    "heldBack": 0
  },
  "titles": "desk/titles.json",
  "ograf": null,
  "fonts": [
    { "family": "Inter", "style": "SemiBold", "hash": "sha256:0282d9b79f42c74c1550b20ff2dd16aafc3fe5d8ae9a00b2f66996d0ae882775", "from": "patterns", "licence": "OFL-1.1" }
  ],
  "notes": [],
  "files": [
    { "path": "desk/titles.json", "size": 4120, "hash": "sha256:11711f3c7657eb7182910ff9224d06666be3785fa7a065d9d334f99c5d011d5f" },
    { "path": "media/id-1042/1920x1080/id-1042_1920x1080_00000.png", "size": 2210, "hash": "sha256:6a3dcd142390ad055276fbc972cec0bd1734deabd0b9f28e41616d073579b5ef" },
    { "path": "media/id-1042/1920x1080/id-1042_1920x1080_00001.png", "size": 48211, "hash": "sha256:bb2a24368fc3bb64399c4b6ec66d92aaef2401ec44360656aaa001bb9ce7c9c9" },
    { "path": "media/id-1042/1920x1080/id-1042_1920x1080_00002.png", "size": 30977, "hash": "sha256:0a62179b5713a2dbc84968e0b744ac427615448f9e6db84f2c7fd33c9323e181" },
    { "path": "media/patterns-export.json", "size": 2904, "hash": "sha256:82455ebb2faa176f76e943046f6f8f5082664739d323e9652e16dd0b9bde1d85" },
    { "path": "media/people.csv", "size": 61, "hash": "sha256:f6392e8341fbc4746c810505aa651f17609b11942a7a99f10a5277fd3ee7b444" },
    { "path": "read-me.txt", "size": 1480, "hash": "sha256:2b01706cad0b639f96299f0b3e0739896bc3b67a1ed3368031559c9c9547427d" },
    { "path": "sheet/sheet-001.png", "size": 90112, "hash": "sha256:ace87406276e22ffa68352257a34011e124865c148a5b837e1151b779238bc26" }
  ]
}
```

A whole one, of one person, one size and three frames; the hashes are made up. Fields come in this order, in UTF-8 without a byte order mark, with `\n` at the line ends, and `files` by path. **No reader may depend on that.** It hashes
the bytes as they lie on the disk, and parses those same bytes afterwards.

| Field | What it is |
|---|---|
| `kind`, `version` | exactly these. A whole number above 1 is refused as `newer` |
| `name` | 1 to 64 characters, in any script. Words for people: make no path of it |
| `release` | 1 to 99999 |
| `media.folder`, `media.list` | always `media` and `media/patterns-export.json` |
| `media.as` | `sequence` or `still`. A still has no `rate` and no `hold`, and one frame |
| `media.rate` | a fraction in its lowest terms, `num` 1 to 240000 over `den` 1 to 1001, between 1 and 240 pictures a second. Never 59.94 |
| `media.frames` | the pictures of each output, 1 to 99999. A folder of a sequence has exactly that many, `<person>_<width>x<height>_00000.png` and on without a gap |
| `media.hold` | `first`, the first frame that stands still, and `out`, the first of the way out, counted from 0. Either may be `null`; where neither is one of the frames, the field is not there |
| `media.picture` | this one value in version 1. The alpha is straight and the colour under alpha 0 is black, so weigh a neighbour's colour by its alpha when you scale. `colour` and `scan` are said, not measured |
| `media.outputs` | one person at one size each, in the set's order. `person` is the set's word for them (`p0001`, `id-1042`), and `media/people.csv` says who that is. `shape` is `wide`, `square` or `tall` |
| `sheet` | the pages, and how many people are on them and how many were held back. No page and no field says who |
| `titles` | always `desk/titles.json` |
| `ograf` | `null`, or `{ "folder": "ograf", "graphics": ["ograf/….ograf.json"] }`. Patterns writes `null` today |
| `fonts` | the faces the pictures were drawn with, by the SHA-256 of the font's file. No font is in a package. `from` is `patterns` with the licence `OFL-1.1`, or `system` with `not known here` |
| `notes` | what the operator was told when the set was made, with nobody's name |
| `files` | every file but the list itself and the approval: `path`, `size` in bytes, and `hash`, `sha256:` and 64 small hex digits |

**What a value may be.** A number is whole and in digits alone: `3.0`, `1e3` and `-0` are refused, since one program's reader takes them and another's does not. A text has no control character, no half of a surrogate pair and none of the marks that
turn a line round (U+202A to U+202E, U+2066 to U+2069, U+2028, U+2029). A field given twice, a comment, a comma at the end or a byte order mark refuses the list; most readers keep the last of two fields
unless they are told not to.

**What is not known.** A field that is not in this table is passed over and named, at any depth. A field no reader may miss would raise `version`. A value that is not in this table is refused and never taken for another.

**What is not in it:** no person's name, no approver, no computer, no path of ours, no time and no version of Patterns. The same set packaged twice by one build on one machine has the same bytes. On another machine it need not.

### Paths

Relative, with `/` alone, at most 6 parts and 200 characters. A part is of `A` to `Z`, `a` to `z`, digits, `.`, `_` and `-`, begins with a letter or a digit, does not end in a dot, has at most 64 characters, and is no device of Windows with or without an
ending (`CON`, `nul.png`). Refused as well: two paths, or two folders on the way, that differ by case alone; a file that is also a folder; and in the list the names of the package's own files, `patterns-package.part`, `patterns-export.part` and what a system leaves
in a folder by itself. **No path is asked of a disk before it was found to be such a one:** Windows signs on to `\\server\share` merely to look whether it is there.

`tests/Patterns.Core.Tests/Assets/PackageCases.json` is the table of path and manifest cases, one file that needs nothing round it, for another program's own tests.

### Limits

250000 files, a list of 134217728 bytes (128 MiB) and 8 levels deep, 9999 people, 8 sizes. A text that is no path has at most 1000 characters.

The set's own list, `media/patterns-export.json`, has at most 1048576 bytes and 1024 more for each file listed here, and never more than this list may have; and at most 10000 JSON tokens and 20 more for each
file. Count them with a reader that keeps nothing, before a parser keeps them: a megabyte of empty brackets takes many megabytes of memory. More than that is `disagrees`.

## 3. The hash

The SHA-256 of `patterns-package.json` as it lies on the disk, written `sha256:` and 64 small hex digits. It is the package's identity, and it is in no file of the package but the approval. The desk shows its first twelve digits in fours, `1a2b 3c4d 5e6f`, for two people
to read to each other. A program compares the whole.

## 4. The check

In this order: the file that says a package is under way; the list's length, bytes and hash; its fields; everything in the folder by name and size; the set's own list; then every byte; and the folder once more, for what came, went or
changed while it was read. Nothing is written, and no link is followed.

| State | Means |
|---|---|
| `Valid` | every file listed is there, every byte was read and agrees, and nothing else is there |
| `Complete` | names and sizes agree, and no byte was read. Never enough to play by, or to approve |
| `Unfinished` | `patterns-package.part` is there, or no list is |
| `Differs` | at least one of the findings below |
| `Refused` | the list cannot be trusted as one, by the refusals below |
| `Unread` | the disk did not answer. It says nothing of the package |
| `Stopped` | somebody stopped it |

| Finding | Means |
|---|---|
| `missing` | listed, and not there |
| `extra` | there, and not listed. A folder too, empty or not |
| `size`, `hash` | another length, or other bytes of the same length |
| `link` | a link or a junction, whatever its name |
| `moved` | its length or its time changed while the package was read |

`Thumbs.db`, `desktop.ini`, `.DS_Store` and names that begin with `._` are left by Windows and Macs on a stick. They are named and are no difference.

| Refusal | Means |
|---|---|
| `no-manifest` | there is no list |
| `too-long`, `too-many` | more than the limits |
| `not-json`, `other-kind` | no whole JSON in UTF-8, or not of this kind |
| `newer` | another version |
| `field` | one that is not there, or holds another kind of thing |
| `value` | what no package of this version may say |
| `path` | not a path as above |
| `twice` | one field, file or output given twice |
| `disagrees` | two parts of the list say different things, or the list and `media/patterns-export.json` do: the form, the rate, the frames, the hold, the sizes, the people, or the files under `media/` by name and size |

The last one is there because a player goes by the set's own list and a person reads this one, and one package must not say two speeds. A package of version 1 has a set's list of version 2.

**What a check does not prove:** that the pictures are right; that the stick will read tomorrow; that nobody made a new list round changed pictures. The hash told by another way shows the last. A copy is checked where it lands.

## 5. The approval, `patterns-approval.json`

```json
{ "kind": "patterns package approval", "version": 1, "package": "sha256:3b066804f6d1d077173cfe4d06002e6a61e6f21c2b2e648417962115f1afcd8e", "by": "Name as typed", "at": "2026-12-24T15:06:55Z" }
```

At most 4096 bytes, by the same rules for texts and fields. `by` is 1 to 80 characters, typed each time; `at` is UTC to the second. A person gives it at the desk, after a check that read every byte, and every byte is read again before it is written. There is no line on the wire, no key on a deck, no proposal of the assistant and no command of the tool for it.

| It is | When |
|---|---|
| none | there is no such file |
| approved | `package` is this package's hash **and** the check was `Valid` |
| for another package | `package` is another hash |
| unreadable | anything else. It is not approved, and the file is deleted by hand |

It ends by itself: a changed byte of the list makes it one for another package, and a changed picture makes the check `Differs`. The next release starts with none.

**It is a note and not a signature.** It does not prove who wrote it, that they looked at every picture, or that names are spelled right. Say "somebody pressed", and no more. Whether a package without one is played is the player's to say. The owner's answer for PlayMap is yes, with an amber word.

## 6. The live titles, `desk/titles.json`

For another Patterns, which reads it as a stranger's file: `kind` "patterns titles", `version` 1, `schema`, the show's own number, then `design`, `brand` and `people`. A player of pictures needs none of it. A design, a brand kit and a person are written as a show file has them, less every text that is the
desk's alone: the desk's ids, notes, what was on air, the sample name, a sound device. Its version is its own: a package whose titles are of a newer show is still `Valid`.

**What another Patterns takes in.** At most 16 MB of titles and 256 MB for one picture's file; a design of at most 100 elements, 8 of them particles or a fractal, which are worked out anew for every frame. One title, which is the design's own pictures and the largest photograph
of its people, opens at most 32 pictures, and by the memory of the computer at most 33 megapixels under 8 GB, 67 under 32 GB and 134 from there on. MAKE names what a computer would refuse. A package past these is no less `Valid`, and its finished pictures play anywhere.

**What it remembers.** The title it makes of them keeps the package's `name`, `release` and hash, in that show's own file, in no package and in no design that is saved as a file: `desk/titles.json` says nothing of where a design came from, and one that does is refused. By the hash the same package is found again and not added twice. By the name, compared without case,
two titles are releases of one, and the desk can put one in the other's place. So keep the name from release to release: a set packaged under another name is another title.
