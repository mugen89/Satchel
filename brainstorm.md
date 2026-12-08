# Brainstorm — new tabs, upgrades and optimizations

Written 2026-12-03, with Satchel at 1.5.18 (about 40 tabs plus the Dashboard and Today), while 1.5.19 is being built.

This file puts everything in **one order of priority**. The two older lists stay as they are:
[Possible feature addition.md](Possible%20feature%20addition.md) (**PFA**, ideas by version) and
[Possible tab enhancements and new tabs.md](Possible%20tab%20enhancements%20and%20new%20tabs.md) (**PTE**, ideas by
tab). Ideas from those two appear here **by name only**, marked **↺**, so they have a place in the order. Their full
description stays in that file. Everything not marked ↺ is new. Nothing here is something Satchel already does (checked
against the code).

- **P1** = next: the most value for the effort, or a risk worth closing now. **P2** = soon. **P3** = later.
  **P4** = maybe: niche, or there's a catch.
- Sizes: **(S)** an evening · **(M)** a day or two · **(L)** a bigger piece. **★** = my top picks.
- Tick a box (`- [x]`) and say *"build the ticked items in brainstorm.md"*.

**How I ranked them:** first what keeps your data safe and Satchel quick on the flash drive. Then what improves the tabs
you use most (GitHub, the Calendar, Money, Software, Music, Cheat sheets, the Board). Then new tabs that reuse what
Satchel already knows. Then everything else.

---

## Done in 1.6.2 (2026-12-09)

Items 36 to 46 of [2.0.0 plan.md](2.0.0%20plan.md), released as 1.6.2 (ticked below, and in PFA):

- **Audiobooks** in Music, and **Software: installers on the drive**.
- **Files where they make sense** (a *Files* box on contacts, projects, tasks, Home & car things, meters, licences
  and trips) and **Satchel's own picture gallery**.
- The dashboard: **more widgets** and **a gallery to add widgets** (↺ PFA).
- Upcoming bills: **paid automatically**, **will the money be there?**, **pay a loan instalment from the widget** and
  **until payday** (↺ PFA).
- Videos: **more sites without downloading**, the sites that want a sign-in included (↺ PFA).

---

## Done in 1.6.1 (2026-12-08)

Items 12 to 35 of [2.0.0 plan.md](2.0.0%20plan.md), released as 1.6.1 (ticked below):

- Across the app: **Tags across tabs** and **A clean-up pass** (↺ PTE), **Templates** (↺ PFA).
- GitHub: **Follow one issue or pull request**, **Is it alive?**, **Follow many at once**, **Snooze a project**,
  **Everything since your version**, **Who visits your repositories** and **The list as a file**.
- Notes and Tasks: **many at once**, **an outline beside long notes**, **text from a picture** and **streaks on
  repeating tasks**.
- **Projects: a budget** and **Contacts: gift ideas**.
- Software: **Settings files**, **What starts with Windows** and **PATH and environment variables**.
- New tabs: **Habits** (↺ PFA), **Meters** and **Licences & keys** (↺ PTE), **Highlights** and **Travel** (↺ PFA).

---

## Done in 1.6.0 (2026-12-04)

The first eleven items of [2.0.0 plan.md](2.0.0%20plan.md), released early as 1.6.0:

- Your own two: **several GitHub accounts**, and **Invoicing**, a new tab.
- **Any tab in its own window**, **Two tabs side by side** and **Pin anything to the sidebar** (ticked below).
- **Notification history and quiet hours** (the bell) and **Tray and quick capture** (↺ PFA, ticked).
- **Home & car** and **Meals**, new tabs (↺ PFA, ticked).
- **One bin for everything** (*Recently deleted*) and **Recently changed** (↺ PTE, ticked).

---

## Done in 1.5.19 (2026-12-03)

- **GitHub → Following:** groups, tags and notes for the projects you follow (↺ PFA *Groups and tags*, ticked).
- **Calendar:**
  - Holidays that repeat every year: six countries' public holidays, worked out offline, and your own (↺ PTE *Holidays by
    country, offline*, ticked).
  - Today, weekends and holidays stand out.
  - Drag an item to another day. If it comes from another tab (a task, a bill, a milestone…), its date changes there
    too, with an Undo (↺ PFA *Move a bill on the calendar*, ticked).

---

## The top 20, in the order I'd do them

1. ★ **Move to .NET 10** (M, optimization). .NET 9 stopped getting security fixes on 2026-11-10. .NET 10 is supported
   until November 2028, and it starts and runs a little faster. You'd need to install the .NET 10 SDK on this PC first
   (only 9.0 is there now).
2. ★ **Backup to a second place** ↺ PFA (M). On a flash drive, losing or breaking the stick is still the biggest risk,
   and the automatic backups are on the same stick.
3. ★ **Notes for the next update** (S–M, new). You test tab by tab and then tell me what you found. A key on any tab
   would let you jot something down the moment you notice it. Satchel attaches the tab, the version and, if you want, a
   picture of the window. One click turns the notes into a tidy list to paste into our next session.
4. ★ **Notification history and quiet hours** (S, new). If a toast disappears while you're away, it's gone, and only 4
   are kept. A bell would keep the last 100, with their buttons. Quiet hours would hold them until later.
5. ★ **Speed check in Settings** (S, new). The checks I run here, built into the app: start-up time and what took it,
   each tab's first open, the database's size and closing time, and a 5-second disk test. The disk test tells you when
   the antivirus is slowing Satchel down (the WithSecure slow phases found while testing 1.5.17–1.5.18).
6. **Text boxes: the typed text's place** ↺ PFA (S). Across the whole app, typed text starts about 10 px further in
   than its grey hint. It's small, but it's everywhere.
7. **Calendar, next:** undated tasks beside the month, to drag onto a day (S, new). Also *The whole year* ↺ PTE and
   *When am I free?* ↺ PTE.
8. **GitHub, next:**
   - Follow one issue or pull request (S, new).
   - *Is it alive?* for each project (S, new).
   - *Is my copy up to date?* ↺ PFA (M).
   - *Download the new version* ↺ PFA (M).
9. **Weekly review** ↺ PTE ★ (M).
10. **Dates in plain words** (S, new). Every date box would understand "fri", "next month", "in 3 days" or "the 25th".
11. **Tray and quick capture** ↺ PFA (M). Reminders keep going with the window closed, and a key captures a note or a
    task from any app.
12. **Habits** ↺ PFA (M).
13. **Home & car** ↺ PFA (M). You picked it on 2026-11-12.
14. **Meals** ↺ PFA (M). You picked it on 2026-11-12.
15. **Bank statement import** ↺ PTE ★ (M).
16. **Sign the program** (M, new). A code-signing certificate makes Windows SmartScreen and antivirus programs trust
    Satchel (your antivirus flagged it once). It might also calm the WithSecure slow phases, which seem to follow new
    unsigned builds. SignPath gives free signing to open-source projects that qualify.
17. **Smaller updates** (M–L, new). Each update downloads the whole ~80 MB zip, even though most of what's inside
    stays the same (the .NET runtime, WPF, the database engine). A patch with only the changed parts would be much
    smaller.
18. **Drag between tabs** (M, new). For example, a task onto a Calendar day, a note or a file onto a board, or a
    bookmark onto a project.
19. **Any tab in its own window** (M, new). For example, the Calendar or a cheat sheet on the second monitor. The music
    player already works this way.
20. **Keep the test runner in the repository** (S, new; this one is for me). The 40-odd test suites I run on a hidden
    desktop live in temporary folders that Windows clears. If they lived in the repository, every update would get the
    full check without my rebuilding the setup each session.

---

## 1. Optimizations: speed, size, safety

### Speed

- [ ] **P1 ★ Speed check in Settings** (S). Settings → Data & backup would get a *Speed* part showing:
  - how long the last start took (unlock → dashboard drawn) and its slowest steps;
  - each tab's first-open time this run;
  - the database's size and its last closing (1.5.18 already shows that one);
  - a **Test the disk** button. It writes and closes a small file a few times, then says either "normal" or "your
    antivirus is slowing file closing right now (~72 ms per MB)". That's the WithSecure state found while testing.
- [ ] **P1 A quicker start** ↺ PFA (S). The Dashboard would read its data in parts, the slow parts last.
- [ ] **P2 Ctrl+K that's ready** (S–M). The search palette reads and decrypts everything every time it opens. Keeping its
  index in memory while Satchel is unlocked (dropped on lock) and updating only what changed would make it instant,
  even with thousands of items.
- [ ] **P2 Tabs that let go** (S–M). Tabs you've opened stay in memory so coming back is instant, and some keep their
  whole page. Big pages you haven't used for a while could be let go, which means less memory on long days.
- [ ] **P2 Fewer web engines running** (S–M). The music player, the video player, the mini player, file previews,
  Mail's reader and PDF printing each use an Edge web view, and each one costs memory. The ones you're not using
  (printing, previews, the reader) could close after a few minutes and start again when needed.
- [ ] **P2 Speed check, everywhere** ↺ PFA (M).
- [ ] **P3 Background work in one queue** (M). Mail, videos, feeds, stocks, GitHub, reminders and backups each run on
  their own timer. One queue would run them one after another, wait while you type or drag, and spread them out instead
  of starting several at once right after you unlock.
- [ ] **P3 Metered connections** (S). On a phone hotspot (Windows marks it "metered"), Satchel would skip pictures,
  background checks and lookups until you say otherwise.
- [ ] **P3 Huge documents in under a second** ↺ PFA (M).

### Size

- [ ] **P2 Smaller updates** (M–L). Satchel.exe holds the whole program (186 MB unpacked) and changes with every version,
  so the updater can't skip it the way it skips unchanged files. A patch made of only the changed bytes (most of the
  runtime and libraries are identical between versions) would be a fraction of today's ~80 MB download. The full zip
  stays as the fallback. Downloads get quicker, and the flash drive gets fewer writes.
- [ ] **P4 A smaller program** (S–M). See what takes the 186 MB and whether some of it can go without slowing the start,
  with measurements before and after.

### Safety and reliability

- [ ] **P1 ★ Move to .NET 10** (M). See the top 20.
- [ ] **P1 ★ Backup to a second place** ↺ PFA (M).
- [ ] **P2 Check the database** (S). Settings → Data & backup would run SQLite's own integrity check and count things
  whose parent is gone. If something's wrong, it offers the newest good backup. Worth running after a flash drive was
  pulled out mid-work.
- [ ] **P2 An update that can't stop Satchel from starting** (M). Today the old files are deleted as soon as the new
  version starts. If they were kept until the new version reaches the sign-in window, and put back at the next start
  when it never does, a broken update would undo itself.
- [ ] **P2 Sign the program** (M). See the top 20.
- [ ] **P2 Signed releases** ↺ PFA (M) and **Release from GitHub itself** ↺ PFA (M).
- [ ] **P3 What Satchel sends, and where** (S–M). A page that lists every online service Satchel talks to (GitHub,
  YouTube, Yahoo, IMDb, Steam, Gmail, Open Library…). For each: what's sent, when it last talked to it, and a switch.
  The one switch for everything online stays.

### Code health (mostly for me, so updates stay safe)

- [ ] **P1 Keep the test runner in the repository** (S). See the top 20. It would sit in a `tools/` folder with no
  personal data.
- [ ] **P3 Smaller pieces** (M). Split the largest page files and test files into parts by feature, so a change in one
  part can't break another by accident.

---

## 2. Across the app

### P1

- [ ] ★ **Notes for the next update** (S–M). A key on any tab (and an item in the top bar's menu) opens a small box for
  what you noticed, good or bad. Satchel adds the tab, what's open in it, the version and the window size. If you tick
  it, it also adds a picture of Satchel's window, never of other apps. The notes collect in Settings → Feedback. *Copy
  as a brief* makes a Markdown list to paste into our next session, and *Done* clears them. Nothing is sent anywhere.
- [x] ★ **Notification history and quiet hours** (S). *(1.6.0: the bell)*
  - A bell in the top bar keeps the last 100 toasts and reminders, with an unread count. Their buttons still work while
    that makes sense (Undo, Taken, Open).
  - Quiet hours (say 22:00–08:00, or while a video plays full screen) collect toasts silently instead of popping them
    up.
- [ ] **Dates in plain words** (S). Every date box (tasks, events, bills, reminders, goals) would understand "today",
  "fri", "next mon", "in 3 days", "in 2 weeks", "25th", "dec 24" and "end of month". A preview shows the date it read.
- [x] **Tray and quick capture** ↺ PFA (M). *(1.6.0)*

### P2

- [ ] **Drag between tabs** (M). For example: a task onto a Calendar day, a note or a file onto a board, a bookmark or a
  file onto a project, or a contact onto an event. It builds on 1.5.19's calendar dragging.
- [x] **Any tab in its own window** (M). Pop a tab out: the Calendar on the second monitor, a cheat sheet beside the app
  it's about, a board at the side of the ultrawide. It stays in step with the main window. *(1.6.0)*
- [x] **Two tabs side by side** (M–L). Split the window: Tasks beside the Calendar, Notes beside the Board, a Library
  document beside a note. A 3440 px screen has room for both. *(1.6.0)*
- [x] **Pin anything to the sidebar** (S). A note, a board, a sheet, a playlist, a project or a cheat sheet, pinned
  under the tabs, one click away. *(1.6.0)*
- [ ] **One way to repeat** (S–M). Tasks, bills, events and now holidays each repeat in their own way. One editor for all
  of them, with the same choices: every 2 weeks, the last Friday, the first working day, weekdays only, until a date,
  skip one. It shows the same plain-words summary everywhere ("every 2nd Tuesday until June").
- [x] **One bin for everything** (M). Deleted notes, tasks, events, files, videos and songs go into one *Recently
  deleted* list for 30 days, with Restore. Today each tab has its own Undo toast, gone in seconds. *(1.6.0)*
- [x] **Recently changed** ↺ PTE (S). *(1.6.0)*
- [x] **Tags across tabs** ↺ PTE (M), **A clean-up pass** ↺ PTE (S–M), **Templates** ↺ PFA (S). *(1.6.1)*

### P3

- [ ] **What's on this tab?** (S). F1 on a tab (or the first visit) shows a short card: what the tab does, its keys,
  and the things that are easy to miss (right-click menus, drag and drop). Many tabs do more than they show at first.
- [ ] **A list as a QR code** (S). Show a shopping list, a packing list or a Wi-Fi password as a QR code your phone
  reads as plain text. Nothing goes online.
- [ ] **Print or PDF any list** (S). Tasks, a checklist, a shopping list, a month of the Calendar, a recipe with its
  scaled amounts, or a Software list for a new PC.
- [ ] **Themes by the time of day** (S). Daylight by day and Graphite (or another theme) after a time you pick. Or
  follow Windows' light and dark setting.
- [ ] **Keyboard all the way** (S–M). Every list works with the arrow keys and Enter, keyboard focus is clearly
  visible, and icon-only buttons have names that screen readers can read.
- [ ] **Satchel as an access point you can reach remotely** (L; your idea, 2026-12-08). An API in Satchel and a
  browser app, so you can use your Satchel from a phone or another PC. In steps:
  - **The API, on this PC first** (M). Satchel answers only while it runs and is unlocked (your data is encrypted with
    your password, so a locked Satchel has nothing to give). Each program or device gets its own key and its own
    rights, tab by tab, read-only unless you allow changes; private tabs and the Vault stay out unless you say so; a
    log shows every call. Your own scripts and the *Tips tab*'s analyst agents ↺ PFA could use it too.
  - **The browser app, from elsewhere** (L). A phone or another PC reaches Satchel through a private network of your
    own (Tailscale, WireGuard) — never a port open to the internet. Off until you turn it on, with the same care as
    *Home PC (remote desktop)*, parked below. It would also cover most of what *A phone app* (parked) was for.
- [ ] **Export everything** ↺ PFA, **Keep two copies in sync** ↺ PFA (L), **Theme studio** ↺ PFA, **Ask Satchel** ↺
  PFA, **Achievements** ↺ PFA, **Lent and borrowed** ↺ PTE.

---

## 3. Tab by tab

### GitHub (after 1.5.19)

- [x] **P1 Follow one issue or pull request** (S). The bug you're waiting for a fix on, or a feature you asked for.
  You're told when it's closed or merged, or gets a new comment. It's listed with the projects you follow, in their
  groups. *(1.6.1)*
- [x] **P1 Is it alive?** (S). Each project shows its last commit, last release, releases per year, open issues and how
  fast they get answered, and its stars over recent months. Marks for "quiet for a year" and "archived" tell you before
  you depend on it. *(1.6.1)*
- [x] **P2 Follow many at once** (S). Paste a list of links (or an "awesome list" address), tick the ones to follow,
  and they go straight into a group. *(1.6.1)*
- [x] **P2 Snooze a project** (S). No toasts for a month, or until its next real release. It stays in the list. *(1.6.1)*
- [x] **P2 Everything since your version** (S). Goes with *Is my copy up to date?*: every release note between the
  version you have and the newest, on one page, before you update. *(1.6.1)*
- [x] **P3 Who visits your repositories** (S). Views, clones and where visitors came from. GitHub keeps only 14 days,
  so Satchel would keep the history. *(1.6.1)*
- [x] **P3 The list as a file** (S). Export and import what you follow, with its groups, tags and notes. Use it to move
  the list to another profile or to share it. *(1.6.1)*
- Already listed:
  - PFA *After 1.5.3:* Is my copy up to date?, Download the new version, Follow the projects you star, A digest instead
    of toasts, Other places.
  - PFA *GitHub, more:* issues and pull requests waiting for you, Dependabot alerts, a release drafted from
    CHANGELOG.md.
  - PTE: Your local copies, Snippets as gists, A project linked to a repository, A piece from a repository.

### Calendar (after 1.5.19)

- [ ] **P1 Undated tasks beside the month** (S). A fold-out list of tasks with no date, and the overdue ones. Drag one
  onto a day to give it that date.
- [ ] **P2 Mail → Calendar** (S). An invitation (an .ics attachment) in a mail becomes an event in one click. So does a
  date written in it ("Thursday at 3").
- [ ] **P2 Week numbers** (S). The ISO week beside each row of the month, and in the week view's title.
- [ ] **P3 How full each day is** (S). A faint shade that deepens with how much is on a day, so a month shows its
  crowded weeks at a glance.
- [ ] **P3 An event in another time zone** (S). A call at 10:00 New York time is saved that way and shown at your time.
- Already listed:
  - PTE: The whole year, When am I free?, Notes for an event.
  - PFA: Calendar subscriptions, Google Calendar sync, Calendar layers in the .ics export.

### Dashboard and Today

- [ ] **P2 Today's three** (S). Pick the three things that matter today (tasks, or just a line of text). They sit at the
  top of Today and on a widget, and you tick them off there.
- [ ] **P3 A wall screen** (S). The dashboard full screen on a second monitor: bigger text, refreshing itself, nothing to
  click by accident.
- Already listed:
  - PTE: Weekly review ★, Profiles that switch by themselves, Since you were away, A number from Sheets.
  - PFA: Widget settings, A gallery to add widgets, A week at a glance, Keep in touch.

### Notes and Tasks

- [x] **P2 Tasks: many at once** (S). Select tasks with Ctrl- and Shift-click, then set one date, list, priority or tag
  for all of them. *(1.6.1)*
- [x] **P3 Notes: an outline beside long notes** (S). The note's headings in a thin column, to jump between them.
  *(1.6.1)*
- [x] **P3 Notes: text from a picture** (S). Paste a screenshot and get its words as text, using Windows' own text
  recognition (offline). *(1.6.1)*
- [x] **P3 Tasks: streaks on repeating tasks** (S). "Done on time 12 times in a row" on a repeating task. *Habits* would
  build on it. *(1.6.1)*
- Already listed:
  - PTE: Versions of a note ★, Remind me about this note, A letter to the future, Two notes side by side, A note as a
    PDF, Waiting for ★, Overdue sorted in one go, Time estimates, Urgent and important, Lists from a template.
  - PFA: Templates, Flashcards from what you've collected, Checklist → board.

### Projects and Mail

- [x] **P3 Projects: a budget** (S). Money entries tagged with a project, set against a budget, on the project's page.
  *(1.6.1)*
- [ ] **P3 Mail: every attachment in one list** (S). Sorted by sender and type, and saved into a File vault section in
  one click.
- Already listed:
  - PTE: A timeline across projects, Stalled projects, Unsubscribe and clean up ★, Remind me if nobody answers,
    Snooze, A receipt into Money.
  - PFA: Outlook, Drafts / undo send / send later, Rich replies and signatures, Rules.

### Vault, File vault, Contacts

- [ ] **P2 Vault: password check** (S). Weak, reused and old (2+ years) passwords together on one page, checked on this
  PC only. Today the strength meter shows one password at a time.
- [ ] **P3 File vault: send a file safely** (S). Make a copy as a password-protected zip to send to someone. The
  password stays in the Vault.
- [x] **P3 Contacts: gift ideas** (S). Save gift ideas on a contact whenever you think of one. They show up before the
  contact's birthday or name day, with what you gave before and what it cost (from Money). *(1.6.1)*
- [ ] **P3 Contacts: everything with one person** (S). The mails, events, tasks, notes, payments and links that involve
  a contact, on one timeline.
- [ ] **P4 Vault: where you use a passkey** (S). Which accounts sign in with a passkey, and on which device it lives.
- Already listed:
  - PTE: Recovery codes, An emergency sheet, Search inside scans, Pages into one PDF, This year's renewals, Name days
    and anniversaries, Merge duplicates, Google Contacts, How you know them.
  - PFA: Breach check and QR codes, Read the invoice for you, Bills ↔ invoice sections, Remind me about invoices,
    Invoices report, Files on other items, Bigger files, Keep in touch.

### Money, Stocks, Gamble

- [ ] **P2 Money: repeating payments found for you** (S). Payments that come back every month (same payee, similar
  amount) are offered as bills or subscriptions, so nothing that repeats goes unnoticed.
- Already listed: plenty. Bank statement import ★ and Split a bill ★ are the two I'd pick.
  - PTE: When will I get there?, No-spend days, What would it be worth?, What's inside a fund, A check-in before and
    after, Study time.
  - PFA: allocated funds, receipts, units, a money calendar, subcategories, several currencies, Paid automatically, Will
    the money be there?, Until payday, Free trials, Price changes, broker statement import, a monthly investing plan, a
    dividend calendar, a tax-year summary, a hand replayer, a push/fold check, player notes…

### Software

- [x] **P2 Settings files** (M). The config files you care about (PowerShell profile, .gitconfig, VS Code and Windows
  Terminal settings, a tool's config), kept with versions for each place. See what changed on this PC, put them on a new
  PC in one click, or go back to an older version. *(1.6.1)*
- [x] **P3 What starts with Windows** (S). The programs that start with Windows on this PC, read-only at first, with
  what each is for, taken from your Software entries. *(1.6.1)*
- [x] **P3 PATH and environment variables** (S). The PATH entries on this PC, flagged when a folder is missing or listed
  twice, and what a script needs set. *(1.6.1)*
- Already listed: A Docker connection (your pinned idea), Find it in winget, Updates for what's installed, A script's
  schedule, Script output kept, Licence keys at a glance, Uninstall, Requirements from other files, What a script
  imports, Which have a newer version… (PFA *After 1.5.10–1.5.14*).

### Board, Worlds, Pixel studio, Sketch

- [ ] **P3 Board: pin a note in place** (S). Lock notes (a background, a heading, a frame) so a drag can't move them by
  accident.
- [ ] **P3 Worlds: a map** (M). A map picture with pins on it. Each pin is a place page, and a click opens it.
- [ ] **P3 Worlds: a timeline** (S–M). The world's history as dated events along a line, each linked to its pages.
- [ ] **P3 Pixel studio: select, copy and paste** (S); **tiles that wrap**, to check a repeating pattern (S); **trace a
  picture** placed underneath (S).
- Already listed:
  - PTE: Tidy a mind map, Board snapshots, Sketch: text.
  - PFA: Frames, shapes and drawing, Presentation mode, More live cards, Checklist → board, Sketch: layers and shapes.

### Library and Sheets

- [ ] **P2 Diagrams from text** (S–M). A `mermaid` code block in a Library document or a note draws a flowchart, a
  sequence diagram, a timeline or a mind map (offline). It can be saved as a picture.
- [ ] **P3 Library: the PDF half of highlights** (S each). Highlights inside PDFs, the PDF's reading place remembered,
  and highlights in search.
- [ ] **P3 Sheets: a form to add rows** (S). A small form for a sheet that's a log (date, weight, a note), so adding a
  line doesn't mean hunting for the bottom row.
- [ ] **P4 Library: comics** (S–M). Read .cbz and .cbr comic books page by page.
- Already listed:
  - PTE: Read aloud, Live numbers, Colours by rule, Sums by group.
  - PFA: Drop files onto a folder, Show a document's folder, Huge documents in under a second, Pictures from old .doc
    files, Save an article, Charts, Colours and borders, Formula help, Merged cells and filters, Money ↔ Sheets, Find
    with wildcards.

### Music, Videos, Feeds, Cheat sheets, Snippets, Flashcards, Clock

- Nothing new here beats what's listed:
  - PTE: Lyrics ★, Skip the sponsor bits ★, Clips, A daily limit, Smart lists, Words to hide, The morning paper, Prompt
    versions, Run it, Practise a sheet, Fill-the-gap cards, Alarms, A meeting across time zones…
  - PFA: Saved filters, Tidy up many, Podcast episodes in the player's window, Playlists out and in, a video queue,
    transcripts, the ten cheat-sheet ideas after 1.5.17…

### Reading, Games, Watching, Collections, Bucket list, Health, Learning, Skills, Insights

- [ ] **P3 Reading: when you'll finish** (S). Pages a day lately turn into "at this pace, done on the 14th", plus
  whether the year's goal is on track.
- Already listed:
  - PTE: Series, A Library document as a book, How long to beat, Free games this week, Backlog roulette, Where to
    watch, What it's worth, Saving for it, Gym log, Symptoms diary, Water, A study plan to a date, What goes with what,
    Your own charts.
  - PFA: Steam wishlist, Steam extras, Watching extras, Imports from other apps, Import from a phone or a watch, A
    summary for the doctor, Skills map and resources, Year in review, Watch time.

---

## 4. New tabs

First the ones that reuse what Satchel already has.

### P2: soon

- [x] **Habits** ↺ PFA (M). Today, the reminders and Insights are already there. *Streaks on repeating tasks* (above)
  would be a first step. *(1.6.1)*
- [x] **Home & car** ↺ PFA (M). You picked it. *(1.6.0)*
- [x] **Meals** ↺ PFA (M). You picked it. *(1.6.0)*
- [x] **Meters** ↺ PTE ★ (S–M) and **Licenses & keys** ↺ PTE ★ (S–M). *(1.6.1)*
- [x] **Highlights** (S–M, new). Every highlight and quote in one place: the Library's highlights, Reading's quotes,
  notes on video timestamps and marked cheat-sheet rows. A few come back each day on Today (spaced like flashcards, so
  the good ones stick), and any one becomes a flashcard in a click. *(1.6.1)*
- [x] **Travel** ↺ PFA (M). *(1.6.1)*

### P3: later

- [ ] **AI workbench** (M, new). The Claude Code projects on this PC side by side. You could read and edit each one's
  CLAUDE.md, memory notes, commands and skills in one place, with your prompts from Snippets beside them, and see which
  project was worked on when. It's read-only until you choose to edit, and nothing leaves the PC.
- [ ] **Tax year** (M, new). One page per year, with:
  - income and spending by category from Money;
  - Stocks' gains and dividends;
  - Gamble's results;
  - what you tagged as deductible;
  - the year's documents from the File vault and the deadlines on the Calendar;
  - a checklist of what to gather.

  It can be saved as a PDF. (Stocks' *Tax year summary* ↺ PFA would be one part of it.)
- [ ] **Calc pad** (S–M, new). A notepad where every line works itself out as you type: "rent 650 + bills 120", "35 €
  in dollars", "3 h 20 min × 4", "15% of 2,340". Name a line and use it further down. Pads are kept like notes. It
  could also be the home of *Tools* ↺ PFA (converters, date maths).
- [ ] **Downloads, tidied** (S–M, new). Satchel watches your Downloads folder and files things by rules you set:
  invoices into the File vault's sections, installers into Software, pictures into Photos. Files older than a month
  are offered for deletion.
- [ ] Also listed, all still possible:
  - PFA: **Ideas inbox**, **Goals**, **Wishlist & price watch**, **Decisions**, **Homelab** (with the Docker
    connection, your pinned idea), **Planner**, **Time tracking & invoices**.
  - PTE: **Workspaces**, **Devlog**, **Domains & sites**.

### P4: maybe

- [ ] **Selling** (S–M, new). Things you're selling: where each one is listed, the price, who asked, and when it's sold,
  the payment in Money.
- [ ] **Connections** (S–M, new). SSH, database and remote-desktop connections with their passwords from the Vault,
  opened in your own terminal or client in one click. It needs the same caution as *Home PC* below: only over a private
  network, and no code of Satchel's own that controls another computer.
- [x] **Audiobooks** (S–M, new). Audiobook files from the drive, with chapters, speed and your place kept for each
  book. It could live in Music. *(1.6.2)*
- [ ] Also listed, all still possible:
  - PTE: **Chess**, **Screen time**, **Wardrobe**.
  - PFA: **Pets**, **Plants & garden**, **Deliveries**, **Places**, **Events & tickets**, **Family**, **Writing
    studio**, **Voice memos**, **Clipboard & screenshots**, **Weather**, **My teams**, **Routines**, **Timeline**,
    **Inspiration**, **Breathing & meditation**.
  - PFA, your pinned Gamble plan for when real betting starts: **Sports research**, **Odds**, **Tips**.

---

## 5. Parked, and why

- **Home PC (remote desktop)** ↺ PTE. You parked it on 2026-11-17 because of the security risk.
- **Two-step codes (TOTP) in the Vault.** Handy, but a code generator next to the password turns two steps into one.
  Not recommended. If you ever want it, keep it in a separate data profile.
- **Syncing the data folder through Dropbox or OneDrive.** The encrypted database can't be merged by those services,
  and copying the file while Satchel has it open can lose changes. *Keep two copies in sync* ↺ PFA is the safe way,
  and it's a big job (L). *Backup to a second place* comes first.
- **A phone app.** It would be a second program to build and keep in step with this one. *A list as a QR code* and the
  export ideas cover the common cases.
