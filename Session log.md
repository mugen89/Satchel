# Satchel — session log

A record of the build sessions: what was asked, what was built, how it was checked and what is still open.
Newest first. Ideas for later are in [Possible feature addition.md](Possible%20feature%20addition.md).
What changed in each version, in short, is in [CHANGELOG.md](CHANGELOG.md).

---

## 2026-12-21 — 1.7.0: a Videos update, published

### Asked

"ok we need to do a minor update on the satchel. its some QoLs to the videos": tools for upkeep, because "at some point
the videos get too mutch and i get some performance issues"; picking several videos to remove them in bulk ("i find
myself interacting with the "New Videos" Quite alot"); a button on each clip that puts it in Saved ("this is not a
download but save and its different from watch later"); "a list view and 1 special view dat pull the video discription
as well" (for the links in descriptions); and "a list of possible other QoLs for the videos alone". Then "commit and
publish". Asked how, you chose Git's saved sign-in, 1.6.2 then 1.7.0, and the code pushed first. Then "publish 1.7.0"
(you had posted 1.6.2 yourself meanwhile).

### Result

**1.7.0**, published: https://github.com/mugen89/Satchel/releases/tag/v1.7.0 (2026-12-21, 11:13 UTC). A minor
number, as asked ("a minor update"). It's outside the 2.0.0 plan, which notes it as the fourth release before 2.0.0.
Code `64a93d5`, release commit `b2b29b5`.

1. **Speed with many videos.** The page reads videos without their pictures. A card's picture is read when it comes
   into sight (a cache keeps the last ones shown, 48 MB at most), and only the cards in sight are made. Mark all seen,
   Watch later and deleting write straight to the database; deleting and unfollowing go through Recently deleted with
   Undo; the search box's index no longer reads the pictures. With 5,000 made-up videos, on this PC:

   | | before | now (the last two runs) |
   |---|---|---|
   | opening on New | 6,624 ms | 554–961 ms |
   | switching lists | about 3,500 ms | 102–292 ms |
   | reloading after a check | 4,022 ms | 524–562 ms |
   | memory the tab keeps | about 176 MB | about 17–18 MB, plus the pictures shown last (48 MB at most) |
   | Mark all seen (1,500 videos) | 5,035 ms | 202–214 ms |
   | deleting one | 3,736 ms | 144–216 ms |
   | the search box's index | 793 ms | 135–411 ms |

2. **Save on every card**, under the mouse with Watch later and the others. It puts the video in Saved without opening
   it: it stays new, and it isn't Watch later or a download. Saved's icon shows on the card, and the button takes it
   out again.
3. **List and Details views**, next to the card sizes. List is a line per video. Details shows the description beside
   the picture: its links open in the browser, its times play the video from there, its links are also listed as
   chips, and *Full description* shows all of it. Descriptions not saved yet are read as they come into sight (online
   only). The view is kept, and switching keeps your place. The player's description got the same links and times.
4. **Pick several**: the tick on a card, Ctrl+click, Shift+click, Ctrl+A; then a click or Space picks too, Esc picks
   none, Del deletes. The bar at the bottom: Mark seen, Watched, Watch later, Save, Download, Move to tab, Delete.
   Marking, saving and deleting have Undo; a delete is one entry in Recently deleted. A search keeps picked only what
   it shows.
5. **Tidy up**, the broom next to *Follow channel*. Rules: seen but never watched, watched long ago, new and never
   opened, Shorts, only a channel's newest so many. Each counts what it finds as you change it, with the room their
   pictures take. Saved, Watch later, downloaded, in a playlist, on a board, with notes, half-watched or playing
   videos always stay. One entry in Recently deleted, one Undo. *Tidy up on its own, once a day* is off unless you
   turn it on; it leaves a note in the bell, with Undo there.
6. **Fixed**: a playlist with one video said "1 videos"; *Save a video* still said Vimeo and Reddit can't be read
   (since 1.6.2 they're read with the browser's sign-in, if you allow it).
7. **More ideas**: [Videos QoL ideas.md](Videos%20QoL%20ideas.md) has 23 ideas for the tab, none already in the other
   lists, with sizes. My 7 picks for how you use it are starred: New by keyboard, Mark seen as you scroll, Save from
   the clipboard, Watched in the browser?, How long have I got?, Channel report, Free the space now. Tick the ones you
   want.

Docs: the CHANGELOG's 1.7.0 section (the release notes), the README (the new parts labelled 1.7.0), the 2.0.0 plan (a
note on this release), and Possible feature addition.md. In that list, *Delete several at once* is ticked (taking
several downloads away and "Delete all downloads…" are still open), and so is *Recently deleted*, which 1.6.0 did.

**Published** with Git's saved sign-in, as you chose (the sign-in was never shown or stored anywhere):

- **The code went first.** GitHub's `main` moved from `cbb2f23` to `b2b29b5`: 21 commits (1.6.2's items 36–46, its
  session log, and this update), a fast-forward. Before it, everything it published was checked: every commit is
  mugen89's noreply address, nothing is over 50 MB, and there are no names, user paths, tokens or keys. The local
  `main` moved along.
- **v1.7.0** is tagged on `b2b29b5`, with `Satchel-1.7.0-win-x64.zip` (88,006,331 bytes, SHA-256
  `24bfeba503f91ddd9984340c6dfb528c8d45d2250b8edae887880f1f83710267`; GitHub's own digest matches) and its `.sha256`.
  The notes are the CHANGELOG's 1.7.0 section. The public API gives it as the latest release. Satchel.exe says
  1.7.0+b2b29b5.
- **v1.6.2** you posted today (10:59 UTC), with the right zip (SHA-256 `0aeb94e9…e824`, the Dec 9 package) and notes.
  Its tag points at `cbb2f23` (1.6.1's code), because GitHub made it before the push. Left as it is.

### Checked

On the hidden desktop, with made-up data. Nothing went online for real, no link was opened, nothing was copied to the
real clipboard, and there was no real input.

- **The new parts** (`--debug-v200-only VideoPerf,VideoSave,VideoPick,VideoViews,VideoTidy`, in
  DebugAutomation.V200Videos.cs):
  - the speed with 5,000 videos (above);
  - 1,000 picked (11 ms) and deleted at once (1.3 s, one entry in Recently deleted, Undo);
  - a tidy-up of 1,775 videos: counted in 163 ms, deleted in 2.1 s, back with Undo in 0.9 s;
  - picking by the tick, Ctrl, Shift, Space, Ctrl+A, Esc and Del, each bar action with its Undo, and a search dropping
    picks out of sight;
  - Save on the card;
  - the List and Details views: links, times, chips, the full description;
  - the tidy-up's rules, counts and kept videos, one bin entry, and the automatic run with the bell's Undo.

  Screenshots looked at, light and dark (graphite).
- **The regression**, on a frozen copy of the build (27 min): the whole 2.0.0 suite (209 parts, 2,681 checks), 1.4,
  1.4.4, 1.4.9, 1.4.11, 1.5.9, 1.5.15, the dashboard, privacy and the module seeds. All passed, 0 binding errors.
- **Older data**: data made by 1.6.1 and opened by 1.6.2 (16 videos and a channel), opened by this build with every
  module's checks run on it. There's no schema change (134 tables before and after); integrity ok, nothing gone, no
  binding errors, nothing in the log.
- **The package**: unpacked into an empty folder and started on a hidden desktop. It was still running after 25 s
  (stopped there), with its new database beside it (134 tables, integrity ok).

### Not checked

- Your own videos: the timings are with made-up ones on this PC, and real pictures and descriptions vary. Your real
  clicks and keys.
- The automatic tidy-up over real days (the tests pass the time in); descriptions read online (the tests never go
  online).
- The update from 1.6.2 to 1.7.0 through Settings → Updates on your PC.

### Open items

1. Update from Settings → Updates (1.7.0 is the latest), then try:
   - picking several in New (the tick, Ctrl or Shift+click, Ctrl+A), then Mark seen or Delete from the bar, and Undo;
   - Save on a card, for a video you watched in the browser;
   - the List and Details buttons next to the card sizes;
   - the broom next to *Follow channel*: do the counts look right for your videos?
2. Tick the ideas you want in `Videos QoL ideas.md`.
3. v1.6.2's tag points at 1.6.1's code (`cbb2f23`). It could be moved to `08e5cd0`, its release commit, only if you
   want: that changes a published tag.
4. Next in the plan: **47. .NET 10** (on your other PC), then **48**, the 2.0.0 release.

---

## 2026-12-09 — 1.6.2: items 36 to 46 as a release

### Asked

"ok commit the code. prepare the update i will publish it" — after the night session (items 36–46).

### Result

**1.6.2** (`08e5cd0`): items 36–46 as a release. A patch number, as you set on 2026-11-11 ("lets make smaller
increments"). The CHANGELOG's 2.0.0 section became 1.6.2's (= the release notes; item 47 starts a new 2.0.0 section),
the README's "(2.0.0)" labels became "(1.6.2)", the plan notes it as the third release before 2.0.0, and brainstorm.md
(a *Done in 1.6.2* section) and Possible feature addition.md tick what was built.

- `release\Satchel-1.6.2-win-x64.zip` — 87,692,590 bytes, SHA-256
  `0aeb94e90ff01d6215a03495c7b2cbef40b9699d26837f94e14c143a71e9e824` (in the `.sha256` beside it); Satchel.exe says
  1.6.2+08e5cd0; no Data folder inside.
- `release\release-notes-1.6.2.md` — the CHANGELOG's 1.6.2 section (48 lines).
- To post (you): Releases → Draft a new release — tag `v1.6.2`, title "Satchel 1.6.2", the notes as the description,
  the zip and its `.sha256` attached.
- Committed on `satchel-2.0` (everything else was committed during the night) — not pushed: you've said "push the
  code" when you wanted a push.

### Checked

On the hidden desktop, with throwaway data and made-up names; nothing went online for real, no link was opened,
nothing was copied to the real clipboard.

- **Older data** opened by this build: 1.6.1's (made by 1.6.1's code, with the module checks run on it) and 1.6.0's —
  a backup first, the new tables and columns made (130 → 134 and 115 → 134 tables: Audiobooks, FileLinks,
  GalleryPictures and SoftwareInstallers; a loan payment's date, an account's floor, a trip's picture), integrity ok,
  nothing gone, no binding errors. The first try with 1.6.1's data went wrong half way: Windows locked during it, and
  Satchel locks with Windows (*Lock when Windows locks*, on by default), so the checks after that found the vault
  locked. Run again: clean.
- **The package**: unpacked from the zip into an empty folder and started on a hidden desktop — still running after 25
  seconds (stopped there), its new database made beside it (134 tables, integrity ok).
- **Every older suite** (41, on a frozen copy of the build, 24 minutes): all passed but 1.5.17's 4 drawing checks,
  which failed because Windows was locked (every picture blank, the known cause) — they passed at an unlocked screen
  after item 36, and nothing since touched Cheat sheets. 1.4.7 and 1.4.8 log their old binding errors (112 and 40,
  for item 48); the drag test skips itself (it would move the real mouse).
- **The whole 2.0.0 suite**: passed on item 46's code in the night session's last run; since then only the version
  changed.

### Not checked

- Your own data; real typing, clicks and copying (the tests type made-up keys and catch copies).
- Item 46 on real sites (Bilibili, Instagram, Vimeo, Reddit): the tests never go online; Chrome and Edge often refuse
  to share their sign-ins, Firefox is the safe choice.
- The update from 1.6.1 to 1.6.2 through Settings → Updates: it needs the release posted.
- 1.5.17's 4 drawing checks at an unlocked screen: Windows stayed locked to the end.

### Open items

1. Post 1.6.2 (above), then update your copy from Settings → Updates.
2. Try items 36–46 — each Done entry in `2.0.0 plan.md` has *To try* — and say what to change.
3. Push the code? Not pushed: GitHub's `main` has 1.6.1's code (`cbb2f23`). Pushed before you post, the release's
   tag `v1.6.2` points at this code.
4. Next: **47. .NET 10** (on your other PC), then **48** — every older suite again, the version set to 2.0.0, the
   package (with the README's test list, the old binding errors in 1.4.7's and 1.4.8's tests, and the flaky music
   checks).

---

## 2026-12-08, 17:30–21:55 — 2.0.0, items 36 to 46 (the night session)

### Asked

"i want to set a starting point ate 17:30 til 03:30 AM / at 17:30 ask me if you should proceed. whan i give the go
ahead you start. at 03:30 you will probably be at some kind of feature so when 03:30 comes assume that current feature
is the last for the session -> complete it and stop" — and at 17:30, "Go". The work: `2.0.0 plan.md` items 36 to 46
in order, without questions — 36 Audiobooks, then your own picks of the day (37–46). For item 46: "for the catalog
idea its important to be able to pull streaming frim wiered sources not only you tube".

### Result

All eleven items, each built, tested on the hidden desktop, written up and committed on `satchel-2.0` (not pushed, no
release). What each one does, and the calls I made where the plan didn't say (*My calls*), are in its Done entry in
`2.0.0 plan.md`, with *To try*; the short version is in the CHANGELOG's "2.0.0 — not released yet" section. They were
done at 21:53, long before the 03:30 cut-off; items 47 (.NET 10, on your other PC) and 48 (the release) were never for
tonight, so the session ended there.

- 36 Audiobooks `0cf088d` · 37 Software: installers on the drive `fdaf664` · 38 Files where they make sense `13aef70`
- 39 Satchel's own picture gallery `62f6e85` · 40 More widgets `654dce2` · 41 A gallery to add widgets `3d4ac35`
- Upcoming bills: 42 paid automatically `3cab3f5` · 43 will the money be there? `75285ff` · 44 pay a loan instalment
  from the widget `4064fd3` (and `b60aa0e`: the older bills checks now expect the loan's ✓) · 45 until payday
  `d65e488`
- 46 Videos: more sites without downloading `1a72a64`

New in the database, each made when Satchel opens: the tables Audiobooks, SoftwareInstallers, FileLinks (the file
boxes) and GalleryPictures; a trip's picture, an account's *Warn me below* and the instalment a loan payment is for.
New settings: the bills paid by themselves that you undid, and the sites read with your browser's sign-in.

Item 46 and the video catalog: picture and sound sent as separate files (Bilibili, Instagram, some news sites) now play
together, and sites that want you signed in (Vimeo, Reddit, Instagram) are read with a browser's sign-in once you allow
it for the site. The part that finds a site's stream (`Services/Downloads/OtherSites.cs`, `SiteSignIns.cs`) and the
player's `LoadStream` stay apart from Videos' screens; the sign-in question is handed in as a function, so the catalog
can ask in its own way. Not done: video that comes as many small pieces (segment lists) — playing it would need Satchel
to put the pieces together itself; those stay downloads.

### Found and fixed while testing

| Problem | Cause → fix |
|---|---|
| Software: a change made a moment before the list was read again could be lost; a script's file typed while Software looked for files showed "No file yet" | The entry was saved twice at once / the look's older answer was put back over it → fixed (37). |
| A second audiobook — any file from another folder — didn't load in the same session | The player's page can't reach a folder given to it after it opened → it opens again, with the file (40). |
| Money → Bills: a bill paid by itself while it was open closed when the page caught up | The page didn't say what was open → it does, and opens it again (42). |
| An instalment paid a few days early didn't count for that instalment | Payments were matched by their date → each remembers the instalment it's for (44). |
| Tasks: a task made elsewhere, opened from Recently changed, opened Tasks but not the task — when Tasks had been open before | The list wasn't read again → Tasks reads it again for a task it doesn't have, as Notes does (found by the full run; 46). |
| The sign-in question's window couldn't be drawn | Two of its styles live only in another dialog file → spelled out in its own (46). |

### Tested

Each item's own parts first (`--debug-v200-only …`, listed in `DebugAutomation.V200Test.cs`), then the suites its
changes touch, on frozen copies of the build. After items 42–45: the bills, Money, dashboard and reminder suites (v145,
v150–v152, v154, v1511) — all passed once the older bills checks expected the loan's ✓ (`b60aa0e`); the full 2.0.0 run
then failed one check, a task opened from Recently changed — the Tasks fix above. After item 46, the last run: the full
2.0.0 suite (19 minutes, no binding errors — that check included), 1.4.11, 1.4.4 and the modules report: all passed.
1.5.15: one check that comes and goes failed (a song's picture after unlocking: it waits a fixed 900 ms); run again,
it passed, and a timing check failed instead (grouping thousands of songs by artist: 833 ms) — timings on this PC vary,
and tonight's work didn't touch Music. Both are left for item 48.

Never: real input, the clipboard, a browser or sound. The joined playback was checked with two silent files in a muted
player of its own; no browser's sign-in was ever read (the tests use stand-in browsers and made-up site answers).

### Open items

1. **Try them** — each Done entry's *To try* in `2.0.0 plan.md`: an audiobook, an installer kept with its program, a
   file box on a panel, the picture gallery, the new widgets and *Add widgets*, a bill paid by itself (and Undo), an
   account's *Warn me below*, ✓ on a loan's row, *Payday*, a Bilibili video, and a site that wants you signed in, with
   Firefox.
2. **Sign-ins with Chrome or Edge**: yt-dlp often can't read them (they lock them while open, and newer versions keep
   them to themselves) — the question says Firefox works best. Not tried on real sites here: the tests never go online.
3. **47 .NET 10** on your other PC, then **48**: every older suite again, the version set to 2.0.0, the package. With
   48: the README's test paragraph lists the parts only up to item 35's; the v147/v148 binding errors (Gamble's stat
   grid, from 1.5.17); v1515 checks that come and go (a fixed wait for a picture after unlocking, a drag in a long
   list, the timing of grouping thousands of songs).
4. **Not pushed**: tonight's commits (and the day's earlier plan and brainstorm commits) are only on the local
   `satchel-2.0` — pushed when you say so.

---

## 2026-12-07 to 12-08 — 2.0.0, items 13 to 35 on my own, then 1.6.1

### Asked

"i have posted 1.6 release. not sure about the commit go on ahead in the list ` by 1 and implement as much as possible.
do not ask me anything. i am leaving you to work and i will check in tommorow": the items of `2.0.0 plan.md` from 13,
one at a time, without questions. On 2026-12-08, during item 35: "lets make the current feature last for today" — so
the run ends with **35. Travel**. Then: "prepare a release and commit".

### Result

23 items, each built, tested on the hidden desktop, written up and committed on `satchel-2.0` (not pushed). What each
one does, and the calls I made where the plan didn't say (*My calls*), are in its Done entry in `2.0.0 plan.md`, with
*To try*; the short version is in the CHANGELOG.

- 13 A clean-up pass `f2f2a79` · 14 Templates `f04282f` · 15 Follow one issue or pull request `574030d`
- 16 Is it alive? `e5723cb` · 17 Follow many at once `3dfd27a` · 18 Snooze a project `386de13`
- 19 Everything since your version `6df7f8d` · 20 Who visits your repositories `2fe5f6f` · 21 The list as a file
  `34e99b4`
- 22 Tasks: many at once `1a919b2` · 23 Notes: an outline beside long notes `973724a` · 24 Notes: text from a picture
  `677fdae` · 25 Tasks: streaks on repeating tasks `7a66c3c`
- 26 Projects: a budget `2046470` · 27 Contacts: gift ideas `fb8231e` · 28 Software: settings files `7a46fd1`
- 29 Software: what starts with Windows `8d3bc7f` · 30 Software: PATH and environment variables `593d215`
- 31 Habits `2d0750d` · 32 Meters `5612a06` · 33 Licences & keys `a1f78ca` · 34 Highlights `1aa30c8` · 35 Travel
  `e18dee3`
- Two commits of test fixes: `a458262` (two checks that failed for the clock or a locked screen) and `cbfd4c0` (the
  whole 2.0.0 run no longer stops at Meters).

New tabs: Habits, Meters, Licences & keys, Highlights, Travel. New tables, each made when Satchel opens: CleanupMarks,
TemplateItems, GiftIdeas, SettingsFiles and SettingsVersions, Habits and HabitChecks, UtilityMeters and MeterReadings,
LicenseKeys, HighlightMarks, Trips, TripItems and TripPacks — and a few new columns (a repeating task's streaks, an
entry's project, a project's budget, a contact's name day, a program's variables).

**1.6.1** (`21e5072`): items 12–35 as a release. A patch number, as you set on 2026-11-11 ("lets make smaller
increments") — 1.6.0 was a minor step only because you asked for one. The CHANGELOG's 2.0.0 section became 1.6.1's (=
the release notes; item 36 starts a new 2.0.0 section), the README's "(2.0.0)" labels became "(1.6.1)", the plan notes
it as the second release before 2.0.0, and brainstorm.md (a *Done in 1.6.1* section) and the two idea lists tick what
was built.

- `release\Satchel-1.6.1-win-x64.zip` — 87,105,419 bytes, SHA-256
  `ac816dc1a307f150b9cbc3fdf5986c3a26b3746e62e2f6a4ab8de4a306147a8a` (in the `.sha256` beside it); Satchel.exe says
  1.6.1+21e5072; no Data folder inside.
- `release\release-notes-1.6.1.md` — the CHANGELOG's 1.6.1 section (169 lines).
- To post (you): Releases → Draft a new release — tag `v1.6.1`, title "Satchel 1.6.1", the notes as the description,
  the zip and its `.sha256` attached.

### Found and fixed while testing

| Problem | Cause → fix |
|---|---|
| Tasks: a repeating task dropped on Done on the board, or checked off in a project, didn't repeat | Those two ways skipped the repeat → they repeat like the others (25). |
| Projects, Contacts, Cheat sheets, Software, Money: opened from elsewhere for something made a moment ago, they stayed on what they showed | The page kept what it had read → it reads again when asked for something it doesn't have (26, 27, 34, 35). |
| Notes' outline: a jump ran late and undid a later scroll | It waited for the editor to be drawn → it jumps at once (23). |
| Settings files: two looks at once could keep one change twice; a put made the file look older | → one look at a time; the "before" copies aren't counted (28). |
| What starts with Windows: a slow first read could overwrite the rows mid-add | → only the newest read is kept (29). |
| Travel: "9 am Breakfast" lost its time; an arrival or a check-out could be moved off its booking | → read as a time; only plans and bookings themselves move (35, before its tests). |
| Travel's look: plans without a time out of line, the tabs and the days not under the header, the reminder's words cut off | → fixed after the first pictures (35). |
| The whole 2.0.0 run stopped at Meters (since 32) | A test picked a dialog that was still closing → it picks the newest open one; a part that hangs is left after 6 minutes and said (cbfd4c0). |

### Checked

On the hidden desktop, with throwaway data and made-up names; nothing went online for real (GitHub was a fake one in
the tests of 15–21), no link was opened, nothing was copied to the real clipboard, and this PC's startup entries and
variables were only read (29, 30).

- **Each item**: its own parts (`--debug-v200-only <Part>`) with pictures in light and dark, then the older suites
  that touch what it changed, then older data opened by the new build (its tables made, the integrity check passed).
- **Travel**: 7 parts, 93 checks, all passed, 0 binding errors; the pictures looked at (a trip's days, bookings,
  packing, budget, the dark theme, both dialogs, Today's card).
- **After Travel**: the whole 2.0.0 suite (16 minutes, 0 binding errors) and 20 older suites passed — the 4 checks the
  whole run had failed since 34 pass now. 1.5.17's suite failed 4 drawing checks because Windows was locked at the time
  (every picture blank, the known cause) — to run again at an unlocked screen; it stayed locked to the end.
- **The other 20 suites** (on a frozen copy of the build, 10 minutes): all passed. 1.4.7 and 1.4.8 log their old
  binding errors (112 and 40, as before 2.0.0 — for item 38); the drag test skips itself (it would move the real mouse).
- **Older data** opened by this build: 1.6.0's (as you have it) and 1.5.19's — a backup first, the new tables and
  columns made (115 → 130 and 106 → 130 tables), integrity ok, nothing gone, no binding errors.
- **The package**: unpacked from the zip into an empty folder and started on a hidden desktop — still running after 25
  seconds (stopped there), its new database made beside it (130 tables, integrity ok).
- During the run: every suite after items 14, 18 and 25 (the few failures were the clock, a locked screen and one fixed
  wait — all fixed in the test commits above); 1.5.18's known flake ("and closed") passes on a re-run.

### Not checked

- Your own data; real typing, clicks and copying (the tests type made-up keys and catch copies).
- The real GitHub (15–21): the tests ran against a fake one that answers the way GitHub's documentation describes.
  Traffic (20) needs a fine-grained token with the repository permission "Administration" (read) —
  https://docs.github.com/en/rest/metrics/traffic and
  https://docs.github.com/en/rest/authentication/permissions-required-for-fine-grained-personal-access-tokens.
- Text from a picture (24) on real photos — the tests draw their text; Windows' own reader does the work.
- The update from 1.6.0 to 1.6.1 through Settings → Updates: it needs the release posted.

### Open items

1. Post 1.6.1 (above), then update your copy from Settings → Updates.
2. Try the features — each Done entry in `2.0.0 plan.md` has *To try* — and say what to change.
3. Push the code? Asked three times, not answered: nothing is pushed (GitHub still has 1.3.0's code).
4. 19's *Is my copy up to date?* is partly done: the version you have is typed or read from an .exe.
5. From before: Tags tried? Should the Notes trash empty itself after 30 days? 1.5.19: Bulgarian holidays right,
   dragging from other tabs as meant?
6. Next: **36. Audiobooks**; then 37 (.NET 10, on the other PC) and 38 (the 2.0.0 release).

---

## 2026-12-07 — 2.0.0, item 12: Tags across tabs

### Asked

"ok couple of days ago i had to stop you because i was running low on usage. now my limit is reset and we can continue
from where we left off": the next item of `2.0.0 plan.md`, **12. Tags across tabs** — "One set of tags for notes,
tasks, bookmarks, files, snippets and projects, and a page per tag."

### Result

- **The Tags tab** (under Organize, after Links): the tags of every tab that has them as one set ("#car", "car" and
  "Car" are one tag). *All tags* shows them by how much they're used; a page per tag lists everything that has it, by
  tab, and a click opens it where it is.
- On a tag's page: *×* takes the tag off one thing, *Rename* renames it everywhere (another tag's name puts the two
  together), *Pin* puts the page in the sidebar, *Take off everything* sends the tag to Recently deleted for 30 days.
  Each has Undo, which leaves alone what changed since.
- Tags shown in the tabs (notes, snippets, songs, contacts, the Vault, the File vault, projects) open their page;
  Ctrl+click opens it beside.
- Suggestions in all 17 tag boxes (12 pages and dialogs): the tags in use, the most used first; ↑ ↓, Enter or Tab, Esc.
- Projects have tags (a box under the goal, chips on the cards). Ctrl+K finds tags ("#car"). F1 has a Tags section.
- `2.0.0 plan.md`: 12 ticked, with "To try". CHANGELOG: a new "2.0.0 — not released yet" section above 1.6.0. README:
  the feature, a row of keys, the test flag.

### Built

- `Services/TagService.cs`: the index of every tag — 26 kinds of things in 24 tabs, each read from its own Tags
  (decrypted in memory) and hidden as everywhere (private things and tabs, nothing in a trash). It's kept until
  something with tags is written: `DataChanges.Wrote` (new) tells of every write at once, on the database's thread.
  Rename and merge, taking a tag off one thing or off everything, and their Undo (only where nothing changed since).
  Renaming and taking off everything aren't edits of each thing (Recently changed leaves them out); taking a tag off
  one thing is.
- `Models/TagInfo.cs` (a new table, `TagInfos`, added by SchemaUpgrader): a tag as a thing of its own, made only when it's
  pinned or taken off everything. A pin keeps only its id (the settings are read before unlocking), and Recently
  deleted keeps it with each thing's tags as they were.
- `ViewModels/TagsViewModel.cs`, `Views/Pages/TagsView.xaml`: the tab; beside another tab, the buttons go under the
  name. `DataChanges.AlsoReads` (new): a page that reads through the index reads again when anything with tags
  changes, beside it or in another window.
- `Behaviors/TagSuggest.cs`: the suggestions, a list under the word being typed. Esc and Enter go to it first, before
  the window or the dialog.
- The tag chip is a button now (`Themes/Base.xaml`, `TagButton` in `Buttons.xaml`, `TagCommands.Open`). Projects:
  `Models/Projects.cs`, `ProjectsView.xaml`. Ctrl+K: `CommandPaletteViewModel`. Pins: `SidebarPin.Tag`, `PinService`
  (a pinned tag in Recently deleted keeps its pin, hidden). `Models/Notes.cs`: tags tidied as in Music.
- Tests: `DebugAutomation.V200Tags.cs`, 8 parts (`--debug-v200-only Tag`).

### Found and fixed while testing

| Problem | Cause → fix |
|---|---|
| Notes: "#car" showed as "##car", and "#car" and "car" were two tags | Notes kept the # it was typed with → tags are tidied the same way as in Music and the Tags tab. |
| Typing quickly, a suggestion could come from the word as it was a key earlier | It was looked up before the key reached the box → after it, once for several quick keys. |
| Right after *Take off everything*, the page showed the tag a moment longer | It read itself twice (its own change and the news of it), the late one last → once, after its own change. |
| Rename was offered on a tag nothing has any more | → only Pin is (Take off already wasn't). |
| The File vault's tags weren't clickable | → they're the same chips as everywhere else. |

### Checked

On the hidden desktop, with throwaway data and made-up names; nothing went online and no link was opened.

- **`--debug-v200-only Tag`**: 8 parts, 103 checks, all passed, 0 binding errors, with pictures in light and dark. For
  example: "#Car", "car" and "Car" as one tag; private things and private tabs hidden, trashed ones left out; a
  rename into another tag's name and its Undo (pins too); Undo leaving alone what changed since; Put back from Recently
  deleted; a page beside Notes following a note's new tag at once; the suggestions' keys (Esc, Enter, a tag typed in
  full not swapped for a longer one); Ctrl+K; the Tags tab made private.
- **Every suite** (42 runs on a frozen build, 35 minutes): all passed, the whole 2.0.0 suite included (76 parts,
  1,280 checks, 0 binding errors). The 1.4.7 and 1.4.8 suites log their old binding errors, the same number as after
  item 11 (112 and 40). The File vault suites ran again after its tags became chips: all passed.
- **Older data**: made by 1.5.19 (every tab seeded), then opened by this build: a backup before the upgrade, 10 tables
  added (1.6.0's nine and `TagInfos`), nothing else changed, the integrity check passed, nothing logged, and the module
  checks gave 1.6.0's results (only the dates differ). The same data after 1.6.0 had opened it: only `TagInfos` added.

### Not checked

- Your own data (the tags as you've written them over time), and real typing in a tag box (the tests type made-up
  keys).

### Open items

1. Try it (the "To try" in `2.0.0 plan.md` under Done) and say what to change.
2. From before: push the code (asked, not answered); should the Notes trash also empty itself after 30 days? (1.6.0
   is posted: on 2026-12-04, the same zip as packaged.)
3. Next: **13. A clean-up pass**.

---

## 2026-12-03 to 12-04 — 2.0.0, items 1–11, packaged as version 1.6.0

### Asked

"- multiple git sign ins / - mayve a new tab invoicing -> for customize and making invoices + store and print. the
invoicing may need amounts in words ( english and bulgarian) / - **Any tab in its own window** … The music this can be
interesting to be able to detach tabs / -**Notification history and quiet hours** / - **Move to .NET 10** …" with more
picks from `brainstorm.md`, ending "we are preparing a 2.0.0". Asked back, the answers were: only the checkbox items;
"skip the transition for now i can not get .NET 10 here we will do that on another PC before the final release of
2.0.0"; "Build them 1 by 1 with no releases until 2.0.0".

On 2026-12-04: "once finished the current item lets wrap it up and list the remeaning features for other session" and
"if possible prepare a minor release for the 11 features you did".

### Result

- **`2.0.0 plan.md`** (repo root): the picks in one order, 38 items, ticked as they're done, each with a line on what
  it does and how to try it.
- **Items 1–11 built**, each tested and committed on its own (branch `satchel-2.0`):
  1. **Several GitHub accounts** — each with its own token, pins, notes, checks and hourly limit; one account or all
     of them together; the 1.5.19 account moves in by itself.
  2. **Invoicing** — a new tab: invoices, proformas, credit and debit notes; Bulgarian numbering; the amount in words in
     Bulgarian and English; three looks of the page as it will print; Issue keeps the PDF in the File vault.
  3. **Any tab in its own window** — the tab moves there as it was; windows keep in step; lock and restart bring them
     back.
  4. **The bell and quiet hours** — the last 100 messages with their buttons, a count of what was missed; quiet hours
     hold reminders and news.
  5. **Home & car** — a new tab: things, warranties and receipts, vehicles, jobs that come back, fuel and costs.
  6. **Meals** — a new tab: the week's meals, the shopping list made from the recipes, the basket into Money.
  7. **The tray and quick capture** — Satchel keeps running by the clock; Ctrl+Alt+Space in any app for a note or a
     task, also while locked; a locked Satchel says that a reminder is due.
  8. **Two tabs side by side** — Ctrl+click a tab; F6 between the sides; Ctrl+W for one again.
  9. **Pins in the sidebar** — a note, a board, a spreadsheet, a playlist, a project or a cheat sheet.
  10. **Recently deleted** — what you delete in any tab waits 30 days and comes back as it was.
  11. **Recently changed** — what you added or changed in any tab lately, by day; a click opens it.
- **Version 1.6.0** packaged with those eleven (asked for on 2026-12-04, an exception to "no releases until 2.0.0"). The
  CHANGELOG's 2.0.0 section became the 1.6.0 section; items 12 and on collect under 2.0.0 again.
- README: the new tabs and features, the keys and the test flag.

### Built

- **1** `Services/GitHubService.Accounts.cs`: the accounts, each with its own token and lists; the old account moved in.
- **2** `Models/Invoicing.cs`, `Services/InvoiceService.cs`, `Services/AmountWords.cs` (the amount in words),
  `Services/InvoiceRenderer.cs` (the page), `InvoicingViewModel` (+ `.Editor`), `InvoicingView`, the dialogs.
- **3** `Services/DataChanges.cs`: an EF interceptor notes which tables each page read and who wrote what, so a page on
  screen that another window changed reads again in place. `Services/TabWindowService.cs`, `TabWindowViewModel`,
  `Views/TabWindow.xaml`, `ShellViewModel.TabWindows.cs`, `Core/WindowPlaces.cs`.
- **4** `Services/NotificationService.cs`: the history, kept encrypted (SecureValues), the count, quiet hours.
- **5** `Models/HomeCar.cs`, `Models/HomeMath.cs`, `Services/HomeService.cs`, the Home & car page and dialogs.
- **6** `Models/Meals.cs`, `Services/MealService.cs`, `Services/ShoppingMath.cs`, `RecipeMath.Shopping.cs`, the Meals page
  and dialogs.
- **7** `Services/TrayService.cs`, `Services/CaptureService.cs`, `CaptureViewModel` + `Views/CaptureWindow.xaml`,
  `Views/CornerToastWindow.xaml` (toasts by the clock).
- **8** `ShellViewModel.SideBySide.cs`: a side for each page, its own bar, the divider.
- **9** `Services/PinService.cs`, `Core/SidebarPin.cs`, `Core/PinState.cs`, `ShellViewModel.Pins.cs` (only each pin's
  kind and id are kept).
- **10** `Data/Bin.cs` (temporary triggers note every row a delete changes, in `BinCells`; putting back undoes them,
  only where nothing changed since), `Data/BinKinds.cs` (91 kinds), the Recently deleted page; about 40 delete sites
  go through it.
- **11** `Data/DataStore.Recent.cs`: a save interceptor notes what's added or really changed (compared with what's
  stored), not refreshes and syncs (`DataChanges.Upkeep()`), not what a delete changes on the way; the Recently changed
  page.

### Found and fixed while testing

| Problem | Cause → fix |
|---|---|
| GitHub's Repositories tile said "1 forks" | → "1 fork". |
| Recipe book: scaling "1/2 cup" or "1½ cups" gave 1 | Those fractions weren't read → they are now (found while building Meals). |
| Home & car's calendar layer was teal | Its colour key didn't exist → brown, and a check that every layer's colour exists. |
| Calendar beside another tab: the month's title was cut off | It shared a row with the buttons → it moves under them when narrow. |
| Notes beside another tab: the buttons covered the note's type | → they no longer overlap. |
| Recently changed: a change to a thing already on the list wasn't kept | The database reads without tracking, so the row read back wasn't saved → read with tracking. |
| Recently changed beside another tab: its header was squeezed ("Recen…") | → the period, search and Clear go under the title when narrow. |
| 1.4.3 test: renaming a file in the vault "didn't stick" since item 3 | The test edited a file nobody had opened, which the page never saves (as before) → the test opens it first, and checks the save. |
| 1.5.1 test: the net worth was read before the games reached Money (a slow disk) | → it waits for them. |
| 2.0.0 test, side by side: 31–52 binding errors in 2 runs out of 3, on item 10's build too | The test closed the Tasks page beside 0.6 s after unlocking, while it was still drawing what the unlock wrote → it waits until the page has read it and is drawn: none in 3 runs. |
| 1.4.4 test: the study streak failed just after midnight | → fixed in the test. |

### Checked

On the hidden desktop, with throwaway data and made-up names. GitHub was only asked, read-only, for its list of releases;
the 2.0.0 checks talk to a made-up GitHub, and no link was opened.

- **`--debug-v200-test`**, a part per feature (68 parts), all passed, with pictures in light and dark: e.g. the amount in
  words in Bulgarian and English, ЕИК / ЕГН / IBAN check digits, numbering, sums; windows and side by side keeping in
  step; the bell's Open after locking; quiet hours past midnight; meal amounts in kg and g, ml and l; quick capture
  while locked; pins following a rename and hiding in the bin; putting back a board with its notes and strings; what's
  noted as a change and what isn't.
- **Every older suite** after item 11 (42 runs on a frozen build, about 35 minutes): all passed but one check.
  1.5.14's "saved as Z:…, found on the drive" failed once: the known race in Software's file check (1.5.19's entry
  below). It passed 3 of 3 when run again. The 1.4.7 and 1.4.8 suites still log their old binding errors (below).
- **Data from 1.5.19**: made by the 1.5.19 build (every tab seeded), then opened by the new one. A backup was made
  before the upgrade, 9 tables were added (nothing else changed), the file's integrity check passed, nothing was logged
  as an error, and the module checks gave the same results as on fresh data (one more reminder: a bill due in three
  days was already there when Satchel started, so it was reminded at once).
- **The package**: `Satchel-1.6.0-win-x64.zip` (85,057,500 bytes), checksum file matches, Satchel.exe is 1.6.0.0, the same 8 files as
  before and no data or key files inside; unpacked into a fresh folder and started with a data folder of its own, it
  ran without errors.

### Not checked

- A real tray icon and a real Ctrl+Alt+Space from another app (the tests only pretend to have them), a real second
  monitor, your own mouse dragging tabs and pins (made-up input only), a real printer or PDF dialog, real GitHub
  accounts (a made-up GitHub answered).
- Updating from 1.5.19 through Settings → Updates (the package is made the same way as before).
- Your own data.

### Found, not changed (older, harmless)

- The 1.4.7 and 1.4.8 suites report binding errors: Gamble's shared stat grid asks two pages for an Open command they
  don't have (since 1.5.17; nothing breaks). For item 38.

### Open items

1. **Post the release** (packaged, not posted): `release\Satchel-1.6.0-win-x64.zip` + `.sha256`, notes in
   `release\release-notes-1.6.0.md`, tag `v1.6.0`, title "Satchel 1.6.0".
2. **The code**: committed on your computer (branch `satchel-2.0`: a commit per item, 3dcd405 to 706a142, then the
   release 4ef26a0 and this log); pushing it to GitHub is your call (asked before, not answered).
3. Try them (each item's "To try" is in `2.0.0 plan.md` under Done) and say what to change.
4. Should the Notes trash also empty itself after 30 days, like Recently deleted? (Now it waits until you empty it.)
5. **Left for the next sessions** (in `2.0.0 plan.md`, in this order): 12 Tags across tabs, 13 A clean-up pass,
   14 Templates; GitHub: 15 Follow one issue or pull request, 16 Is it alive?, 17 Follow many at once, 18 Snooze a
   project, 19 Everything since your version, 20 Who visits your repositories, 21 The list as a file; Notes, Tasks and
   other tabs: 22 Tasks: many at once, 23 Notes: an outline beside long notes, 24 Notes: text from a picture, 25 Tasks:
   streaks on repeating tasks, 26 Projects: a budget, 27 Contacts: gift ideas, 28 Software: settings files,
   29 Software: what starts with Windows, 30 Software: PATH and environment variables; new tabs: 31 Habits, 32 Meters,
   33 Licenses & keys, 34 Highlights, 35 Travel, 36 Audiobooks; before the release: 37 Move to .NET 10 (on your other
   PC), 38 every older suite again, the version set to 2.0.0, the package.

---

## 2026-12-03 — version 1.5.19 (GitHub groups, tags and notes; calendar holidays; dates dragged from other tabs)

### Asked

"lets work on our next update. i am starting to like the github section alot. can we improve the section of the repos that
i am folowing. i want to be able to set groups, tags and notes / another section is the calendar i want to be able to set
hollydays that repeat each year. maybe some formatting as well to accent the current day and weekends and hollydays /
another cool feature on the calendar will be to be able to drag some events on another date ==> if those are items on
other tabs they should change that date / also make a brainstorm.md --> possible new tabs + possible Upgrades and
optimizations. make it extensive and prioritize it before the update so i can look at it whiwe you implement the changes"

### Result

- **`brainstorm.md`** (repo root), written first: one order of priority for new tabs, upgrades and optimizations (P1–P4,
  sizes, top picks), with the ideas from the two older lists placed in it by name. Its 1.5.19 section now says what was
  done.
- **GitHub → Following:** groups (colour, fold, order, rename — onto another group's name joins the two — delete with
  Undo), dragging a project onto a group or picking one in its menu or pane; tags (a dialog to tick the ones you use or
  type new ones, rename a tag everywhere, take it off every project with Undo); chips above the list for a group and/or
  a tag (Esc clears), "#tag" in the filter; a note on each project (its first line in the list, found by the filter).
  The list from 1.5.18 loads as it was.
- **Calendar holidays:** a manager (side panel → Holidays) with six countries' public holidays worked out offline
  (Bulgaria 15, Germany 9, the UK 8, the US 11, France 11, Italy 12; Western and Orthodox Easter; days off moved off a
  weekend where the country does that) and your own: a date every year, a weekday of a month, days around Easter, or
  once; a day off or only a name; 1–14 days; colour; on/off; private. Save has an Undo. They show on the month, the
  week, the agenda, Coming up, the little calendars (side panel and date pickers) and the Today page. Settings →
  General → Show holidays.
- **Today, weekends and holidays stand out** on every calendar view, in light and dark themes.
- **Dates dragged from other tabs:** 14 kinds of item from other tabs, besides events and tasks: bills and
  subscriptions, loan payment days, saving goals, projects, milestones, countdowns, the bucket list, files and accounts
  that expire, invoices, courses, health visits, skill steps and stock events. Each move has an Undo (events and tasks
  too, now). Done items and holidays don't move.

### Built

- `Models/Holidays.cs` (`CalendarHoliday`, table `Holidays`, the name encrypted), `Services/HolidayCalendar.cs` (the
  dates: both Easters, the nth weekday, moved days off, the six countries), `Services/HolidayService.cs` (loaded after
  unlocking, cleared on lock; save and an exact Undo), `ViewModels/Dialogs/HolidayDialogs.cs` + `Views/Dialogs/HolidayDialogs.xaml`.
- `Services/CalendarMoves.cs`: one place that changes a date in its own tab. It writes only that column and lets a page
  that holds the old copy go first. `CalendarFeed` tags each movable item (`DatedItem.Move`).
- `GitHubService.Following.cs` (groups, tags and notes in the encrypted list, tidied when read),
  `GitHubFollowingViewModel`, `ViewModels/Dialogs/GitHubDialogs.cs` + `Views/Dialogs/GitHubDialogs.xaml` (the tags dialog).
- Theme brushes `WeekendBrush` (see-through, so the week's hour lines show) and `WeekendTextBrush`.

### Found and fixed while testing

| Problem | Cause → fix |
|---|---|
| Undo after changing a holiday put back the deleted ones but not the changed one | The database reads without tracking, so changing a row read from it saved nothing → Undo writes with Update/Remove/Add. |
| Undo of a holiday made private while private items are hidden would have added a second copy | Undo looked only at the holidays shown → it now puts back exactly the rows the save touched, and removes the ones it added, shown or not. |
| A save compared with the holidays loaded at that moment, not those the manager opened with | If private items were shown while the manager was open, Save would have deleted the private ones → it compares with the list the manager started from. |
| Deleting one holiday said "9 changed, 1 deleted" | The ones below it moved up a place → only real changes are counted. |
| A holiday marked private another way stayed on the calendar | The holidays reloaded only when privacy was switched → also when one is marked. |
| The editor's date row and Easter row were cut off on the right | Fixed widths added up past the panel → they share its width, or stack. |
| Saving a holiday as private made it vanish without a word | The toast says so now ("— the private one is hidden now"). |
| The agenda wrote next year's days as "01/01/2027" (older than 1.5.19; seen in the holiday screenshots) | Days in another year got a plain date → they're named like this year's ("Fri, 1 Jan"); the year is in the line below. |

### Checked

On the hidden desktop, throwaway data, made-up names; nothing went online and no link opened.

- **`--debug-v1519-test`**: 205 checks, all passed, no binding errors — the dates (both Easters 1900–2099, moved days
  off in Bulgaria, the UK and the US), the six countries, the manager (every rule, Save, Cancel, Undo, private), the
  calendar views, the little calendars, the Today page, all 14 kinds moved and put back (a yearly countdown too),
  dropping in each view, one drag with made-up mouse input (a saving goal's chip onto another day, and Undo), GitHub
  groups, tags and notes. Pictures in light and graphite.
- **Data from 1.5.18** (`--debug-v1519-before` / `-upgrade`): the `Holidays` table is the only change; the projects
  followed (with a note) come in as they were.
- **Every older suite** (29 runs on a frozen build, about 25 minutes): all passed except five single checks.
  - 1.4.5 "a loan instalment can't be dragged": it can now, on purpose (it moves the loan's payment day). The check
    follows the new behaviour and passes.
  - 1.5.15 "dragged in the middle of a long list" (light and forest): it failed the same way today on the **1.5.16**
    build, so it isn't from this version. Opening a list scrolls it to the top once it's laid out; at a busy moment
    that came ~0.55 s later, after the test's own scroll, and undid it. The test now lets the page finish opening
    first: passed 3 of 3.
  - 1.5.17 "Home comes back" (a 300 ms wait for a 4,800 px scroll) and 1.5.14 "saved as Z:… found on the drive":
    timing. Each passed 3 of 3 when run again on the same build.
- **The package**: `Satchel-1.5.19-win-x64.zip` (83,457,238 bytes), checksum file matches, Satchel.exe is 1.5.19.0,
  no data or key files inside; started from a freshly unpacked folder (with its own data folder), it ran without errors.

### Found, not changed (older than 1.5.19, harmless)

- **Music**: the scroll to the top when a list opens waits until the list is laid out. If you scroll within about half a
  second of opening a big list, it can jump back to the top once.
- **Software**: a background look for files that started just before an entry was saved can finish after it and show
  "No file yet" on that entry until the page refreshes (seen once in about 30 runs).

### Not checked

- Dragging with your own mouse (the tests drive the window with made-up input, never the real cursor).
- Your own data, and regional holidays (only nationwide ones are built in).

### Open items

1. **Post the release** (packaged, not posted): `release\Satchel-1.5.19-win-x64.zip` + `.sha256`, notes in
   `release\release-notes-1.5.19.md`, tag `v1.5.19`.
2. **The code**: committed on your computer (branch `satchel-1.5.19`, commit 3b81351 and this log); pushing it to
   GitHub is your call (asked before, not answered).
3. Try it: your country's holidays, a bill dragged to another day, groups and tags on the projects you follow.
4. Which ideas from `brainstorm.md` come next?

---

## 2026-11-25, evening — version 1.5.18 (the database stays open)

### Asked

After the explanation of the slow closing (see *Later the same day* below): "OK. go ahead and build it".

### Result

- **One connection, kept.** Satchel opens the database once and keeps it open while it's unlocked. It's closed when Satchel
  locks, when the computer goes to sleep and when you quit; on a disk that can be pulled out and in a network folder three
  seconds after its last use. The closing runs in the background. (Something asked for in just that moment waits until
  it's done — unlocking right after locking, while closing is slow.)
- **Every save is in `satchel.db` itself before it counts as done**, as before: the file beside it (`-wal`) is empty
  between two pieces of work, so a copy of the main file alone is whole.
- **After an error** (or when the file isn't there any more) the connection is thrown away and the next piece of work opens
  a new one. An unfinished transaction is undone.
- **Backups** use the open file, and the new file is closed with the database free again. One that fails leaves no half
  file behind (it used to, and it counted as one of the newest). Restoring and compacting close the database first, all the
  way.
- **The first start** makes a copy first (`…-before-upgrade.db`), unless there's a backup from the last hour; in-app updates
  make one anyway. Nothing in the database changes (its version number goes to 3, to know that the copy was made).
- **Settings → Data & backup** says how long the last closing took, and that something on the computer is slow if it took
  over 0.1 s.

Different from what was described before: the closing "after a minute without use" hardly ever happens on an ordinary disk,
because the reminders look into the database every half minute. It stays open until Satchel locks. (On a flash drive it's
the three seconds.)

| one database (made up) | 1.5.17 | 1.5.18 |
|---|---|---|
| opened from the start to the first page | 95–99 times | once |
| opened for the Dashboard / Today | 52 / 63 times | not at all |
| a small read, usually | 2.9–3.9 ms | 0.3–0.4 ms |
| a small save, usually | 7.3 ms | 3.1 ms |
| a small read, slow state (1.2 MB) | 87–91 ms | 0.2–0.3 ms |
| a small save, slow state (1.2 MB) | 186–187 ms | 2.3–2.8 ms |
| the Dashboard's 52 questions, usually (25 MB) | 451 ms, 283 ms again | 44 ms, 184 ms again |
| the Dashboard, slow state (1.3 MB) | 10.6 s | — |

The slow state was on by itself while the new suite ran the first two times (18:13–18:19), so everything was checked in both
states. A Python script was quick at that very moment, the test build wasn't: it isn't always all programs at once. What
starts it is still not known.

### Built

- `Data/DataStore.File.cs` (the store's other half): `Work`, `Open`, `IntoMainFile` (checkpoint after every change), `Drop`
  and `Close` in the background, the idle timer, `LetGoAsync`, `RunAloneAsync`, `Close(wait)`, `LastClosing`.
- `Core/DriveKind` — whether a folder's disk can go: Windows' kind of drive, and how the disk is connected (a USB disk
  calls itself fixed).
- `AppDbContext(SqliteConnection)` and `OpenToKeep`: EF's functions are put on the connection once. Doing it for every
  context is slower, and fails while a reader is still open ("unable to delete/modify user-function due to active
  statements").
- The first reading on a new connection has a busy time of its own: the provider would wait 150 ms when the last connection
  is just being closed.
- `DatabaseInitializer.Initialize(store)`, `BackupService` (`PutBackAsync`), `SessionService.LockAsync`, `App` (sleep, quit).

### Checked

On the hidden desktop, throwaway data, made-up names.

- **`--debug-v1518-test`**, light and forest: all passed, no binding errors. Opened once; every kind of save found in a copy
  of the main file alone; closed after a while, when locked, when asked; errors, unfinished transactions, a reader left
  half-way, the connection closed by a piece of work; a drive gone and back; backups (also three during sixty saves),
  putting one back, compacting; a closing that takes 1.5 s; Settings; speed.
- **Data from 1.5.17** (`--debug-v1518-before` / `-upgrade`): a copy is made, or not when there's a fresh backup; nothing
  in the database changes.
- **Ended in the middle of saving, 300 times** (the process killed at a random moment; the file kept open, and closed all
  the time): every save that had been reported as done was there (15,307 of them), the database was whole every time, and when
  nothing was left beside the main file the main file alone was whole too. Ended while a save was on its way into the main
  file, the two belong together until the next start — as in every version before.
- **The open file going bad** (its handle closed under SQLite, as when a drive is pulled out and put back): an error at
  once, nothing hangs, what was reported is what's there, the next action works.
- **Eight threads at once**, with errors on purpose, while the file is closed and opened all the time: 8,000 pieces of
  work, nothing lost, nothing left open.
- **The older suites**, on a frozen copy: 27 runs, all passed but one check of 1.5.15's in the dark theme (after unlocking,
  a picture within 0.9 seconds). The crash test was running beside it; by itself that part passed three times out of three,
  and then the whole suite once more. Privacy, modules, key bindings, the lock cycle and the dashboard have no verdict of
  their own; they log what they did before. Several suites took half the time they used to (1.5.12's 22 s instead of 68).
- **The package**: `release\Satchel-1.5.18-win-x64.zip` (83,198,087 bytes, sha256 dbd606b7…434ce), made from the commit; 8
  files, no data, no recovery key. It starts from a fresh folder (22 s, nothing in its log) and on made-up data from 1.5.17: a
  copy in Backups, version 3, whole, nothing left beside the database.

### Not checked

- A real flash drive pulled out, a computer going to sleep and waking up, the other computer.
- Your own database. The first start makes a copy of it.

### Open items

1. **The code**: committed on your computer (branch `satchel-1.5.18`); pushing it to GitHub wasn't answered. `main` and the
   code on GitHub are still 1.3.0.
2. Is it quicker on your computer? Settings → Data & backup shows how long closing the file took.
3. From 1.5.17: how the import of `Cheat sheets/Claude Code.md` went, and which tab is next.

---

## 2026-11-25 — version 1.5.17 (Cheat sheets: quick, importing, a Claude Code sheet to try it with)

### Asked

"next tab we gonna focus is cheat sheets. its a bit laggy / it need import option / lets test the import option with- make
a claude code commands cheetsheet so i can import it"

### Result

- **The lag is gone.** Measured before and after with the same steps on the same (debug) build, on made-up sheets:

  | | 1.5.16 | 1.5.17 |
  |---|---|---|
  | Satchel's own sheet (183 rows, now 188) | 1,304 ms, 11,386 elements | 38 ms, 626 elements |
  | a sheet of 384 rows | 2,871 ms, 21,896 elements | 54 ms, 626 elements |
  | the first opening after the start | 2,382 ms | 315 ms |
  | from one sheet to another (the middle value) | 252 ms | 11 ms |
  | coming back to the tab | 1,439 ms every time | 3 ms |
  | a letter of a search in every sheet | 1,374 ms (at most 10,545) | 13 ms (at most 35) |
  | a change while editing 384 rows | 2,452 ms | 25 ms |

- **Import** — a button at the top (Files… / Paste text…), dropping files on the page, the + menu and the search palette.
  Reads Satchel's own format, Markdown, plain text, CSV and Excel, JSON, saved web pages, Word and RTF. The words or the
  comment before one command say what it does, so READMEs, AI answers, tldr pages, `cheat` and navi files work. The
  dialog shows the sheet as it will look, with its name, description, colour and where it goes: a new sheet, an update
  of one there is, or rows added to the open one. Several files at once; what can't be read says why. A page with more
  talk than rows comes without the talk unless it's ticked. Undo for every import.
- **The same file again** updates the sheet it made (its name, icon, colour and place stay).
- **Save as a file** and **Name, icon and colour** in a sheet's menu.
- **`Cheat sheets/Claude Code.md`** — 231 rows in 23 sections: starting and resuming, flags, scripts, keys, every useful
  /command, permission modes and rules, background sessions, MCP, plugins, files, skills, hooks, VS Code. Written from
  the help of the Claude Code installed here (2.1.332) and the official documentation of that day.
- Along the way: search words are marked, Enter copies the first match, the arrow keys walk through the rows, a row's
  menu, a card's name opens its sheet (In every sheet), `code` and **bold** in the words, long commands get their words
  below them, F5 stays on the sheet.

### Why it was slow

A row was made of about sixty elements: keys, command, term and note all existed in every row, three of the four hidden;
the widths depended on each other (a shared column, half of the card's own width), so the layout ran several times. Every
row of a sheet existed, in sight or not, and everything was thrown away and made again for each letter of a search, each
change while editing and each visit to the tab. Once a sheet had been edited, the hidden half of the page was kept up to
date as well. Reading a sheet's text took about a millisecond: all of it was drawing.

### Built

- `Controls/CheatBoard` — draws the sheet itself: cards in columns, only the ones in sight as (reused) elements; a row's
  texts are laid out once with WPF's own text engine (`TextFormatter`) and kept as drawings; widths go in steps of four,
  so resizing the window doesn't lay everything out at every pixel; code in the words is a chip in one piece; the hidden
  board waits until it's seen. Hover, click, right click, keyboard, marks, gliding cards.
- `Models/CheatSheets.cs` — the reader: backticks, "·", "Ctrl+P/Ctrl+N", "⌘⇧P", "Ctrl-C", single letters beside keys,
  `code` and **bold** (`CheatInline`); a line read before is the same row again. New column `CheatSheet.Source`
  (encrypted): the file a sheet came from.
- `Services/Import/CheatSheetImport.cs` + `…Nodes`, `…Markdown` (Markdig), `…Html` (own forgiving reader), `…Data` (CSV,
  Excel, plain text, JSON, commands under comments): everything becomes headings, tables, items, code and text first,
  then rows.
- `ViewModels/CheatSheetsViewModel.Import.cs`, `ViewModels/Dialogs/CheatDialogs.cs`, `Views/Dialogs/CheatDialogs.xaml`;
  the page's view is kept while you're on other tabs (`IKeepAlivePage`).
- `SecureClipboard.Catcher` (debug builds): tests see what would be copied; the clipboard isn't touched.

### Found and fixed

- A lone backtick hid the separator: "Ctrl+` or Ctrl+\ | …" in Satchel's own sheet and "Ctrl+` | Terminal" in VS Code's
  were drawn as one block of code (since 1.4.4).
- "Find in files", "Go to a line" and the like were drawn as commands (their first word is a command's name).
- The rest of a long sheet wasn't in Ctrl+K's search (only its first 2,000 letters were).

### Checked

On the hidden desktop, throwaway data, made-up names; the clipboard, the real mouse and the browser weren't touched.

- **`--debug-v1517-test`** (light and forest, the final build): all 243 passed, no binding errors — lines, 38 kinds of
  files, the import dialog, updating, adding, undo, pasting, dropping, the drawn sheet with a simulated mouse and the
  keyboard, search, editing, files out and in again, the Claude Code sheet (one page as a PDF), privacy, themes, window
  sizes, speed.
- **From 1.5.16** (`--debug-v1517-before` / `-upgrade`): one new column, nothing else; the sheets are as they were.
- **Real documents**: 29 pages of the Claude Code documentation (up to 1,644 rows). They showed two things made-up files
  hadn't: tables ruled with a single dash were read as rows, and the address of a linked cell became part of the command.
  Both are fixed.
- **The older suites** (27 runs on a frozen copy, each under its own program name): all passed but one check in `v151`,
  the dashboard's net worth. It compares the widget with the books while a made-up game's result is still being posted,
  and another test ran beside it. By itself on the same copy: 3 of 3. The copy was made before the last changes to the
  importers, the import dialog and the drawing of very tall cards; those are covered by the 1.5.17 suite above.
- **The package**: 8 files, no data, no recovery key; the checksum is right; the program starts from a fresh folder on the
  hidden desktop (still running after 22 s, nothing in its log, version 1.5.17).
- **Screenshots looked at**: the tab, every state of the import dialog, searching, editing — light, graphite and forest.

### Not checked

- The real mouse and the real clipboard (Ctrl+V into the paste box), files dropped from Explorer, the Open and Save
  dialogs.
- How it feels on your computer and with your own sheets.

### Open items

1. **Keep the database open while it's in use?** Asked again and explained (see *Later the same day*); not answered yet.
2. Ideas: *After 1.5.17* in `Possible feature addition.md` (from a link, rows in Ctrl+K, a sheet in its own window…).
3. **Posted by you** on 2026-11-25 at 14:29 UTC (the packaged zip, 83,174,873 bytes) and in use since 16:32 local time.
   `Cheat sheets/` is a new folder in the repository; it isn't in the zip.
4. Seen, not changed (it's old, and the same everywhere): typed text starts further to the right than the grey hint it
   replaces — by the width of the box's own margin, so most of all in search boxes. It's in the list of ideas
   (*Text boxes: the typed text's place*).

### Later the same day: the slow closing, and the code committed

Asked: "elaborate more on: Still open from last time: should Satchel keep its database open…", then "a couple of times you
mention that there are no commits. i am posting the releases and all are up to date if you need to comit the changes in
the code feel free to do so. i am noticing a bit of slow down. i am currently using 1.5.17 so everything is working fine
for now".

What I had written on 2026-11-24 was partly wrong. Measured again, from inside throwaway Satchels and from plain Python,
on made-up files:

- It's the **closing** of a file that was opened for writing, not the opening (0.4 ms), and it grows with the file:

  | size of the file | closing, slow state | closing, otherwise |
  |---|---|---|
  | 1 MB | 80 ms | 0.02 ms |
  | 3 MB | 240 ms | 0.02 ms |
  | 10 MB | 740 ms | 0.02 ms |
  | 25 MB | 1,840 ms | 0.02 ms |
  | 60 MB | 4,400 ms | — |

- It isn't about one program: fresh copies of Satchel under new names and Python were all slow at the same time, on both
  drives, with any content and any extension. Opening a file only to read it, and using it while it's kept open, stay fast.
- It comes and goes: slow in every run from 16:34 to 16:54, fast in every one from 17:02 on. What starts it isn't known
  (1.5.17 had been installed at 16:32; one case proves nothing). Whether the Satchel you use is slowed as well couldn't
  be seen from here without touching it.
- While a file is being closed, the next opening waits for it (1.6 s).
- How often Satchel opens and closes the database, counted on made-up data: 95–99 times from the start to the first page,
  Dashboard 52–54, Today 63–69, Calendar 25, Links 23, Board 22, Insights 16–22, Money 14, Videos 11, Vault 10, most
  others 1–5, F5 16. The Dashboard with a database of 1.3 MB: 10.6 s in the slow state, 0.4 s otherwise.

**Committed** (locally, on the branch `satchel-1.5.17`; nothing pushed): everything from 1.3.1 to 1.5.17. `.gitignore`
kept out `src/Satchel/Data` (four source files) because of its name, so the code on GitHub — still 1.3.0 — can't be
built; that's fixed here.

---

## 2026-11-24, later — version 1.5.16 (Music: pictures off, the songs before, a slim bar and a pocket player)

### Asked

"ok overall its preaty good. i need option to hide the images. there is 1 annoying thing when a song ends and the next one
starts on the detached player the previous songs ar not dysplayed on the list. i need a toggle to see the previous as
well. also an ultra minimalist switch on the detatched -> only the main buttons and volume. basically the same look as in
the satchel player at the top lane but detatched. maybe a ipod format as well"

### Result

- **Pictures off**, in two places: the picture button beside rows and tiles (the Music page: rows of 46 px instead of 56,
  tiles as small cards with words, the card without its picture — the video still shows there when it's asked for), and
  *Pictures* in the player's settings (top bar, panel, own window, dashboard, board). Both are in Settings too.
- **The songs before** stay in the player's list (its window and the top bar's panel): the whole queue, earlier songs
  dimmed, the one playing marked; it follows the song unless the mouse is over it. The clock (or H) switches it; on by
  default. Only the lines in sight exist (3,000 songs: 15 lines).
- **Three looks** of the detached player, each a window of its own with its own place; changing puts the new one where
  the old one was (the corner nearest the screen's stays):
  - *Player* — as in 1.5.15;
  - *Slim bar* — the very control the top bar uses (`MusicStrip`): song, previous / play / next, volume. Song name off:
    only the buttons and the volume, with a grip. Dragged by anywhere, over the taskbar too; a double click = Player;
  - *Pocket player* — a screen and a click wheel: turned = volume while the song shows, else through the menus (faster the
    longer it's turned, with the letter it's at); MENU, middle, sides (held: ±5 s), bottom. Menus: Now playing, Queue,
    Playlists, All songs, Artists, Tags, Shuffle all, Settings (shuffle, repeat, speed, sleep, pictures, on top, colour,
    size, look). Nine colours, three sizes. Lines can be clicked, the mouse wheel and the keys work.
- V changes the look; the panel's "Own window" offers all three; Settings and the palette have them.
- Locked: nothing of the song in any of them, no menus; the buttons and the volume work.

### Built

- `AppSettings`: `MusicPictures`, `MusicPlayerPictures`, `MusicShowPlayed`, `MusicLook`, `MusicBarSong`,
  `MusicPocketColor`, `MusicPocketSize`, `MusicBarWindow`, `MusicPocketWindow`. No new columns.
- `MusicService.PlayerList` / `ListTitle` / `ListText` / `ShowPlayed` / `ShowPictures`; `MusicTrack.IsPast`.
- New: `Controls/MusicStrip`, `Controls/ClickWheel`, `ViewModels/MusicPocketViewModel` (pages, colours),
  `Views/MusicFloatingWindow` (base), `MusicBarWindow`, `MusicPocketWindow`, `MusicKeys`.
- `MusicWindowService`: looks, `DetachAs`, `NextLook`, `OpensOver`; `WindowFit.PlaceOver`.
- `TilePanel`: as tall as its rows in a short list; `ScrollNear`. `MusicUpNext` rewritten on it.

### Found while testing: the virus protection can make the database slow

*(Corrected on 2026-11-25: it's the closing, not the opening; it grows with the file; and it isn't about one program. See
that day's entry.)* After a run with much writing the computer's virus protection starts "watching" a program (by its path
and content): from then on **every opening of the database file for writing takes about 230 ms** (a 3 MB file) instead of
0.4 ms — measured with the new `--debug-io-probe` in both states. Opening it read-only (0.15 ms) and using it while it's
kept open (0.07 ms to read, 2 ms to write) stay fast. Satchel opens the file for every call, so in that state everything
that reads or writes is slow: 300 songs moved in 38 s instead of 0.35 s, F5 in 8–18 s instead of 0.3 s. The same program
in another folder, or under another name, is fast. It's the cause of the "sometimes 7 s" F5 of earlier sessions, and the
same could happen to the Satchel you use. Not changed here: it's in the backlog (*The database kept open for a moment*).

### Checked

On the hidden desktop, throwaway data, made-up names, nothing heard.

- **`--debug-v1516-test`**, light and forest: all passed, no binding errors.
- **`--debug-v1515-test`**, light and forest: all passed.
- **Regression** on a frozen copy, each suite under a program name of its own (so the virus protection couldn't slow it):
  v1411, v149, v150, v1514, v1512, v1511, v1510, v151, v152, v154, v155, Money, v14, v143, v144, v145, the File vault and
  the layout all passed, with no binding errors where they're recorded; privacy, modules, key bindings, the lock cycle
  and the dashboard log what they did before (183 shortcuts listed, 180 before).
- **After the last fixes**: the whole 1.5.16 suite (light and forest) and the 1.5.15 suite again, and
  `--debug-v1515-online` (real playback, muted at the browser): all passed. One run of the 1.5.15 suite had nine failures
  because its program path was being watched (236 ms per opening, measured right after); under a fresh name it passed.
- **Screenshots looked at**: all of it in light and forest, the nine colours, locked.

### Not checked

- The real mouse dragging the small windows (Windows' own window moving; the simulated mouse can't).
- Your monitors, and how the click wheel feels by hand.

### Wrap-up

The user's words: "ok that is cool and slick. autstanding job! i did not expect you to build a functional i pod menu but
its cool." 1.5.16 is on GitHub (posted 2026-11-24 15:12 UTC, the packaged zip) and in use.

### Open items

1. **Keep the database open for a moment?** Asked, not answered yet (see *Found while testing*): a small version of its
   own, with a backup first. `--debug-io-probe` measures it before and after.
2. **By hand**: dragging the slim bar and the pocket player, and how turning the wheel feels.
3. From 1.5.15: is a full move out of every playlist (from All tracks) what's wanted? Text boxes: typed text starts about
   10 px further in than the hint.
4. Nothing is committed (as before: everything since 1.3.0).

---

## 2026-11-24 — version 1.5.15 (Music: tiles, names, tags, All tracks, moving songs, the player in its own window; asking before deleting)

### Asked

"ok its turn for the music tab to be fixed and updated (i finally tested it)

i want a tiled view as well
option to rename them
option to add tags and filter by tags
a collective list where i can see all tracks on all playlists + filters
option to move songs across lists - full move or Copy

& (a screenshot of the top bar's music player) _> option the detach this + expandable settings (volume must be seen)"

Then, while it was being built: "by detatchable i mean simular to the floating video player but focused for audio
player", and "i also want an option for both videos and music to turn on or off the confirmation window on delete.
wometimes when i want to clean the area a bit that window is on the way and annoying me".

### Result

- **All tracks**: every song of every playlist, each once, with the playlists it's in. Search (your names, YouTube's
  names, artists, tags, playlist names), filters (playlist, artist, length, plays, newly added / renamed / in several
  playlists / can't be played here / private), sorts, and groups by playlist, artist, tag or length that fold.
- **Rows or tiles** (S, M, L) in every list. Only what's in sight exists, so 3,000 songs open in about half a second.
- **Names**: your own title and artist for a song (menu, F2, the pencil on the playing song), with Tidy up for YouTube's
  clutter and a way back to YouTube's name. **Tags**: per song or for several at once, dropped on a tag in the side
  panel, renamed, removed, played; chips above the list filter by any or all of them.
- **Move and copy**: drag onto a playlist (Ctrl = copy), or Move to / Copy to for one song or for the selected ones
  (Ctrl+click, Shift+click, ticks, Ctrl+A). Every move, copy and removal has Undo. From All tracks a full move takes the
  song out of every playlist it's in — or, with one playlist chosen in the filter or the group, out of that one.
- **The player**: the top bar's pill has the volume. ⌄ opens its panel (speed, sleep timer, what's next). Own window
  takes it out into a small window on top of everything (cover, seek bar, buttons, volume; what's next and the settings
  fold out; its place and what's folded out are kept). Double-click its title, or close it, and it's back in the top
  bar. The lock screen's controls have the volume too. While locked the window shows no names, covers or queue.
- **Ask before deleting**: a switch under the side panel in Music and in Videos (also in Settings → Sidebar & online),
  and "Don't ask again" in the question itself. Off: everything is deleted at once, with Undo for a few seconds.
- The volume is never hidden: in narrow windows its bar gets shorter and other buttons step aside.

### Built

- `Models/Music.cs`: `MusicPlaylist.LeftOut` (ids a refresh leaves out); `MusicTrack.CustomTitle`, `CustomArtist`,
  `Tags` (all encrypted; four new columns, added on the next start), `DisplayTitle` / `DisplayArtist`.
- `Services/MusicService.cs` rewritten (the queue holds copies of its own, list order beside the shuffled one, volume /
  mute / speed / sleep timer, only the columns that changed are saved); new `MusicService.Library.cs` (names and tags,
  move / copy / remove / delete with `MusicChange` for Undo, what a refresh leaves out), `MusicCovers.cs` (pictures read
  as they come into sight, 40 MB in memory, dropped on lock), `MusicWindowService.cs`.
- New controls: `TilePanel` (rows or tiles, only what's in sight), `MusicCover`, `SeekBar`, `VolumeBar`, `MusicNow`,
  `MusicOptions`, `MusicUpNext`; new `Views/MusicPlayerWindow`, `Core/MusicNames.cs` (Tidy up), dialogs in
  `ViewModels/Dialogs/MusicDialogs.cs`.
- The page: `MusicViewModel.cs` + `.Songs.cs` + `.Playlists.cs`, `MusicView.xaml` rewritten.
- `YouTubePlayer`: keeps the volume it was asked for (set again as a video starts) and says when it's changed in
  YouTube's own controls. `DnD`: lists that only make what's in sight can be reordered; a drag shows how many.
- Videos: `MayDeleteAsync` for every deletion, Undo for a channel, group, playlist, tab and downloaded file;
  `VideoDownloadService.SetAsideAsync` / `PutBack` / `PurgeAside` (the file waits ten seconds as
  `satchel-deleted-….tmp` in the same folder; left-overs of a crash are cleaned up).
- Messages go when Satchel locks (`MainWindowViewModel.OnLocked`); a song's private flag goes on all its copies
  (`PrivacyService.SetAsync`).

### Good to know

- A song is its YouTube id: names, tags and private go on every copy you can see. The ids are encrypted with a new
  nonce each time, so copies are matched after reading, never in SQL.
- WPF: a recycled container isn't "newly realized" — `GenerateNext(out isNew)` says false, and the panel must put it
  back among its children itself. Missing that made long lists go blank once scrolled far (found by the 3,000-song test).
- A combo box whose choices are replaced while it has a two-way `SelectedValue` ends up blank: `Refill` in the view
  model chooses nothing for a moment.
- Detaching only opens a second set of controls: the player itself is the hidden one in the main window, so nothing is
  interrupted, and it goes on with the main window minimized.

### Fixed on the way

Music: the first song played at full volume whatever the volume said; lengths were an hour too long past half past
("2 h 45 min" for 1 h 45); a song added by its link never got a length; shuffle off lost the order and the songs to play
next; a shuffled queue could repeat the song just heard; repeat one got stuck on a song that can't be played; the same
song twice in the queue; saves from the player writing over newer changes; Refresh from YouTube bringing back songs you
had moved or removed; a hidden private song's name in the top bar; the video covering the Add music box; queue and
playlist both highlighted. Videos: unfollowing removed the channel's downloaded and playlist videos.

### Checked

All on a hidden desktop (never your mouse, keyboard or clipboard), with throwaway data and made-up names, sound off.

- **`--debug-v1515-test`**, light and dark (forest), no binding errors: names and Tidy up, the queue, moves / copies /
  removals with Undo, every filter, sort and group, tiles, the dialogs, selecting, dragging and menus with a simulated
  mouse, the pill / panel / window, asking before deleting in both tabs (files set aside and put back), private songs,
  the lock, 3,000 songs (opening, searching, scrolling both ways, dragging far down the list).
- **`--debug-v1515-online`** (real YouTube, muted at the browser): the first song at the volume asked for (23), the
  bars following YouTube's own controls, speed, detaching without a gap, the next song with Satchel minimized, plays and
  lengths counted, pictures fetched, a public playlist brought in (48 songs) and refreshed without the song moved away.
- **`--debug-v1515-upgrade`**: only the four new columns are added; songs, names, order and pictures as 1.5.14 left them.
- **Regression** on frozen copies: 1.4 to 1.4.11 (v14, v143–v149, v1410, v1411), 1.5.0 to 1.5.9 (v150–v159, v159
  with the stand-in GitHub), Software (v1510, v1511, v1512, v1514), profiles (1.5.13, with a real restart), Money, Gamble,
  the File vault and the layout all passed, with no binding errors where they're recorded. Privacy, modules, key bindings
  and the lock cycle log what they logged for 1.5.14, apart from dates; the dashboard's shortcut search lists 180
  shortcuts (166 before). v150 and v152 first failed on the slow copy described under *Seen, not changed*, and passed on
  a fresh one. The profiles check needs the folder's full name (it failed once when started through `RSTEFA~1`).
- **A slip**: the old `--debug-drag-test` was on the regression list. It uses the real mouse (`SetCursorPos`), which
  Windows ignores from a hidden desktop — it moved nothing there, on 1.5.14 either. It now does nothing unless
  `--debug-real-mouse` is given, and the old `--debug-music` test mutes the player first.
- **Screenshots looked at**: light, forest, 2,900 px wide, 960×640 and 760 px wide.
- **The package**: 8 files, no `Data` folder, no `Satchel.profiles.json`, no `.pdb`; the packaged program starts (on a
  hidden desktop, with a throwaway data folder). Only Debug test code changed after it was built.

### Not checked

- Your own library and playlists, and how the window behaves on your monitors (its place is kept on screen by the same
  code as the videos' mini player).
- Sound itself: everything ran muted (the volume was read back from the player).

### Seen, not changed

- Everywhere in Satchel, typed text starts about 10 px further in than the grey hint it replaces (it did before).
- One frozen test copy ran every database call 10× slower than the same files in another folder, or under another
  program name (found while looking for a false alarm: v150 and v152 failed there). Probably Windows' real-time
  protection; it explains the "sometimes 7 s" F5 seen in earlier sessions.

### Open items

1. **Post 1.5.15** (done: on GitHub since 2026-11-24 13:38 UTC): `release\Satchel-1.5.15-win-x64.zip` (82,544,628 bytes, sha256
   `097df3ea93b81e755e7b9f78788edad8dc79993b6d2104d8286135e48a5e4ff6`), its `.sha256`, and
   `release\release-notes-1.5.15.md` as the text. 1.5.14 is on GitHub already (posted 2026-11-19 13:44 UTC).
2. Try the player window while working in another app, and say whether its size, buttons and keys fit.
3. Nothing is committed (as before).

---

## 2026-11-19, evening — version 1.5.14 (Software: notes on hover, requirements, updates, drive places)

### Asked

"in software tab if an item has Note i want to see it on hoover over the item. Scripts need a field to link to libraries
as a requierment list. maybe even a call the list with buttons to installs those libraries. a new field for the spaces:
for example my Dynamic Storage is a flash drive. so i need to mark it as USB or Dyn check. what does will allow us is an
additional option to switch the Drive of the paths to the scripts so i can use those scripts on various machines. a new
field for the libraries for updating"

### How it was built

Another Claude session (started in another folder) got the same request and built most of it. It was stopped while
undoing its own changes, which left the code half 1.5.13 and half 1.5.14, and it no longer built. Then: "i stopped the
other session. please review and finish the requested features". This session:

- put back that session's 1.5.14 versions of the five files it had undone, from Claude Code's own backups of them;
- reviewed the whole change against the 1.5.13 files from the same backups;
- fixed what's under *Fixed in review*, tested and packaged it.

### Result

- **Notes on hover**: a row's tooltip is the entry's notes (no notes → no tooltip). A tile's tooltip is what it's for,
  then its notes; the Scripts widget's tiles end their tooltip with the notes too. Long notes are cut at 700
  characters.
- **Requirements**: scripts already had "Needs" (1.5.10). For a script it's now labelled "Needs (its requirements)" and
  has:
  - **From requirements.txt…** (pip format: versions, extras, markers, comments, `-r`/`-e` and links are skipped; names
    match the way pip matches them). Each package links to the library you have for it, or a new pip library is made.
    Then they're checked here.
  - An Install button on each chip that isn't installed here.
  - **Install what's missing (n)**, **Update them** and **Check them**.
- **Updates**: a new `UpdateCommand` field. Package managers have a usual update command (pip `--upgrade`, npm, dotnet
  tool, PowerShell module, winget, choco, cargo `--force`, gem, go). Programs with a winget id use `winget upgrade`.
  There's an **Update** button beside Install, and Duplicate copies the field.
- **Drive places** ("Dynamic flash"): right-click a place → **A USB / removable drive…** picks it from the drives
  plugged in (USB first, not Windows' drive). The place keeps the drive's volume serial and label, and is found by the
  serial first, then the label.
  - **Its drive letter on this computer…** sets a letter per computer (`DriveLetters` "PC=F:"), or goes back to finding
    it by itself.
  - A script's file is moved onto the drive's current letter (`SoftwareService.FileAt`): at the drive place always; at a
    computer place, when the saved file isn't there and the drive (with the file on it) is plugged in.
  - A script only for a drive that's plugged in runs from it on any computer ("Ready on Dynamic flash (G:)"), and its
    run is kept under the drive place. The same applies on the Scripts widget.
  - Unplugged: "Not plugged in" in the side panel. Its scripts say "Dynamic flash isn't plugged in" in the list and
    on the widget (with All too), and aren't counted as missing. Running one says the drive isn't plugged in.
  - A computer can't be at a drive place: it isn't offered in "Which place is this computer", and "This computer is
    here" is hidden. Marking a place as a drive clears its computers (if this computer was there, the toast says to
    pick its place again). Must have shows a tick for the places of computers only.

### Built

- `Models/Software.cs`: `SoftwareItem.UpdateCommand`, `NeedsInstall`, `HasNotes`/`NotesTip`/`TileTip`;
  `SoftwarePlace.IsDrive`, `DriveLabel`, `DriveSerial`, `DriveLetters`, `DriveText`, `SideText`, `LetterOn`/`SetLetterOn`;
  `SoftwareFlavors.Manager.Update`.
- New `Services/SoftwareDrives.cs`: the drives plugged in (removable and fixed only, cached 3 s, serial from
  `GetVolumeInformationW`), `FindIn`, `OnDrive`, `Describe`, and `TestDrives` for tests.
- `SoftwareService`: `FileAt`, `DriveOf` / `PluggedDriveFor`, `UpdateCommandOf`, `ReadRequirements`, `SamePackage`.
- `ScriptRunner` (it reads the places, plus the "isn't plugged in" message); the Software page (`Refresh`,
  `RefreshHereAsync`, check, run, pick file; `MakeDrive`, `SetDriveLetter`, `ComputerPlaces`; `UpdateItem`,
  `InstallNeeds`, `UpdateNeeds`, `CheckNeeds`, `ImportRequirements`/`LinkRequirementsAsync`); the Scripts widget
  (`RunPlace`); `SoftwareView.xaml`.
- The new columns are added by `SchemaUpgrader` on the next start; no new tables.

### Fixed in review

- **The Update command wasn't saved.** `UpdateCommand` wasn't in the page's list of fields that save (`Saved`). A
  command typed in the box was kept only when something else on the same entry changed too, and the panel's Update
  button didn't follow it at once. The 1.5.14 test hadn't caught it: it only checked that a cleared box read back
  empty. The upgrade check found it; the test now reads back a command that was typed.
- **No file look-ups on the UI thread again.** With a drive place, `FileAt` looks for the saved file before trying the
  drive, and the list did that for every entry on the UI thread (a network path could hold the window up). The page now
  works out each file, and whether it's there, off the UI thread with the drives (`HereFile`). It looks again only for
  an entry whose file, places or kind changed.
- **The drives are looked at out of the way.** `SoftwareDrives.Connected` asked on the UI thread with a list over 3 s
  old gives that list back and looks again in the background (a disk waking up can take seconds). Run, and the widget's
  file check, look first, off the UI thread, so a drive plugged in a moment ago counts.
- **"Dynamic flash isn't plugged in"** instead of "Not for Home" in the list, and instead of "Not found at Home" on the
  widget under All (`SoftwareService.DriveOf`: the drive a script belongs to, plugged in or not). Run from the page
  says it isn't plugged in, rather than looking for the file at Home.
- **Must have** didn't hide the drive: a drive place got an empty column there. It now shows places of computers only.
- **Install what's missing (n)** didn't change when something the open script needs was ticked as installed or not;
  now it does.
- **requirements.txt**: `name @ https://…` and `…#egg=name` links give the package's name. Local folders, wheels and
  archives (`./pkg`, `C:\wheels\x.whl`, `x.tar.gz`) are left out (`C:\…` became a library called "C"). A comment
  after a tab counts as a comment.
- **Update** said "X is installed" when the window closed; it now says the update ran.
- The USB icon is one of the places' icons. A place's tooltip says right-click has the drive option.
- The widget's caption with a drive shown says where it is ("Dynamic flash is G: on this computer" / "isn't plugged
  in") instead of "this computer is at Home"; its chip's tooltip says its scripts run from the drive.
- Tests: the stand-in drives count as plugged in wherever they really are (Debug builds only), so the drive test runs
  from a folder on Windows' drive too. New checks were added for each fix above, plus `--debug-v1514-upgrade` (data made
  by 1.5.13).

### Checked

All on a hidden desktop (never your mouse or keyboard), with throwaway data folders and made-up names, on frozen
copies of the Debug build.

- **Build:** Debug and Release (`release.ps1`), no errors or warnings.
- **`--debug-v1514-test`** (62 checks), light and dark: all passed, no binding errors. It covers:
  - the rules: requirements files, pip names, update commands, drive letters, serial before name, a letter per computer;
  - the tooltips on the real rows and tiles, and on the widget's tiles;
  - Update, with your own command saved and read back;
  - requirements.txt: linking, Install beside what's missing, the buttons counting at once;
  - the drive place: picked, found under a letter that isn't there any more, run from it, renamed, unplugged ("isn't
    plugged in", Run refused), a letter of your own and back, Must have without it;
  - the Scripts widget: All and the drive, plugged in and not, and the caption.
- **`--debug-v1514-upgrade`:** data made by 1.5.13 (its own 1.5.12 test) opened by 1.5.14.
  - Only the five new columns were added.
  - All 11 entries and 3 places are as they were, and scripts are found as before.
  - An update command and a drive place are saved.
- **Regression, in three rounds:**
  - **The final build:** 1.5.14, 1.5.12 (light and dark) and 1.5.11 all passed.
  - **The build just before it** (with the save fix):
    - The upgrade check, 1.5.14 (light and dark) and 1.5.10 passed.
    - 1.5.12 failed one check: it looked at the place chips before the page had rebuilt them. Since then, the page
      reads the drives only when a place is a drive, and the test waits for the chips.
  - **The first fixed build:**
    - 1.5.14 (dark), 1.5.12, 1.5.11, 1.5.10, 1.5.1, 1.5.2, Money and 1.4 all passed.
    - Profiles (1.5.13) behaved as before: a real restart onto a new profile, a missing folder, a broken list.
    - The dashboard, privacy, modules, keys and lock-cycle logs match 1.5.13's, apart from the dashboard's frame rates.
- **Screenshots looked at:**
  - the Needs section with its Install buttons;
  - Update beside Install, with the Update command box;
  - the drive place ("Dynamic flash · C:", "Ready on Dynamic flash (C:)");
  - the widget's place switch.
- **The zip** has no `Data` folder, no `Satchel.profiles.json` and no `.pdb`.

### Not checked

- A real USB flash drive. The tests use stand-in drives (`SoftwareDrives.TestDrives`). Real serials and labels were
  only read from this PC's own drives (`GetVolumeInformationW`).
- Real installs and updates. The test caught the commands instead of opening windows.
- The file pickers (From requirements.txt…, Browse) and how the tooltips look. Hovering can't be screenshotted on the
  hidden desktop, so only the bindings were checked.

### Open items

1. **Mark Dynamic flash as a drive**: plug it in, then Software → Places → right-click Dynamic flash → *A USB / removable
   drive…*. If a computer was at Dynamic flash, pick that computer's place again at the top of the side panel.
2. **Post 1.5.14**: `release\Satchel-1.5.14-win-x64.zip` (82,197,055 bytes, sha256
   `27530dc64a0ce7a4af2f1d99d654fa710d231ae289f0a657f59cf97baced9b23`), its `.sha256`, and
   `release\release-notes-1.5.14.md` as the text. 1.5.12 and 1.5.13 are on GitHub already (posted 2026-11-19 ~10:56
   UTC).
3. Nothing is committed (as before).

---

## 2026-11-19 — versions 1.5.12 (Software: places and categories) and 1.5.13 (data folders as profiles)

### Asked

"ok we need a bit more polish on the software tab (btw i love this tab) i added a new section so currently i have
home;work;Dynamic flash i started adding scripts an i need to see which script to where is from. they are assosiated
with paths so it actually useful to also have a check see only selected section. As for the categories i want to be
able to create new ones and remove categories. for the software widget on the dashboard - add a switch for toggling
home;work;Dynamic flash so when i am at home i can see my home scripts". Then, while I was building it: "i have anothe
idea but its kind of a huge one. on the sign window can we add a ger icon that can allow ass to point to another data
folder? essentially that create a like profile structure. we need error handling if that folder does not exist ==>
revert to the default. also the ger should have an option revert to default". I did the Software polish first (1.5.12,
packaged on its own) and the data folders as 1.5.13, so a start-up change can't hold the Software work back.

### Result

**Version 1.5.12 (Software):**
- **Which place each entry is for**: a small tag per place in its colour on rows and tiles (none = every place; hidden
  in Must have, which shows every place's tick). The panel's new "For" row: a chip per place, click to add or take it
  away ("Only Home", "Home and Work", "Every place"); the last one can't be switched off (it would mean every place
  again) — a toast says so.
- **One place's entries only**: chips above the list — Every place, Home, Work, Dynamic flash — each with how many the
  current view has for it; kept for next time; "5 entries for Work" in the caption; a new entry made while a place is
  shown is for that place; opening an entry the view hides (a link, the dashboard) shows every place again.
  More → "In groups by place" (Home, Work…, then combinations, then Every place).
- **Scripts for another place**: "Not for Work" instead of "Not found at Work" — not counted in Missing here.
- **Categories of your own** (`SoftwareCategory`, its own table): + beside Categories (name, icon, colour; a name you
  have is refused), right-click → Name, icon and colour… (its entries take a new name) / Delete category (asks when it
  has entries; they stay without one; Undo puts it back). Empty ones show in the side panel; groups in the list show
  the category's icon in its colour; the category box offers yours only — the 11 built-in suggestions are gone. The
  names in use become categories the first time (usual ones get their own icon: Development → code, Utilities →
  tools…); a name typed on an entry makes one, written another way ("  utilities") takes yours. The category open last
  time opens again (1.5.11 kept it by name — that's found too).
- **Scripts widget switch**: All · Home · Work · Dynamic flash chips (they wrap in a narrow widget). It shows the place
  this computer is at until you pick another; the pick is kept per computer (`DashboardScriptsPlace`
  "PC=3;OTHERPC=all"; picking its own place again keeps nothing). Another place's scripts run with that place's file and
  are kept as run there; "Not on this computer" when that file isn't reachable; the caption says "… · this computer is
  at Home". Choose shows which places each script is for.

**Version 1.5.13 (data folders as profiles):**
- A **gear** on the sign-in card (while signing in or making a vault — not while a new recovery key is shown) opens
  **Data folder**: the folder open now; the usual one and every folder used before, each with its name and state
  ("Open now", "Has its data", "Empty — a new Satchel", "Not there now"), Open / rename / forget (files stay);
  **New profile…** (a name → `Profiles\<name>` beside the usual data folder, opened — you make its password),
  **Another folder…** (a folder with Satchel's data; Satchel's own folder → its Data; a folder with other things in it
  → asks, then "Satchel data" inside it), **Back to the default**. Opening one closes Satchel and starts it again on
  that folder (`--wait-for`, like the updater).
- **A folder that isn't there** (or can't be written to) at start: the usual folder opens, the list goes back to the
  default (the folder stays listed), and the sign-in window says why — once (locking again doesn't repeat it). A broken
  list file: the usual folder.
- The profile's name: under the tagline on the sign-in window, after the drive in the sidebar, and in Settings → Data
  & backup (which says where to switch). `--data` still wins (the dialog says switching is off then).

### Built

- 1.5.12: `Models/Software.cs` (`SoftwareCategory`, `SoftwarePlaceTag`, [NotMapped] `PlaceTags`/`PlacesText` on
  `SoftwareItem`); `AppDbContext` (DbSet + privacy filter); `SoftwareService.PlaceTagsOf`; new partial
  `SoftwareViewModel.Categories.cs` (categories, `SoftwarePlaceChip`, the place view, groups by place,
  `PlacesSummary`); `SoftwareViewModel` (InView/InPlaceView, group icons, script NotHere state, `AdoptCategory`, the view
  remembered before anything can change it); `SoftwarePlaceRow` (one place at least, `ChipTip`); `SoftwareView.xaml`
  (place chips, tags on rows and tiles, the panel's For row, category menu and +, group header icons, More menu);
  `ScriptsWidget` (`ScriptPlaceChip`, `PickedFor`/`WithPicked`/`ShownFor`, `ShownPlace`, runs with the tile's place);
  settings `SoftwarePlaceView`, `SoftwareGroupBy`, `DashboardScriptsPlace`.
- 1.5.13: `Core/DataFolders.cs` (the list `Satchel.profiles.json` next to the exe, {Satchel}/{Drive} paths, `Resolve` at
  start, `SwitchTo`/`Restart`, `Forget`, `Rename`, `TakeProblem`); `AppPaths.Initialize` (--data wins, else Resolve);
  `ViewModels/Dialogs/DataFolderDialog.cs` + its template in `MoreDialogs.xaml`; `LockViewModel`/`LockView.xaml` (gear,
  name pill, the notice); the sidebar's drive line; Settings' note.

### Checked

- `--debug-v1512-test` (new, 58 checks): the rules (tags, the widget's per-computer pick, category names and looks),
  categories (typed → made, written another way → yours, the box offers yours only, + with a refused duplicate, New in
  an open one, rename with its entry, delete with its entry → asked → Undo, groups' icons, made again from the names in
  use, a 1.5.11 view kept by name), places (tags, "Not for Home" not missing, counts per place, Work's only, New for
  Work, the panel's chips and one place at least, opening a hidden entry, groups by place, tags on tiles, the place view
  kept), the widget (this computer's place first, Work's with their files at Work and a run kept for Work, "Not on this
  computer", All, own place keeps nothing, a place with none, Choose shows places). ALL PASSED, light and dark, no
  binding errors (the first run found a widget binding that looked one list too high — fixed).
- `--debug-v1512-upgrade` on a copy of a 1.5.11 test data folder: only the new table added, the names in use became
  categories, entries unchanged, the widget shows this computer's place. ALL PASSED.
- Regression on a frozen 1.5.12 build: 1.5.10, 1.5.11 (light, dark), 1.5.1 widgets, 1.5.2 bills — ALL PASSED; the
  dashboard, privacy, modules and key-binding logs match 1.5.11's (only timings and today's dates differ).
- 1.5.13, for real on the hidden desktop, three starts without --data (`profiles1513.ps1`, light and dark; 24 checks in the first, then what each new start found): the rules
  ({Satchel} paths, missing/broken/usable folders, switching refused/kept, --data), the gear, the dialog (three rows,
  one not there doesn't open, forget, rename, another folder with other things → asked → "Satchel data", open one,
  back to the default), then New profile → "Work desk" → Satchel closed and opened again on it (Setup, its name under
  the tagline); a folder that's gone → the default with the notice, the list back to the default, not repeated on the
  next lock; a broken list → the default. All passed; no Satchel.profiles.json was written next to the test build.
- Regression on a frozen 1.5.13 build: 1.5.12 (dark), 1.5.11 (light, dark), 1.5.10, 1.5.1, 1.5.2 — ALL PASSED, no
  binding errors; the dashboard, privacy, modules and key-binding logs as before. After two small fixes (a place tag's
  tooltip, a new profile can't take a name already in the list — both checked): the 1.5.12 suite, the lock cycle (lock, a wrong password, unlock), Money and 1.4 — ALL PASSED; the profile test once more on the final code — passed.

### Not checked

- The real folder picker ("Another folder…" was fed a folder by the test) and a real flash drive's {Drive} path.
- Your own Software data: existing scripts count as "every place" until their For row says otherwise (I didn't guess
  places from per-place files).

### Open items

- **Packaged, not posted, not committed:** 1.5.12 (`release\Satchel-1.5.12-win-x64.zip`, 82,117,013 bytes, sha256
  745c0342…19d4) and 1.5.13 (`release\Satchel-1.5.13-win-x64.zip`, 82,138,554 bytes, sha256 c4fe22e3…2d4e). Posting only 1.5.13? Paste `release-notes-1.5.13-with-1.5.12.md` so What's new shows both. v1.5.11 is on GitHub.
- Try: give each script its place (the For row), the chips above the list, the widget's switch at home and at work;
  + a category, delete the ones you don't want. Then Lock → the gear → New profile….
- Next ideas are in "After 1.5.12" in `Possible feature addition.md` (many at once, category order, merge categories,
  a profile's colour, switching from inside Satchel).

---

## 2026-11-18 (evening) — version 1.5.11: the Scripts widget, tiles with icons, lists, licence tags

### Asked

After trying 1.5.10 on the work PC (and asking how to change the place they had picked by mistake — Places →
right-click Work → This computer is here; I offered a visible "Change"): "thats not exactly what i had in mind but its
actually better so i am ok with the pivot. i like the script runs. lets make a widget that i can configure that hold
several scripts that i can run from the main dashboard. i also need an icon view with additional customization where i
can attach icon or image so i can quickly recognize the program/ script. multiple list - basically i can make some
templates for various tasks so i can have a list in hand if i need it for a task - that way i can know what i need to
install/ have". Then, while I was building it: "another think ws optional download link and a tag if its free/ open
source etc".

### Result

**Version 1.5.11:**
- **Scripts widget** (dashboard, opt-in, key "scripts", steps aside with a hidden Software): Choose (the header link) →
  tick scripts, ↑/↓ for their order, Tiles or Rows. A click runs one as set up in Software (asks first when it should;
  in a window or inside Satchel); each shows how its last run went at this place ("Ran 5 min ago · code 3", "Stopped",
  "Not found at Work", "Running…" with Stop); scripts not meant for this place are hidden ("1 more isn't meant for Home").
- **One runner for both** (`ScriptRunner`): a script started on the dashboard shows running in Software with its output,
  and the other way round; runs inside Satchel go on when the page is made again, and end with Satchel.
- **Tiles view** in Software (rows / tiles toggle by the search; small, medium, large in "…"): big icons, the state
  under the name, the licence tag, Run on scripts, the must-have star, the missing-file warning, the open one marked.
- **Icons of your own**: click the icon in the panel (or drop a file on it, or right-click → Icon…): a picture (any
  image, made ≤ 256 px), the icon inside a program/.dll/.ico, or one of 68 Satchel icons on a colour; "Its usual icon"
  goes back. Programs' own icons are read at 64 px now (32 before); Check everything here upgrades 1.5.10's.
- **Lists** (the "templates for tasks"): side panel → Lists (+). A list = a name, icon, colour, notes (the steps) and
  its entries. Open: what's missing at this place first ("Missing at Work", "Not checked", "Ready", "Not for Work"), the
  caption ("6 entries · 2 missing at Home · 3 ready"), Install what's missing (whatever is on the list, not only
  must-haves), Check what's on this list, Export as Markdown, Make a copy, rename, delete with Undo. Entries: "Put on a
  list…" (menu, panel), "On lists" chips in the panel, a new entry made while a list is open goes on it, deleting takes
  it off (Undo puts it back). "A list of what's shown…" from any view. Lists in search; private like the rest.
- **Licence tag** (Free, Open source, Freemium, Trial, Paid, Subscription, Company licence) — coloured tag on rows and
  tiles, a Licence section in the side panel, in search and the Markdown. **Download link** — Install opens it when
  there's no install command ("Download"), plus a Download button.
- **"Change"** on the "At Home" card: pick the place (or a new one) — this computer moves there.

### Built

- `Models/Software.cs`: `SoftwareItem` + `Picture` (enc), `Glyph`, `Color`, `DownloadUrl` (enc), `License`; [NotMapped]
  `IconMode` (picture/glyph/own/kind), `TileGlyph`, `IsOpen`, licence names; `SoftwareLicenses`; new `SoftwareList`
  (Name, Notes enc, Icon, Color, ItemsJson enc, SortOrder) + DbSet/filter (TabBits.Software).
- `Services/ScriptRunner.cs` (singleton; `RunAsync`, `RunningOf`, `LastOf`, `RecordOf`, `Stop`, `StopAll` on exit;
  events `Changed`, `Recorded`, `OpenRequested` → MainWindowViewModel); `SoftwareService.RunCommandAt`,
  `IconPng(spec, size = 64)` via SHDefExtractIcon, `PictureFromFile`, `IconPixels`; `RunHiddenAsync(…, started)`.
- `SoftwareViewModel` (+ new `.Lists` partial: lists, the view, icons, ChangePlace); runs moved to the runner;
  `CheckItemsAsync` shared by Check everything / Check this list; `AppendEntry` for both Markdown exports.
- `SoftwareView.xaml` rewritten around `ItemRow` / `ItemTile` templates; the shared `SoftwareIcon` template (Viewbox,
  40 px) in `Views/Dialogs/SoftwareDialogs.xaml` with `SoftwareIconDialogViewModel` and `SoftwarePickDialogViewModel`
  (ticks, ↑/↓, tiles/rows).
- `ViewModels/DashboardWidgets1511.cs` (`ScriptsWidget`, `ScriptTile`); `WidgetViewModel.OnAction` (a header link that
  isn't a page); settings `SoftwareLayout`, `SoftwareTileSize`, `DashboardScripts`, `DashboardScriptsLayout`; search,
  palette ("New software list").

### Checked

- `--debug-v1511-test` (new, ~85 checks): pictures from an image / a program / not from a text file, 64 px icons, the
  icon dialog (picture, a file without one, Satchel's icon + colour, saved, dropped, back to the usual), tiles (one per
  entry, Run on scripts, three sizes, only the open one marked, back to rows), licence tags (side filters, search,
  tags on rows), download links (Install opens it — the browser caught), lists (new → ticks, grouped by what's missing,
  caption, Install what's missing for the list — the window caught —, notes, panel chips, Put on a list, take off +
  Undo, new-while-open, delete + Undo, Check this list, Markdown, search opens it, copy, rename, delete + Undo, a list
  of what's shown, private), Change (→ Work, → a new place, back), the Scripts widget (opt-in, Choose with order,
  Work-only hidden, missing file, a run from it → output in Software and the record in the database, a run from
  Software → running on the dashboard → Stop there → "Stopped just now", asks first then a window, a missing file says
  so briefly, rows). ALL PASSED, light and dark, no binding errors. Looked at: tiles, the icon dialog, a list (rows and
  tiles), the widget (tiles and rows), the Choose dialog, dark.
- Found and fixed on the way: every tile showed as the open one (the `AllEqual` converter compares `ToString()` — the
  open entry has its own `IsOpen` now); a dashboard refresh under way when a script ran could rebuild the tile from
  older data ("Not run here yet") — tiles take this session's runs from the runner (`RecordOf`; checked with a tile
  made from a copy read before the run); tile statuses cut off; tiles of different heights not lined up.
- `--debug-v1511-upgrade` on a copy of a data folder made by the 1.5.10 build: its 9 entries open with the new things
  empty, the lists' table is there, an old entry takes a licence/link/icon, Check everything here turned a 32 px program
  icon into 64 px, the widget reads the old scripts. ALL PASSED.
- `--debug-v1510-test` on the new code (runs through the runner now): ALL PASSED.
- Regression on a frozen copy of the 1.5.11 build, 35 runs (every version's suite, the dashboard, Money, privacy,
  modules, gamble, key bindings; 1.5.5–1.5.11 in dark too): all passed except 1.5.1 (3 parts: `vm.Shell` was null) —
  Windows locked during it and Satchel locked with it (that suite doesn't opt out). Run again alone, with Windows still
  locked (a lock already on doesn't fire again): ALL PASSED.
- After freezing, one fix: a Software page made again while a script still runs shows it running (`IsRunning` from the
  runner when it loads). On the final code: 1.5.10 and 1.5.11 suites ALL PASSED. The packaged exe starts from a fresh
  data folder on the hidden desktop (still running after 20 s, no errors, version 1.5.11).

### Open items

- **Packaged, not posted, not committed:** `release\Satchel-1.5.11-win-x64.zip` (82.1 MB, sha256 6df7f5e4…2770) and
  `release-notes-1.5.11.md`. GitHub (API, this evening): v1.5.9 and v1.5.10 are published, so 1.5.11's own notes are
  all "What's new" needs.
- Try it: Add widgets → Scripts → Choose; give your programs pictures in the tiles view; make a list per task.
- Asked about but not built: steps on a list that aren't Software entries, a list on the dashboard, launching programs
  from tiles, scripts per dashboard profile — in "After 1.5.11" in `Possible feature addition.md`. Docker: still pinned.

---

## 2026-11-18 (later) — version 1.5.10: Software

### Asked

"Actually i thought of another tab that i will be needing. Its basically a mix of vaults and lists functionalities. we
will call it software. the idea is to make a software tracking and basic must install/installed software, notes what it
is for, various libraries - installed or not and what are they for. i am starting to lose track of what there is on my
PC and what it is used for. a script library a place where i can place explanations what the script do what libraries
its using and option to link it to the actual script and trigger it if needed. those paths may fail depending on if i
move the data around so maybe a grouping so i can make a home and work groupings. add a note that we can be making a
docker connection at some point"

### Result

**Version 1.5.10 — Software** (Tools, after GitHub; key "Software", privacy bit 38):
- **Entries** of three kinds: programs, libraries (pip, npm, .NET tool, PowerShell module, winget, Chocolatey, cargo,
  gem, Go, NuGet, runtime…) and scripts (PowerShell, Python, batch, Node, Bash, VBScript, an .exe…). Each: what it's
  for, notes, a category, "must have", what it needs (other entries, with their state here), its licence or login in
  the Vault, its installer or licence file in the File vault, Linked from.
- **Places** — the "home and work groupings": Home and Work to start (rename, add, delete; name, icon, colour). Satchel
  knows the place by the computer's name (asked once: "Which place is this computer?"). Each entry keeps per place:
  installed or not (or "don't know"), its own file there, version, last check, last run and exit code; an entry can be
  meant for some places only. Paths: in Satchel's folder → {Satchel}\…, on its flash drive → {Drive}\…, in the user
  folder → %USERPROFILE%\…, so moving the data or another computer doesn't break them; a place's own file wins.
- **Knowing what's installed** — programs by their name in Windows' list of installed programs (read only, never
  changed; "Git" finds "Git version 2.47", not "GitHub Desktop"), libraries by their package manager's check command
  (pip show, npm ls -g, Get-Module…), scripts by their file, anything by your own command (code 0 = installed) or by
  hand. Scan this PC lists Windows' programs to bring in (with their own icons); Check everything here re-checks this
  place (three commands at a time). Views: Must have (a tick per place on each row), Missing here, Not checked here.
- **Installing** — winget for programs with a winget id, the package manager for libraries, or your own command; one,
  or "Install what's missing" (one window, one after the other). It asks first and checks again when the window closes.
- **Running scripts** — in a console window of their own (stays open), or inside Satchel with the output, the exit code
  and Stop; arguments, a folder to run in, "run with" your own command line ({file}, {args}), as administrator (Windows
  asks; always a window), asking first (on by default — and saying which needed libraries aren't installed here). Edit
  opens the script in an editor without running it; Show in folder.
- Export the list as Markdown (must-haves first, with install commands — a setup list). Search, the [[ picker and the
  Links tab know Software entries.
- **Fixed on the way:** in Snippets (Folder), Bookmarks (Folder), Money → Bills (Category) and the new tab, the open
  item's editable box went blank when the list beside it was rebuilt (cleared and refilled) — a click into it and away
  then saved it blank. The lists are now brought up to date in place (`NameList.Sync`).
- **Fixed on the way (found by the regression):** a file imported into the Library — or a new document, or the
  Markdown guide — while the Library was still reading its documents the first time it opened vanished from the list
  (the reading finished with what it had read before the import) until the next start. Loads now run one at a time and
  adding documents waits for one under way; the page's "loading" flag is set at last, so the tests' wait for it waits.

### Built

- `Models/Software.cs` (`SoftwareItem`, `SoftwarePlace`, `SoftwareAt` per-place JSON, `SoftwareFlavors` managers and
  languages), `Services/SoftwareService.cs` (paths, Windows' list via the registry's Uninstall keys, icons via
  ExtractIconEx, usual commands, `RunHiddenAsync` with UTF-8 output, `StartWindow`), `SoftwareViewModel` (+ `.Places`,
  `.Work`), `SoftwareView`, `SoftwareScanDialogViewModel` + `Views/Dialogs/SoftwareDialogs.xaml`; DbSets + filters,
  `TabBits.Software`, nav item, search, palette (New program / library / script, Scan this PC), link kind "software",
  Links tab switch, cheat sheet, `AppSettings.SoftwareFilter` / `SoftwarePlacesMade`, glyphs `Package` / `AppIcon`.
- `ViewModels/Common.cs` `NameList.Sync` (Snippets, Bookmarks, Money → Bills, Software).
- `LibraryViewModel`: `LoadAsync` one at a time (`_loading`), `WaitForLoadAsync` before Import / New / the guide,
  `IsLoading` set while reading.

### Checked

- `--debug-v1510-test` (new, ~60 checks): paths both ways, name matching, the usual commands, Windows' list read (47
  programs here, 30 ms) and an icon, places (first open asks, this computer → Home, a new place, deleting one), programs
  and libraries checked (a real program from Windows' list found with its version; a made-up one not; libraries by
  commands that answer yes and no), ticks by hand per place, "only at" a place, Install and Install what's missing (the
  windows are caught by the test — nothing was installed), scripts run inside Satchel (batch with arguments → output and
  code 3; PowerShell → code 0; a slow one stopped), run in a window (caught) after the question that names a missing
  library, a missing file, a place's own file, switching this computer to Work and back, Scan this PC (two programs
  brought in), links / Linked from / search / privacy, the page (categories, Scripts view, Ctrl+Q fold, Ctrl+N). ALL
  PASSED. Shown on screen and looked at: first open, the list with a program's own icon, a script's output, the Must
  have view with a tick per place.
- The blank-box fix was proven both ways: the new Snippets check fails with the old code (the box empty) and passes with
  the fix.
- Regression on a frozen copy of the 1.5.10 build, 33 runs (every version's suite, the dashboard, Money, privacy,
  modules, gamble, key bindings; 1.5.5–1.5.10 in dark too): all passed except three suites.
  - 1.4.5 (5 Spin & Go goal checks) and 1.5.0 (4 parts threw a database error or NullReference): Windows locked
    during the run ("The vault is locked" in their logs; the older suites don't opt out of locking with Windows). Both
    passed when run again alone.
  - 1.5.8 light and dark ("brought into the Library": the e-book wasn't in the list — the screenshot showed 1 document)
    failed again on a quiet re-run → the Library race above (it was the "timing flake" in 1.5.9's regression too).
    With the fix: 1.5.8 light and dark, Library folders, 1.4, 1.4.5, 1.5.0, 1.5.5, 1.5.6 and 1.5.10 all pass.
- The packaged exe starts from a fresh data folder on the hidden desktop (still running after 20 s, no errors, version
  1.5.10).

### Open items

- **Packaged, not posted, not committed:** `release\Satchel-1.5.10-win-x64.zip` (81.9 MB, sha256
  518ba07c…82b7), `release-notes-1.5.10.md`, and `release-notes-1.5.10-with-1.5.9.md` (1.5.9 was never posted: paste
  this one so "What's new" covers both — as with 1.5.8 and 1.5.3–1.5.7). The 1.5.9 zip is still in `release\`.
- Try it on both computers: say which place each is, Scan this PC, mark the must-haves, put your scripts in (with their
  paths at home and at work), and check whether the defaults fit — e.g. run in a window vs inside Satchel, asking first.
- **Docker connection: later** — noted at the top of "After 1.5.10" in `Possible feature addition.md`.

---

## 2026-11-18 — version 1.5.9: side panels that fold, links to more things, updates on the dashboard

### Asked

"ok i think we added enough tabs for now so we start focusing on polish, upgrades and optimization" — then four things:
- "i like the new links tab. can we add option to link to some other items like videos, bills, accounts in the vault?"
- "all tabs that have internal panes like this [Videos' side panel] we should make it colapsable + keybind (default
  Ctrl + Q)"
- "when i click the mail for the first time its start loading and when it finish it does not display the items. i need
  to switch tab and switch back to see the items"
- "when opened for the first time make a update check and if there is an update show it on this widget [the
  dashboard's greeting]"

### Result

**Version 1.5.9:**
- **Side panels fold** on all 28 tabs that have one (the 25 with the shared side-panel look, plus the lists of
  Library, Contacts and Sheets): to a 44 px rail with an unfold button at the top. Ctrl+Q, the new panel button at the
  left of the top bar (it keeps its place, invisible, on tabs without a panel), or a click on the rail. Each tab
  remembers its own (`FoldedSidePanes`). Ctrl+Q is a default you can change or clear in Settings → Key bindings (a row
  under "Show or hide private items"); it's in the F1 cheat sheet. Unfolding slides the panel's content in; the keyboard
  focus leaves a panel that folds.
- **Links to six more kinds** in the [[ picker: tasks ("Task · due …"), contacts, videos ("Video · channel"), bills
  and subscriptions, vault accounts ("Profile · account", never a password) and File vault files. Opening one: the task
  in Tasks, the person in Contacts, the video plays, the bill in Money → Bills, the account's profile in the Vault with
  that account open and lit up for a moment, the file in the File vault. **Linked from** shows on each of those. The
  Links tab got a switch per kind; "Unlinked too" adds only notes, documents and the like (not every video). A Library
  [[Title]] still only finds notes, documents, projects, books, boards and worlds.
- **Updates**: the check runs every time Satchel opens (3 s after unlocking; it was once a day), then daily while it
  stays open. A newer version shows as **Update to x.y.z** on the greeting, beside New note… — it opens Settings →
  Updates and asks before installing (the toast stays too). Not offered while online features are off.
- **Mail fixed**: the code that lays out Mail's columns also set the list's visibility, which replaced the list's
  binding — on the first open the accounts weren't read yet, so the list stayed hidden until a tab switch made a new
  view. The "Connect Gmail" page no longer flashes while Mail opens (a spinner instead).

### Built

- `Controls/SidePane.cs` + its style in `Themes/Panels.xaml`; `Services/SidePaneService.cs`; the shell's
  `HasSidePane` / `IsSidePaneFolded` / `ToggleSidePaneCommand` and the top bar's button; `KeyBindingService` defaults
  (Ctrl+Shift+H, Ctrl+Q), `Shortcuts.SidePaneKeys`, the Settings row; glyphs `OpenPane` / `ClosePane`.
- `LinkService` kinds task, contact, video, bill, account, file (`AddTargets`, `TargetKinds`); Vault `"account:N"`
  parameter with the lit card; `Backlinks` on six more pages; Links tab switches; the picker shows long subtitles
  trimmed.
- `UpdateService.Checked` / `OfferedUpdate`, the start-up check in `MainWindowViewModel`, the greeting's button,
  Settings `"Updates:install"`.
- `MailView` / `MailViewModel` (`ShowSetUp`, `IsOpening`).

### Checked

- `--debug-v159-test` (new, ~65 checks, against a stand-in for GitHub on 127.0.0.1 serving a made-up 9.9.9): ALL
  PASSED on the first run, no binding errors. It covers: the check when Satchel opens and the greeting's button (and
  that a development build refuses to install, so nothing is downloaded), the button going when nothing is newer or
  online features are off; Mail opened for the first time from the dashboard (list visible with its three rows, binding
  intact, no setup page, narrow window); every new kind's title, search, Linked from, opening, the graph and the
  picker; Ctrl+Q typed as keys, the rail, the top bar's button, per-tab memory, the Dashboard (no panel: the button
  steps aside, Ctrl+Q does nothing), a playing video, focus leaving a folded panel, a page made again by F5, all 28
  panels folding and unfolding (widths 220–340 → 44 and back), and rebinding / clearing / resetting the keys.
- Screenshots looked at: the greeting with Update to 9.9.9, Videos open and folded, Library folded (the reader gets
  the room), the Vault account lit with Linked from, the Links tab with the new kinds, Mail on first open, Key bindings.
- Regression on a frozen copy of 1.5.9 (28 earlier suites + 1.5.9 in both themes + the key-bindings log): everything
  passed except three, none a fault of 1.5.9's code: 1.5.5's picker check typed "Lan" and expected one result, but the
  sample task "Plan the weekend trip" now matches too (tasks are linkable) — the check now wants the title that starts
  with it first, and passes in both themes; 1.5.8's e-book check failed in the dark theme only (the timing flake seen
  in yesterday's run; passes on a re-run); 1.4.4's real YouTube download got "HTTP Error 403: Forbidden" from YouTube
  once (yt-dlp 2026.10.26, the newest) — a re-run an hour later downloaded the video fine and passed everything, so it
  was YouTube turning this connection away for a while. Seen on the way: a dark-theme shot caught Mail still opening after F5 — Mail's first read now always
  ends its spinner (even if reading failed), and the test waits for it and checks the list.
- The published build (`release\Satchel\Satchel.exe`) starts on a fresh data folder and keeps running.

### Open items

- **Publish v1.5.9**: `release\Satchel-1.5.9-win-x64.zip` (77.9 MB) + `.sha256`
  (7fefcb5469f033c2491001e8058aa5b1de87cdc3ed10aba973600dff5ce43154), notes `release\release-notes-1.5.9.md`. GitHub
  shows v1.5.8 as the latest (1.5.4–1.5.7 weren't posted, which is fine: each zip is a whole build).
- Try it on the other PC: does folding per tab feel right (or one switch for all tabs)? Should the middle columns fold
  too (Notes' list, Mail's list, the Vault's profiles)? Which other things should links reach (events, bookmarks,
  recipes, games…)? Does Update to … on the greeting lead to a smooth install?
- Ideas: "After 1.5.9" in `Possible feature addition.md`.

---

## 2026-11-17 (the end of the batch) — version 1.5.8: e-books, PDFs and highlights in the Library

### Asked

The last part of the batch: "**Library: e-books and PDFs** (L) — EPUB books in the same reading themes, PDFs in a
built-in viewer, and highlights with margin notes."

### Result

**Version 1.5.8:**
- **EPUB** (drop or Import): one Markdown document — title, author and cover at the top, then the chapters in reading
  order (headings a level down) with pictures, lists, quotes, tables; links inside the book become text, links out stay.
  It reads in the usual themes, page view and contents.
- **PDF**: kept whole (an encrypted asset "document.pdf", `LibraryDoc.Format = "pdf"`, pages counted) and shown in the
  built-in viewer (WebView2's, as in the File vault); the list and header say "PDF · 2 pages"; text-only buttons hide;
  *Save the PDF*. **Page notes** beside it: a note for a page, *Show it* opens the viewer at `#page=N`.
- **Highlights**: select words → a bar with four colours and "With a note" → marked in the text (scroll and page view)
  and listed beside it with a note each (saved as you type); *Show it* scrolls there; delete has Undo; *Copy them all
  into a note*. A highlight is kept as its words, the 32 characters before them and where it was — found again by its
  words with the same words before them (or the same last 8 characters: a word just before it edited), nearest to where
  it was; preceded by something else it's another place, and the highlight says "Not found in the text any more".

### Built

- `Services/Import/EpubConverter.cs` (EPUB → Markdown; `PdfFile`: recognise, count pages, plain title),
  `DocumentImporter` (.epub, .pdf), `Models/Library.cs` (`LibraryDoc.Format`/`PageCount`, `DocHighlight`),
  `Services/HighlightText.cs` (a rendered document's text ↔ places, find again), `LibraryViewModel.Highlights.cs`,
  `LibraryView` (the PDF viewer, the selection bar, the notes panel, painting highlights after each render),
  `WebPreview.ShowFile(…, fragment)` + `CurrentAddress`, setting `ReaderShowNotes`.

### Checked

- `--debug-v158-test` (new, ~25 checks, with `--debug-bindings`): ALL PASSED in the light and the dark theme, no binding
  errors; also on a copy of a 1.5.7 database (the upgrader added `Format`, `PageCount` and `DocHighlights`). The PDF is
  a real two-page one made by the app's own PDF printer, and the viewer was seen drawing it. Found and fixed on the way:
  a highlight whose words changed jumped to another copy of the same words (now it's lost instead); the contents panel
  stayed beside a PDF; the list said "1 min read" for a PDF. The Library's speed test reads the same as 1.5.6 (long book
  ≈ 1.9 s to open, ≈ 0.06 s back to the tab — as in 1.3.0).
- Regression on a frozen copy of 1.5.8 (20 suites + 1.5.5–1.5.8 in both themes, plus the Library speed test): 26 of 28
  suites passed; 1.5.8's own check "the e-book's contents in the reader" failed in both themes, and the speed test
  showed documents not rendering in time. Traced (new debug switches `--debug-db-trace`, `--debug-sql-log`): in some
  minutes this PC runs Satchel several times slower — the dashboard's start-up read held the database 3.2–3.6 s
  instead of 0.6–0.8 s, the calendar's 1.5 s instead of 0.1 s — and everything queued behind it, so the check looked
  before the e-book had rendered. Not a 1.5.8 change: alternating the same probe on 1.5.7 and 1.5.8 (three pairs) gave
  the same times, and no SQL command took over 40 ms. The check now waits for the database to be free; both themes
  pass on a refreshed frozen copy. The speed test is a measurement, not a check: off the regression list.

### Open items

- **Publish v1.5.8**: `release\Satchel-1.5.8-win-x64.zip` (77.9 MB) + `.sha256`
  (94a6dd5d5c80f58dc8a1c7bb867e44ebf53846a071ce8ad8990e25929fdf2ccb), notes `release\release-notes-1.5.8.md` — after
  1.5.3–1.5.7 (oldest first, so each one's notes show in What's new).
- Try it with real books and PDFs: big EPUBs (speed, pictures), EPUBs with odd markup, PDFs with many pages; ideas:
  highlights inside PDFs (the viewer's own highlights aren't read), reading position for PDFs, highlights in search.
- The batch is done: 1.5.4 Vault fold + Documents, 1.5.5 Links, 1.5.6 Worlds, 1.5.7 Pixel studio, 1.5.8 Library.

---

## 2026-11-17 (last) — version 1.5.7: Pixel studio

### Asked

The fourth part of the batch: "**Pixel studio** (M) — a pixel-art editor for sprites, with palettes, layers,
frame-by-frame animation and sprite-sheet export."

### Result

**Version 1.5.7:**
- **Pixel studio** (Create, after Sketch; key "Pixels"): a gallery of sprites (crisp thumbnails, size and frames); New
  sprite with a size (16–128); *Try an example* = "Bouncy slime" (16 × 16, body and face layers, four frames, 6 fps).
- The editor: tools down the left (pencil, eraser, fill, line, rectangle, ellipse, colour picker, move; filled shapes,
  mirror, grid, onion skin, zoom); the canvas (whole-number zoom over a checkerboard, the wheel zooms where the mouse
  is, middle button / Space+drag looks around, shapes show while dragging); colours, palette and layers on the right;
  the frames along the bottom with Play and frames a second. Left button = first colour, right = second.
- Undo/redo for strokes and for layers/frames. Save as a PNG (this frame), a sprite sheet or an animated GIF, scaled
  up to about 256 px; put the frame on a board. Sprites are in search; a sprite can be private; delete has Undo.

### Built

- `Models/Pixels.cs` (`Sprite`: Name, Width, Height, Fps, FrameCount, DataJson, Thumb; `SpriteData`; `PixelPalettes`),
  `Services/PixelArt.cs` (`PixelDoc`: layers × frames of 0xAARRGGBB, drawing, blending, snapshots, Brotli-packed cels;
  `PixelHistory`; `PixelRender`: colours, bitmaps, PNG, sprite sheet, an own animated-GIF writer with LZW),
  `Controls/PixelCanvas.cs` (`Begin`/`Continue`/`End` in pixels — the mouse and the tests use them),
  `PixelStudioViewModel` + `PixelStudioView`; `DataStore.SaveColumnsAsync` (the gallery's copies don't carry the
  pixels). `TabBits.Pixels` = 1 << 37.

### Checked

- `--debug-v157-test` (new, ~60 checks, with `--debug-bindings`): ALL PASSED in the light and the dark (Graphite) theme,
  no binding errors. The files are decoded again (WPF's PNG and GIF decoders) and compared pixel by pixel. Found on the
  way: a hand-worked expectation for a Bresenham line was wrong (the code was right); the privacy check looked before
  the page the shell recreated had read its gallery.
- Regression on a frozen copy of 1.5.7 (20 suites + 1.5.5, 1.5.6 and 1.5.7 in both themes): all 26 passed, no binding
  errors — 1.4.3's board steps included, now that they wait for the board.

### Open items

- **Publish v1.5.7**: `release\Satchel-1.5.7-win-x64.zip` (77.8 MB) + `.sha256`
  (35a8b2b0481b0f37a9c23fcbce37c0e5b43cae44212012f5fb42640c7dbaba32), notes `release\release-notes-1.5.7.md` — after
  1.5.3–1.5.6.
- Try it with a real sprite: how drawing feels with the mouse (or a tablet), whether the tools and keys are the right
  ones; ideas: selection and copy/paste, a picture to trace, tiles that wrap, a sprite as a Worlds page's picture.
- Next: 1.5.8 Library e-books and PDFs with highlights (the last of the batch).

---

## 2026-11-17 (later still) — version 1.5.6: Worlds

### Asked

The third part of the batch: "**Worlds** (L) — a wiki for game ideas: characters, places, items and lore pages that
link to each other, a board showing how they relate, and a game design document template."

### Result

**Version 1.5.6:**
- **Worlds** (Create, after Board): a shelf of worlds (cover or colour + icon, pitch, genre, what's in it); New world
  asks for a name; *Try an example* makes "Lanterns of Vell" (9 pages, 9 relations, links in the text, the design
  document started).
- Inside a world: the kinds down the side with counts, the pages as cards grouped by kind (picture or the kind's tile,
  the line under the name, the first details), find. A page opens beside the cards: its kind (changing it changes the
  details asked for), a picture (click or drop), name, line, details, **relations** (how · the other page; they read
  "Wren · apprentice of · Old Tamsin" on both pages, a click opens the other), the text with [[ links, Linked from.
- **Relations** view: the world's pages as a graph (LinkGraph), relation names on the strings, plain strings for links
  in the text; double-click opens a page. **Design document** view: the template (a heading and a question per part,
  milestones as a checklist) in a full editor, with Export.
- **Export to the Library**: one document in a "Worlds" folder (pictures as the document's pictures); again = updated.
- Worlds and pages in search, the [[ picker (a page's kind and world shown), Linked from and the Links tab (Worlds
  switch); a world or page can be private; delete with Undo (same ids back, so links work again).

### Built

- `Models/Worlds.cs` (`World`, `WorldPage` with `FieldsJson`, `Picture` + `Thumb`, `WorldRelation`; `WorldKinds`),
  tables + filters (a private world hides its pages; a relation shows while both pages do), `TabBits.Worlds` = 1 << 36.
- `Services/WorldService.cs`: the shelf, pages without their text for the cards, **saves that name their columns**
  (`SaveAsync(entity, columns)` — a list copy can't blank a page's text), delete/restore, the example, the export;
  `WorldTemplates` (the design document, rich text from pieces), `RichMarkdown` (rich text → Markdown: headings, bold,
  italic, links, lists, checklists, tables), `WorldExport`.
- `LinkService`: kinds "world" and "page" (opened with "world:5" / "page:12"), `LinkItem.Label` (the page's kind),
  `TargetsOfAsync` (a world's links in one pass), `ItemsChanged()`; `LinkGraph` draws relation names
  (`LinkGraphData.Labels`). `WorldsViewModel` + `WorldsView`.

### Checked

- `--debug-v156-test` (new, ~60 checks, with `--debug-bindings`): ALL PASSED in the light and the dark (Graphite) theme,
  no binding errors; an upgrade from a 1.5.5 database made the three tables. What the checking found and fixed:
  **a page reloaded without its text could be saved over it** (after Undo or a privacy change the pages are new objects;
  the "text was read" mark was kept by id, so the new, empty copy counted as read — it is now kept per object, pending
  edits are saved before a reload, and the open page reads its text again); **exporting again didn't update the
  document** (the database reads untracked by default — the document is now read tracked); a new page's "focus the
  name" could arrive late and pull the caret out of the text (it now gives up if another page opened); the design
  document's parts came out a level too deep in the export; the relation row read in the wrong order.
- Regression on a frozen copy of 1.5.6 (20 suites + 1.5.5 and 1.5.6 in both themes): 23 of 24 passed, no binding
  errors. 1.4.3's "Turn into a checklist opens its dialog" failed: the board was read 1.2 s after asking for it, and
  with other tests running alongside it wasn't in yet ("Nothing on this board"). Both of that test's board steps now
  wait for the board and its notes (in 1.5.7's regression).

### Open items

- **Publish v1.5.6**: `release\Satchel-1.5.6-win-x64.zip` (77.6 MB) + `.sha256`
  (f366eb5c67ef4e2fe7d08b5276b5c6e41a55a36a0061a77f7ee7593a7f53978a), notes `release\release-notes-1.5.6.md` — after
  1.5.3–1.5.5 if they aren't up yet.
- Try Worlds with a real game idea: are the kinds and their details the right ones, is the design document's outline
  what you'd use, does the export read well in the Library?
- Next: 1.5.7 Pixel studio, 1.5.8 Library e-books and PDFs with highlights.

---

## 2026-11-17 (late night) — version 1.5.5: Links between everything

### Asked

The second part of the batch asked for in 1.5.4: "**Links between everything** (L) — type `[[` to link notes, projects,
books and boards, see what links back to each item, and a graph view that moves like the corkboard strings."

### Result

**Version 1.5.5:**
- **`[[` in a note** (and in a note on a board — they share the editor): a list opens at the caret with notes,
  projects, books, boards and Library documents, newest first; typing narrows it (titles that start with it first),
  ↑↓ choose, Enter or Tab links, Esc leaves the text as typed. The "[[…" becomes a link with the item's name, pointing
  at `satchel://kind/id`, so renaming the item doesn't break it. Ctrl+click opens it (a plain click where the text is
  read-only); the tooltip says what it is. A note isn't offered as a link to itself.
- **Library documents**: `[[Its title]]` shows in the reader as a link to the item of that title (a document first,
  then a note, project, book, board, when two share a title); a title nothing has stays as text. The tooltip says
  "Note in Satchel — click to open" rather than the address.
- **Linked from** under a note, on a project's Goal card, on a book, under a Library document's title and in a board's
  bar: what links to it, each a click away (a board counts as linking when one of its notes does).
- **The Links tab** (Organize): the graph of what links to what — dots coloured by kind, bigger the more they're
  linked, strings that sag and swing like the corkboard's yarn as the layout settles; drag dots, drag the background,
  wheel zoom, double-click opens, Fit. Pick an item for its panel: Open, Links to, Linked from. Find by name (the rest
  dims), Notes / Projects / Books / Boards / Documents switches, *Unlinked too*. In the palette and the shortcut list.
- Private items stay out of the picker, Linked from and the graph while private items are hidden.

### Built

- `Services/LinkService.cs`: the items that can be linked (titles only — a note's text and pictures aren't read for
  this), the picker's search, the index of links out of every note, board note and document (re-read only when one
  changes; documents also when the set of titles changes, so a note made after a document names it is found), Linked
  from / links to / the graph, opening a link (`OpenRequested` → the shell). One index update at a time, the index
  written in one go under a lock (a note opening while the Links tab reads can't trip it).
- `Controls/RichTextEditor.Links.cs` (the picker, inserting the link, Ctrl+click), `Controls/Backlinks` (Linked from;
  `Compact` for the board's bar), `Controls/LinkGraph.cs` (the force layout and the strings), `LinksViewModel` +
  `LinksView`; `MarkdownRenderer` (a Satchel link's tooltip) and `LibraryView` (`[[Title]]` resolved before rendering).

### Checked

- `--debug-v155-test` (new, with `--debug-bindings`): ALL PASSED in the light and the dark (Graphite) theme, no binding
  errors. What the checking found and fixed on the way: the reader's link check looked in the wrong place (the
  renderer keeps the address on the link's Tag, now with a readable tooltip); a document's `[[Title]]` wasn't found for
  a note made later (the documents are now read again when the titles change); two lookups at once could write the
  index together (now one at a time, under a lock); the item list read every note's whole text for its title (now only
  the title columns); Fit stopped at 160%, leaving a few items small in a big window (now up to 240%; the dots stop
  growing at 140%). The first "dark" run used `--debug-theme dark`, which isn't a theme's key (it fell back to
  Daylight) — rerun with `graphite`.
- Regression on a frozen copy of 1.5.5 (20 suites + 1.5.5 in the light and the dark theme): all 22 passed, no binding
  errors — the 1.4.3 and 1.5.3 checks that failed on timing in the 1.5.4 run included.

### Open items

- **Publish v1.5.5**: `release\Satchel-1.5.5-win-x64.zip` (77.5 MB) + `.sha256`
  (adee9eca9ebbf326157bf63e6f78d046c80dca69d962e573bedbfab965396b11), notes `release\release-notes-1.5.5.md` — after
  v1.5.3 and v1.5.4 if they aren't up yet.
- Try Links on real notes: how the picker feels while typing, and the graph with many items.
- Next: 1.5.6 Worlds, 1.5.7 Pixel studio, 1.5.8 Library e-books and PDFs with highlights.

---

## 2026-11-17 (night) — version 1.5.4: Vault accounts that fold, Documents in the File vault, groups that fold

### Asked

> "ok lets try to implement some items from the list:" — Links between everything; "Documents … -> as a tab in the File
> vault. Also groupings in the file vault with colapsable option"; "on the accounts vault -> when i press the account i
> see the subb accounts (perfect) we only need a button to colapse expand the details. currently all detailes are
> expanded and if more accounts are present i need to scroll alot"; Library: e-books and PDFs; Worlds; Pixel studio.

Split into versions so each can be tried while the next is built: **1.5.4** Vault folding + Documents + groups that
fold; 1.5.5 Links between everything; 1.5.6 Worlds; 1.5.7 Pixel studio; 1.5.8 Library e-books and PDFs.

### Result

**Version 1.5.4:**
- **Vault — Collapse all / Expand all** above a profile's accounts (the cards already had a small chevron each, and a
  click on a card's title folds it; every card opened unfolded). Folded is remembered (`VaultAccountsFolded`); a profile
  with one account always shows it open; an account the health filter points at opens by itself. A folded card has
  copy buttons for the user name (or email) and the password.
- **File vault → Documents**: a file can be a document of a kind (14 kinds: ID card, passport, driving licence,
  residence permit or visa, insurance, contract, warranty, receipt, medical, certificate, car papers, home, tax letter,
  other). Each kind has its own fields (whose, number, issued by, issued, valid until — the file's expiry — notice to
  cancel and "renews by itself" for contracts and insurance, what a warranty or receipt was for and its price, how to
  renew it) and its own warning time (passport 180 days, ID 90, driving licence 60, insurance and contracts 30,
  warranty 14…), changeable per document. The side panel's **Documents** lists All documents and each kind; the
  documents view is grouped by kind, with a summary ("cancel Contract (Iron Gym) by 27 Nov if it shouldn't renew · next
  to run out …"); files dropped on a kind come in as it; "Not a document" has Undo. Reminders: each document by its own
  warning time (and a week before, and on the day); a contract with notice also two weeks, three days and on the last
  day to cancel. "Expiring" uses each document's warning time. The existing preview (PDFs included) shows them.
- **Groups that fold**: Group: (next to Sort) — none, section, kind of file, kind of document, month added; a group's
  heading folds it, remembered per grouping; "Fold or open every group". The side panel's groups (Invoices & bills,
  Documents, Sections, Kinds) fold, keeping the open entry in sight.

### Built

- `Models/FileDocuments.cs` (`DocumentType`/`DocumentTypes`, `VaultDocument` as encrypted JSON in the new
  `VaultFile.DocumentJson`, like invoices), `FileVault.SaveAsync` saves it, `ReminderService.CheckExpiryAsync`
  (document lead times, notice dates; files read up to 400 days ahead).
- `FilesViewModel`: `DocumentFilters`, `FileGroup`/`Groups` (+ `Visible` follows the groups' order), side folding
  (`SideFilter.IsFoldedAway`), commands; `FilesView.xaml`: the card and row templates moved into resources (shared by the
  flat and grouped views), `FoldHeading`, `GroupHeader`, the Document card, the document pill. Settings:
  `FilesGroupBy`, `FilesFoldedGroups`, `FilesFoldedSide`, `VaultAccountsFolded`.

### Checked

- `--debug-v154-test` (new, 40 checks, with `--debug-bindings`): ALL PASSED in the light and the dark theme, no binding
  errors, first run.
- Regression on a frozen copy of 1.5.4 (20 suites): 18 passed. Two checks failed on timing, not on what they check:
  1.4.3's hub board (read 1.2 s after asking for it; it passed when run alone) and 1.5.3's Open (it looked 0.3 s after
  the project opened; the next check, the sidebar badge going, passed — "seen" came a moment later). Both now wait for
  what they check (in 1.5.5).

### Open items

- **Publish v1.5.4**: `release\Satchel-1.5.4-win-x64.zip` (77.3 MB) + `.sha256`
  (c418eb08ae6ca00cd161a6065791da4e6a4a8186395c1e28a585030fa1ccb864), notes `release\release-notes-1.5.4.md` — and v1.5.3
  first if it isn't up yet.

---

## 2026-11-17 (evening) — version 1.5.3: GitHub → Following, other people's projects checked for updates

### Asked

> "ok for the git hub is it possible to add a tab where i can set tracking to other people projects to track for updates?"

v1.5.2 wasn't on GitHub yet (the API's newest was v1.5.1), but it was already packaged and might be uploaded any
moment, so this became 1.5.3 rather than a changed 1.5.2 — and you did publish 1.5.2 while this was being built.

### Result

**Version 1.5.3** — the GitHub tab has two parts now, a switch at the top: **Yours** (as before) and **Following**:
- **Following a project**: paste a link to it or to anything inside it (a release, a file, the clone address,
  `git@github.com:…`), type owner/name, paste someone's profile (or `@name`) to pick from their projects, type words
  to search GitHub, or (with a connected profile) pick from the projects you starred. It's read at once: the project,
  its releases — and its tags when it has no releases.
- **Checked while Satchel is open** on a timer of its own (every hour by default; 30 minutes, 3 hours or only by hand
  in the ⋯ menu). Without a token GitHub allows 60 requests an hour, shared with your own repositories, so a timed
  check reads at most ~10 requests' worth and each project at most every two hours; with a token every project, each
  time. Every answer's ETag is kept, so an unchanged project answers "304 not modified" (free with a token).
- **News**: a new release moves the project to the top with a New mark, the Following switch and GitHub in the
  sidebar (a badge, like Mail's) show how many have news, "Lately" lists what came out across them, and a toast says "aurora v2.2.0 is out" with Open (which opens the
  project in the tab). Opening a project counts its news as seen (the new releases stay marked while it's open);
  "Mark everything as seen" in the ⋯ menu.
- **A project opened**: its releases with their notes (Markdown made into lines; HTML, pictures and comments dropped,
  long notes cut with a link to the rest) and their files as download links; stars, the latest release, last push,
  language and licence; links to releases, issues, pull requests and commits; your note.
- **What counts as news, per project**: releases (the default — pre-releases only when it has nothing else; tags when
  it has no releases), pre-releases too, or every commit to the main branch. Changing it reads the project again and
  counts what's there as seen. Each project can be quiet (no toast, still marked New).
- A project renamed or moved is followed under its new name; one gone from GitHub says so on its row and keeps what was
  read; GitHub's hourly limit shows in the status line and the rest waits for the next check.
- Works **without connecting** your profile; **disconnecting keeps** what you follow (kept apart, encrypted, as
  `github.following`).
- **Dashboard widget "Following on GitHub"** (Customize → Add widgets): the projects, the ones with news first, each
  with its newest release; the name opens it in the tab, ↗ opens the release (and counts it as seen); it updates when
  a check finds something.
- F5 checks them too (not forced: without a token it respects the two-hour rule); Ctrl+N on Following goes to the
  box; the command palette has "Follow a project on GitHub"; the GitHub tab remembers which part you were on.

### Built

- `Services/GitHubService.Following.cs` (`GitHubService` is partial now): `GitHubFollow` / `GitHubFollowing`
  (secure key `github.following`), `GitHubUpdates` (what counts, what's unseen, the toast text, reading what you type,
  release notes as lines), the check with ETags and a request budget, follow / unfollow / Undo / mark seen / what
  counts, finding projects (search, someone's projects, your stars), a timer of its own.
- `GitHubService.cs`: releases can keep their notes and each file's download link; a repository's owner picture; one
  repository read on its own; a search's answer; the rate-limit reading shared; a debug-only `FakeApi` hook for tests.
- `ViewModels/GitHubFollowingViewModel.cs` (`GitHubFollowingSection`, rows, the opened project, picks),
  `GitHubViewModel` (the Yours / Following switch, `following:owner/name` parameters), `GitHubView.xaml` (the switch,
  the Following part), `ViewModels/DashboardWidgets153.cs` + its template, F5 in `ShellViewModel`, the palette, the
  shortcut list, `AppSettings.GitHubSection`.
- `UiCommands.OpenLink` has a debug-only `LinkCatcher`, so tests never open a browser on the desktop.
- The sidebar badge: `MainWindowViewModel.BadgeGitHub` (on unlock and on every `FollowingChanged`). For it,
  `GitHubService.LoadAsync` now shares one read when several parts ask at once (before, two loads at unlock could each
  replace what the other had read), and says when the projects you follow are in.

### Checked

- `--debug-v153-test` (new, 91 checks, with `--debug-bindings`) against a made-up GitHub inside the app — nothing goes
  online: 16 ways of typing a project, a profile or a search; tags, notes and download links read; release notes
  without HTML or pictures (a collapsed `<details>` part no longer runs into the line before — found in the first
  screenshots); what counts (pre-releases, only pre-releases, commits, tags, seen and unseen, the toast texts);
  following by a release's link (2 requests), a project with only tags, one GitHub doesn't have, one renamed, one
  followed twice, another site, a search and someone's projects; "not modified" (9 times, nothing lost); a new release
  with its toast, the New mark, the switch's count, Lately and the toast's Open; a pre-release before and after
  "Pre-releases too"; every commit ("2 new commits"); a new tag; a quiet project; the two-hour rule; the hourly limit;
  a project gone and back; × with Undo (same place, nothing lost); mark all seen; the filter, Esc, Ctrl+N; getting
  there by name; privacy (no toast; the widget steps aside); the widget (opt-in, news first, ↗ marks seen, updates by
  itself, opens the tab); kept in the vault (12 KB for 5 projects); Disconnect keeps them; screenshots. ALL PASSED in
  the light and the dark theme, no binding errors. (The first run failed its two very first checks: the GitHub page
  opened for the first time took longer than the test's fixed wait — the test now waits for the page.)
- `--debug-v153-online` (new): microsoft/terminal (latest stable v1.25.3131.0, notes, 6 files, the owner's picture),
  BurntSushi/ripgrep (15.2.0), torvalds/linux (no releases: tags v7.4-rc3…), checked again at once (nothing new), a
  search and someone's projects — ALL PASSED, 19 of the 60 anonymous requests an hour.
- The 18 earlier suites (dashboard, Money, 1.4.0, 1.4.3–1.5.2, privacy, modules, Gamble): all pass, no binding errors.
  After the sidebar badge was added, the 1.4.9, 1.5.1 and 1.5.3 suites ran again: 1.5.3 (now also "GitHub in the
  sidebar shows 1", "seen: the badge goes") and 1.4.9 pass. 1.5.1 failed one check four runs in a row and then passed
  four in a row on the same code: "Subscriptions' All opens Money → Bills" waited a fixed 1.2 s, and Money, loading
  from scratch, sometimes needs longer (it still lands on Bills). The badge itself runs twice at start-up and never
  again in that test. The check now waits for Money to get there (up to 4 s): passes.
- The Release build first failed on the new test file: its made-up release notes had lines starting with "##", and in
  a Release build the whole (debug-only) file is skipped — where a line starting with # reads as a directive. The
  notes are joined from strings now. (Worth remembering for any debug-only file.)
- The packaged exe starts from a fresh data folder on the hidden desktop (still running after 20 s, no errors,
  version 1.5.3).

### Not checked

- With your token and the projects you'd actually follow; a toast from the timer after an hour (the timer itself is
  the same kind as the other GitHub checks).

### Open items

- **Publish v1.5.3** on GitHub: `release\Satchel-1.5.3-win-x64.zip` (77.3 MB) + `.sha256`
  (6eb9b066a379e88fc28a9c39a8e58c85aacc0e35b6f982e3dea9800d737bd455), notes in `release\release-notes-1.5.3.md`.
  (1.5.2 is already up — 13:27 UTC, checked: same size and SHA-256 as the package.)
- Ideas for later: "After 1.5.3" in `Possible feature addition.md` ("is my copy up to date?", download the new
  version, groups, follow what you star, a daily digest, GitLab and package registries).
- Afterwards, as asked: **`Possible tab enhancements and new tabs.md`** — new ideas for every tab and new tabs, tab by
  tab, with a top ten; nothing in it repeats `Possible feature addition.md` (each tab names what's already there).

---

## 2026-11-17 (later) — version 1.5.2: Upcoming bills on the dashboard, week or month

### Asked

> "for the widgets i need upcoming Bills / subscriptions with togglable periods week/ month"

v1.5.1 was already published on GitHub (10:34 UTC, checked through the API), so this became 1.5.2.

### Result

**Version 1.5.2** — a new widget, **Upcoming bills** (Customize → Add widgets, not on by itself):
- Everything you pay regularly that's due in the **next 7 days** or the **next month** — a Week / Month switch at the
  top, remembered (Settings: `DashboardBillsPeriod`). "Month" runs from today to the day before the same date next
  month, so a monthly bill shows once.
- Bills, subscriptions and **loan instalments** (money lent out is coming in, so it stays out; cancelled items too).
- What it comes to in your currency (≈ when a bill's guessed amount is in it), another currency on its own line, what's
  overdue in red (each overdue item once — paying it catches it up, as in Money → Bills).
- A bar for each day of the period (square-root heights, so a 10 € subscription still shows next to rent; dollars
  don't make a bar taller); hovering a day lists what's due. The week is labelled by weekday, the month once a week.
- The payments: overdue first, then by date — the logo of the linked Vault login, the date (amber today/tomorrow, red
  overdue), the kind, auto-pay. A weekly item shows on each of its dates in the month. Six rows, "+ N more" (to Money →
  Bills); a widget made taller shows them all.
- **✓ = paid**, on the next date of each bill and subscription (not on loans — Money → Loans pays those): a
  subscription is paid at once, a bill asks what it came to; with an account to pay from, the payment goes into the
  ledger. The message has Undo. Click a row to open it in Money → Bills (a loan in Loans).

### Built

- `ViewModels/BillPay.cs`: paying and undoing a bill, shared by Money → Bills and the widget (it was inside
  `MoneyBillsViewModel.MarkPaid`). The widget lets Money's kept page go before it writes (`ForgetPageAsync`), saves the
  item, then refreshes the dashboard so the Money widgets count the payment; Undo reads the item fresh first.
- `ViewModels/DashboardWidgets152.cs` (`UpcomingBillsWidget`, `UpcomingRow`), the `DueStrip` control
  (`Controls/DashboardCharts.cs`), the template in `DashboardView.xaml`.
- **Fixed on the way**: paying a bill whose amount changes, when the bill was set to "Not in the ledger", put the payment
  into the ledger anyway (the dialog's hidden "Paid from" still held the default account). And the paid message no
  longer lower-cases dates ("next due Sat, 19 Dec").

### Checked

- `--debug-v152-test` (new, 62 checks, with `--debug-bindings`): the week (order, totals, ≈, dollars apart, overdue
  apart, the day strip and its labels and tooltips, the ticks — not on the loan — and the switch); the month (11
  payments, the weekly box five times with one tick, labels once a week, "+ 6 more", taller = all rows, remembered after
  leaving the dashboard, the switch clicked back and forth); nothing due ("Next: CloudDrive on …"), nothing at all, no
  ledger; paying (a subscription at once into the ledger, Money's kept page let go, Undo removes payment and entry and
  puts the date back; a bill through its dialog and kept out of the ledger; the dialog cancelled; an overdue one caught
  up; Money → Bills shows the same date); the links into Money; Money private and hidden; screenshots. ALL PASSED in the
  light and the dark theme, no binding errors. (A Windows lock in the first run locked the test's vault midway — the
  test now turns "lock with Windows" off in its throwaway data.)
- The 17 earlier suites (dashboard, Money — whose "Paid" now goes through `BillPay` —, 1.4.0, 1.4.3–1.5.1, privacy,
  modules, Gamble): all pass, no binding errors. The 1.5.0 suite failed 4 Watching checks once, while the release was
  being packaged at the same time (F5 took 7.3 s and the Watching page wasn't loaded yet when they looked); run again
  on its own: ALL PASSED.
- The published exe starts from a fresh data folder on the hidden desktop (still running after 20 s, no errors).

### Not checked

- With your real bills on your PC.

### Open items

- ~~Publish v1.5.2~~ — published by you the same day (13:27 UTC); the zip on GitHub has the same size and SHA-256
  (653eaf2e…2eee) as the package, and the notes are attached.
- Ideas for later: "After 1.5.2" in `Possible feature addition.md` (auto-pay paying itself, "will the money be there?",
  a ✓ for loans, "until payday").
- Worth a look later: in the 1.5.0 suite, F5 (reload every tab) takes about 7.5 s in some runs and 0.4 s in others —
  the same split shows in the 1.5.0 runs of 2026-11-16, so it isn't from this change. Find out what it waits for (a
  start-up backup holding the database?) before telling whether you'd ever feel it.

---

## 2026-11-17 — version 1.5.1: 19 more dashboard widgets (subscriptions first), GitHub releases for every repository

### Asked

First, how to remove a widget (answered: Customize, then the eye on its corner; it goes back to "Add widgets"). Then:

> "we added alot more tabs and functionalities soo lets make more optional widgets for the main Dashboard. anything you
> can think of. for sure i need to track my subscriptions"

While it was being built, after connecting GitHub: "can we refine that section a bit. 1 think i really want to see is
list of repos and releases and option to open the links".

### Result

**Version 1.5.1** — 19 widgets in Customize → Add widgets, none turned on by itself:
- **Money**: Subscriptions (a month and a year, a bar by kind, the next five to renew, overdue in red, the Vault login's
  logo), Net worth (with six months and the change since the month began), Savings goals (+ puts money aside), Budgets.
- **GitHub**, refined as asked: the repositories (pinned first, then the last pushed) each with its newest release and
  a button to open it on GitHub, and the latest releases across them (each opens its page on GitHub). To have releases
  for every repository, the GitHub check now reads each one's release list (see below).
- **Up next to watch** (✓ = watched, with Undo), **From your feeds** (an episode plays), **Flashcards** (Study),
  **On this day** (a photo from this date years ago, or a favourite), **Bookmarks**, **What to cook**, **Snippets**
  (Copy), **Bucket list**, **Spin & Go** (bankrolls, only while Gamble is on), **Invoices to pay**, **Timers**,
  **Boards** (each board in miniature: notes in their colours, strings, cork), **Year progress**, **Storage & backup**.

### Built

- **How a widget gets its data** (`DashboardViewModel.cs`): a widget can read rows of its own inside the dashboard's one
  database call (`Load`), or from a service after it (`LoadAsync`); the Money widgets share one read of the ledger
  (`NeedsLedger`). Only widgets on the dashboard read anything. Adding one from the bar reads just its own part
  (`RefreshWidgetAsync`) — this also fixed the Money and Stocks widgets staying empty after being added. Refreshes asked
  for while one runs wait for one more round instead of running side by side.
- **Changing things from the dashboard** without a stale page undoing it: the shell can let go of a tab's page that
  isn't on screen after saving what it had pending (`INavigator.ForgetPageAsync`); "Watched", a bookmark's visit and a
  snippet's use count do that first.
- **GitHub releases for every repository**: the check reads `/repos/…/releases` for repositories not read yet, pushed to
  since, or not read for 12 hours — 6 a check without a token (within the 60 requests an hour), 40 with one — and skips
  those whose full details were just read. `ReleasesOf` takes whichever was read last; a new release found this way is
  announced (once, even when the details find it too). The GitHub tab's rows show the newest release for all of them.
- Spin & Go: the widget keeps what it worked out until Gamble's data changes (or the day turns, or 10 minutes pass), and
  `GambleService.LoadAsync` runs one at a time (its first run may make bankrolls).
- New controls: `ShareStrip` (the subscriptions' bar) and `BoardMiniMap` (`Controls/DashboardCharts.cs`).
- Flashcards opens studying a given deck (`FlashcardsStudy`).

### Problems hit and fixed

- The photo didn't show: a `Rectangle` inside the row-button style gets no size (the template doesn't stretch its
  content) — now a sized border painted with the picture.
- A name clash: the GitHub tab already had a `GitHubEventRow`.
- Git Bash turned a `// ----- GitHub -----` marker into a path (one slash lost), which shifted a splice by a character —
  caught at once and fixed by hand.

### Checked

- `--debug-v151-test` (new, about 50 checks, with `--debug-bindings`): every widget filled from made-up data and checked
  (amounts, order, colours of overdue and soon, another currency kept apart, net worth = the ledger's, which release wins,
  the photo drawn at its size…); none on by itself; a widget added fills in at once; three refreshes at once share one
  run; Watched + Undo while Watching holds its own copy (Watching reads it fresh afterwards); +100 on a goal; a 25-minute
  timer; Back up now; Study; the links into Money; Money private and hidden (its widgets step aside, not even in Add
  widgets) and back; Gamble off and on; screenshots light and dark, wide and narrow. ALL PASSED, no binding errors.
- The 16 earlier suites (dashboard, Money, 1.4.0, 1.4.3–1.5.0, privacy, modules, Gamble): all pass, no binding errors
  (the dashboard, privacy and modules suites print measurements, which look as before: the same 17 widgets by default,
  drag, resize, profiles). Then a last 1.5.1 run with the Spin & Go widget keeping its numbers until a game comes in
  (checked: a game added → read again).
- The published exe starts from a fresh data folder on the hidden desktop (still running after 20 s, no errors).
- An older 1.4.3 test used your Windows user name as a file name (a ".ovpn" file); renamed to a made-up one before
  the repository goes public with it.

### Not checked

- Anything against GitHub itself (the tests go nowhere online): the release lists are checked on made-up snapshots.
- Opening a bookmark (it opens your browser), Copy on a snippet (the clipboard) and playing an episode (sound) from the
  widgets — try them on your PC.
- The widgets with your real data, on the 3440-wide screen.

### Open items

- ~~Publish v1.5.1~~ — published by you the same day (10:34 UTC).
- Did "refine that section" mean the GitHub tab too? Its repository list now shows every repository's newest release;
  the widget has the lists with links.
- Ideas for later: "After 1.5.1" in `Possible feature addition.md` (free trials, price changes, widget settings…).

---

## 2026-11-16 — version 1.5.0: faster checklists, Mail and Videos on demand, F5, Watching like Games, vault sections and invoices, documents in Money, the starting hands report

### Asked

> "we are moving to 1.5.0
> lets remove the big grid for hands bucketlist, performence went down since we added it so we will remove it and ofser it as PDF report on demand across all sessions
> mails and videos on demand as well. lets add a shortcut to refreshsh and recall all tabs
> in watching i need another section not compleated
> in the files vault i need a new section where i can upload invoices. lets add some themed interfaces and
> from finances i will need option to link to a document in the vault
> overall performance optimization is needed - i was working on a checklist and it was slugish"

Asked back (three questions) and answered:
- Watching: "currently i am selecting the tag completed so if not checked consider it not completed. i look at them in
  tiles view and i just need additional section"
- Themes: "no new themed interfaces. i ment nameable sections for the files. for example antropic bills, electricity
  bills etc"
- Mail and Videos: "When I open the tab or press F5 (Recommended)"

Then, while it was being built: "watching view to be like the games. i can add and arrange", and "once done can you
post the release ?"

### Result

**Version 1.5.0** (the user asked for the minor step this time):
- **checklists are fast again** — in a checklist note of ~280 items a key took ~100 ms and ticking an item about a
  minute; now ~6 ms and ~10 ms (measured, below);
- **Mail and Videos check on demand** (opening the tab, F5), nothing in the background or at start-up;
- **F5** (and a ↻ in the top bar) refreshes every tab and checks mail, videos, feeds, stocks and GitHub;
- **Watching works like Games**: sections of your own on the board, rename/hide the built-in columns; the posters have
  **Not completed** and a chip per column and section;
- **the File vault has sections you name**, and sections for **invoices** with their details, a summary, a Calendar
  layer;
- **Money points at documents in the vault** (entries, bills, loans), and an invoice can record its payment;
- **the 1,326-hand grid left the bucket list**: a **PDF report** made on demand, from every session.

### Why the checklist was slow (measured first)

`--debug-v150-perf` (new) seeds 150 made-up notes and a checklist of 282 items, opens it and times each key until the
next frame has been drawn (layout and render included). On the code as it was:

| In a 282-item checklist note | Before | After |
|---|---|---|
| A key while typing | ~100 ms (grid of notes), ~73 ms (list) | ~6 ms / ~5 ms |
| Ticking a top item | ~60 s | ~11 ms / ~8 ms |
| Enter (a new item) | ~350 ms | ~23 ms / ~14 ms |
| Opening Notes again (150 notes) | ~1.1 s | instant (kept) |

Three causes, found by timing the pieces one by one (the profiler couldn't be installed):
1. **A hidden rich-text editor got every change.** The note editor has one editor for text notes and a list for
   checklists; the rich-text one was only hidden for checklist (and code) notes, but still bound to the note's content.
   Every change of the list rewrote the note's content, which made the hidden editor reload it: a failed attempt to read
   JSON as rich text, then the whole JSON as one paragraph in a spell-checked editor — ~200 ms each time. Now it's bound
   only for text notes.
2. **Ticking moved every item it passed, one by one**, and each move rewrote and re-serialised the whole list (and fed
   the hidden editor again): ~280 moves of ~200 ms. Now only the item and its sub-items move (a block move, one move per
   item in it), and a group of changes is dealt with once (`Batch`).
3. **Every key rewrote the note** (JSON, plain text, the card in the notes list with its preview items, a word count
   over the whole text three times). Now the list is written into the note when it saves (700 ms after the last change,
   or before anything reads it) — `PushItems`.

Also: a long animated list now glides only the rows in view (adding an item started two animations for each of the ~270
rows below it); Notes keeps its page while you're on other tabs (`IKeepAlivePage`); Videos reloads its list only when a
check brought new videos (it reloaded every video after every check); `Reorder.Apply` (new) puts a list in a new order
with the fewest moves (the items outside the longest run already in order move once each), used by checklist drags.

A measurement lesson: waiting for the dispatcher's *ApplicationIdle* took ~220 ms even with no change on the hidden
desktop (idle work goes one item per timer tick there), which first made everything look ~220 ms slower. The perf test
waits for the next frame's render pass instead (two `Loaded`-priority waits around `UpdateLayout`).

### Built

- **Mail and Videos on demand** — `AppSettings.OnDemandApplied` sets both check intervals to 0 once (0 = on demand, the
  new default); `MailService`/`VideoFeedService.OnDemand`, no timer then, only the badge counts from the database after
  unlocking. Opening Mail syncs when the last sync was over 2 minutes ago (`MailService.LastSync`), opening Videos checks
  the channels when the last check was over 30 minutes ago; Settings → Sidebar & online offers "When I open … or press
  F5" first, then the background intervals.
- **F5** — `ShellViewModel.RefreshAllAsync`: saves and reloads every page (`ReloadPagesAsync(all: true)`), then checks
  mail, videos, feeds, stocks and GitHub together (tabs that are hidden or private are skipped) and says what came in
  ("3 new videos · 1 new email"). The ↻ in the top bar, the palette's "Refresh every tab", the cheat sheet.
- **Watching** — `WatchCategory` (name encrypted, icon, colour, order) and `WatchItem.CategoryId`; a show in a private
  section is hidden with it (as Games). `WatchColumn`s: the four built-in ones (On hold and Dropped share one, as
  before), renamable and hideable (`WatchColumnNames`, `WatchHiddenColumns`), then your sections (`CategoryDialog`
  with `WatchIcons`). Moving into a section keeps the status; the details have a Section row; a card's menu has Move
  to…; the header counts by status.
- **The File vault's sections** — `VaultSection` (name encrypted, icon, colour, `IsInvoices`, order); a file's section is
  still its `Folder` (so Health's visits and older files keep working); every folder name in use becomes a section
  when the vault opens (`AdoptFoldersAsync`). Side panel: "Invoices & bills" (All invoices + invoice sections) and
  "Sections", each with a +; a section's right-click menu (edit, move up/down, invoices or not, delete — its files stay);
  drag a card onto a section. Adding files while "All invoices" is open asks which section.
- **Invoices** — `VaultFile.InvoiceJson` (encrypted) ↔ `VaultInvoice` (issuer, number, amount as invariant text,
  currency, dated, due, paid): the details panel's Invoice block, "Paid today", the cards' and list's amount and status,
  the summary over the section, the newest first. Calendar layer **Invoices** (due while not paid, red when overdue; the
  day it was paid).
- **Documents in Money** — `MoneyEntry/Subscription/MoneyLoan.VaultFileId`; `EntryDraft.VaultFileId`;
  `Services/VaultDocuments.cs` picks a file (invoices first, newest first; or adds a new one to a section) and describes
  one. The entry dialog's Document row (open = a temporary copy in its app), the 📎 on entry rows (opens the vault on
  the file with its preview: `VaultTarget`), a bill's Document row, a loan's Agreement. On the vault side: In Money
  (`Ledger.EntriesForDocumentAsync`), "Record the payment in Money" (`MoneyDocumentEntry`: the entry filled in and
  linked; the invoice marked paid that day once it's saved), "Link an entry…" (`EntriesNearAsync`: by amount and day).
- **The starting hands report** — `Services/Poker/SpinHandReport.cs` (HTML for A4 landscape: the won grid, the dealt
  grid, then hand by hand in two columns) → `HtmlPdf`; `SpinBucketPage.ReportData` builds it from every game
  (`SpinFilter()`: no period, buy-in, site or bankroll). `Controls/ComboGrid.cs` is gone; Cards' best/worst hands open
  a list of the hand's suits (a pick dialog; picking one opens the game it first won a pot in).

### Problems hit and fixed

- **The vault's reload could undo a change.** Adding files raises the vault's Changed event (a reload) and the page
  reloads after adding as well; the second reload read the database before an edit was saved and copied the old values
  back (lost invoice details in the test). Then deleting a section: a reload put the old section name back on the very
  object being saved on the database's thread, so the old name was written. Fixed three ways: reloads run one at a time,
  files changed during a reload keep their changes (`_touched`), and moving files between sections writes fresh copies
  by id (`FileVault.SetFolderAsync`). A first version of the one-at-a-time wait spun forever (awaiting a finished task
  continues at once, so "wait while a load is set" never ended) — it waits only for an unfinished one now.
- An F5 in the first full run took 8 s; the same steps alone took 0.3–0.5 s (start-up work still running then).
- A command name clash: `OpenDocumentCommand` on Money's sections base and on Bills (MVVMTK0023) → Bills' is
  `OpenBillDocument`.
- Found on the way: "Open" after saving a cheat sheet as a PDF did nothing (a file path went through the web-link
  helper) — `UiCommands.OpenFile`.
- Late fixes after the first full test: F5 leaves a page with something half-done alone (`PageViewModel.KeepOnRefresh`:
  Mail while a mail is being written) and Notes opens the note that was open again (`ReloadParameter`); trashing a
  checklist writes its last edits first (`PushItems`); "All invoices" has no section menu and takes no drops.
- In the test tools: the regression script's `{dir}\bindings.txt` had become `{dir}` + a backspace character (the
  Python-heredoc gotcha again), so the binding checks of the v149 and v1411 suites wrote nowhere; with them working, one
  v149 run failed its first Videos checks — the test looked at the page a fixed 800 ms after opening it. It now waits
  for the page to load and says how long that took (176 ms).

### Checked

- `--debug-v150-test`: ALL PASSED (the fewest-moves helper on 200 random orders; the checklist editor — the note
  written on save, the hidden editor fed nothing, a block move of 2 for an item with one sub-item, Enter, Backspace,
  Clear done, saved on leaving; code and text notes; on-demand settings, no timers, F5 reloading every page; Watching's
  sections, drag in with the status kept, the details' chips, rename/hide/show a column, move left, delete; the vault's
  sections from folders, an invoices section, two invoices dropped in, their details saved and encrypted on the drive,
  the summary, statuses, the Calendar layer, All invoices, move/rename/toggle/delete; Money: an entry filled in from an
  invoice and saved linked, the 📎 opening the vault with the preview, In Money, the invoice marked paid, linking by
  hand, a bill's and a loan's document; the report as a PDF of ~860 KB, the bucket list's button, no grid). No binding
  errors (`--debug-bindings`).
- `--debug-v150-perf` before and after (the table above).
- Regression (16 suites, one after another): all passed — v143, v145, files, money, privacy, modules, v1410, v149,
  v1411, v144, v14, dashboard (the same results as before; 147 shortcuts with F5), gamble, v146, v147, v148; v149 and
  v1411 again with their binding checks working: no binding errors. The final build: `--debug-v150-test` ALL PASSED
  (F5 reloads every tab in 0.4 s), no binding errors.
- Upgrades: a 1.4.11 database and four older test databases (files, v145, money, modules — made by 1.4.10/1.4.11)
  opened by 1.5.0 — the schema changes are only additions (3 VaultFileId, InvoiceJson, VaultSections, WatchCategories,
  CategoryId; plus 1.4.11's DeletedVideos for the older ones); the folder in use became a section ("VPN"), old files
  keep an empty invoice, old shows sit in their status columns, the bills, entries and loans have no document; every
  page opened at three window sizes without a binding error or anything in the log.
- The published app (`release\Satchel\Satchel.exe`, Release build) starts on the hidden desktop with an empty data
  folder (ran 20 s, made its database, nothing logged).
- Why the bills looked empty in one upgrade run: `--debug-v150-money-probe` and `--debug-v150-db-probe` (new) time the
  pages and log every database call (who asked, waited, held it — `DataStore.TraceHolders`, debug builds only). Money
  and its bills load in a third of a second; in three of four runs of the pages' order every page had its data within
  1.4 s. The one long hold is the Dashboard's first refresh at start-up: 0.7–0.9 s with the database's queries run for
  the first time (0.2 s after that); the pages opened meanwhile wait for it. The two slow runs (5 s holds, notes still
  empty after 17 s) didn't come back — the machine was busy (one was the first run after a build).

### Not checked

- The user's own data: how long their real checklists, notes and Spin & Go history take now (the numbers above are from
  made-up data on the hidden desktop, software and hardware rendering).
- Mail on demand with a real Gmail account (offline in the tests), and the background-interval choices.
- A real PDF invoice's preview in the vault (the test files are tiny made-up PDFs).
- The report from the user's real hands (made-up counts in the test; the 1.4.10 suite checks the data from simulated
  games).
- The new screens in the dark theme and other accents (looked at in the default light theme only).

### Open items

- **v1.5.0 is packaged but not posted.** The user asked me to post it; the GitHub CLI isn't installed, the browser
  tool can't upload more than 10 MB (the zip is 77 MB), and using git's stored GitHub sign-in for the API was refused by
  the permission check. The user decides: post it on github.com (step 9 in the instructions), say that I may use the
  stored sign-in, or set up the GitHub CLI once (`winget install GitHub.cli`, `gh auth login`) for
  `.\release.ps1 -Publish -SkipBuild`.
- The Dashboard's first refresh holds the database for most of a second at start-up (see Checked).
- Ask how the checklist feels on the other PC, and whether anything else is slow (with numbers if possible).
- Ideas listed in `Possible feature addition.md` → "After 1.5.0".

---

## 2026-11-15 (evening, into 11-16) — version 1.4.11: delete videos, clear the Downloads list, other sites' videos play right away

### Asked

> "for the videos i need to be able to delete videos. currently i have 1 in downloads that i want to clear"

Then, while the regression ran:

> "the suits part works so we can skip these tests"
> "i tried running clips from other sites. it loaded the clip but it could not be played until it gets downloaded"

### Result

**Version 1.4.11** (v1.4.10 was already on GitHub, published 17:37 UTC, checked read-only):
- any video can be **deleted**: the bin on its card, *Delete video…* in its menu, *Delete* under the player;
- the **Downloads list** has a button on each card that takes the download away and keeps the video;
- **other sites' videos play straight from the site**, no download needed (it used to be the only way);
- older bugs fixed on the way (below): Refresh on a playlist made all its videos again, and a downloaded video's
  menu could miss its delete line after a reload.

Packaged, not published, not committed.

### What was there before

- Videos had a `DeleteVideo` command that nothing used, and for a channel's video it only marked it watched (deleting
  the row would have let the channel's feed bring it back on the next check, as new).
- A downloaded file could be deleted only from the card's right-click menu, and that line showed only once the file had
  been checked as ready. A failed download could be cleared only from the Downloads header's ⋯ menu; a missing one
  only forgotten from the right-click menu.

### Decisions (my call)

- **Deleted means deleted.** The video's notes and places in playlists go with it, and so does its downloaded file (a
  file left behind would be an orphan in the downloads folder). The video's id is kept in a new table,
  `DeletedVideos` (encrypted, with the channel), so the channel's feed and a playlist's next check leave it out.
  Saving the video again yourself (a link, a board, Learning, bringing in a playlist anew) clears that.
- **Asked first** when Settings asks before deleting (on by default), and **always when there's a file**, since a file
  can't come back. Undo on the message that follows brings back the video with the same id, its notes and its places,
  but not the file.
- **In Downloads the bin takes the download away, elsewhere it deletes the video.** That's how a downloads list
  usually behaves (YouTube's own "Delete from downloads"). The button does what the card's state needs: cancel a
  download in progress, clear a failed one, forget a missing copy (nothing is deleted), or delete the file (asked
  first); its tooltip says which. The right-click menu has both, plus *Delete video…* at the bottom.
- Only the recorded file is deleted, never another copy with the same id elsewhere (one kept on purpose).
- The deleted list keeps only the id and the channel, not the title: a deleted video shouldn't leave more behind than
  needed.
- **Other sites' videos, played from the site.** The player already played downloaded files in a plain HTML5 video
  element; the same element plays a site's video address. So when you click one, yt-dlp is asked where the video is
  right now (`-J`, 3 s for Dailymotion, up to 15 s for the Internet Archive, with "Getting the video from …" over its
  picture meanwhile) and the player reads it from there. What it picks:
  - one file with picture and sound, up to 1080p, H.264 before HEVC (not every PC decodes HEVC), MP4/WebM (not Theora
    .ogv or .flv, which the engine can't read);
  - else the site's HLS list, the master one (the player picks the size and finds the sound). The Edge engine behind
    the player (version 157 here) plays HLS itself, so no player library was added;
  - else sound only, but only for a site with no picture at all (a podcast);
  - picture and sound as separate pieces (DASH, Bilibili) can't be played this way: the download is offered, as before.
- The address is kept 20 minutes (sites sign them and they expire); the one read when the video was saved is kept too,
  so the first play is immediate. If a video stops (an expired address), it's read again once and carries on at the same
  moment; if that fails, the player says so and offers the download.
- The site is told nothing about where the request comes from (no Referer: some refuse strangers), unless yt-dlp says
  it wants one, which is then added. The site's cookies are set for the session only (they go when Satchel closes).
- Downloading stays as it was, for offline.

### Built

- **Data**: `VideoDeleted` (`Models/Videos.cs`) in `AppDbContext.DeletedVideos`, with the Videos tab's privacy filter;
  the schema upgrader creates the table on start (after its usual backup).
- **Feed** (`VideoFeedService`): `KnownIdsAsync` = the videos you have plus the deleted ones (the feed skips them);
  `StoredIdsAsync` (the "it's private" check when saving a video, so a deleted one can be saved again);
  `DeletedIdsAsync`; `ForgetDeletedAsync`.
- **Videos**: `DeleteVideo` rewritten — asks, cancels a running download, closes the player or the mini player
  first, deletes the file, then in one save the notes, the places and the video go and the id is kept; the page's
  lists, counts and playlists follow; Undo. `RemoveDownload`, `ClearFailedDownload` (with `AfterFailureAsync`, also used
  by "Clear finished and failed"), `DeleteDownload` closes the mini player too. `Video.CanDeleteFile`,
  `RemoveDownloadTip`, `RemoveDownloadGlyph`. `VideoDownloadService.DeleteFileAsync` and `ClearJob`.
- **View**: the bin (or the Downloads button) on the card's bar, *Clear the failed download* and *Delete video…* in the
  menu, "Delete the downloaded file" and "Show in folder" shown whenever there's a file, *Delete* (red) under the
  player.
- **Other sites' videos** (`Services/Downloads/OtherSites.cs`): `Stream` (address, HLS or not, label, headers,
  cookies, when read), `PickStream`, `ReadCookies`, `StreamAsync`; `ReadAsync` keeps the stream from the same answer.
  `YouTubePlayer.LoadStream` (cookies into the session, the Referer onto the page's media requests, `StreamErrorCode`
  901; in the page, `loadStream` sets no Referer and YouTube's `load` puts it back). `VideosViewModel.Streams.cs`:
  `PlayingStream`, `StreamForAsync` (kept 20 minutes), `PlayFromSiteAsync`, `OnStreamError` (read again once).
  The player's label ("From Dailymotion · 1080p"), its "open it outside" button and the fallback name the site; the
  mini player takes a stream too; a downloaded file of another site that fails carries on from that site.
- **Ad blocker** (`WebViewEnv.AdBlock`): it answered every request its hook saw with "no content", which would have
  blocked the site's video once the player looked at media requests; it now refuses only real ad addresses (`IsAd`).
- **Tests**: `DebugAutomation.V1411.cs` (`--debug-v1411-test`, `--debug-v1411-online`).

### Problems found and fixed

- **Encrypted ids can't be matched in SQL.** `[Encrypted]` values get a fresh nonce every time they're written, so
  `ids.Contains(v.YoutubeId)` in a query finds nothing (the test shows 0 for a video that's there). Three places did
  that:
  - bringing in a playlist and **Refresh** on one: no video was ever found again, so every Refresh made all the
    playlist's videos again and added them to it once more (the playlist doubled each time), and a video you had from
    a channel came in twice;
  - Learning: a course's videos never showed as watched, and saving them could make copies.

  All three now read the ids and match them in memory (`VideosViewModel.MatchVideosAsync`, `StoredIdsAsync`).
  Duplicates already made aren't merged; that's an idea for later.
- **Download states after a reload.** When Videos reloaded (new videos from the feed) while its file check was
  running, the new rows were never checked: no badge, and the menu missed "Delete the downloaded file" until the tab was
  shown again. Possibly why the user couldn't clear their download. Now the rows keep what the last check found, and
  a check asked for while one runs goes round once more.
- "Clear finished and failed" marked a failed new try as downloaded without looking; it checks the file now.

### Checked

- `--debug-v1411-test` (with `--debug-bindings`): ALL PASSED, 0 binding errors (39 checks).
  - SQL finds 0 for an encrypted id that's there; the in-memory match finds it.
  - A channel's video: asked (the text says the channel won't bring it back), deleted from the database and the page,
    the new count drops; its id is in the feed's skip list, encrypted on disk; Cancel keeps it.
  - A saved video with two notes and a playlist place: not asked (confirmations off), all three gone; Undo brings back
    the same id, both notes and the place, and it's no longer marked deleted.
  - A video with a 200 KB file: asked even with confirmations off; the video and the file are gone.
  - The video playing: the player closes first, no error. A real MP4 playing from its file is let go and deleted.
  - The video in the mini player: the mini player closes.
  - A deleted video saved again comes back and isn't marked deleted.
  - Downloads: a queued one is cancelled, a failed one cleared, a missing one forgotten (nothing asked), a downloaded
    one asked and its file deleted — each video stays. The buttons' tooltips. "Clear finished and failed" shows a gone
    file as Missing. A reload keeps the states; a check asked for during a check goes round again.
  - Which stream (on made-up yt-dlp answers): HLS only → the master list; plain files → the MP4, not the .ogv, with
    the site's two cookies; files and HLS → a file, H.264 before a higher HEVC, only the Referer kept; DASH only →
    none; picture and sound apart → none; a podcast → the best sound; a lone file. The ad blocker refuses ads only.
- `--debug-v1411-online`: ALL PASSED.
  - A Dailymotion video (HLS only) saved and played straight from the site: 1920×1080, picture and sound decoded, time
    moving, no Referer sent, nothing downloaded; seeking to 2:00 works; the mini player takes over at the same moment.
  - An Internet Archive film plays from its MP4 (320×240), looked up when played ("Getting the video from Internet
    Archive…" over its picture).
  - A real public playlist (48 videos) brought in, then Refresh: still 48 videos and 48 places (no copies). One
    deleted, Refresh again: 47 and 47, the deleted one stays out.
- Screenshots looked at: the bin on a card, the question, the player's Delete with the Undo messages, the Downloads
  list's buttons (bin for a file, × for failed, queued and missing), a Dailymotion video playing (a frame of it, and
  the "From Dailymotion · 1080p" label), the "Getting the video…" message.
- Regression (before the second request): v1411, v1410, v149, v148, v147, gamble, v146, v14, v144, privacy, modules
  and money passed; the user asked to skip the rest (v143, v145, dash, files). After the player changes v144 ran again:
  all passed but one Learning check that ran just after midnight (a 40-minute timer started at 23:4x on Sunday, so
  "this week" was empty on Monday) — the clock, not this change.
- A 1.4.10 database started with 1.4.11: one change, the new `DeletedVideos` table, after the automatic backup.

### Not checked

- The user's real Downloads entry (what state it's in on the other PC); every state has a way off the list now.
- The sites the user tried their clips on (not named). Dailymotion and the Internet Archive were checked; sites that
  need a sign-in, or send picture and sound apart, fall back to the download.
- Dark mode.

### Open items

- The user publishes v1.4.11, clears their download and tries their clips again on the other PC (which sites?).
- If their playlists were refreshed in 1.4.9 or 1.4.10, they may hold copies of their videos ("Merge the copies" in
  `Possible feature addition.md`).

---

## 2026-11-15 (later) — version 1.4.10: every starting hand with its suits, the Heads-up and Cards views

### Asked

> "in spin and go if possible even more stats. in the bucket list i want a grid that is the cards + their suits +
> counters and wins. its going to be cool if i can try to get all possible starting hands"

### Result

**Version 1.4.10** (1.4.9 was already published on GitHub, so this is a new patch version):
- the **Bucket list** has a grid of **every starting hand with its suits** — all 1,326, with the dealt and won counts;
- two new Spin & Go views: **Heads-up** (how games end) and **Cards** (what you were dealt against the odds);
- six new **Board** tiles and two **Studio** groupings.

Packaged, not published, not committed.

### Decisions (my call)

- **"Cards + their suits" = the 1,326 exact hands.** The grid keeps the usual 169 chart (pairs on the diagonal, suited
  above, offsuit below) and draws each hand as a square of its suits. The row is the higher card's suit and the column
  the lower card's, spades first. A pair fills six of the sixteen squares, a suited hand the four on the diagonal and an
  offsuit hand the twelve around it, so the whole grid is the 52 × 52 of two cards.
  - "Won" means the hand won you a pot, as on the 169 grid.
  - Each hand shows its count of suits won ("9/12").
  - Dealt mode shows how often each hand came.
  - Three sizes: L draws the counts inside every suit when there's room.
  - The picked hand's suits are listed beside the grid with their counters and wins.
- **The data**: hand summaries go to **version 5**, which keeps for every hand:
  - your exact cards ("AsKh", the higher card first);
  - what you did, as one hex digit (took a pot, played it, saw the flop, showdown);
  - how many were dealt in.

  It also keeps:
  - how the flops you saw hit your cards;
  - your share of the chips when it got heads-up;
  - the first player out and who knocked them out (the biggest winner of that hand);
  - the players you knocked out;
  - who knocked you out, and the hand.

  Older summaries are worked out again once, in the background (the 1.4.8 mechanism). It now refreshes the views every
  20 s while it runs, so a long history fills in as it goes. The views say when hands are still waiting.
- **Heads-up against your chips**: with equal play, a stack wins heads-up about as often as its share of the chips. So
  "beyond your chips" is your heads-up win rate minus your average share when heads-up began.
- **Card luck**:
  - The odds are exact counts over the 1,326 hands and over every flop of the 50 cards left (19,600). A pair flops a set
    or better in 2,304, two suited cards a flush in 165 and a flush draw in 2,145, two different ranks a pair or better
    in 6,356 and two pair or better in 680. The test counts all of these over every flop.
  - "Above / below the odds" needs two standard deviations and 30 or more hands, else "normal".
  - Your hands' strength is the average of each hand's chance against a random hand (1.4.9's order). The normal range
    for that many hands is ±1.96 spreads ÷ √hands.
- **1.4.10, not a new 1.4.9**: v1.4.9 was already on GitHub (published 14:35 UTC, checked read-only). The updater
  compares versions as numbers, so 1.4.10 counts as newer than 1.4.9.

### Built

- **Data** (`Services/Poker/HandStats.cs`):
  - `HandSetSummary` v5 adds `HeroHoles`, `HeroMarks`, `Seated`, `Flops` (`FlopCounts` with the exact odds),
    `HeadsUpShare`/`With`, `FirstOut`/`By`, `HeroKnockouts`/`HeroKnocked` and `HeroOutBy`/`At`/`Hand`.
  - Helpers: `MarksAt`, `TookPotAt`, `SeatedAt`, `NetBbAt`.
  - `PokerText` adds `ComboText`, `ComboCards`, `Pretty` and the suit symbols.
- **Bucket list**:
  - `SpinBucket.Combos` / `CombosOf`, the records `SpinCombo` and `SpinComboHand`.
  - Three new items: all 1,326, every suit of one hand, all six pocket aces.
  - `Controls/ComboGrid.cs` is custom-drawn and cached, so hovering over 1,326 squares stays quick.
  - In `SpinBucketPage` the size and mode are kept (`SpinComboSize` in the settings) and `Pick(hand)` picks a hand.
  - The item groups moved into a two-column masonry below the grid.
- **Heads-up**: `Services/Poker/SpinEndings.cs`, `SpinHeadsUpPage` and `SpinHeadsUpView`.
  - 8 tiles and tables:
    - heads-up by your chips;
    - the first knockout;
    - when and how you went out;
    - who knocked you out and who you knocked out (both open Head to head);
    - games by length;
    - records;
    - your last exits.
- **Cards**: `Services/Poker/SpinCards.cs`, `SpinCardsPage` and `SpinCardsView`.
  - 8 tiles and tables:
    - what you were dealt, 12 groups;
    - on the flop;
    - waiting for…;
    - best and worst starting hands. A row opens that hand on the bucket list's grid (`GambleSpinsViewModel.ShowHand`).
- **Board tiles**: `huedge`, `knockouts`, `cardluck`, `combos`, `hushare`, `dealt`.
- **Studio groupings**: `huchips`, `firstko`.
- **Palette**: "Spin & Go: heads-up" and "Spin & Go: cards".
- **Tests**: `DebugAutomation.V1410.cs` (`--debug-v1410-test`), with a small Spin & Go simulator.
  - Three made-up players play to the end with 500 chips, blinds up every five hands.
  - They shove, raise, limp, call or fold by their cards' strength and depth, and bet made hands after the flop.
  - Side pots are shared out by hand rank.
  - It writes PokerStars hand histories and summaries and keeps the truth of each game: cards, pots, heads-up chips,
    knockouts and who took you out.

### Problems hit and fixed

- The 1.4.9 suite expected summary version 4; it now accepts 4 or later.
- The Cards view had no row command (a binding error in the log). Its best and worst rows now open the hand on the
  bucket list's grid.
- In the picked hand's list, "first won …" squeezed the counts out of sight; each row now has two lines.
- Labels were cut in Cards' flop table and "Waiting for…" headers. They're shorter now, and the verdict reads
  "normal / above the odds / below the odds".
- The upgrade check first failed only because Gamble caches summaries by their update time; the test now changes it, as
  the real upgrade does.
- A summary with hands but no screen name in it would have counted as "still being worked out" for ever. The note now
  counts only summaries from before 1.4.10.
- The heredoc-Python backslash trap struck twice: a `\n` in a C# string and a regression script's path. Both were fixed
  with the Edit tool.
- **Pull's time could go back to "Not pulled yet"** (the 1.4.8 suite caught it). A page reload that started just before a
  pull and finished after it brought back the bankrolls without the new pull time; the next reload put it right a moment
  later. The page now keeps its own last pull time (`GambleSpinsViewModel.PulledAt`), so an older reload can't undo it.
- The 1.4.8 suite counted 16 Board tiles to add; with the six new ones it's 22.

### Checked

- `--debug-v1410-test` (with `--debug-bindings`): ALL PASSED, 0 binding errors.
  - The exact-hand checks, and the flop odds counted over all 19,600 flops.
  - The v5 summary of a known hand history.
  - 160 made-up games (2,584 hands): every game's summary matched what happened, with 0 wrong. That covers cards, pots,
    heads-up chips and hands, knockouts, the first out, who took you out and your place.
  - Brought into the app, the grid's dealt and won counts matched the games for each of the 1,326 hands. The 169 and the
    1,326 agree.
  - Heads-up, Cards, the bucket items, the Board tiles and the Studio groupings matched the truth.
  - An older summary was worked out again to the same cards.
- Screenshots looked at: Heads-up (three screens), Cards (two), the grid at S, M and L (won and dealt) and the Board's
  new tiles.
- Regression: v149, v147, gamble, v146, v14, v144 (with a real yt-dlp download), money, files, v143 and v145 all passed.
  Privacy, modules and dash ran as usual (logs only).
- v148 first failed twice, then passed after the two fixes below.
- Packaged: `Satchel-1.4.10-win-x64.zip` (76.6 MB, sha256 8d7e38e4…ee36) and `release-notes-1.4.10.md`. The zip holds
  only the `Satchel` folder (8 files: no data, tools or recovery key), and the Release build has no warnings.

### Not checked

- The upgrade of the user's real history (thousands of tournaments worked out again in the background): how long it
  takes there, and the grid on their real hands.
- Dark mode, and the grid's L size on the 3440-px screen (the test window is 1600 wide, so its L cells stayed small).

### Open items

- The user publishes v1.4.10 and tries it on the other PC: the grid on their real hands, Heads-up and Cards.
- Next ideas: the top section "After 1.4.10" of `Possible feature addition.md`.

---

## 2026-11-15 — version 1.4.9: Spin & Go bankrolls, streaks, the hand bucket list, Their style, GitHub, Bookmark groups, Videos tabs and playlists

### Asked

> "ok on bookmarks lets add some groupings. also some additional customization on the link card + button on the card to
> go directly to the link / for the videos i want to be able to add another tabs. like profiles. also in videos and
> music to bring in full playlists / can downloads work on other sites as well ? can i bring in videos from others sites
> as well / can we add more tabs on the spin and go section. something to see my best streaks and my worst streaks. for
> the hands wining/losing table, i also thought of something a bit stupud but a hand bucketlist as a different tab.
> overall i use the spin and go section alot. the session currently does not make sence so we may need to restructure
> it a bit. insteat of session lets open a object that start with amount. we can have multiple objects. each have its
> own data and own links to folders. i want to record the withdraws here as well. maybe add more tabs and more options.
> additional dayly stats with played games, win percentages etc"

During the session: "in the heads up section i see "Their Style" can we expand this ?" and "can we make a new tab where
i can connect my github profie somehow ? i want to monitor my projects and repos".

### Result

**Version 1.4.9**: Spin & Go is built around **bankrolls** (an amount to start, deposits, withdrawals, bonuses,
corrections, its own folders and screen names; Money gets the transfers, fees and bonuses), with new **Bankroll**,
**Days**, **Streaks** and **Hand bucket list** views and a much deeper **Their style** in Head to head. A new **GitHub**
tab watches the user's repositories. **Bookmarks** has groups, card looks and an open button on every card. **Videos**
has tabs like profiles, whole playlists and videos from other sites; **Music** brings in whole playlists. Packaged, not
published, not committed.

The answer to "can downloads work on other sites": yes, through the same yt-dlp — checked signed out on 2026-11-15
(yt-dlp 2026.10.26): Dailymotion, the Internet Archive and Bilibili read; Dailymotion sends streams, so it needs FFmpeg
to save; Vimeo and Reddit now want a sign-in for every video; TikTok blocked the test post by country. Copy-protected
(DRM) video can't be saved at all.

### Decisions (my call)

- **Bankrolls over sessions**: a bankroll is what you pick and see; sessions stay underneath (a game still belongs to a
  session, a session now to a bankroll) because Money's links, limits, the Time view and older data use them. The first
  load makes one bankroll per site from the sessions there are, named after the site, with 1.4.8's Pull folders and
  screen names; a session without a bankroll later joins its site's open bankroll. Import picks the bankroll by the
  screen name in the files and asks when none matches.
- **The balance** = start + deposits − withdrawals (one still on its way has left the site already) + bonuses +
  corrections + the games. Fees don't change the site's balance; they're counted on their own.
- **Money**: a deposit or withdrawal with a Money account picked is a transfer — only when the site has its own account
  in Money (otherwise its results already land in the user's account and a transfer there and back would change
  nothing); fees are money out (linked by the move's id below zero), a bonus is income in the site's account, a
  withdrawal on its way waits, corrections stay in Spin & Go. Locked in Money like the game results.
- **Variance check**: the bankroll's own results resampled — 2,000 runs of the next 1,000 games, seeded so the numbers
  don't change between visits; the chance of being up, of going broke and the 10th–90th percentile range.
- **Streaks**: the chance of a run worked out exactly (a recurrence, not a simulation); the longest run to expect in n
  games is log(n·(1−q)) / log(1/q).
- **Bucket list**: hand summaries go to version 4 with each hand's "feats" (the made hand by the river, the flopped
  hand, double knockouts); older summaries are worked out again in the background, as in 1.4.8. 40 items in five
  groups plus goals of your own (kept in Gamble's encrypted settings, as are hidden items).
- **Their style**: the 169 hands ordered by a seeded simulation against a random hand, used for the estimated ranges;
  24 habits compared with the pool of all opponents at the user's tables (z-scores; coloured at |z| ≥ 1.64 with 8 or
  more chances); a style needs 20 hands.
- **GitHub**: the public REST API with a generic user agent ("Satchel/1.4.9"); a token is optional (private
  repositories, Actions, visits, and the contribution calendar through GraphQL), stored encrypted and sent only to
  api.github.com; the last answer is cached encrypted so the page opens at once; a timer (15/30/60 minutes or off)
  announces new stars, releases, failed runs and new repositories (not while the tab is private). Tab bit 35.
- **Bookmarks**: a group is the existing folder; its colour, icon, order and folding live in an encrypted setting; the
  drag uses the shared drag-and-drop behaviour; a card's own look is a few new columns on the bookmark.
- **Videos**: tabs are rows of their own; channels, groups, saved videos and playlists carry the tab (none = the first
  tab); a private tab hides all of it through the query filters. A video only in a playlist stays out of All videos.
  Another site's video gets an id of Satchel's own ("dailymotion-x5kesuj") so notes and downloads work as for YouTube;
  it plays only from its downloaded file.
- Sites that want a sign-in were left alone: using the browser's cookies is the user's call (in the ideas list).

### Built

- Spin & Go: `Models/Gamble.cs` (SpinBankroll, SpinBankrollMove), `Services/Gamble.cs` (bankrolls made and adopted,
  moves, delete with undo), `Services/Poker/SpinBankrolls.cs`, `SpinStreaks.cs`, `SpinBucket.cs`, `PlayerStyle.cs`,
  `HandStats.cs` (feats, version 4), `SpinImport.cs` (into a bankroll), `Services/LedgerLinks.cs` (moves in Money),
  `ViewModels/SpinPages149.cs`, `GambleSpins.cs`, `GambleViewModel.cs`, `SpinRivals.cs`, `Dialogs/BankrollDialogs.cs`,
  `Controls/SpinCharts.cs` (StyleMap, clickable heat cells), views `SpinBankrollView`, `SpinDaysView`,
  `SpinStreaksView`, `SpinSessionsView`, `SpinBucketView`, and the bankroll strip and grouped picker in
  `GambleSpinsView.xaml`.
- GitHub: `Services/GitHubService.cs`, `ViewModels/GitHubViewModel.cs`, `Views/Pages/GitHubView.xaml`, registered in the
  shell, privacy bits, shortcuts and the command palette.
- Bookmarks: `Models/Bookmarks.cs`, `ViewModels/BookmarksViewModel.cs`, `Dialogs/BookmarkCardDialog.cs`,
  `Views/Pages/BookmarksView.xaml` (rewritten).
- Videos and Music: `Models/Videos.cs` (VideoTab, VideoPlaylist, VideoPlaylistItem, other sites),
  `ViewModels/VideosViewModel.Tabs.cs`, `VideosViewModel.cs`, `Views/Pages/VideosView.xaml`,
  `Services/YouTubePlaylists.cs` (rewritten), `Services/Downloads/OtherSites.cs`, `VideoDownloadService.cs` (other
  sites' formats), `Services/MusicService.cs`, `MusicViewModel.cs`, `WebService.PostJsonAsync`.
- Tests: `DebugAutomation.V149.cs` (`--debug-v149-test`, `--debug-v149-online`); the 1.4.8 Pull test now goes through
  a bankroll.

### Problems hit and fixed

- **YouTube changed its playlist pages twice.** The videos now come as `lockupViewModel` (the old reader found none),
  and — found by the online test at the end — the token for the next 100 moved into a `continuationItemViewModel`, one
  level deeper, so long playlists stopped at 100. Both layouts are read now; an offline check covers each.
- The 1.4.8 regression failed twice with "The vault is locked": moving the Pull folders into bankrolls made Pull open
  the New bankroll dialog, the test waited on it and the idle auto-lock locked the vault. Fixed by taking 1.4.8's folders
  into the first bankroll and making Pull work per bankroll.
- Test expectations of my own, fixed in the test: Money counts that included the first bankroll's bonus; undo gives
  the moves new ids (as everywhere in Gamble); no tips under 20 hands is right, so the style is also checked on a
  made-up calling station with 300 hands.
- **The 1.4.7 regression caught a real gap in the bankroll import:** a game logged by hand in a session that had no
  bankroll yet wasn't matched with the same game from the file (the searches for twins and host sessions looked only
  at the bankroll's own sessions), so it counted twice and the file's games made a session of their own. Sessions
  without a bankroll now count as the import's bankroll and join it.
- The 1.4.3 regression expected exactly 8 overview tiles with Net first; the overview now starts with the bankroll's
  Balance (and Today) on purpose, so that check finds the 1.4.3 figures by name now.
- The 1.4.5 regression missed six reminders: it calls the reminder check directly, but a check the timer had started
  was still running (the call then returns at once), and it looked after a fixed 300 ms. A busier start-up made that
  race show. The test now waits for the running check first; the reminders themselves were fine.
- **Found once Windows was unlocked for a while (real screenshots and a binding log):**
  - Twelve sections that should hide when empty never did (a Visibility binding on a `ContentPresenter` reads the
    content, not the page): the bankrolls table and the variance check in Bankroll, Head to head's month-by-month and
    biggest pots, GitHub's releases, runs, issues and commits — and four older ones from 1.4.7 / 1.4.8 (Buy-ins'
    comparison and shared pools, Countries' styles, Games' all-ins). Now `ContentControl`s; the binding log is clean.
  - "Winning days in a row" counted an even day (net 0) as a winning one; Days counts it as even. Now it's neither.
  - With a single bankroll there's no "Every bankroll" card, so nothing was selected: no Balance on the overview and a
    one-row table instead of the bankroll's own page. A single bankroll is now selected by itself.
  - Pull wrote the whole bankroll back after importing, which could put back an older copy — losing the screen names
    the import had just learned — and a reload during the import didn't see the pull's time yet. Pull now saves only
    the time, before importing.
  - GitHub's "watching" showed the star count (GitHub's `watchers_count` is the stars under an old name); only the
    real watcher count is shown now, when GitHub gives it.
  - The playlist bar (Play, Refresh) sat above the playlist's title; it's under it now.

### Checked

- `--debug-v149-test`: 9 parts, 97 checks, ALL PASSED — the last run with `--debug-bindings`: 0 binding errors (13
  before the fixes above).
- `--debug-v149-online`: ALL PASSED — a 450-video slice of a long public playlist read through five pages, a Music
  playlist (48 songs), GitHub's public `octocat` (8 repositories, a repository's commits and issues; 35 of 60 requests
  left), a Dailymotion and an Internet Archive video read with yt-dlp; Vimeo answered that it wants a sign-in.
- Regression after the fixes: v148 (70 checks, now also "the screen name stays after a pull"), v147 (75), gamble,
  v146, v14, v144 (with a real yt-dlp download), money, files, v143 and v145 — ALL PASSED; privacy, modules and dash
  ran as usual (logs only, no errors).
- Real screenshots, taken while Windows was unlocked for a while, looked at: Bankroll, every bankroll, Days (a day
  opened), Streaks, Sessions, Bucket list, Head to head, the overview, Bookmarks with a group and a card of its own
  look, a Videos tab, a playlist, and GitHub connected to `octocat`.
- Packaged: `Satchel-1.4.9-win-x64.zip` (76.4 MB, sha256 726b8d6e…03d6) and `release-notes-1.4.9.md`; the zip holds
  only the `Satchel` folder (no data, tools or recovery key).
- No trace of the user's real screen name anywhere in the repository (checked against their own hand histories).

### Not checked

- The new dialogs (a bankroll, a deposit or withdrawal, a bookmark card's look, a Videos tab) and Their style itself
  (below the fold in the captures) were checked by their view models, not seen; nothing in dark mode.
- The upgrade of the user's real 1.4.8 data (one bankroll per site from their sessions, their folders and screen
  name) — only made-up data here.
- A whole download from another site (FFmpeg isn't set up in the test build, and the Internet Archive file is large);
  the download plan for other sites is checked offline.
- GitHub with a token (private repositories, Actions, visits, the contribution calendar) — only the public profile.
- Dragging bookmark cards with the mouse (the drop itself is checked through its command).

### Open items

- The user's feedback on 1.4.9 from the other PC, with their full history: the bankroll(s) made from their sessions,
  a withdrawal, Money's transfers if PokerStars has its own account there.
- Publishing 1.4.9 (the zip is ready); committing and pushing as before (fix `.gitignore`'s `Data/` first).
- A look at the new dialogs and the dark theme.

---

## 2026-11-14 (afternoon) — version 1.4.8: Pull from folders, the Board, the Studio, more hand statistics

### Asked

> "ok this is amazing. i want to be able to set up folder paths for both type of files and a button to pull in fresh
> files. maybe a couple of more views 1 of withch tiled so i can araange it as i like and 1 with more customizations for
> the visuals. overally it looks stunning so far"

During the session: "also if possible extend the hands statistics". Later, with the summary of a game just played:
"i just had a 10$ game ... there ate a few changes on bigger multipliers", and "also lets add a view where i cna clit a
user that i have alot of games with and see more stats between us".

### Result

**Version 1.4.8**: Spin & Go reads its **folders** with one click (**Pull in new files** — only new or changed files),
has a **Board** (tiles you move, size, add and hide) and a **Studio** (charts you design, save and pin to the Board),
the **Hands** view goes much deeper, a **Head to head** view shows everything between you and one opponent, and big
pools shared with 2nd place (80% / 20% at 10×) are handled everywhere. Packaged, not published, not committed.

### Decisions (my call)

- **Pull**: two folders (summaries, hand histories) in Gamble's encrypted settings; either kind of file is read from
  either folder, subfolders too. A file index (path → size and last write, encrypted as `gamble.spinfiles`) means a pull
  reads only new or changed files. Files are opened shared (PokerStars keeps the current hand history open and appends
  each hand); a hand without its summary block isn't finished and waits for the next pull. A pull saves straight away
  (no preview) and says what came in; the preview stays for "Bring in files". "Find PokerStars' folders" looks for
  `PokerStars*` folders with `HandHistory` / `TournSummary` in the local app data and program folders. Optional pull when
  Spin & Go opens.
- **Board**: built like the Dashboard (masonry columns, drag with the nearest-spot rule, corner grip in whole columns
  and 10 px steps, double-click to fit), 29 built-in tiles in four groups plus every saved Studio chart; the layout
  (keys, columns, heights) in `AppSettings.SpinBoard`. A table row on the Board opens its player, country or game.
- **Studio**: 19 measures × 26 groupings × 9 kinds; a grid takes a second grouping; options: colour (the chart palette,
  no purple) or green / red by result, values, grid lines, rounded bars, biggest first, running total, smoothing, the
  break-even or zero line, top N, at least N games, height. Specs in `AppSettings.SpinCharts`; a pinned chart is a
  `chart:<id>` tile, and deleting the chart takes its tile off.
- **Hands, version 2 of the counts**: new counters per player (fold to 3-bet, 4-bet, limp reactions, isolation, big-blind
  defence, per-street seen / aggression / facing a bet / folding, check-raise and donk on the flop, won when the flop was
  seen, won without a showdown), and for you: first-in actions and calls of all-ins by stack depth and hand (the range
  grids), blind levels, showdowns by made hand, chips and all-in luck hand by hand, who shoved in each all-in. Hands
  stored by 1.4.7 are worked out again from their kept text in the background (once, then cached).
- **Shared pools** (the $10 game: 1st 80%, 2nd 20%, your 2nd place paid $2). The reader already took every place's
  prize, so net was right. What assumed winner-takes-all: logging by hand (shared only from 100×, as typed in a pay
  table) and the luck-free results. Now: the splits are learned from complete summaries (`SpinPayouts.Seen`), shown in
  Buy-ins, and used to log by hand when there's no pay table of your own; `Spins.SplitFrom` is 10 and a new pay table
  row starts from 10× at 80 / 20 / 0. Luck-free: the average pool (2.76× at $1) is shared out by place with the share
  of all prize money each place got (`SpinPayouts.Shares`), starting from 100 winner-only games so one big pool in a
  few games doesn't swing it; break-even = (1 − pool × Σ share × your rate at 2nd, 3rd) ÷ (pool × 1st's share). With
  only winner-takes-all pools both stay exactly as before.
- **Head to head**: summary version 3 adds `VersusCounts` per opponent. The chips between you come from the pot cut in
  layers (a side pot per all-in), each layer shared by the players still in by what they collected, top layer first —
  so for every hand the chips between you and each opponent add up to your result. Also: pots you both put chips in,
  showdowns and all-ins between you, heads-up hands, answers to each other's single raise (fold / call / re-raise),
  all-in and c-bet, the hands they showed down against you and shoved with, the biggest pots, the big blinds hand by
  hand. The view lists players met 3+ times (a search finds anyone), opens the one you met most, and shows results
  from the summaries next to everything from the hands; their counts sit beside yours with them and yours overall.

### Built

| Area | What changed |
|---|---|
| Pull | `SpinImportService`: `ReadShared`, `FreshFilesAsync`, `RememberAsync`, `FindPokerStarsFolders`, `UpgradeHandSetsAsync`; `ParsedHand.Complete`; `GambleSettings.SpinSummaryFolder / SpinHandFolder / SpinPullOnOpen / SpinLastPull`; `GambleViewModel.PullSpinFilesAsync`, `EditSpinFoldersAsync`; `SpinFoldersDialogViewModel`; the Pull button, the "Pulled … · folders" line, palette entry. |
| Hands | `HandStats` (counters, `OpenCounts`, `CallCounts`, `ShowdownCounts`, `HandSetSummary.CurrentVersion = 2`), `SpinPeople.Hero` (ranges, levels, showdowns, chips), `SpinHandsPage` (more tiles, streets, table sizes, levels, equity buckets, showdowns, chips line, range grid with kind and depth), `HeatGrid.Sequential`, `ProfitChart.Unit`. |
| Board | `ViewModels/SpinBoard.cs` (tile contents, `SpinTile`, `SpinBoardPage`), `SpinBoardView` (+ resize handlers), content templates in `GambleShared.xaml`. |
| Studio | `Services/Poker/SpinChartSpecs.cs` (`SpinChartSpec`, `SpinMetrics`: measures, groupings, series, grid, donut, table, starters), `Controls/StudioChart.cs`, `ViewModels/SpinStudio.cs`, `SpinStudioView`. |
| Shared pools | `Services/Poker/SpinPayouts.cs` (`Shares`, `Seen`, `TableFor`, `PriorPool`); `SpinRow.PlaceShares` / `LuckFreePrize`, `SpinGroup.BreakEven` / `SharedPrizes`; `SpinStats` luck-free; `Spins.SplitFrom` 10, `SpinSplit` defaults; `SpinBuyInsPage.SharedPools`. |
| Head to head | `VersusCounts`, `VersusPot`, `HandStats.Transfers`, `HandSetSummary.Versus` (version 3); `SpinPeople.Rival` / `RivalStat`; `ViewModels/SpinRivals.cs` (`SpinRivalsPage`, `RivalDetail`, `RivalItem`), `SpinRivalsView`; Opponents' Head to head button; palette entry. |
| Tests | `DebugAutomation.V148.cs`: `--debug-v148-test <dir>`. |

### Problems hit and fixed

| Problem | Cause → fix |
|---|---|
| Board tiles with a donut failed to draw | `DonutChart.CenterCaption` wasn't a dependency property, so it couldn't be bound → now it is (also `ResultBars.Unit / ZeroLabel`, `HeatGrid.Square / CellText / Sequential / MaxCell`, `ProfitChart.Unit`). |
| The "add a tile" and "start from" chips failed | The app's `Chip` style is for toggle buttons → toggle buttons (Board) and chip radios (Studio). |
| The Studio's title was blank without a name | → the name it would get (e.g. "Win rate by hour of the day"). |
| "No exchange rate yet" after every pull (offline) | → once a run. |
| With 5 games, one 10× pool made 2nd place look like 11% of all prize money (break-even 35.8%) | → the shares start from 100 winner-only games (break-even 36.2% again). |
| Chart axes on small amounts read "1$, 1$, 0$, −1$, −1$" | Ticks were rounded to whole numbers → small steps keep a decimal. |
| The 1.4.5 test relied on a new pay table row being "from 100×: 80 / 12 / 8" | → it checks the new 10× default, then types its 100× row in. |
| The 1.4.3 suite failed in one regression run (no page came back) | The vault was locked mid-run (Windows lock) → passed on its own. |

### Checked

- Console harness on your files: 396 checks (the new counters on real hands, every counter within its chances on every
  hand and player, hand-by-hand chips adding up; the $10 summary with both prizes; four side-pot cases; on all 51 real
  hands the chips between you and each opponent add up to your result).
- `--debug-v148-test`: Pull (three new files, a hand still being written left for later, nothing new the second time,
  the grown file read again with its third hand, a file held open by another program read, the folders dialog and an
  invalid folder), 240 made-up games for the views; Hands (a version-1 summary worked out again, the new counts on
  made-up hands — isolation, showdowns by hand, who shoved, the views' new tables, ranges by kind and depth); Board (the
  starting 13 tiles all drawn, arranging, adding two tiles, sizing kept, a tile taken off and back in the list, the layout
  read back, reset, a player opening from a Board table); Studio (all six series kinds, a running total ending at the
  net, a donut adding up to every game, a 7 × 24 grid, a table, horizontal bars, saving, pinning, a starter, deleting a
  pinned chart, all 19 × 26 measure-grouping pairs drawing); Shared pools (a made-up 10× game paid 80 / 20 with you
  2nd: $2 counted, the split learned, the shares and break-even formula, Buy-ins' table, logging by hand pays 2nd $2 at
  10× and nothing at 3×); Head to head (exact counts against two made-up opponents over three hands — +15 bb each way,
  2 heads-up hands, pots 1–1, a raise folded to, a shove called, ATo shown and shoved — the list, the one met most
  opened, search, the detail's tables and grid, the button from Opponents, the palette). Screenshots looked through.
- Your real files in a throwaway copy: 5 games (with the $10 one), 51 hands, every view including Head to head.
- Regression on the hidden desktop: the 1.4.8, 1.4.7, Gamble, 1.4.3, 1.4.5, 1.4.6, privacy, modules (with seeds), Money and
  Dashboard suites all pass (the 1.4.3 luck-free check now expects the shared-pool rule; one run hit the Windows-lock flake).

### Not checked

- The real PokerStars folders on your PC (none on this one) and a pull while the client is writing — simulated by
  growing a file and holding it open.
- Dragging tiles with the mouse (the arrangement logic is the Dashboard's, tested before; the Board's drag isn't
  simulated here).
- Dark themes for the Board, Studio and Head to head.
- Head to head with many real hands (your files so far hold 51; the counts are checked hand by hand).
- Pools above 10×: how PokerStars splits 25× and up isn't in your files yet — each split is learned when one comes in.

### Open items

- Publish v1.4.8; set the folders on the other PC (Bring in files → Folders for Pull → Find PokerStars' folders), Pull,
  arrange the Board, try the Studio and Head to head — and say what you'd like changed.

## 2026-11-14 — version 1.4.7: Spin & Go from PokerStars files, statistics in seven views

### Asked

> "ok lets wotk on the spin and go parsers … here are some games … here are som game hands
>
> i want as much detailed statistic as possible. maybe even multiple views
> i will be bringing files in batches. detect duplicates
> i want to see general statistics per buy in wit lots of details
> round the buy in $0.92/$0.08 USD = 1 USD
> i want to see enemy player statistics. by countries statistics
> overall as much details you can gather
> hands and games batches are separate. games are more important for now"

During the session: "detect time when i am more succesfull, day etc. GO DEEP".

The files: 4 PokerStars tournament summaries (TS…, $0.92/$0.08 Spin & Go, 2× and 3× pools: two wins, a 2nd, a 3rd —
the 3rd saved while the others were still playing) and their 4 hand histories (51 hands, a side pot, 9 all-ins).

### Result

**Version 1.4.7**: Spin & Go reads PokerStars **tournament summaries and hand histories** — files, folders or drops, in
batches, with duplicates, updates and hand-logged games handled — and shows the statistics in **seven views**: Overview,
Buy-ins, Time, Opponents, Countries, Hands, Games, with period / buy-in / site filters. The sample files import
cleanly (4 games, 51 hands, one session). Not published, not committed.

### Decisions (my call)

- **Games come from summaries; hands are their own batch.** A game is a summary (place, prize, pool, every player with
  country); hands are stored per tournament (the text Brotli-compressed and encrypted, plus everything worked out from
  them) and joined to the game by site + tournament number, whichever comes first.
- **Duplicates**: the same tournament (site + number) or hand (number) is kept once; a later, more complete summary
  (final places) updates the game; a hand-logged game matching an imported one (same place, pool, buy-in, within 20
  minutes) is replaced by it, in its own session; games played while a hand-logged session ran join that session.
  Summaries saved while you're still in the game (no place yet) are left out until they come back finished.
- **Sessions** for imported games: games closer than 30 minutes (Goals & pay tables) form a session; tables at once
  = the most games overlapping.
- **Buy-in as people say it**: the game keeps the exact total ($0.92 + $0.08 = $1.00) and the fee; labels and grouping
  round within 2% ("$1").
- **Currency**: games keep the site's currency (USD); Spin & Go shows that currency; Gamble's session amounts (totals,
  monthly limit, Money) are converted with the day's Yahoo close (cached encrypted as `gamble.fx`, works offline);
  without a rate yet they count 1:1 and are fixed later.
- **Times** from the files' Eastern time (DST-aware) to the PC's clock (the client writes Moscow time; Eastern time is in brackets).
- **Break-even and luck**: the site's average pool = players × prize part (3 × $0.92 = $2.76 = 2.76×) → break-even
  36.2%; "luck-free" = every win paying the average pool. Time findings compare **win rate** (a two-proportion z-test,
  ≥ 20 games on each side): the pool is luck, winning is mostly you. Also by the day's volume and the game's number
  in the day, and heads-up: how often you reach it and how often you win it.
- **Hands**: VPIP, PFR, limps, opens and open shoves, 3-bets, steals and folds to steals, calls of shoves, c-bets and
  folds to them, aggression, WTSD / W$SD, bb/100; by position (3-handed / heads-up) and effective stack; 169 starting
  hands; all-in equity (exact for ≤ 2 cards to come, 12,000 sampled boards otherwise, side pots by contribution
  layers) → all-in luck and a chip-EV win rate.

### Built

| Area | What changed |
|---|---|
| Readers | `Services/Poker/PokerText.cs` (site time zones, amounts, cards, roman levels), `TournamentSummary.cs` (`PokerStarsSummaryReader`), `HandHistory.cs` (`PokerStarsHandReader`: blinds, antes, actions, streets, side pots, finishes, shown cards), `Equity.cs` (7-card evaluator, pot-layer equity). |
| Hand stats | `Services/Poker/HandStats.cs`: `PlayerCounts`, `CardCounts`, `AllInRecord`, `BigPot`, `HandSetSummary`; positions, per-hand facts, per-tournament summaries. |
| Import | `Services/Poker/SpinImport.cs` (`SpinImportService`: read, check, import in one transaction; summaries worked out in parallel), `GambleFx.cs` (daily rates, manual rate). |
| Model | `PokerGame.Site` (encrypted), `.Currency`, `.DetailsJson` (`PokerGameDetails`: buy-in parts, pool, players with country / place / prize, completeness, last hand); new table `PokerHandSet`; `GambleDetails.Imported / GamesCurrency / FxRate / GamesStake / GamesReturn`; `GambleSettings.SpinHeroNames / SpinSessionGap`; `AppSettings.SpinView`. |
| Statistics | `Services/Poker/SpinAnalysis.cs` (`SpinRow`, `SpinGroup` with Wilson range and edge, every breakdown, the day × hour grid, findings, swings), `SpinPeople.cs` (opponents, countries, regions, your hands), `Countries.cs` (codes and regions). |
| Views | `GambleSpinsViewModel` rebuilt around a view switcher and filters; `ViewModels/SpinPages.cs` and `SpinTables.cs`; views `SpinBuyInsView`, `SpinTimeView`, `SpinOpponentsView`, `SpinCountriesView`, `SpinHandsView`, `SpinGamesView`; the import preview `SpinImportDialogViewModel`; controls `Controls/SpinCharts.cs` (`StatGrid` sortable table, `ResultBars`, `HeatGrid`); the page takes dropped files and folders (`FileDropTarget` folders). |
| Gamble | Session amounts from games via `GambleService.Recompute` (converted, imported sessions take their times and tables), `FixMissingRatesAsync`, deleting a session removes its hands (Undo restores), the games CSV has site / currency / length / opponents, the palette's "Bring in Spin & Go files". |
| Tests | `DebugAutomation.V147.cs`: `--debug-v147-test <dir>` (75 checks, made-up names only) and `--debug-spin-real <dir> --debug-spin-files <folders>` (real files into a throwaway copy, screenshots). Console harness for the readers (122 checks on your files, outside the repo). |

### Problems hit and fixed

| Problem | Cause → fix |
|---|---|
| The game type read as "USD Hold'em No Limit" | The hand header regex took the first capitalised word after the buy-in → a list of game names. |
| Hands brought in before their summary didn't join the game when both were in the same folder later | Already-known hands skipped the linking step → games without hands are linked to stored hands afterwards in every case. |
| The running total's axis showed € for dollar games | The chart took Gamble's currency → the analysis' currency. |
| Narrow tables cut their headers ("ur win %") | Columns now try tighter padding, then shortened headers with "…", then shrink together. |
| A summary saved while still playing would count as a loss | Skipped (no place yet), counted in the preview. |
| Hands of a private session's game could show as "without a game" | `HandSetInfo.HasGame` from every game incl. hidden ones. |

### Checked

- Readers on your 8 files (console harness, 122 checks): buy-in $1 (0.92 + 0.08), pools 2× / 3×, places and countries,
  "still playing", Moscow time → this PC's clock, 51 hands, chips add up to zero in every hand, a side
  pot, positions, VPIP / PFR / 3-bet logic, equity against a 400,000-board sample.
- `--debug-v147-test` (75 checks, all passed): hands before summaries, a folder with another file in it, the preview, 4 games in 2
  sessions, partial → final summary update, the same files again (nothing doubled), a hand-logged game replaced and
  another joining its session, a typed rate ($7 → 6.30 €), a still-running summary left out, delete + Undo with hands;
  240 made-up games (mornings 25%, evenings 50% won) — the findings flag both as strong; buy-ins, tables, runs,
  opponents, countries, hands, chip-EV win rate; every view with screenshots, an opponent and a game opened, search,
  the $5 and this-week filters, links between the views (a player in a game, a country), the preview of nothing new.
  Import of 240 games 0.1 s, analysis of 246 games 26 ms (Debug build). In Release your 8 files read in 12–25 ms and
  their hands (with 9 all-ins' equity) are worked out in about 65 ms.
- Your real files through the app (`--debug-spin-real`): 4 games, 51 hands, 1 session, every view looked through.
- Regression (hidden desktop): gamble, v143 (Spin & Go logger), v145, v146 (Gamble → Money), privacy, modules (with
  seeds), money, v144, v14, files, dash — all passed. v145 failed once half-way with "The vault is locked": Windows locked
  the session (Satchel locks with Windows, test runs too); run again, it passed.

### Not checked

- **Exchange rates online**: the tests ran with online features off (rates typed in); the Yahoo USD→EUR history is the
  same call Stocks uses.
- Files from other PokerStars clients (languages other than English, .es / .fr / .it euro tables), Spin & Go Max, big
  shared pools in real summaries, play money — written to the format, not tried on real files.
- Thousands of real games (speed was measured on 246; the analysis is in memory, each view rebuilt on change).
- Dark themes for the new views.

### Open items

- Publish v1.4.7, bring in your files on the other PC (Bring in files → A folder…), and tell me what you'd like more of.
- Next steps are in `Possible feature addition.md` (Spin & Go files and statistics): watching the PokerStars folders, a
  hand replayer, a push / fold check, notes on players, more sites and languages.

## 2026-11-13 (afternoon) — version 1.4.6: Stocks, Gamble and Stocks in Money, the Gmail rate limit

### Asked

> "the gambling sessions should create items in the money. only the result value with locked sums in money so if
> something neet to be changed it should be changed within the gamble session. In the monny section it should be
> assigned to account.
>
> I want to make a Stocks trading tab. i have no experience in trading so i am not sure what i need there (i will be
> researching it ). i just know i need feeds. device the tab with the best practices in your opinion that make sence for
> this app. in any case we should link it to the mony tab. we can make a specific account to be assigned if that will
> ssave interactions"

During the session: "i hooked up gmail but seems there is an issue" — a toast: *Gmail: Quota exceeded for quota metric
'Total Query Cost' and limit 'Units per minute per user'*.

### Result

**Version 1.4.6**: a **Stocks** tab (watchlist, practice money, broker portfolios, trades with reasons, holdings, news
feeds, your rules and a check of your money, a stock's own page with charts), **Stocks and Gamble in Money** (locked
entries owned by their tab; Money picks the accounts), and **Gmail pacing** so a new Google Cloud project's lower limit
isn't hit. Packaged by `release.ps1` (zip 74.5 MB, SHA-256 `14b7a4cd…12f3`, the 8 app files, no data), ready to publish
as `v1.4.6`. Not published, not committed.

### Decisions (my call, as asked)

- **One rule for both links**: the other tab owns the amount, date and description; Money only chooses where it goes.
  Changing the account in Money applies to every result of that site (Gamble) or portfolio (Stocks), past and future —
  no per-entry overrides to drift.
- **Gamble**: one entry per settled bet or session = its net result (win = money in, loss = money out), nothing while
  open or running, nothing for a zero result. Category "Gambling" (in and out, so a budget nets wins against losses);
  the site is the payee. Account: the site's own (Setup → From other tabs, or the entry's dialog), else "Results go to",
  else Money's default. Existing results are brought in on the first unlock, with one note pointing to the choice.
- **Stocks in Money (the "specific account")**: a broker portfolio gets an Investments account made for it. Buying isn't
  spending, so only a sale's gain or loss, dividends, interest and fees are entries; money in / out are transfers from
  / to the account picked on the trade ("outside Satchel" = a balance change not counted as income). The account's
  balance is then cash + what the shares cost — exactly Stocks' book value — and Money's net worth adds the shares'
  gain at today's prices (kept on the portfolio by the price updates). Practice portfolios never touch Money.
- **Best practices for a beginner** built in: practice money first, a pre-buy checklist of your own rules, a warning when
  one stock passes 10% of a portfolio (funds exempt), the reason for every trade, checks from Money before investing
  (emergency fund, expensive debt, card balance, spending vs income), a basics cheat sheet and three learning links, no
  advice anywhere ("examples to look at, not advice" for the index funds shown in search).
- **Feeds**: Yahoo Finance RSS per ticker (Google News by name when Yahoo has none — ETFs) plus market feeds
  (MarketWatch and CNBC on, Seeking Alpha and Investing.com one click away), hourly; a News section with unread,
  stars and filters.
- **Prices**: Yahoo's public chart endpoints, no key: batch quotes (`v7/finance/spark`, 20 a request), a year of daily
  history with dividends and splits (`v8/finance/chart`), search (`v1/finance/search`), exchange rates (`USDEUR=X`; the
  lev through the euro at 1.95583 — Yahoo has no USD/BGN any more). Pence → pounds. Every 15 min while open, history
  every 12 h. `quoteSummary` and `v7/quote` need a crumb → not used (no earnings dates; a stock's own "date to watch").

### Built

| Area | What changed |
|---|---|
| Model | `Models/Stocks.cs`: `StockPortfolio` (practice / real, `MoneyAccountId`, starting cash, the valuation `MarketValueText` / `CostValueText` for Money), `Stock` (symbol, name, currency, type, watchlist flag, notes, alerts, target, date to watch, `QuoteJson` = `StockQuote`, `HistoryJson` = `StockHistory`), `StockTrade` (kind Buy / Sell / Dividend / Deposit / Withdrawal / Fee / Interest / Split, shares, price, fee, rate, total in the app's currency, transfer account, note), `StockNewsItem`, `StockFormat`. `MoneyEntry.GambleEntryId` / `StockTradeId`, `EntryKind.Gamble` / `Stocks`. `TabBits.Stocks` (1 << 34); query filters (a private Stocks tab hides its Money entries and values too). |
| Logic | `Services/StockMath.cs`: `Replayer` (average cost, splits, buys beyond the recorded cash count as money from outside), `HoldingsValue`, `DayChange`, `Curve` (daily value vs money put in, weekly beyond 400 days), `TradeTotal`. `Services/MarketData.cs` (Yahoo + feeds). `Services/Stocks.cs`: `StockSettings` (rules, checklist, limit, interval, feeds), `FxBook`, `PriceBook`, `StockData`, `StockService` (timers on unlock, refresh, alerts, valuation, news with pruning, targeted column saves). |
| Money links | `Services/LedgerLinks.cs`: debounced passes on Gamble / Stocks changes and privacy changes, plus one on unlock; compares everything and fixes what differs (orphans removed, `IgnoreQueryFilters` throughout); settings in SecureValue `money.links` (site → account, default account, categories). `LedgerData.Portfolios` / `Unrealized()` / `MarketValue(account)`; net worth includes the shares' gain. Money: `EntryRow.IsLocked` + dice / chart mark, `LinkedEntryDialogViewModel`, no copy / delete for linked entries, Setup → *From other tabs* (default account, category, each site, each portfolio), Accounts: "Shares at today's prices" and "worth … today" on the broker account, Overview's net-worth caption. CSV import turns Gamble / Stocks kinds into ordinary entries. |
| Stocks page | `StocksViewModel` (side panel: Buy / Sell / Watch / Cash menu, sections, portfolios, the price status), sections in `StocksSections.cs` (Overview, Watchlist with drag order, Holdings with the mix, Trades by month with the year's sums and CSV, News with sources, Plan with rules, limit, interval, portfolios, Money checks, learning), `StockDetailViewModel` (chart 1D–5Y with your buys / sales and target, facts, position, notes saved as you type, alerts and date, trades, news), dialogs in `StockDialogs.cs` (search with examples, trade with checklist / top-up / limit / rate / result of a sale, portfolio with a new Money account, a stock's notes and alerts). Views `Stocks*.xaml`, `StockDetailView.xaml`, `StocksShared.xaml`, `StockDialogs.xaml`; charts `Controls/StockCharts.cs` (`PriceChart`, `ValueChart`, `Sparkline`, `RangeBar`). |
| Everywhere | Nav item Stocks (Keep, after Money), start page, palette (buy, watch, practice, news), shortcuts, search (stocks, trades by their reason), calendar layers `stockdates` and `trades` (history), Stocks widget (opt-in), cheat sheet "Stock market basics" (`template:stocks` opens it from Plan), Gamble → Limits "In Money" card. |
| Gmail | `GmailPacer` (per account: 50 units a second, burst 100, costs per call), rate-limit answers (429, and 403 with a rate or quota reason) wait as long as Google asks (else 2, 4, 8, 16 s), then a plain message and a minute's pause; 4 header fetches at a time instead of 8. |
| Tests | `DebugAutomation.V146.cs`: `--debug-v146-test <dir>` (81 checks) and `--debug-v146-online <dir>` (real Yahoo / feeds, 10 checks). |

### Problems hit and fixed

| Problem | Cause → fix |
|---|---|
| Gmail "Quota exceeded … Units per minute per user" | Google Cloud projects made since May 2026 allow 6,000 units per user a minute (100 a second) instead of 15,000; the first sync fetched message headers 8 at a time (5 units each) and gave up after two short waits → the pacer above. |
| A past-dated foreign trade didn't get its exchange rate | `new DateTimeOffset(localDate, TimeSpan.Zero)` throws on a local date → the day as an unspecified-kind date (found by the online test). |
| Tags typed on a linked entry undid an account move | The whole entry was saved with the account it had before the move → only the Tags column is written. |
| "Poker · Poker" for a session without details | → "Poker session". |
| The year-range bar showed only its dot | Its track used `SegmentBrush`, which is the card colour in light themes → `TrackBrush` / `StrokeBrush` like the meters. |
| A buy or sale dot outside the price chart | The y range came from the closes only → your trade prices in the range are included. |
| The Stocks category picker empty before any result | → shows the category that will be used (Investments / Gambling). |
| Top-up money defaulted to the Cash wallet | → the account money came from last time, else a current account; the broker's own account isn't offered. |
| "1 sales", "0 € more went out than came in" | Plurals; the spending check skips a month with nothing in it, and an even month says "Nothing left over". |
| The Money links' first pass ran 250 ms after unlock instead of 2.5 s | Setting a running `DispatcherTimer`'s `Interval` restarts it, so the start delay was undone at once → the tick puts the short debounce back. The Gamble pass also set Money up (categories, accounts) at every first unlock → only when Gamble has results. |
| The 1.4.1 Money test and the 1.4.4 Mail check failed on fixed waits | The PC was busy (Docker's VM, about 30% CPU): Money's first load took 3.3–4 s, then 0.37 s on a quiet moment. Timed with and without the new 1.4.6 services: no difference (3.9 / 4.0 s, 3.3 / 3.4 s), and Mail, unchanged since 1.4.4, was slow the same way → the tests now wait for the data (and log how long it took) instead of a fixed time. |

### Checked

- `--debug-v146-test`: 81 checks, all passed — the portfolio arithmetic (average cost 55.10, the sale's 73.50, cash 654,
  fees, splits, money from outside, practice money, the value curve, today's move), Yahoo's JSON (pence, empty closes,
  dividends), exchange rates incl. the lev, number formats, Gmail's rate-limit answers and the pacing (20 calls at once,
  the next 10 in about a second, a pause respected); Gamble → Money (only settled results, amounts, dates,
  descriptions, the Gambling category, default account, settle / edit / delete / undo follow, a site's own account incl.
  any spelling, the default moving the others, private, locked rows, refused delete, the dialog moving every result of a
  site, tags kept, CSV import, Setup's list, Gamble's card); Stocks → Money (five entries — two transfers, the gain, the
  dividend, the fee; none for buys or practice; the account's balance 1,480.50 = cash + cost; valuation 900 / 826.50 →
  net worth +73.50; the account card "worth 1,554.00 € today"; delete / undo; moving the portfolio's account; a private
  Stocks tab hiding it all); the pages (side panel, tiles, curve, mix, watchlist moves and ownership, holdings and the
  limit, trades and the year's sums, news unread, plan rules and checks, a stock's page with 3 trades on its chart, the
  buy dialog: price, total, top-up from the last source, checklist refusal, saving buy + money in; practice; the
  portfolio and search dialogs; a ticker used as typed; calendar layers; search by a trade's reason; the dashboard
  widget; Money → Accounts). Screenshots of every page and dialog looked through.
- `--debug-v146-online` (real internet, only public tickers sent): search, a 4-symbol batch quote with a made-up one left
  out, USD→EUR now and a month ago, a year of AAPL (251 days, 4 dividends), five days in 30 minutes, 20 Yahoo headlines,
  adding SAP.DE online, a full price update, 50 headlines fetched.
- Regression (hidden desktop): `--debug-v145-test`, `--debug-v144-test` (with the stand-in video), `--debug-v143-test`,
  `--debug-v14-test`, privacy, modules (with seeds), files, dash, `--debug-money-test`, `--debug-gamble-test` — all
  passed (Money and 1.4.4 after the waits above).
- The sell dialog (all 35 shares offered; 5 at 70 "Makes 60.50 € (+20.9%)") and a stock's alert / target saved without
  touching its prices: 81 checks in all.

### Not checked

- **Gmail against your real account**: the pacing and the plain message are tested on their own; whether Google still
  complains with your project's limit needs your PC (a first sync now takes about 10–15 s instead of a burst).
- **Real trades with a real broker**: the statements (fees, the broker's own exchange rate) can differ from what the
  dialog suggests; the total field is what counts and can be typed.
- Dark themes for the new pages; very narrow windows.
- The news feeds' long-term reliability (Yahoo's public endpoints are unofficial and can change).

### Open items

- Publish v1.4.6 and check on the other PC: Gamble's old results land in Money (one note), the Gmail sync, a real buy.
- Ideas for Stocks (a broker CSV import, an earnings calendar, a dividend calendar, a tax summary per country, rebalancing
  hints, more charts) are in `Possible feature addition.md`.

## 2026-11-13 — version 1.4.5: everything with a date on the Calendar, Health, Skills, new reminders, the quick wins

### Asked

> "ok lets see what we have on the list for upgrades"
>
> "ok the quick wins seems ok. Bills on the Calendar, and loan payment reminders - basically everything assosiated with
> date should end on the callendar with options to filter out
>
> btw all till the last one are released
>
> from the big items we can do Health and Skills"

Checked on GitHub before starting: v1.3.0 to v1.4.3 and "V1.4.4" are published (the updater's version parser takes the
capital V).

### Result

**Version 1.4.5**: the Calendar shows every dated thing from every tab, each kind with its own switch; new reminders
(loans, saving goals, expiring files and cards, new episodes, medicine, visits, the study streak); the **Health** and
**Skills** tabs (Skills fed by Learning's courses); and all the quick wins from the list: folding checklists (notes and
board cards) and dragging a parent with its sub-items, board align and distribute, File vault rename on the card, Spin &
Go pay tables and goals, the Learning study goal, recipe amounts in words, dragging sidebar tabs between groups (with a
group icon and colour), new-episode refresh in Watching, Sheets find and replace, and renaming or hiding the Games
columns. Packaged by `release.ps1` (zip 73.9 MB, SHA-256 `80f09bac…820b`, the 8 app files, no data), ready to publish
as `v1.4.5`. Not published, not committed.

### Built

| Area | What changed |
|---|---|
| Calendar | `Services/CalendarFeed.cs`: `CalendarLayer` (key, title, glyph, colour, tab, history or not), `DatedItem`, `Collect(db, from, to, layers, currency)` for bills and payments, loan instalments (`Instalments`, the schedule from the loan, paid ones skipped), saving goals, project due dates and milestones, countdowns, bucket list, expiring files / cards / tokens, episodes (`ParseAirdate`), courses, visits, skill milestones; history layers: journal, study and practice, workouts, cooked, played. Settings `CalendarLayers` keeps only what differs from the default (`-bills,+journal`); a private tab's layer is left out. `CalendarViewModel`: the feed for the visible window, *From your tabs* / *What you did* switches, right-click → *Show only this*, All · None; `OccurrenceKind.Item` (not draggable, opens its tab), done items struck through. Today and the dashboard's Up next use the same feed. |
| Reminders | `ReminderService` now takes `HealthService` and `EpisodeService`: medicine at each dose time with *Taken* on the toast, a refill nudge every 3 days while low, visits (the chosen time before, and on the day), loans (`RemindDays` on the loan, empty = 3 days), saving goals a week before, expiring files and cards (Settings → General: 30 days by default, then a week, then the day), new episodes on air day, the study streak in the evening (20:00 by default). `FirstTime(key)` over `RemindedKeys` so a restart doesn't repeat one. Toasts can carry an action. |
| Health | `Models/Health.cs` (`HealthEntry` with `Kind` weight / sleep / workout / blood pressure / heart rate / steps and encrypted values, `Medication` with times, weekdays, stock and refill level, `MedicationDose`, `HealthVisit` with kind, doctor, place, notes, results and a File vault file, `HealthTarget`, `HealthUnits` kg / lb), `HealthService` (today's plan, taking a dose, adherence from the day it started), `HealthViewModel` + `HealthView` (overview with tiles and charts, weight, sleep, workouts, blood pressure & more, medicine, visits; log buttons), dialogs in `HealthDialogs.cs` / `HealthSkillsDialogs.xaml`, Health widget. |
| Skills | `Models/Skills.cs` (`Skill` tree with starting minutes, weekly goal, next step, notes, colour, emoji; `SkillPractice`; `SkillMilestone`), `SkillMath` (levels at 0, 3, 10, 25, 50, 100, 200, 400, 700, 1000 h; a finished course counts at least its estimate), `SkillsViewModel` + `SkillsView` (cards, tree, detail: progress, next step, milestones, sub-skills, linked courses, practice incl. the sub-skills' with their names; a timer kept in settings), `SkillDialogs.cs`, Skills widget. `Course.SkillId` + the course dialog's *Counts towards a skill*. |
| Quick wins | Checklists: `ChecklistTree.UpdateFolding` / `MoveWithChildren`, `IsCollapsed` saved with the note, fold arrows in the note editor and on the board's live checklist card, Fold all · Unfold all. Board: `AlignSelected` (left, centre, right, top, middle, bottom) and `DistributeSelected` (h / v) in `BoardViewModel.Select.cs`, gliding, one Undo. File vault: rename on the card (click the selected card's name or F2; typing the file name clears the own name). Spin & Go: `SpinPayTable` (fee, shared pools from a multiplier up, per site or for all), break-even win rate, `SpinGoals` (games a day / week), stop-loss and a break every N games. Learning: `StudyGoal` (minutes a day or hours a week, streak by days or weeks), goal dialog. Recipes: `RecipeMath` plurals and words ("an onion", "half a lemon", "2 × 400 g cans", "a pinch" kept). Sidebar: drag a tab onto a tab or a group's name, a group's icon and colour. Watching: `EpisodeService` refreshes the episode lists of shows you watch at most every 20 h (online features on), keeping what you'd watched. Sheets: find / replace bar (Ctrl+F / Ctrl+H, match case, whole cell, all sheets, values and formulas, one Undo for Replace all). Games: rename or hide built-in columns (`GameColumnNames`, `GamesHiddenColumns`). |
| Everywhere | `TabBits` Health (1 << 32) and Skills (1 << 33); privacy cascades (a private skill hides its practice and milestones); search for medicine, visits and skills; palette commands; Insights charts (weight, sleep, exercise, practice); auto-diary lines; `LineChart` `Unit` / `GoalValue` dependency properties and `AutoRange` (three round ticks); the bar chart keeps labels apart; nav items Health and Skills under Track; three widgets (Expiring, Health, Skills). |
| Tests | `DebugAutomation.V145.cs` (`--debug-v145-test <dir>`); the screenshot helper lays out the page before capturing. |

### How it works — notes for the next session

- **One feed for dates**: anything new with a date belongs in `CalendarFeed.Collect` (a layer key, `DatedItem` with the
  page and id to open). Calendar, Today and Up next pick it up; the layer appears in the side panel by itself.
- **History layers** (journal, study, workouts, cooked, played) are off by default; turning one on writes `+key`.
- **Reminders don't repeat**: each has a key (`loan:12:2026-11-15`…) stored with the day in `RemindedKeys`; old keys are
  pruned by their date.
- **Health values** are encrypted text (`ValueText`, `Value2Text`, `Value3Text`), parsed for charts; weight is stored in
  kg and shown in the unit chosen under *Goals and units*.
- **Skill hours** = own practice + linked courses' study + starting minutes + sub-skills' totals; a parent's practice
  list shows the sub-skills' sessions too.
- **The practice timer** (like Learning's) is kept in settings (`SkillTimerSkill`, `SkillTimerStart`), so it survives a
  restart; under a minute isn't logged.

### Problems hit and fixed

| Problem | Cause → fix |
|---|---|
| Two `WeekdayToggle` classes | The event editor has one → the medicine dialog's is `DoseDayToggle`. |
| Health and Skills pages didn't load | The `CardHeader` style is local to Today → copied into both pages. |
| Logging a workout crashed its row | A TwoWay binding on a read-only text in a trigger → `Mode=OneWay`. |
| The weight chart ignored its unit and goal | `LineChart.Unit` was a plain property → dependency properties `Unit` and `GoalValue`, plus `AutoRange`. |
| Weight ticks 77.5 · 81.3 · 85 | → three round ticks with the data inside (75 · 80 · 85). |
| "Ibuprofen" instead of "Took Ibuprofen" | `StringFormat` doesn't apply to a button's content → `ContentStringFormat`. |
| A medicine added today: "1 of 14 taken in two weeks" | Counted 14 days back → from the day it started or was added. |
| "12 13" crowded under the sleep chart | A step label didn't leave room for the last label → it does now. |
| A hidden Games column made the board throw | `.First` → `FirstOrDefault`. |
| Board checklist rows uneven | The fold arrow's minimum size → `MinWidth` / `MinHeight` 0, centred. |
| A parent skill said "Nothing logged yet" | Its time came from a sub-skill → sub-skills' practice listed with their names. |
| The milestone toast showed a black block | WPF draws 🏁 without colour → a plain title. |
| Build warnings in `SkillsViewModel` | A field read outside its pragma and an unused flag → fixed (0 warnings). |
| A multi-day range ran into its title in the agenda ("Sun, 22 Nov – Mon…Conference") | The 130 px column had no gap → 150 px, a 12 px gap, trimmed with the full range as a tooltip. |
| The 1.4.4 test failed without the download tools | Its stand-in video was linked on a copy the Videos page didn't use (and it expected 480p from a 360p file) → linked in the database, the page reloads, the size check follows the file. The shopping-list check now expects "2 cucumbers". |
| Test side | Only 4 toasts stay on screen (the test records them as they come); encrypted names can't be compared in SQL (by Id); SimMouse needs `SimMouse.Prepare(window)`; a live board card needs `Kind = StickyKind.Live`; shots taken mid-glide or before layout (the fold gap, the agenda, the study goal) → the test waits and the capture lays out first. |

### Checked

All on the hidden desktop with throwaway data.

- `--debug-v145-test` (**all passed**, 180 checks, light and dark (`graphite`) themes, **no error log**): recipe plurals
  (16 cases), study goals and nudges, skill levels, pay tables and break-even, checklist folding and moving, layer
  choices, loan instalments, medicine plans, sleep parsing, episode refresh merging, Sheets find / replace / undo; the
  feed puts each seeded item on its layer; the agenda with bills off, only episodes, all back; every new reminder
  (bill, loan, goal, expiry steps, episode, medicine with *Taken*, refill, visit, study); Health (weight in kg and lb,
  sleep, a workout, blood pressure, a medicine taken from the toast, one taken when needed with Undo, a visit booked,
  reminded the day before and marked done); Skills (tree,
  practice levelling the parent, a linked course counting 2 h then 6 h when finished, milestones, next step, the timer);
  vault rename; Spin & Go goals and pay tables in a session; Games columns renamed and hidden; checklist fold in notes and
  on a board card; board align and distribute with Undo; dragging sidebar tabs with a simulated mouse; group icon and
  colour; Watching's new episodes; search, palette, the three widgets, Insights.
- **Regression** (same build): `--debug-v144-test` (all passed, with a ready-made video standing in for the download:
  played offline from the file with sound and picture, seeking, moved / missing / found, delete), `--debug-v143-test`,
  `--debug-v14-test`, `--debug-files-test` and `--debug-money-test` all passed (Money failed once on its fixed 2.2 s
  wait for the page, then passed); `--debug-privacy-test` (shown / hidden / shown again), `--debug-modules-test` with
  seeds and `--debug-dash-test` — no exceptions, as before.
- **Upgrade**: two databases made by 1.4.4 (one with every module seeded, one with mail, recipes and courses) opened with
  this build. The schema upgrade added `Courses.SkillId`, `MoneyLoans.RemindDays`, the Health tables and the Skills
  tables; Dashboard, Today, Calendar, Health, Skills, Learning, Money, Watching, File vault, Notes, Gamble, Games and
  Sheets opened with nothing in the error log.
- Debug build 0 errors, 0 warnings; the Release build by `release.ps1` too; no control characters in the sources.

### Not checked

- TVmaze's episode refresh against the live site (the merge was checked with a fake refresh), reminders across a real
  evening (times were faked), real mouse drags and the rename click on the user's PC, Health and Skills in a narrow
  window, a visit's results file going into the File vault.

### Open items

1. ~~Publish v1.4.5~~ — published by the user on 2026-11-13; update the other PC and try it there.
2. From before: connect Gmail for real, commit and push (main is still 1.3.0; fix the `.gitignore` `Data/` line first),
   code signing, .NET 10.

---

## 2026-11-12, night — version 1.4.4: Mail (Gmail), Snippets & prompts, Recipe book, Cheat sheets, Bucket list & countdowns, Learning, video downloads, sidebar groups

### Asked

> "ok lets build the gmail connection. **Snippets & prompts** tab, **Recipe book**, **Cheat sheets**, **Bucket list &
> countdowns** and **Learning**
> For videos => option to download the video ==> separate downloads folder not encripted. since the data will be moved
> constantly ==> exception handling for missing files"
>
> "i also need a shortcut to expand colapse the mane with the tabs. ctrl + `. also obtion to define the groupings in the
> main pane"

Asked before fetching code from outside: yt-dlp (22 MB) and QuickJS (2 MB) from their GitHub releases into the session's
temp folder, to download one short public video and check the joined MP4 — the user answered "Yes, test it".

### Result

**Version 1.4.4** with six new tabs (Mail, Snippets & prompts, Recipe book, Cheat sheets, Bucket list & countdowns,
Learning), video downloads in Videos, and sidebar groups of your own with Ctrl+` (any layout: the key under Esc).
Packaged by `release.ps1` (zip 73.2 MB, SHA-256 `6b1c67e0…f1b0`, the 8 app files, no data), ready to publish as
`v1.4.4`. Not published, not committed.

From the web (for the decisions below):

- **yt-dlp needs a JavaScript runtime for YouTube** since late 2025 (Deno by default; Node or QuickJS when named with
  `--js-runtimes`) — [yt-dlp wiki: EJS](https://github.com/yt-dlp/yt-dlp/wiki/EJS),
  [GIGAZINE](https://gigazine.net/gsc_news/en/20251113-yt-dlp-required-deno-javascript-runtime/). FFmpeg builds for the
  optional step: [yt-dlp/FFmpeg-Builds](https://github.com/yt-dlp/FFmpeg-Builds).
- **Google sign-in for a desktop app**: the system browser, a loopback redirect on a random port, PKCE —
  [OAuth 2.0 for native apps](https://developers.google.com/identity/protocols/oauth2/native-app). `gmail.modify` is a
  *restricted* scope ([Gmail scopes](https://developers.google.com/gmail/api/auth/scopes)): a shared Satchel client id
  would need Google's security review, so each user makes their own Google Cloud app (free; test users or "published,
  unverified"). In *Testing* mode refresh tokens expire after 7 days
  ([Unipile](https://www.unipile.com/google-oauth-refresh-token/)) — the setup dialog suggests publishing the app.

### Built

| Area | What changed |
|---|---|
| Mail | `Models/Mail.cs` (`MailAccount`; `MailMessage` with addresses, subject, snippet, bodies, headers and attachment list encrypted, labels plain as `,A,B,` for queries; cascade). `Services/Mail/GoogleAuth.cs` (browser sign-in, `TcpListener` loopback on a random port, PKCE S256, state, `access_type=offline`, refresh, revoke; refresh token and the Google app in `SecureValue`s), `GmailApi.cs` (profile, send-as, labels and counts, list, metadata 8 at a time, threads, attachments, batchModify, trash / untrash, send raw, history with a 404 → full-sync fallback; MIME walk with charsets and inline parts), `MimeText.cs` (RFC 2047, building mail with UTF-8 headers and attachments, reply / forward text, HTML → text, cleaning, the conversation page, held-back pictures), `MailService.cs` (accounts, a sync timer, first sync inbox 60 / sent 25 / starred 25, history afterwards, a copy pruned to 4000, new-mail notifications, unread badge, open / modify / send / search). `WebPreview`: `AllowScripts`, `BlockRemoteContent`, `LinkClicked`, user-initiated navigation only. `MailViewModel` + `MailView` (accounts and folders, one row per conversation, reader, compose with suggestions and attachments, keys, narrow layout), `GoogleSetupDialog` (six steps with console links, reads the client JSON), `MailSignInDialog`, Mail widget, search, palette, Settings rows (check every N minutes, notifications, show pictures). |
| Snippets & prompts | `Models/Snippets.cs` (kinds; blanks `{{name}}`, `{{name:default}}`, `{{name|a|b}}`), `Services/CodeHighlighter.cs` (27 languages, blanks highlighted, `CodeView.Code` / `.Language` attached properties, no purple), page: filters by kind / language / tag, cards or list, detail panel (edit ↔ highlighted, fill in the blanks, *What you'll copy*, Copy, Copy and open for five AI sites), duplicate, delete with Undo, examples, Markdown export. |
| Cheat sheets | `Models/CheatSheets.cs` (the text format and `CheatSheetParser`: keys / commands / terms / notes, `Win+← / Win+→` as keycaps, backticks for commands with `|` in them), `Services/CheatSheetTemplates.cs` (10 sheets), Satchel's sheet from `Shortcuts.All`, page: sheets list, masonry sections, search in one or every sheet, click to copy, edit with live preview, columns, one-page landscape PDF (`HtmlPdf.SaveAsync(…, landscape)`). |
| Recipe book | `Models/Recipes.cs` (`Recipe`, `RecipeCook`), `Services/RecipeMath.cs` (fractions, mixed numbers, ranges, scaling, metric ↔ US, step timers, ISO 8601 durations), `Services/RecipeImport.cs` (schema.org `Recipe` JSON-LD, `@graph`, `HowToSection`, Open Graph fallback), page: filters, servings and units, ingredient ticks, step timers (`TimerService`), *I cooked it* (history, rating), cook mode (keys, keeps the screen awake), Shopping list → Tasks, PDF, import from a link, `RecipeDialog`, `CookedDialog`. |
| Bucket list & countdowns | `Models/Bucket.cs`, page: quick add, categories, to do / done / all, cards, detail panel (status, kind, date or year, place, notes, colour, photo), ideas dialog, done dialog + `Controls/Confetti.cs`, countdown strip (the existing `Countdown` table; hidden when Clock *or* Bucket list is private), *Count down to it*. Today: countdowns of the next 60 days as chips. The Countdowns widget opens the Bucket list. |
| Learning | `Models/Learning.cs` (`Course` with links JSON and certificate fields, `StudySession`), `Services/YouTubePlaylists.cs` (playlist page, RSS fallback), page: filters, stats (week, month, total, streak, 8 weeks), study timer kept in settings (survives a restart), log time, lessons, links (deck with due counts, Library document, YouTube video / playlist saved into Videos, web page), certificate file into the File vault, Learning widget. |
| Video downloads | `Services/Downloads/DownloadTools.cs` (yt-dlp with its SHA2-256SUMS checked, JS runtime: Deno → Node ≥ 22 → QuickJS, optional FFmpeg zip; `Tools\` next to the exe), `ProcessJob.cs` (a Windows job object: nothing outlives Satchel), `Mp4Merge.cs` (fragmented DASH video + audio → one fast-start MP4: stbl rebuilt, co64, edit lists kept, ~1 s interleaving), `VideoDownloadService.cs` (queue, `-J` then `--load-info-json`, format plan, progress template, joining, recording, relinking by `[id]`, missing, unplugged drive, find in a folder, delete / forget, partials cleaned). `Video`: download fields + live state. `YouTubePlayer`: `LoadFile` through the virtual host `satchel.media` and an HTML5 `<video>` (error 900 = file gone → YouTube). Videos: Downloads section, badges, menus, player chips, `DownloadVideoDialog`; the mini player plays files too. |
| Sidebar | `Core/SidebarLayout.cs` (groups as JSON in `SidebarGroups`), a tab's menu → *Move to group* / *New group…*, a group's menu (rename, up, down, new group below, remove with Undo, built-in groups), Settings → *Built-in groups*. Ctrl+` / Ctrl+\ toggle the sidebar; the key under Esc is recognised by scan code (0x29) on any layout. |
| Everywhere | Six `TabBits` (private tabs), search results for the new kinds, palette commands, shortcuts (Mail, cook mode), `ShellViewModel` logs a page that fails to load. |
| Tests | `DebugAutomation.V144.cs` (`--debug-v144-test`), `GmailApi.ParseJson` (for the parsing checks). |

### How it works — notes for the next session

- **One Google app per user**: Satchel ships no client id. The JSON from Google Cloud (Desktop app) is read by the setup
  dialog; the refresh token is the only token stored (encrypted). An expired one (7 days in Testing mode) raises
  `GoogleSignInExpiredException` → the account shows *Sign in again*.
- **The mail copy**: lists come from the local copy (fast, offline); a conversation's bodies are fetched when it's opened
  and kept. Typing filters the copy; Enter searches Gmail. Changes (read, star, archive…) go to Gmail first, then to the
  copy.
- **Reading mail safely**: one page per conversation; each mail sits in its own shadow root (its styles can't reach the
  others), scripts are off twice (CSP and the WebView2 setting), remote content is refused by the request filter, and
  held-back `<img>`s are hidden until *Show pictures*. `cid:` pictures are served from memory.
- **Downloads without FFmpeg**: H.264 video + AAC stereo (≤ 200 kbps, never 5.1) joined by `Mp4Merge`; 360p is one
  file; sound only is the M4A. With FFmpeg, any codec. Names are `Title [id].ext`; the record keeps a path relative to
  the downloads folder (absolute outside it). A missing file is looked for by `[id]` three levels deep; *Look in a
  folder…* searches six.
- **Playing a file**: WebView2 maps `https://satchel.media/` to the file's folder, so the `<video>` gets range requests
  (instant seeking) without a local server.
- **Videos re-checks downloads** every time the tab is shown (files moved while Satchel runs are noticed), and when a
  video is played.
- **Countdowns** are one table shown in Clock, the Bucket list, Today and the widget.

### Problems hit and fixed

| Problem | Cause → fix |
|---|---|
| The download took 5.1 audio (format 258) | → AAC stereo ≤ 200 kbps preferred (format 140). |
| HTTP 416 on the second try | Old parts with `--no-part` → the job's partial folder is deleted first; `--no-part` dropped. |
| "URLs are ignored due to --load-info-json" | → the URL isn't passed in the download step. |
| QuickJS: 13 s per video, Node 5.6 s | → Deno and Node first, QuickJS last. |
| The dashboard failed to load once a study session existed | `Format.StartOfWeek()` inside an EF query → worked out before the query. |
| *Add to Shopping list* would make a new "Shopping" list every time | List names are encrypted, so `Name == "Shopping"` never matched in SQL → compared after loading. |
| Files moved while Satchel ran still showed as there | Downloads were checked only on the first load → checked every time the tab is shown. |
| "You cooked it" crashed its star row | A `MultiBinding` with a one-value converter → the five star buttons the Games tab uses. |
| The snippet's language box was empty | It listed value tuples (fields; WPF binds properties) → `Choice<string>` records. |
| Long key combinations squeezed a cheat sheet's words to one letter a line | The keys column could take 260 px of a 350 px card → at most half the card; keys wrap. |
| Learning's "1 h 25 min1 h 25 min1 h 25 min" | Three columns in a 200 px panel → rows; empty dates show "—" (the converter returned "", so `TargetNullValue` never applied). |
| The bucket item's emoji box looked empty | 10 px padding left 24 px for a 20 px emoji → 2 px padding. |
| A blocked tracking picture showed as a broken image | → held-back pictures are hidden. |
| Today's countdowns check failed in the first run | The first load of Today took over 1.4 s (its auto-diary was empty in the screenshot too) → the test waits up to 3 s; passed in every run since. |
| A heredoc Python patch wrote a backspace character into a regex (`\b`) | Fixed with Edit; the sources were scanned for control characters (none left). |

### Checked

All on the hidden desktop with throwaway data; Debug and Release builds 0 errors, 0 warnings.

- `--debug-v144-test` (**all passed**, 139 checks, light and dark (`graphite`) themes, **no error log**):
  - sidebar: Ctrl+` both ways, a new group from a tab's menu, a second tab into it, rename, up, down, saved in
    settings, remove (tabs to the group above), built-in groups;
  - blanks, highlighting (C#, PowerShell, blanks in any language), cheat-sheet parsing and every template, recipe maths
    (fractions, ranges, ½ × 3, US and metric, timers, ISO times), a recipe page with `@graph` and sections, RFC 2047, a
    mail built with an attachment, a Gmail message in JSON (windows-1251 text, inline picture, PDF), HTML cleaning,
    held-back pictures, the download plan (1080 / 720 / 360 / sound only / with FFmpeg), file names, yt-dlp errors;
  - snippets (examples, a prompt with three blanks, filled, saved, filters, search, list view); cheat sheets (Satchel's
    first, ten added, search one and all, live edit, a one-page PDF); recipes (the form, scaling, units, ticks, cooked
    with stars, shopping list without the ticked ones and the same list the second time, cook mode, search); bucket list
    (quick add, ideas, done, two countdowns); learning (a course, lessons, the timer → 40 min, a logged session → a
    2-day streak, a deck linked with its due cards, playlist ids);
  - mail from a seeded copy with online features off: the setup screen and the Google JSON, two accounts, all inboxes as
    conversations, the conversation page (WebView2 screenshot), reply with quoting, suggestions, "not sent" offline,
    starred, a label, filtering, mail → task and → note, compose;
  - **a real download** (Big Buck Bunny, 480p, 36.7 MB, Node.js as the runtime): progress, joined MP4 recorded, parts
    cleaned up; **played offline from the file** (10:34, 854 × 480, sound and picture decoded), **seek to 5:00 → 5:02**;
    moved into a subfolder → found again; moved out → *Missing* on the card, offline play explains, *Look in a folder*
    finds it; Delete removes the file and keeps the video; an unplugged drive is reported;
  - search knows the new kinds and opens a mail; Today's countdowns; the Mail and Learning widgets; a private Learning
    tab leaves search.
- Earlier, in the scratchpad harness: the merged MP4 read by Windows (634.6 s, 854 × 480, 30 fps, H.264, AAC stereo
  44.1 kHz), sound-only M4A, format 18 kept as is, finding files by `[id]`.
- **Regression** (same build): `--debug-v143-test`, `--debug-v14-test`, `--debug-files-test`, `--debug-money-test` —
  all passed; `--debug-privacy-test` (private notes, accounts, board notes and search hidden and shown again),
  `--debug-dash-test` (drag order, resizing, profiles, Esc, the shortcut list) and `--debug-modules-test` with
  `--debug-seed-modules --debug-seed-new` (search, palette, bills, watching, flashcards, photos, collections, bookmark
  import, insights, Today) — as before, no exceptions. (Without the seeds the modules test can't find its seeded
  items and throws — a test setup matter, not a fault.)
- A last `--debug-v144-test` run on the packaged code (after the keyboard-layout change): all passed.

### Not checked

- **A real Gmail account**: no Google sign-in was made (that needs the user's Google app and password). The Gmail
  parsing and the mail page were checked with Gmail-shaped JSON and a seeded copy; sending, syncing and history against
  Google weren't.
- Recipe import from a live site (the JSON-LD reader was checked on a sample page), YouTube playlist pages live, FFmpeg
  downloads (1080p with FFmpeg), Deno and QuickJS as the runtime inside the app (QuickJS worked in the scratchpad), the
  real keyboard for Ctrl+` (simulated; other layouts by scan code untested on a real Bulgarian layout).

### Open items

1. **Publish v1.4.4** (with 1.4.3 and 1.4.2 if they aren't up) and update the other PC.
2. **Connect Gmail for real**: make the Google app (the dialog's six steps), sign in, check sync / reply / archive on the
   real account, and publish the app (or re-sign-in weekly).
3. From before: commit and push (main is still 1.3.0), the `.gitignore` `Data/` line, code signing, .NET 10; the Gamble
   expansion when sessions start.

---

## 2026-11-12, evening — brainstorm: mail, Google Calendar, new tab ideas (no code changes)

### Asked

> "this will be a very short session NO CODE CHanges we will pin some future ideas and brainstorm expansion
> new idea -> connect gmail account/ outlook account. Possibility on multiple accounts
> Possiblity to connect google Calendar
> what we have pined so far ? come up with 10 more tab ideas"
>
> "pets pin 2 + recepy book. 1, 4, i also like 7 + skills tab + cheat sheet tab. i also like 6. put the rest in a maybe
> and come up with a new batch" — then "here i only like 7. the rest may go to maybe but mark them as more obscure.
> make a last batch" — then "put all of thees in the obscure section".
>
> "if i move the data folder around can i substitute it on another machine ?"

### Result

Only [Possible feature addition.md](Possible%20feature%20addition.md) changed. New sections at its top:

- **Mail and Google Calendar** — a Mail tab for several Gmail / Outlook accounts (OAuth sign-in, tokens encrypted,
  mail → task / note / vault) and Google Calendar sync as Calendar layers (read-only first, then two-way).
- **New tabs — picked:** Health, Meals, Recipe book, Home & car, Learning, Skills, Snippets & prompts, Cheat sheets,
  Bucket list & countdowns.
- **New tabs — maybe:** Travel, Goals, Wishlist & price watch, Homelab, Decisions.
- **Maybe — more obscure:** Pets, Plants & garden, Ideas inbox, Time tracking & invoices, Deliveries, Places, Tools,
  Events & tickets, Family; Planner, Writing studio, Voice memos, Clipboard & screenshots, Weather, My teams, Routines,
  Timeline, Inspiration, Breathing & meditation.

"pets pin 2" was read as "let's pin 2" (Meals); Pets went to the obscure list — ask if Pets was meant as a pick.

### Answered: moving the data folder to another machine

Yes. Everything is in `Data\` next to the exe (`AppPaths`), nothing in AppData or the registry, and the encryption comes
from the user's password / recovery key, not from Windows — so the folder works on any PC. Caveats given: close Satchel
before copying (`satchel.db-wal` / `-shm`); use the same or a newer Satchel version; `Data\WebView2` sign-ins (YouTube)
will likely need signing in again (WebView2 ties its cookie key to the Windows user); `--data <folder>` points the app
at a data folder anywhere; only one PC at a time (no merging — see *Keep two copies in sync*).

### Open items

Unchanged from the 1.4.3 entry below: publish 1.4.3 (+1.4.2), fix `.gitignore` and commit/push, .NET 10.
(Superseded by the 1.4.4 entry above.)

---

## 2026-11-12, afternoon — version 1.4.3: Spin & Go sessions, checklists with sub-items, board selection, board → checklist, vault names

### Asked

> "ok we will not be doing this at the moment but when i actually do some gamble session so we need to pin for later
> date an expansion- mostly we will be doing parsers, so i can bring sesisons data and analyse it. for bets i want to
> connecto to some stats sites. i need to know upcoming sports events in various sports and leagues. when i like
> something i need to pull odds from sites.for the sports section basically we need something like research tab. later
> i am planing to make som analytist agents that will be researching sports analyze and push tips from API. the tips
> should be its own tab but that is a later stage implementation"
>
> "For now lets expand the poker ones. especially the spin and go section. spin and go is primerely a many bames per bet
> for time. look at pokerstars spin and go. within a session i usually play multiple games at once. at some point when
> we build the parsers we will be opening a session ==> bring in the files and they will build the statistics for that
> session"
>
> File vault (with a screenshot of a lone card): "the card should show more details. currently the file name is the card
> name but i want 1 additional custom name on top (valid only in the organizer context- for better structuring)"
>
> "in notes i need easier creation of checklist. the checlist should have option to go in sublevels ==> checking out the
> parent, check out the children. i want to be able to use such checklist item on board"
>
> Board: "option to convert a board into a note/ checklist considering the notes connection", "option on the board to
> drag on the board using the middle mouse button", "option to select multiple notes vor moving" — with two screenshots
> (a hub-and-spoke board around "Organaizer Upgrade"; a grid of one-line reminders and one note with four lines): "In
> other words i mostly use nort notes to remind me of somethings".

### Result

**Version 1.4.3**, packaged by `release.ps1` (zip 71.8 MB, SHA-256 `97511f5d…9722`, the 8 app files, no data), ready to
publish as `v1.4.3`.

- The Gamble expansion (parsers, stats sites, upcoming events, odds, a research tab, analyst agents, a Tips tab) is pinned
  as the new top section of `Possible feature addition.md` — none of it built, as asked.
- **PokerStars Spin & Go**, from web searches (third-party guides, not PokerStars' own pay tables, which vary by market):
  three players, 500 chips (25 big blinds), fast blinds; 2× is by far the most common pool (about three games in four);
  small pools are winner-takes-all, big ones are shared (80 / 12 / 8 is one example); Spin & Go Max has 3–8 players;
  Flash has been merged into the main game. So the logger defaults to 2× and three places, works out the winner's prize,
  and takes a typed prize for shared pools.

### Built

| Area | What changed |
|---|---|
| Spin & Go | `PokerGame` table (a game inside a session: format, buy-in and prize encrypted, multiplier, place, players, played-at, minutes, hands, tournament number, source; cascade with its session; hidden with it). `GambleService`: add / update / delete games (with undo), set a session's games, a session with games adds them up (buy-ins in; prizes out once it's over), end with games, games CSV, deleting a session restores its games on Undo. `Services/SpinStats.cs` (win rate, break-even = 1 ÷ average pool, average and biggest pool, the luck-free result — every win paid the average pool —, the result under 10×, pace, tables, streaks, a curve per game, breakdowns by pool / place / buy-in / tables / site). `ViewModels/GambleSpins.cs` (`SpinLogger`, `SpinLiveSession`, `SpinSessionRow`, `GambleSpinsViewModel`), `SpinSessionDialogViewModel`, `GambleSpinsView` (keys 1–8), the logger as an implicit template in `GambleShared.xaml`. Gamble: a Spins section after Poker, 2 × 2 quick buttons, running spin sessions stay out of Poker's card and badge, spin sessions open their own dialog, palette "Start / Log a Spin & Go session", `GambleDetails.Tables`. |
| Checklists | `Models/ChecklistTree.cs` (sub-tree, parent, cascade down, parents follow, "2/3" counts, levels never jump, parse a pasted list with indents and markers, copy as text). Checklist notes: cascade, "move done to bottom" moves whole top-level groups, Tab moves a sub-tree (at most one under the line above), removing an item lifts its sub-items, Enter on a parent starts its first sub-item, Tab in the add box, counts on parents. `RichTextEditor`: the same rules for ☐ / ☑ lines (levels = left indent), `[] ` / `[x] ` autoformat, `Outline()` reads a note's lines with levels and boxes. The board's live checklist card cascades too. Notes: a "New checklist" button. |
| Board | `StickyNote.IsSelected` (not saved), selection API and a selection bar (count, colours, turn into a checklist, delete, deselect), box selection on empty canvas, Ctrl+click, Ctrl+A, Esc, arrow keys, Delete with one Undo, group moves through the header thumb, middle-button panning on the scroll viewer, Add → Checklist. `Services/BoardOutline.cs` + `BoardToNoteDialogViewModel` (checklist or list; lines as items or under the first; rows or columns; only the selection; notebook; live preview). |
| File vault | `VaultFile.Name` is now an optional name of your own: new files start without one, a one-time migration clears names equal to the file name without its extension, the card shows the name above the file name with size, added / opened, the note's start, folder, tags, expiry and versions; the list shows the real file name under a custom name; Rename can clear it (`PromptAsync(allowEmpty)`). |
| Tests | `DebugAutomation.V143.cs` (`--debug-v143-test`); `SimMouse` got the middle button and a held Ctrl. |

### How it works — notes for the next session

- **A session with games is the sum of its games**: `SyncSessionAsync` sets the session's stake (and its return once it's
  over), so every existing number (month net, limits, the overview, Poker's lists) includes spins without changes.
- **The live card owns its site / tables / format** for 3 s after an edit: a reload already on its way can't undo a click,
  and everything that saves the running session (logging a game, removing one, ending) first applies the card's values.
- **Hub choice for board → checklist**: most connections, then the bigger note, then reading order; children are placed
  breadth-first (under the note nearest the hub), ordered by reading order. Reading order = rows of tops within 60 px.
- **XAML across sibling dictionaries**: the logger is an implicit `DataTemplate` (by type) in `GambleShared.xaml`, so the
  dialog in `GambleDialogs.xaml` gets it by type lookup at run time.
- **Typed text after a ticked box** gets "springloaded" done formatting (struck through, grey), otherwise it would take the
  green of the box.

### Problems hit and fixed

| Problem | Cause → fix |
|---|---|
| Three quick "+ table" clicks saved two | A reload already loading put the old value back on the card → the card's edits win for 3 s, and saves apply the card's values first. |
| Text typed after `[x] ` came out green | It took the box's formatting → springloaded done formatting. |
| A tie for the hub on the user's board (Gamble and Organaizer Upgrade, 4 strings each) picked Gamble | Reading order alone → the bigger note wins a tie. |
| Deleting a selected note with its own button left "3 notes selected" | The selection count wasn't refreshed → it is. |
| Heredoc Python edits mangled `\u` escapes | Scripts written to files (as the memory note says). |

### Checked

All on the hidden desktop with throwaway data; **0 binding errors and 0 error logs**; Debug and Release builds 0 errors, 0
warnings.

- `--debug-v143-test` (**all passed**, 107 checks):
  - checklist rules (paste with indents and markers, cascade both ways, counts, levels);
  - a checklist note (paste, tick a parent → the group moves down, untick a sub-item → it comes back up, Tab moves a
    sub-tree, removal lifts sub-items, Enter on a parent, Tab in the add box, saved with levels);
  - a text note (cascade, `[] ` / `[x] `, Tab limits, Enter after a parent);
  - the board, with the **simulated mouse**: a box drag selects Poker, 8888 Slots and Bets; dragging one moves all three by
    the same (62, 41); Ctrl+click adds and removes; arrows, Esc, Ctrl+A, click-to-deselect; edge clamping; colour; Delete
    + one Undo restores notes and strings; **middle-button drag over a note scrolls exactly 220 × 120**; Add → Checklist,
    typing, Enter, Tab and ticking on a board note;
  - board → checklist on copies of the two screenshots: the hub board gives *Niso | Organaizer Upgrade → API in and out,
    Random Spinner, mail Connect → Trade, Gamble → Poker, 8888 Slots, Bets*; the reminder grid row by row, column by
    column, and with the four-line note's lines under its first;
  - Spin & Go: start, 8 games logged with the logger (a 100× 2nd place with a typed prize), key 1, remove + Undo, tables /
    site / Max saved, end → 145 back, +105; stats (average pool 15.375, break-even 6.5 %, luck-free +327.52, under 10× +5,
    streaks 3 / 2 / −2, pools and places); a past session in the dialog (4 games spread 10:15–11:00, a typed prize, totals
    8 in / 15 back), editing it, delete + Undo with its games, Poker's list, the CSV;
  - vault names (new files without one, the one-time migration, the card, Rename clearing it).
- **Upgrade**: the 1.4.2 vault test's database (old default names, no games table) — the table was created, the names
  cleared (the cards show the real file names), and the whole 1.4.3 test passed on it.
- **Regression**: the 1.4.2 tests `--debug-files-test`, `--debug-gamble-test`, `--debug-cv-test`, `--debug-portfolio-test`
  — all passed.

### Not checked

- Real typing and Shift+Tab: the tests type through the editor's own preview handler and put the character at the caret
  (synthetic text events don't reach a RichTextBox), and Shift+Tab needs the real Shift key. Real mouse hardware: the
  simulated mouse goes through WPF's input manager like the hardware, but the real wheel button wasn't pressed.
- PokerStars' exact pay tables (they differ by market): the prize of a shared pool is typed in.

### Open items

1. **Publish v1.4.3** (and v1.4.2 if it isn't up yet) and update the other PC. Gamble is off after 1.4.2: Settings →
   Sidebar & online turns it on.
2. The pinned Gamble expansion (parsers first) when the user starts playing sessions.
3. From before: commit and push (main is still 1.3.0), the `.gitignore` `Data/` line, code signing, .NET 10.

---

## 2026-11-12 — version 1.4.2: File vault, CV builder, Portfolio, Gamble split; Steam numbers, IMDb search

### Asked

> "can we build a file vault ? i want to be able to drag in files and possibly make some notes for them. not big files
> but if possible pulling out the files the be possible only from the app — example i want to put my vpn proffile, some
> kind of document. another cool tabs that i thought- CV builder, and another tab portfolio. make the gamble off by
> default. we need to split the betting to 3- poker, sports betting, slots. Do whatever you think is ok there we can
> polish it later"

Then, while it was being built: "for the games tab can we connect to steamdb and pull stats for a game ?" and "we need
to upgrade the watch list as well with backup search to other places with more data. maybe imdb!? i was looking for a
movie It's All Gone Pete Tong from 2004 but i could not find it".

### Result

**Version 1.4.2** with three new tabs (File vault, CV builder, Portfolio — 30 tabs now), Gamble rebuilt (off by default,
with Poker, Sports bets, Slots, an Overview and Limits and breaks), Steam numbers in Games and IMDb search in Watching.
Packaged by `release.ps1` (zip 71.6 MB, SHA-256 `709e533d…af47`, the 8 app files, no data), ready to publish as `v1.4.2`.

- **SteamDB** has no public API and asks not to be scraped, so the numbers come from Steam's own public endpoints (no
  key) and a link opens SteamDB for what only it has (price history, player charts).
- **"It's All Gone Pete Tong" (2004)** wasn't found because movies were only searched on iTunes. IMDb's title list finds
  it; Wikidata and Wikipedia (matched by its IMDb id) fill in 90 minutes, Drama, the poster and a summary.

### Built

| Area | What changed |
|---|---|
| File vault | `Models/Files.cs` (`VaultFile` — metadata; `VaultFileVersion` — the bytes, encrypted, Brotli-compressed when that saves ≥ 10 %), `Services/FileVault.cs` (add / read / replace / restore versions, Recently deleted for 30 days, save a copy, temporary copies in `Data\Temp` wiped on lock, exit and start, a watcher that offers to keep changes made in another app), `Services/FilePreviews.cs` (picture, text, Markdown via the Library's importers, ZIP listing, PDF / SVG / audio / video through WebView2), `Controls/WebPreview.cs` (WebView2 that serves content from memory via `https://satchel.local/…`, no-store, hides under dialogs, the PDF viewer's Save buttons hidden), page with kinds, folders, favourites, expiring, grid / list, details panel, versions, drag-out, Ctrl+V. |
| CV builder | `Resume` (content as one JSON `CvContent`: person, profile, sections of entries; entries know their section's kind for the editor's hints), `Services/CvRenderer.cs` (four templates as HTML + CSS, A4 / Letter, page breaks, Markdown export), `Services/HtmlPdf.cs` (an invisible WebView2 prints HTML to PDF), page with the CV list, editor and live preview (content swapped in by script — no reload, no flicker; zoom to fit; Edit / Preview switch on narrow windows). |
| Portfolio | `PortfolioItem` + `PortfolioImage` (full picture + thumbnail), profile as an encrypted JSON value, `Services/PortfolioSite.cs` (static site: home page with filters, a page per piece with the Markdown story and gallery, `images/`, `style.css`; a printable version for the PDF), page with chips, cards, a piece view (cover, story, facts, links, gallery), a picture viewer, drops, "from a project", and the CV's "Add from your portfolio". |
| Gamble | `GambleEntry` (one row per bet or session; kind-specific details as encrypted JSON), `Services/Gamble.cs` (`GambleData` stats: net, ROI / yield, hit rate, hourly, bb/100, cashes, RTP, expected value from your odds, closing-line value, breakdowns, running total; `GambleService`: settle, live sessions with top-ups, limits, breaks, the time check, CSV), `Controls/GambleCharts.cs` (`ProfitChart` above / below zero with an expected line, `ShareBar`), sections Overview / Poker / Sports / Slots / Limits, bet and session dialogs (accumulator legs multiply; results follow the legs). **Off by default**: a one-time settings migration hides it (also on existing installs). |
| Games | `Services/SteamStats.cs`: store details (price in the Windows region's currency, Metacritic, release, developer, genres, features), the review histogram (summed, Steam's own labels), players right now, global achievement rates; an "On Steam" card in the game panel, Find it on Steam, SteamDB link. |
| Watching | `Services/MovieLookup.cs`: IMDb suggestions merged with TVmaze / iTunes (same title and year → one result), TVmaze matched by IMDb id for episodes, Wikidata + Wikipedia by IMDb id for runtime, genres and a summary. Wikimedia requests use a plain "Satchel/version" user agent (it refuses browser ones). |
| Everywhere | Tab bits for Files, CV, Portfolio, Gamble (private tabs); search and palette entries; start pages; shortcut list; `App.Log` writes inner exceptions; `DocumentImporter.Import(bytes, name)`. |

### How it works — notes for the next session

- **Vault files never touch the disk decrypted** except when you ask: *Open* and drag-out write `Data\Temp\<random>\name`,
  wiped (overwritten, then deleted) on lock, exit and the next start. Previews are served to WebView2 from memory with
  `Cache-Control: no-store`.
- **Big blobs stay out of lists**: `VaultFile` has no bytes (versions do); `PortfolioItem` loads cover thumbnails by a
  projection; `PortfolioImage.Data` loads when a piece opens or a picture is shown large.
- **XAML resources in nested dictionaries can't see siblings**: `GambleShared.xaml` has its own `GambleFigure` style
  because `MoneyFigure` (in `MoneyShared.xaml`) isn't visible to its templates.
- **CV preview**: the page defines `window.__cv(css, html)`; edits re-render the body and swap it in. Each template's
  print CSS uses `@page { margin: 0 }`, `box-decoration-break: clone` for padding on every page, and a fixed sidebar
  background for Modern.
- **Gamble numbers**: profit = return − cost (a free bet costs nothing); a bet counts on the day it's settled.

### Problems hit and fixed

| Problem | Cause → fix |
|---|---|
| Gamble's overview drew nothing below the header | `MoneyFigure` not found from a sibling resource dictionary → a local style. Found by logging inner exceptions (now always logged). |
| The File vault's viewer showed the page through it | `BackgroundBrush` isn't a theme key → `BgBrush`. |
| The audio preview's player collapsed to a sliver | `html` and `body` were both flex containers → only `body`. |
| CV templates: Minimal split the languages over two grid columns; Compact's extra line drifted right | One wrapper per section body; headers rebuilt per template. |
| "System.Windows.Controls.TextBlock" on portfolio link buttons | That button style shows its content as text → bind the label as content. |
| Steam reviews came back empty | `appreviews` now redirects to the store front page → the store's review histogram, summed. |
| Wikidata answered 403 | It refuses browser user agents from scripts → a plain "Satchel/1.4.2" agent for Wikimedia hosts. |
| `$$"""` CSS with `}}` didn't compile | Triple-dollar raw strings. |

### Checked

All on the hidden desktop with throwaway data; **0 binding errors and 0 error logs** in every run.

- **Build:** Debug and Release, 0 errors, 0 warnings.
- `--debug-files-test`: 11 kinds detected (a `.conf` WireGuard profile is VPN; a `.pem` is a key), text compressed and
  pictures not, every file read back byte for byte, **no plain text of the files or their names in the database file**,
  duplicates spotted, the 51 MB file refused, previews of each kind (the PDF and the WAV through WebView2, captured),
  Save a copy, temporary copies wiped, versions (replace, restore, list), folder / note / expiry / favourite saved,
  search by note (page and Ctrl+K), Recently deleted (delete, put back, delete for good removes the bytes), a private file
  hidden and shown — **all passed**.
- `--debug-gamble-test`: off by default (not in the sidebar), sports profit 56.00 from a won single, a lost one, an
  accumulator, a half win, a void, a free bet and a cash-out; yield, closing-line value (+5.2 %), expected value, hit
  rate; settling an open bet; the bet dialog's legs (5.40, 2.70 with a void leg, the result following the legs); poker
  net, cashes, bb/100 = 140, hourly; a live session with a top-up and its end; slots return-to-player 105 %; the limit;
  CSV; a break blocks new bets and ends; search leaves bets out while Gamble is off and finds them when it's on — **all
  passed**.
- `--debug-cv-test`: a full CV saved and read back, every template as a page capture and a one-page PDF, a live edit
  reaching the preview without a reload, Markdown, the PDF opened in the File vault's viewer, narrow-window Edit /
  Preview — **all passed**.
- `--debug-portfolio-test`: pieces with pictures, cover change, the picture viewer, the website (13 files; drafts left
  out; the Markdown story and captions on the piece's page), a 4-page PDF, search, the CV taking a piece — **all passed**.
- `--debug-online-test` (real internet): *It's All Gone Pete Tong* (2004) found via IMDb and added with 90 min, Drama,
  poster and summary; *Severance* found on TVmaze and IMDb as one result; Portal 2 on Steam: Overwhelmingly Positive,
  99 % of 430,484, players right now, €9.69, Metacritic 95, 51 achievements — **all passed**.
- **Upgrade:** a 1.4.1-era test database got the six new tables (after the before-upgrade backup) and passed the Gamble
  test, including Gamble being switched off by the one-time migration.
- Regression: `--debug-money-test`, `--debug-v14-test`, `--debug-modules-test` — as before.

### Not checked

- Real mouse dragging a file out of the vault to Explorer (needs the real cursor) and opening a temporary copy in its
  app (the shell launch); the change-watcher that offers to keep edits.
- Real file drops from Explorer (the drop code is the Library's, which works).
- The PDF viewer's look on your PC (on the test desktop it takes ~3 s to draw).

### Open items

1. **Publish v1.4.2** and update the other PC. After the update Gamble is off: Settings → Sidebar & online turns it on.
2. From before: commit and push (main is still 1.3.0), the `.gitignore` `Data/` line, code signing, .NET 10.

---

## 2026-11-11, afternoon — version 1.4.1: the Money ledger

### Asked

> "on videos are now great. only a minor fix -> i want to be able to drag channels from 1 group to another
>
> now in D:\01_Organized\Personal Organizer\Finance app i placed an app that i build that run in browser. see what you
> can implement from it in money tab"

Then: "lets make smaller increments. instead of 1.5 lets call it 1.4.1" and "finance folder only served as initial template
fill free to delete it".

### Result

**Version 1.4.1** (first packaged as 1.5.0, renamed at your request; the 1.5.0 files were removed from `release\`),
packaged by `release.ps1` (zip 70.7 MB, SHA-256 `1057cfd6…a9d9`), ready to publish as `v1.4.1`. The `Finance app`
copy in the repository folder was deleted once it had served as the template.

- **Channel drag fixed.** Dragging onto another group's rows and headers already worked (shown with simulated mouse
  input); dropping on an empty group's *Drag channels here* line did nothing, because that line sat outside the group's
  list. It's now inside the list, so a channel dropped there lands in the group.
- **Money became a ledger** with nine sections, carrying over most of the Finance Tracker (Blazor + PostgreSQL) into
  Satchel's encrypted, portable database.

### Built

| Area | What changed |
|---|---|
| Channel groups | The empty-group line is part of the list (`ItemsControl` template); the group a dragged channel will land in lights up (`DnD` sets `IsDragOver` on the landing list); an empty *Other channels* says *Drop here for no group*. |
| Ledger model | `Models/Ledger.cs`: `MoneyAccount`, `MoneyCategory`, `MoneyPayee`, `MoneyItem`, `MoneyEntry`, `MoneyBudget`, `MoneyRule`, `MoneyGoal`, `MoneyLoan`, `LoanPayment`. Amounts and names encrypted (invariant text). FKs: category / account / payee / item → SetNull; budget, rule, loan payment → cascade. Privacy: an entry hides with a private account or category. `Subscription.AccountId` / `LedgerCategoryId`, `Payment.EntryId`. |
| Logic | `Services/Ledger.cs`: `LedgerData` (balances, net worth, financial months with a start day, flows, by category, trend buckets, budgets net of refunds with carry-over and history, due items, loan state / instalment / schedule, payee / amount / item suggestions, category guessing) and `Ledger` (load, first-run seed, add with learning, update, delete with undo, transfers, loans with payout and payments, bill payments, CSV in / out). `Services/QuickLine.cs`: the Finance Tracker's shorthand parser. |
| Sections | `MoneyViewModel` is now a container (side panel: quick buttons, sections, accounts, net worth); Overview, Entries, Bills & subscriptions (the old page, plus *Pay from* / *File under*), Budgets, Accounts, Goals, Loans, Reports, Setup. |
| Dialogs | Entry (add / edit / copy, chips, learning), Basket (pick / type it, receipt total), Transfer, Account, Category, Budget, Goal, Goal bought, Loan, Loan payment, Balance check, Pay bill. Long ones scroll with the buttons kept in view. |
| Elsewhere | Dashboard **Money widget** (opt-in), search (entries, accounts, goals, loans), palette commands, Money keys in the shortcut list, `FlowChart` and `Meter` controls, `Ui.FocusOnChange`, `AdaptiveWrapPanel.MaxColumns` / `Balanced`, new glyphs (coffee, bus, transfer, pie chart…). |

### How it works — notes for the next session

- **Everything is computed in memory** from one `LedgerData` load (amounts are encrypted, so SQL can't sum them).
  The Money page reloads it after any write (`Ledger.Changed`, debounced 60 ms) and every section re-renders from it.
- **Learning** happens in `Ledger.LearnContext.Apply`: payee and item matched by name (case-insensitive, private ones
  included so there are no duplicates), category = picked → item's group → payee's usual → keyword rules
  (`GuessCategory`: whole words; keywords of 5+ letters also match inside words), account = picked → payee's usual →
  default. Edits refresh what's remembered without counting another purchase.
- **Transfers** are one row (`Kind = Transfer`, `TransferAccountId`), minus on one side, plus on the other, out of the
  totals unless "count it as spending". **Loan payouts** are `Kind = Loan` + `ExcludeFromTotals`, so taking a loan
  doesn't move net worth.
- **Budgets** are net: a category's refunds count back; the overall cap nets off income only in budgeted categories.
- **First open** seeds 23 categories, 3 accounts and ~100 keyword rules, once (`AppSettings.MoneyLedgerSeeded`).
  Other settings: `MoneyMonthStart` (1–28), `MoneySection`.
- **CSV** uses the Finance Tracker's columns plus `TransferTo`; a Finance Tracker transfer (no destination) imports as
  an entry kept out of the totals.

### Problems hit and fixed

| Problem | Cause → fix |
|---|---|
| Couldn't test a drag on the hidden desktop | Windows refuses `SetCapture` there → test-only `SimMouse` feeds raw mouse reports to WPF's `InputManager`, sets the WPF mouse provider's DWM flag (skips the OS capture) and sends `CancelCapture` after a release. The real cursor is never touched. |
| The empty-group hint trigger never fired | `RelativeSource TemplatedParent` in a `ControlTemplate`'s `MultiDataTrigger` → a plain `Trigger` on `HasItems` plus a later `DataTrigger`. |
| A long entry dialog was cut off when *Item, count, tags* opened | The dialog frame only rescales when its size changes → the long Money dialogs scroll, with the buttons docked. |
| A PowerShell edit mangled the test file's “…” characters | Windows PowerShell 5.1 reads BOM-less UTF-8 as cp1251 → repaired by re-encoding; edit files with Python or the Edit tool. |
| The upgrade test read the page's data a step behind | Startup jobs (the automatic backup) held the database queue → the test waits until the data shows the change. |

### Checked

All on the hidden desktop with throwaway data.

- **Build:** Debug and Release, 0 errors, 0 warnings.
- `--debug-channel-drag`: 13 checks with simulated real mouse input — onto a row, a header, an empty group's line,
  *Other channels* (line and header), below a list, reordering within a group, a folded group — **all passed**.
- `--debug-money-test`: shorthand (9 forms) and amounts (7 forms); first-run seed; 40 entries with learning (keyword
  rules, payee memory, item price); the entry dialog (payee suggestions by category, amount chips, *save and add
  another*, item price × count); a typed basket with a new group and a receipt remainder; a transfer (balances move,
  not spending); budgets (a refund makes a category €25 ahead); a loan (net worth unchanged, instalment 221.60, first
  payment 25.00 interest / 196.60 principal, 24-row schedule ending at 0); a balance check that posts a €4.50 fee; a
  bill paid into the ledger; a Finance Tracker CSV (3 imported, 1 bad row reported, quoted note, tags); a private
  account hiding its entries; the month starting on the 15th; the dashboard widget; every section and dialog as
  screenshots, light and dark, 1440 and 1000 px wide — **all passed**, **0 binding errors**.
- Upgrade: a 1.3-era test database got the new tables and columns (after the before-upgrade backup) and passed the
  whole Money test.
- Regression: `--debug-v14-test`, `--debug-modules-test` (no binding errors) — as before.
- The zip holds the 8 app files, no data.

### Not checked

- Real mouse dragging on your PC (the simulated input goes through WPF's own pipeline, but not Windows' capture).
- Importing your real Finance Tracker export (tested with a hand-made file in its format).
- A very large ledger (50,000+ entries) hasn't been timed; everything is summed in memory, instant for thousands.

### Open items

1. **Publish v1.4.1** (tag `v1.4.1`, the zip, the `.sha256`, notes from `release-notes-1.4.1.md`) and update the other PC.
2. To bring your Finance Tracker data over: in it, Settings → Data → export CSV; in Satchel, Money → Setup → Import.
   Then set each account's opening balance (Money → Accounts → edit) so balances match.
3. From before: commit and push (main is still 1.3.0), the `.gitignore` `Data/` line, code signing, .NET 10.

---

## 2026-11-11 — version 1.4.0

### Asked

> "ok i tested it from another PC and the updates work really well so from now on we will be fixing from here and i
> will be testing from the other PC … lets focus on the videos section. my screen is wide so when i start watching a
> clip it gets cut off. in the suggestions i saw some suggestion to make it run on a small background window so lets do
> this as well. in the pane where i see the chanels and videos an option for grouping. some othe features that you can
> come up with will be appriciated. we also want to add option to make main tabs private. overall optimization for
> different resolutions"

> "in the games section i want to be able to add more categories + favourite option"

(The session was opened in the ProjectManager folder by mistake; all work is in this repository.)

### Result

Everything asked was built: **version 1.4.0**, packaged by `release.ps1` into `release\` (zip 70.0 MB, SHA-256
`4593a74c…11b1`), ready to publish as `v1.4.0` so the other PC can update itself.

### Built

| Area | What changed |
|---|---|
| Video player | Sized by a new `VideoStagePanel`: the largest 16:9 box that fits under the title and above the details, so it's never cut off. On this PC's 3440×1440 screen the old player overflowed by ~380 px. "Up next" steps aside on short windows. Theater mode (T), full screen (F / Esc; also YouTube's own button), speed 0.5–2×, autoplay of the next video, description and **chapters** (parsed from the description; fetched from the watch page for saved / older videos). |
| Mini player | `MiniPlayerService` + `MiniPlayerWindow`: on top of other apps, ±10 s, speed, a note at the current moment, back to the page at the same moment (button or double-click on the title), keeps 16:9 while resizing, remembers its place. Opens with I, from a card, or when you leave Videos while a video plays (Settings → Sidebar & online). Closes on lock and when its video becomes hidden. |
| Channel groups | `VideoGroup` (name, icon, colour, folded) and `VideoChannel.GroupId`. Side panel with folding groups; drag channels between groups or onto a header; *Move to group…*; group menu: edit, mark all seen, notifications, private, move up/down, delete (channels stay). |
| Video grid | Search, sort, group by channel / channel group / date (folding sections), S / M / L cards on an `AdaptiveWrapPanel` that fills the width, *Continue watching*, duration badges, *play in the mini player* on hover. |
| Private tabs | `AppSettings.PrivateTabs`. While private items are hidden, a private tab leaves the sidebar, can't be opened (links, keys, palette, history), and its rows are filtered out of every query (`AppDbContext.HiddenTabs`, one bit per tab in `TabBits`). Its dashboard widgets step aside (layout kept), its music / podcast pauses. Right-click a tab, or Settings → Privacy → Private tabs. |
| Games | `GameCategory` + `Game.CategoryId`: categories of your own as extra columns (keep the game's status), editor dialog, ⋯ menu (edit, move, private, delete). Favourites: heart on covers, card menu, *Favourites* filter, library filters for favourites and categories. Board columns fill wide screens (`FillColumnsPanel`). Wishlist icon is now a cart. |
| Any screen | Compact sidebar + top bar on narrow windows (`LayoutState`, `ShellViewModel.SetWidth`); the top bar is a grid (search shrinks, music titles hide); `HeaderBar` puts buttons under the title when needed (Games, Videos); side and detail panels follow the width; dialogs that can't shrink are scaled to fit; Tasks list, Flashcards and Today keep a readable width on ultra-wide screens; min window size 760×520 (lower on tiny screens); a saved window is moved/resized onto the current monitor (`WindowFit`). |
| Fixes | Maximized windows hung 8 px over every edge (Windows ignores the old WM_GETMINMAXINFO values) → the content steps in by the measured overhang. Feed refresh treated hidden private videos as unknown and re-imported them → known ids ignore the privacy filters. A private notes board was replaced by a new one → existence checked without filters. |
| Shared | `CategoryDialogViewModel` (name, icon, colour) for groups and categories; `VideoNotes` (note parsing and board stickies) for page and mini player; watching a video resets the idle auto-lock. |

### How it works — notes for the next session

- **Layout panels** are in `Controls/LayoutPanels.cs`: `VideoStagePanel` (child 0 header, 1 video, rest details; the
  last child drops out when the video would get under 420 px), `AdaptiveWrapPanel`, `FillColumnsPanel` (reads its
  ScrollViewer's viewport), `HeaderBar`.
- **Private tabs at the database level:** every filter in `AppDbContext.ConfigurePrivacy` starts with
  `(HiddenTabs & TabBits.X) == 0`. EF turns it into a boolean parameter (`@__ef_filter__p_1`); see the SQL in the
  v14 test log. Background writers must use `IgnoreQueryFilters` for "does it exist?" checks (`KnownIdsAsync`,
  `VideoNotes.BoardExistsAsync`).
- **Page reloads keep your place:** `PageViewModel.ReloadParameter` (Settings → its section, Videos → `VideoResume`).
- **Full screen** is `Core/Immersive`: the shell hides the sidebar and top bar; `MainWindow` makes itself a normal
  window exactly the size of the monitor (Topmost) and restores afterwards.
- **Maximized overhang:** `MainWindow.UpdateMaximizedMargin` measures window rect vs work area and sets `RootGrid.Margin`.
- **Dialog fit:** `DialogFrame.FitCard` scales only when the content overflows its slot (fixed height or a long form);
  scrolling dialogs keep scale 1.
- The YouTube page (`YouTubePlayer.PageHtml`) gained `toggle`, `skip`, `setRate` (kept across videos), `mute`, `exitFs`
  and a `rate` message; `ContainsFullScreenElementChanged` drives full screen.

### Problems hit and fixed

| Problem | Cause → fix |
|---|---|
| Player cut off on wide screens | Height = width × 0.5625 ignored the window height → `VideoStagePanel` fits both. |
| Full screen didn't cover the taskbar | Windows ignores WM_GETMINMAXINFO's size here → a normal window placed on the monitor's rectangle. |
| Maximized content 8 px off every edge | Same Windows behaviour → margin = measured overhang. |
| Dialog scaling never ran | It checked `IsLoaded` before load → runs after load; and only for content that can't shrink. |
| Games title squeezed to "G…" at 1000 px | DockPanel header → `HeaderBar`. "Not played" ran under the Favourite button → the heart moved onto the cover. |
| Left-aligned max widths shrank to content | `HorizontalAlignment=Left` on a Grid → the column itself is capped (like Settings). |

### Checked

All on the hidden desktop, with throwaway data folders (Windows was locked for the first part; screenshots worked later).

- **Build:** Debug and Release, 0 errors, 0 warnings.
- `--debug-layout-test`: the stage at 9 sizes (old layout overflowed by 38–1180 px at each; new one always fits),
  full screen 2560×1440 on 3440×1440, card grid and board columns, chapter parsing, watch-page description, maximized
  content inside the work area — **all passed**.
- `--debug-v14-test`: groups (drag into a group saved; group view 8 videos; by channel / group / date; title sort;
  search; continue watching), private group hides 8 videos, private tab (sidebar, refused navigation, empty queries,
  dashboard widget, palette, shown again with the mark, unmarked), Games (category refused with a status's name,
  created, Celeste moved with status kept, favourites only, library filters, delete returns the game), window bigger
  than the screen fitted, compact sidebar at 1000 px, Games header wraps, a scrolling dialog keeps scale 1 while the
  600 px note editor is scaled to 0.79 in a 560 px window, 25 private-tab switches — **all passed**.
- `--debug-player-test` (real YouTube): playing; maximized / theater / 1920 / 1366 / 1093 / 800 px windows all fit;
  full screen 3440×1440; Esc; mini player playing, note saved, back on the page at the same moment, opened when leaving
  Videos, closed — **all passed**.
- `--debug-pages-pass`: every tab at 1000×640, 1366×728 and maximized 3440 wide, looked through.
- Regression: privacy, modules (no binding errors), key bindings, dashboard, board upgrade, Library folders — as before.
- Upgrade: the Release build on a copy of a 1.3.1 database made the before-upgrade backup and added `VideoGroups`,
  `GameCategories`, `VideoChannels.GroupId`, `Videos.Description`, `Games.CategoryId`. The zip holds 8 app files, no data.

### Not checked

- Real mouse use: dragging channels between groups and games between columns (the moves behind them were tested),
  resizing the mini player by its edges (the 16:9 rule is in `WM_SIZING`), YouTube's own full-screen button.
- Keyboard focus inside the video: YouTube's own keys work there; Satchel's keys need the page focused. Esc while the
  video has the keyboard should reach Satchel (WebView2 forwards it as an accelerator key) — not verified.
- How the mini player feels over other apps on your desktop, and on a second monitor.
- The new screens in a dark theme.

### Open items

1. **Publish v1.4.0** on GitHub (tag `v1.4.0`, the zip and the `.sha256`, notes from `release-notes-1.4.0.md`) and
   update from the other PC.
2. **Commit and push** — `main` still holds 1.3.0; 1.3.1 and 1.4.0 are uncommitted.
3. **`.gitignore` line `Data/` also ignores `src/Satchel/Data/`** — `AppDbContext.cs`, `DataStore.cs`,
   `DatabaseInitializer.cs` and `SchemaUpgrader.cs` were never pushed. Change it to `/Data/` (the real data folders are
   under `bin/` and `release/`, already ignored) before the next push.
4. From before: antivirus false positive / code signing, .NET 10 (only the .NET 9 SDK is installed).

---

## 2026-11-10, evening — on GitHub, version 1.3.1

### Asked

> "ok i am starting to make the repo" — then: "do i need to keep it public ?", "can you make the initial push ?",
> "how to download and run the app? lets test it in …\Test Build", "make 1.3.1 lets change how the settings tab
> works … lets change it to individual sub tabs", "my antivirus flaged it as potential threat. how can we fix this ?"

### Result

The whole GitHub and update flow works. The full record is
**[GitHub release test log.md](GitHub%20release%20test%20log.md)**. In short:

- **Repository** `mugen89/Satchel`, public (one repository for code and releases). The csproj points the updater there.
- **Git identity** set with the GitHub noreply email; **first push** of 1.3.0 (commit `6cc27fb`, 275 files, checked
  for personal data first).
- **Release v1.3.0** published by the user. On the first try of the form the tag (`v0.51011`), the attachments and the
  notes were wrong; they were fixed before publishing and the release was checked through GitHub's API.
- Installed from the release page into `Test Build\` (now in `.gitignore`): 1.3.0, up to date.
- **1.3.1:** Settings sections became **sub-tabs**. Only the section picked in the left list is shown, at one width.
  `SettingsView.xaml.cs` replaced scroll-tracking with `ShowSection`. The user published v1.3.1, and Test Build
  **updated itself successfully**.

### How it was checked

- Settings sub-tabs: Debug build, screenshots on the hidden desktop of Appearance, Updates, Key bindings, Keyboard
  shortcuts and About (`--debug-shots "Settings:<Section>=<full path>"`; relative paths land in the working directory).
- Releases: zip contents checked for `Data`/`.db`/recovery files, and the GitHub asset digest compared with the local
  checksum.
- The real update: the user's test in Test Build.

### Open items

1. **Commit and push** the 1.3.1 code, `.gitignore`, the CHANGELOG and these logs. `main` still holds 1.3.0.
2. **Antivirus false positive.** Get the antivirus name and detection name; consider code signing (see the test log).
3. **.NET 10** (from the session below), then the ticked items in `Possible feature addition.md`.

---

## 2026-11-10 — version 1.3.0

### Asked

After testing 1.2, in order:

> "moving elements on the Dashboard is buggy … on the dash board we want profiles … the element on the dashboard
> should be resizable / the button Private Hidden should be inside settings / in settings i need a list of all the keybinds"

> "the board is my favourite feature so far so i would like to upgrade it … an pull a note from the notes and convert
> it as a board note … the tabs are expanding a bit so make the grouping colapsable … make a Gamble tab (for now just a
> place holder)" — and: "notes on the board can be become private individually or the entire board can be private"

> "a new tab in settings wit option to map my main tabs keybinds. also lets add a configurable keybind to toggle
> visibility of the private items"

> "Library should have a drag and trop feature. it should read .md and .txt. a cool extra can be a .doc and .docx
> convert to .md and .xls and .xlsx also to convert. we might need a new tab for spreadsheet work"

> "Library need some optimization. also when a bigger file is active on Library when clicking the tab it requires a
> long time to load. the library pane on the laft should have option to create folders … i want to upload the project
> on github and then to push an update. in settings we will need a tab with version, a button check for updates, update
> button and a section with feeds where we should post the changes … I have never done this procedure so i will need a
> github and update instructions.md … once we set it up we will make a minot update and push it so i can test the update"

Also answered: how to mark items private, and what can be private.

### Result

Everything asked was built. Satchel is **version 1.3.0** with **27 tabs**. It can update itself from GitHub
releases, and **[GitHub and update instructions.md](GitHub%20and%20update%20instructions.md)** walks through the
setup. The test update to 1.3.1 waits for that setup (*Open items*).

### Built

| Area | What changed |
|---|---|
| Dashboard | Customize mode no longer shakes. Widgets land where you drop them and resize from a corner. **Profiles**, each with an optional icon shortcut in the top bar (`Alt+1 … 9`). |
| Settings | *Show private items* moved here (Privacy). **Keyboard shortcuts** lists every shortcut with a search box. **Key bindings**: your own keys for every tab and for private items. **Updates** is new (below). |
| Board | Notes edit like the Notes tab (checklists, lists, headings, a large editor). **Insert from Satchel** brings in notes, photos, videos, games, books, shows, bookmarks, projects and task lists. Private notes take their connections with them, and whole boards can be private. |
| Sidebar | Sections fold away. A **Gamble** tab placeholder. |
| Library import | Drop files anywhere on the page. `.md` / `.txt` in any encoding; `.docx`, `.doc` and `.rtf` become Markdown with pictures; `.xlsx`, `.xls` and `.csv` become tables. |
| Sheets (new tab) | Formulas with 100 functions, fill, sort, insert / delete, undo, several sheets, a frozen row; `.xlsx` / `.xls` / `.csv` in, `.xlsx` / `.csv` out, *Copy to the Library*. |
| Library speed | A 645 KB book: opening it **~38 s → 1–2 s**, coming back to the tab **~37 s → instant**. Search: up to 1.6 s → under 0.1 s. The live preview waits longer in big documents. |
| Library folders | Nested folders in the left pane; drag documents and folders onto them, or ⋯ → *Move to folder*. Private folders, *Undo* on delete, and old collections became folders. |
| Updates | Settings → Updates: version, *Check for updates*, *Install*, the repository, a daily check, and *What's new* (each release's notes). `release.ps1` packages a release; `CHANGELOG.md` holds the notes. |

### How it works — notes for the next session

- **Pages that keep their view:** `Controls/AnimatedPanels.cs` → `PageHost` replaced `TransitionContentControl`.
  - A page view model marked `IKeepAlivePage` (Library, Sheets) keeps its view, which is only hidden while you're elsewhere.
  - When the view model is disposed (showing private items recreates the pages), its view goes too.
  - A hidden page gives up the keyboard focus.
- **Why the Library was slow:** the hidden editor `TextBox` held the whole book, with spell checking on. Each visit
  re-laid out that text for ~35 s. Now the editor gets the text only when you start editing, and spell checking is off
  above 150,000 characters.
- **Folders:**
  - `LibraryFolder` (Name, ParentId) and `LibraryDoc.FolderId`, added by `SchemaUpgrader`.
  - The query filter hides documents whose folder is hidden. `PrivacyService` marks subfolders along with their folder.
  - `LibraryViewModel.MoveCollectionsIntoFolders` turns the old `Collection` text into folders when the Library loads,
    also for Sheets' *Copy to the Library* (folder "Spreadsheets") and the Markdown guide ("Guides").
  - Folded folders are remembered in `AppSettings.LibraryCollapsedFolders`.
- **The updater (`Services/UpdateService.cs`, `ViewModels/UpdatesViewModel.cs`):**
  1. It reads `api.github.com/repos/<repo>/releases` with the User-Agent `Satchel/<version>`. Drafts, pre-releases
     and releases without a `.zip` and its checksum are skipped.
  2. It downloads into `Data\Updates` and checks the SHA-256 against the `.sha256` file or GitHub's own `digest`.
  3. It unpacks, makes a backup (`before-update`) and renames each changed file to `*.old` before copying in the new
     one; unchanged files are skipped.
  4. It starts the new exe with `--wait-for <pid>` and closes.
  5. The new version waits, then deletes **only** the files listed in `Data\Updates\installed.json`. That file also
     drives the "Updated to …" toast.
- **Where the version and repository come from:** the version is `<Version>` in the csproj. The repository is
  `<SatchelUpdateRepository>` in the csproj (as assembly metadata), or Settings → Updates.
- **Debug builds only:** `--debug-update-feed <url>` points the updater at a local stand-in for GitHub.
- **`BackupService.Restart`** (after restoring a backup) also passes `--wait-for` now, so the new copy can't lose the
  race for the single-instance lock.
- **Windows PowerShell 5.1** reads a `.ps1` without a BOM as ANSI. An em dash turns into a quote character and breaks
  the script. Keep `publish.ps1` and `release.ps1` plain ASCII.

### Problems hit and fixed

| Problem | Cause → fix |
|---|---|
| Library tab took ~37 s to show a big document | The hidden editor held the whole text with spell checking → text only while editing, and the page view is kept. |
| Quick switches between documents lost the last edits | The save on switching saved the *new* document → it saves the one you leave. |
| Search across documents up to 1.6 s | Culture-aware comparison → ordinal, ignoring case. |
| Folding a folder jumped the selection to All documents | The selected subfolder vanished → the folded folder is selected. |
| Clean-up after an update could have deleted a user's `*.old` files (e.g. Satchel run from a drive's root) | It scanned the folder → it deletes only the files it renamed itself. |
| `release.ps1` failed to parse | PowerShell 5.1 and UTF-8 without BOM → ASCII-only script. |
| Wrapped CHANGELOG lines showed as separate paragraphs in *What's new* | The notes parser → continuation lines join their item. |
| Sample data in the debug code used real-looking `@gmail.com` / `@outlook.com` addresses | Switched to `mail.example` before the code goes public. |

### Checked

All on the hidden desktop, with throwaway data folders.

- **Build:** Debug and Release, 0 errors, 0 warnings.
- **Library speed** (`--debug-library-perf`, a 645 KB book, a 500-row table, 60 code blocks):

| | Before | After |
|---|---|---|
| Open the long book | 38–39 s | 1.0–2.0 s |
| Open the table / the code | 6.1–7.9 s | 1.0–2.3 s |
| Back to the tab, long book | 35–41 s | ~0.06 s |
| Back to the tab, table / code | 6.9–7.7 s | 0.05–0.3 s |
| Search across documents | 0.35–1.6 s | 0.06–0.09 s |

"Back to the tab" is measured with 400 ms spent on another tab; that's subtracted here.

- **Folders** (`--debug-library-folders`), all as expected:
  - Collections became folders ("Recipes" and "recipes" merged) and none were left in the database.
  - Nesting, moving and the refused move into a folder's own subfolder.
  - Folding, and search across folders.
  - A private folder and its subfolder hidden in the list and in the database, then shown again.
  - Deleting a folder moved its subfolder up and kept the document.
- **Sheets regression** (`--debug-sheets` with the fixture files): passed, alongside the two Library tests.
- **The updater, end to end** (`upd-test.ps1` in the session scratchpad):
  1. A published 1.3.0 checked a local stand-in for GitHub and found 1.3.1, with 3 versions in the feed. A draft and
     a pre-release were ignored.
  2. A download with a wrong checksum was refused, and no file changed.
  3. The real one downloaded with a progress bar, a backup was made, only `Satchel.exe` was replaced, and the app restarted.
  4. 1.3.1 started, removed `Satchel.exe.old` and the download, and showed *Updated to Satchel 1.3.1*. The note
     written before the update was still there.
  5. The requests carried `User-Agent: Satchel/1.3.0`.
- **Parser checks** (console harness): CHANGELOG notes, repository names (pasted URLs, `.git`, invalid names), tags,
  checksum files, GitHub's JSON.

### Not checked

- **Dragging documents and folders onto folders, and the ⋯ → Move to folder menu.** Real drag-and-drop needs the
  mouse; the moves behind them were tested.
- **The updater against the real GitHub.** That happens with your first release (*Open items*).
- From before: Sheets copy/paste (tests never touch the clipboard), real mouse use in Sheets, and file drops from
  Explorer.

### Open items

1. **Your GitHub setup.** Follow [GitHub and update instructions.md](GitHub%20and%20update%20instructions.md):
   account, repository, `<SatchelUpdateRepository>`, first push, release **1.3.0**, and install it on the drive by hand
   once.
2. **Then the test update:** I make a small visible change as **1.3.1**, you release it, and the 1.3.0 copy updates
   itself.
3. **.NET 10.** .NET 9 support ends today. Once the .NET 10 SDK is installed, retargeting is a good next version,
   and it can go out through the updater.
4. **Move `Satchel recovery key.txt` out of the project folder.** `.gitignore` already keeps it out of git.

---

## 2026-11-09, 17:39–21:30 — version 1.2.0

### Asked

> "ok try to implement as many items from the list that we have + maybe we can add a music player from ytune lincks
> on background if possible some kind of add blocker for youtube clips"

"The list" was the backlog pinned at the end of the previous session: 8 of your own ideas plus 11 picks from the
30-idea list.

### Result

Everything on the list was built, plus background music from YouTube / YouTube Music links and ad blocking in the
YouTube player. Satchel is now **version 1.2.0** with **24 tabs** in sidebar sections, and the README describes
all of it. About 120 source files were added or changed.

### Built

**New pages**

| Page | What it does |
|---|---|
| Today | Your day on one page: weather, what's due, events, a mood, an automatic diary of what you did, and *on this day* from earlier years. |
| Clock | Named timers, a stopwatch with laps, world clocks and countdowns. |
| Money | Subscriptions and bills, what's due next, *mark paid* with a payment history, totals per currency, a link to the vault profile, a reminder before each payment. |
| Bookmarks | Cards or a list, folders, tags, favorites, *read later*; import from Chrome, Edge, Brave or a bookmarks HTML file. |
| Photos | A gallery with albums, favorites, captions, a zoomable viewer and a slideshow; pictures are stored encrypted. |
| Watching | Shows and movies looked up on TVmaze / iTunes, episode tracking, statuses as a board or a library. |
| Collections | Your own trackers with the fields you choose (or a template), as cards or a table. |
| Music | YouTube and YouTube Music links in the background: playlists, shuffle, repeat, a queue, media keys, a *now playing* pill. |
| Feeds | Blogs, news and podcasts (the feed is found from the site's address), a reader, OPML, notifications; episodes play in the background and resume. |
| Flashcards | Decks with spaced repetition, import from text, keyboard-only study. |
| Insights | An activity heatmap and charts: tasks, pages read, hours played, things watched, mood, flashcard reviews. |

**Upgrades to existing pages**

- **Tasks** — repeating tasks, also from quick-add (`Water plants every monday`); completing one creates the next.
- **Board** — live cards (task list, note, project, countdown, clock, weather, music) and video study: dock a YouTube
  video, press `Enter` to pin a note at the current moment, and a note's time chip jumps the video back there.
- **Library** — a page view laid out like a PDF (A4, Letter, book or fit to window; one or two pages side by side).
- **Games** — Steam import, from this PC's Steam folder or with a Web API key kept in the Vault; pick the games, sync play time.
- **Dashboard** — weather, world clocks, countdowns, a daily quote, *rediscover* (a random old note) and the music player.
- **Videos** — ad blocking in the player (best effort; it can be switched off in Settings).

**Across the app**

- **Private flag on every item.** A private notebook, list, calendar, profile, album, deck or board hides everything
  in it. `Ctrl+Shift+H` shows or hides them; settings to hide them again at every unlock and to ask for the password.
- **Choose which tabs appear** and in what order; hidden tabs keep their data.
- **Shortcuts:** back / forward (`Alt+←/→`), an `F1` cheat sheet, `Ctrl+Shift+D` Today, `Ctrl+T` Clock,
  `Ctrl+Shift+T` start a timer, music keys.
- **`Ctrl+K` searches every module** and opens the exact item; palette commands for all the new pages.
- Fixed the known 1.1 text bug: Videos now points to *Settings → Sidebar & online*.

### How it works — notes for the next session

- **Private items** are EF Core global query filters on `AppDbContext.ShowPrivate`; child rows follow their parent.
  Every page uses one shared menu command, `PrivacyCommands.Toggle`.
- **The app-wide players live in `MainWindow`**, so they keep playing on every page: `MusicService` + `YouTubePlayer`,
  and `PodcastService` + `AudioHost` (a WebView2 `<audio>` page). Both stay one visible pixel, because Chromium
  won't start media in a hidden page. Ad blocking is in `WebViewEnv`.
- **Payment reminders** remember what they have announced in settings (`RemindedPayments`), not on the subscription
  row, because the Money page saves whole rows.
- **Search results** carry `ItemRef(ParentId, Id)`, so a hit opens the item inside its deck, feed, playlist or collection.
- **`DataStore` uses `ConfigureAwait(false)`** and settings save asynchronously; a synchronous save on the UI thread deadlocked.
- **Schema:** additions only. On the first start of 1.2, `SchemaUpgrader` makes a backup, then creates the new tables and columns.

Where to look (under `src/Satchel/`):

| Area | Files |
|---|---|
| Private items | `Services/PrivacyService.cs`, `Core/PrivacyState.cs`, `Data/AppDbContext.cs` |
| Players and ad blocking | `Services/MusicService.cs`, `Controls/YouTubePlayer.cs`, `Services/PodcastService.cs`, `Controls/AudioHost.cs`, `Services/WebViewEnv.cs` |
| Reminders, repeating tasks | `Services/ReminderService.cs`, `Services/TaskRepeat.cs` |
| Today's diary | `Services/Diary.cs` |
| Flashcard scheduling | `Services/SpacedRepetition.cs` |
| Steam | `Services/SteamService.cs`, `ViewModels/GamesViewModel.Steam.cs` |
| Board live cards | `ViewModels/BoardViewModel.Live.cs`, `ViewModels/BoardLive.cs` |
| Search | `Services/SearchService.cs` |
| Charts, page view | `Controls/Charts.cs`, `Controls/PagedReader.cs` |
| Test automation (Debug only) | `DebugAutomation.cs` |

### Problems hit and fixed

| Problem | Cause → fix |
|---|---|
| The private-items test hung | A synchronous settings save deadlocked with the database gate → asynchronous saves and `ConfigureAwait(false)`. |
| Music stuck on "buffering" | Chromium defers media in hidden pages → the player stays one visible pixel. |
| Podcasts wouldn't play: "Only site-of-origin pack URIs are supported for media" | WPF's media player can't follow podcast redirect links → podcasts play through a WebView2 audio page. |
| Opening Clock sometimes showed Today | Navigation was dropped while Today waited for the weather → the weather loads in the background and navigation is queued. |
| Searches on encrypted fields found nothing | Encrypted columns can't be compared in SQL → filtered in memory. |
| The "already reminded" mark on a bill would have been overwritten | The Money page saves whole rows → the mark moved to settings. |
| Screenshots came back blank | Windows was locked, and WPF screenshots render nothing then. Not an app bug. |
| Compiler warnings | Fixed: 0 warnings in Debug and Release. |

### Checked

All tests ran on a hidden desktop (never your mouse or keyboard), against a real database file.

- **Build:** Debug and Release, 0 errors, 0 warnings.
- **Screenshots, before the PC locked:** Clock, Today, Dashboard, Settings, board live cards and video study, Library page view.
- **Earlier automated tests:** private items hidden and shown again across notes, vault, boards and search; music keeps
  playing across pages and pauses; a note's time chip jumps the video to its moment; the Steam file reader works on sample files.
- **Module test** (`--debug-modules-test`):

| Area | Result |
|---|---|
| Search | 8 of 8 test queries found the right kind of item |
| Command palette | the new commands are there |
| Money | marking Netflix paid moved it from 12 Nov to 12 Dec and logged one payment |
| Watching | marking an episode watched: 3 → 4 watched, next is S01E05 |
| Flashcards | 12 answers saved (review log 20 → 32), card states updated |
| Photos | 9 → 11 photos imported, favorite saved, the viewer loads the full-size image |
| Collections | a tracker with 7 fields and 2 items saved |
| Bookmarks | the browser-bookmark readers parse sample files |
| Feeds / podcasts | an episode streamed (muted) and pausing saved its position |
| Steam | the import window opens |
| Reminders | the overdue test bill was announced exactly once |
| Insights, Today | the numbers match the test data |

- **Logs:** no binding errors, no exceptions in `Data\Logs`.

### Not checked

- **Screenshots of Money, Watching, Flashcards, Photos, Collections, Bookmarks, Feeds, Insights and the Steam window.**
  The PC was locked for the rest of the session, so they still need a look on an unlocked PC.
- Steam import on a PC with Steam installed (only sample files were available).
- Ad blocking against today's YouTube. It is best effort by nature.
- Known and harmless: a brief binding warning from an analog clock's hands when it first appears. The hands draw
  correctly, so it was left as is.

### Open items

1. **.NET 10.** Support for .NET 9 ends **2026-11-10**. Install the .NET 10 SDK, then retarget (README → *Extending*).
2. **Visual check** of the pages listed under *Not checked*, in a light and a dark theme.
3. **Publish.** `.\publish.ps1` updates `release\Satchel\` and leaves your `Data\` folder alone. Not run yet.
4. **Test 1.2 yourself.** The test log (https://claude.ai/artifact/SjgXa7XZfzmK5ktusdBkEH) covers 1.1 only; a 1.2
   checklist can be made the same way.

---

## 2026-11-09, until 17:30 — versions 1.0 and 1.1

- **1.0:** notes, tasks, calendar, vault, contacts and board. Portable: everything lives in `Data\` next to the exe,
  with per-field AES-256-GCM encryption. Themes without purple or indigo.
- **1.1:** board upgrade (rich text, images, link cards, connections, a corkboard with swinging strings), Projects,
  Library (Markdown), Reading, Games, Sketch and Videos (YouTube channels and a player with timestamped notes).
- Then: the 1.1 test checklist (https://claude.ai/artifact/SjgXa7XZfzmK5ktusdBkEH), an answer on whether n8n could
  go inside Satchel (nothing built), and a list of 30 ideas, from which the 1.2 backlog was pinned.
