# Possible tab enhancements and new tabs

Ideas for every tab, and for new ones — written 2026-11-17, with Satchel at 1.5.3 (38 tabs, plus the Dashboard and
Today).

[Possible feature addition.md](Possible%20feature%20addition.md) collects ideas version by version, as they came up.
This file goes **tab by tab**, and has **only ideas that aren't in that file yet**. Where a tab already has ideas waiting
there, the last line of its section names them ("Already listed"), so everything for one tab is in one place. Nothing
here repeats what Satchel already does.

Sizes: **(S)** an evening · **(M)** a day or two · **(L)** a bigger piece. **★** = one of the ten to start with. Tick a
box when it's built.

---

## The ten to start with

1. **Weekly review** (Today, M) — the organizer's missing habit: a guided look back and ahead, made from what Satchel
   already knows.
2. **Waiting for** (Tasks, S) — the most common hole in a task list: things that depend on someone else.
3. **Versions of a note** (Notes, S–M) — notes are the most-edited thing in the app and the only big one without a way
   back.
4. **Unsubscribe and clean up** (Mail, S) — the quickest win for a busy inbox.
5. **Bank statement import** (Money, M) — typing every entry is the hardest part of keeping the books.
6. **Split a bill** (Money, M) — shared costs are a real gap: Loans are too heavy for a dinner.
7. **Skip the sponsor bits** (Videos, S) — fits the ad blocker that's already there.
8. **Lyrics** (Music, S) — small, and the player feels finished with it.
9. **Meters** (new tab, S–M) — the electricity and water bills are already in the File vault and Money; this explains
   them.
10. **Licenses & keys** (new tab, S–M) — software and game keys have no home yet (the Vault is for sign-ins, the File
    vault for files).

---

## Across tabs

- [ ] **Lent and borrowed** (S–M) — "lent to … since …" on the thing itself (a book, a game, a collection item), with a
  reminder after a few weeks and one list of everything that's out; things you borrowed too, with when they're due
  back. Collections has a *Things I lent* template, but the book or game itself doesn't know it's away.
- [x] **Tags across tabs** (M) — one set of tags shared by notes, tasks, bookmarks, files, snippets and projects, and a
  page per tag showing everything with it (#car: the insurance file, the service task, the garage's bookmark). Not the
  same as *Links between everything* (no links to type, just the same tag). *(1.6.1)*
- [x] **A clean-up pass** (S–M) — once a month, a page of what went stale: tasks overdue for weeks, feeds you never
  open, channels you stopped watching, bookmarks never opened, notes untouched for a year. Keep or archive each in one
  click. *(1.6.1)*
- [x] **Recently changed** (S) — everything edited in the last few days, across tabs, newest first, to find "the note I
  changed yesterday" (Ctrl+K finds things by words; this goes by time). *(1.6.0)*

---

## Dashboard and Today

### Dashboard

- [ ] **Profiles that switch by themselves** (S) — a profile can have days and hours (Work on weekdays 9–17, Evening
  after, Weekend on Saturday and Sunday); the dashboard changes when one starts. Alt+1…9 still switches by hand.
- [ ] **Since you were away** (S–M) — after unlocking, one card with what changed since you last looked: new mail,
  episodes and videos, releases of the projects you follow, bills that came due, tasks that went overdue. Each is a
  click away.
- [ ] **A number from Sheets** (S) — a widget that shows one cell or a small range of a spreadsheet (a savings
  tracker's total, a training log's best) with its label.
- Already listed: Widget settings, A gallery to add widgets, A week at a glance, Keep in touch.

### Today

- [ ] ★ **Weekly review** (M) — on Sunday (or a day you pick), a page that walks through the week: what got done, what
  slipped (move it on in one click), the projects with no update, then next week's events, bills, birthdays and
  deadlines, and a line on how it went. Saved as a journal note, so the auto-diary and Insights see it.

---

## Organize

### Notes

- [ ] ★ **Versions of a note** (S–M) — the last versions of each note kept (like the File vault's versions), what
  changed between two of them, and Restore. For the time a paste or a select-all-and-type wipes something.
- [ ] **Remind me about this note** (S) — a date on a note ("read again Friday", "when the car is due"): it comes up as a
  reminder and on Today.
- [ ] **A letter to the future** (S) — a note sealed until a date: it can't be opened before, then it turns up on Today
  ("A note from you, a year ago").
- [ ] **Two notes side by side** (S) — open a second note next to the first, to compare them or copy between them.
- [ ] **A note as a PDF** (S) — print or save a note with the Library's page layout (themes, margins), not only as
  Markdown.
- Already listed: Links between everything, Templates, Flashcards from what you've collected, Checklist → board.

### Tasks

- [ ] ★ **Waiting for** (S) — a task can wait on someone (a contact, or just a name) with a follow-up date. A *Waiting*
  list shows what you're waiting on and since when; the follow-up date reminds you to chase it.
- [ ] **Overdue, sorted in one go** (S) — "5 overdue": move them all to today, tomorrow or next week, or go through them
  one by one with a key for each choice.
- [ ] **Time estimates** (S) — an estimate on a task (15 min, 1 h); My day adds them up against the hours left today,
  and quick-add understands `~30m`.
- [ ] **Urgent and important** (S–M) — a four-box view (do now, plan, hand off, drop) to drag tasks into, next to the
  list and kanban views.
- [ ] **Lists from a template** (S) — "Moving house", "Before a trip", "Selling the car": a list saved once and made
  again, with its subtasks, and dates counted from a day you pick.

### Calendar

- [ ] **The whole year** (S) — twelve small months with dots for events, birthdays, trips, bills and holidays; click a
  day to open it.
- [ ] **When am I free?** (S) — pick a length (2 hours) and when (this week, evenings): the free slots between events,
  and one click to put something there.
- [ ] **Notes for an event** (S) — a meeting or a visit gets its own note (the agenda before, notes after), linked both
  ways.
- [x] **Holidays by country, offline** (S) — a built-in public-holiday layer for your country, no link needed
  (*Calendar subscriptions* needs one). *(1.5.19: six countries, and holidays of your own)*
- Already listed: Google Calendar sync, Calendar subscriptions, Move a bill on the calendar, Calendar layers in the .ics
  export.

### Projects

- [ ] **A timeline across projects** (S–M) — the milestones and dated tasks of every active project on one timeline (a
  simple Gantt chart); drag a milestone to move it.
- [ ] **Stalled projects** (S) — a project with no update, task or note for a few weeks gets a "stalled" mark and a
  nudge on the dashboard: next step, pause it, or call it done?
- [ ] **A project linked to a GitHub repository** (S) — its releases, open issues and latest commits show in the
  project's log, and a release can tick off a milestone.
- Already listed: Templates; *Time tracking & invoices* (a new tab).

### Mail

- [ ] ★ **Unsubscribe and clean up** (S) — senders sorted by how much they send, each with its unsubscribe link (the one
  newsletters must include) a click away, and "archive everything from this sender".
- [ ] **Remind me if nobody answers** (S) — on a mail you send: if no reply comes in 3 days, it comes back to the top
  with a reminder.
- [ ] **Snooze** (S) — hide a conversation until a date or "tomorrow morning"; it comes back to the inbox then.
- [ ] **A receipt into Money** (S–M) — a mail that's a receipt or an order (a shop, a subscription renewal) offers
  *Record in Money*, with the amount and the payee read from it. (*Read the invoice for you* is the same idea for
  files in the File vault.)
- Already listed: Outlook / Microsoft 365, Drafts / undo send / send later, Rich replies and signatures, Rules.

---

## Keep

### Vault

- [ ] **Recovery codes** (S) — an account's 2FA backup codes as a list you tick off as you use them, with a warning
  when only a few are left.
- [ ] **An emergency sheet** (S) — a one-page PDF with the accounts you choose (and how to reach them), to print and keep
  somewhere safe for family. It says clearly that the printout is as sensitive as the vault.
- Already listed: Breach check and QR codes.

### File vault

- [ ] **Search inside scans** (M) — the words in pictures and scanned PDFs read with Windows' own text recognition
  (offline), so a search finds the contract that mentions "deposit".
- [ ] **Pages into one PDF** (S–M) — put several scans or photos together as one PDF (both sides of an ID, a contract
  page by page), in order, inside the vault.
- [ ] **This year's renewals** (S) — every expiry date in the vault (IDs, passport, insurance, certificates) on one list
  for the year, each with its steps (what to bring, where to go). *Expiring* shows only the next 30 days.
- Already listed: Read the invoice for you, Bills ↔ invoice sections, Remind me about invoices, Invoices report, Files
  on other items, Bigger files.

### Contacts

- [ ] **Name days and anniversaries** (S) — besides birthdays: name days from a built-in list by country (a big day in
  Bulgaria and much of Europe) and anniversaries of your own, with reminders, on the Calendar and on Today.
- [ ] **Merge duplicates** (S) — contacts with the same name, email or phone found and merged field by field.
- [ ] **Google Contacts** (M) — bring contacts in from Google with the sign-in Mail already uses (read-only first).
- [ ] **How you know them** (S) — relations between contacts (partner, child, colleague of …) shown on each card.
- Already listed: Keep in touch.

### Money

- [ ] ★ **Bank statement import** (M) — a CSV from your bank: its columns matched once per bank (date, amount, payee,
  reference) and remembered. Entries already in the books are recognised; the rest come in through the usual payee
  rules.
- [ ] ★ **Split a bill** (M) — a dinner, a trip, a shared flat: who paid, who owes whom (from Contacts), and settling up
  with one transfer each. Your share goes into the ledger; the rest is money owed to you.
- [ ] **When will I get there?** (S–M) — net worth carried forward: your average month in and out, the goals and the
  loans, as a line into the coming years ("100,000 in June 2031").
- [ ] **No-spend days** (S) — days without spending marked on a calendar, a monthly challenge and its streak.
- Already listed: allocated funds, receipts as records, units, a money calendar, Explore and Pulse, a duplicate check,
  subcategories, several currencies in the ledger, one total in your currency, Paid automatically, Will the money be
  there?, Until payday, Free trials, Price changes, Do I still use it?

### Stocks

- [ ] **What would it be worth?** (S) — "100 a month into this fund since 2020": the result from real prices, the money
  put in and the worst drop on the way. For learning, not advice.
- [ ] **What's inside a fund** (M) — an ETF's biggest holdings, and how much two of your funds overlap.
- Already listed: broker statement import, a monthly investing plan, a dividend calendar, earnings and ex-dividend
  dates, a tax-year summary, target mix and rebalancing, compare with an index, crypto, alerts beyond price.

### Gamble

- [ ] **A check-in before and after** (S) — before a session: sleep, mood and focus (1–5); after: how you played. Over
  time, your results by how you felt ("3 buy-ins worse per 100 games when tired").
- [ ] **Study time** (S) — log poker study (videos, books, a solver) and see it beside your results month by month; it
  can count towards a skill in Skills.
- Already listed: a lot — the Spin & Go, 1.4.9, 1.4.10 and Gamble sections there (a hand replayer, a push/fold check,
  stop-loss per bankroll, a tilt warning, player notes, more sites…).

### Recipe book

- [ ] **Pantry** (M) — what's at home, how much and until when. *What can I cook?* finds recipes from it; a shopping list
  leaves out what's there; cooking takes the ingredients off.
- [ ] **Nutrition** (M) — calories, protein, carbs and fat per serving, worked out from the ingredients (a built-in food
  table, or Open Food Facts online).
- Already listed: *Meals* (a new tab), Recipe book → Meals.

### Bookmarks

- [ ] **Open a group at once** (S) — every link of a group in the browser in one click (a "morning reads" or a "work
  tools" group).
- [ ] **Opened and never opened** (S) — how often each bookmark is opened from Satchel; sort by it, and see the ones never
  opened since you saved them.
- Already listed: Bookmarks, more (dead links, a group's own sort, a group shared as a page), Save an article to the
  Library.

---

## Create

### Board

- [ ] **Tidy a mind map** (M) — the notes connected to a hub arranged as a tree or a circle automatically, then
  fine-tuned by hand.
- [ ] **Board snapshots** (S–M) — save how a board looks now and step back through the snapshots later ("the plan last
  month").
- Already listed: Frames, shapes and drawing, Presentation mode, More live cards, Checklist → board.

### Sketch

- [ ] **Text** (S) — type labels on a sketch (size, colour), moved with the lasso like the rest.
- Already listed: Layers and shapes.

### Library

- [ ] **Read aloud** (S–M) — a document read by Windows' own voices (offline), the sentence highlighted as it goes, at
  your speed.
- Already listed: PDF and EPUB, Drop files onto a folder, Show a document's folder, Huge documents in under a second,
  Pictures from old .doc files, Save an article to the Library.

### Sheets

- [ ] **Live numbers** (S–M) — formulas that read Satchel: `=STOCK("VWCE.DE")`, `=FX("EUR";"BGN")`,
  `=BALANCE("Everyday")` (prices from Stocks, balances from Money).
- [ ] **Colours by rule** (M) — conditional formatting: red when negative, a colour scale, a bar inside the cell.
- [ ] **Sums by group** (M) — a simple pivot table: pick a column to group by and what to add up; the result as a new
  sheet.
- Already listed: Charts, Colours / borders / wrapped text, Formula help, Merged cells and filters, Money ↔ Sheets, Find
  with wildcards.

### Photos

- [ ] **A photo book** (M) — an album or a year laid out in pages and saved as a PDF, to print or send.
- [ ] **Photos on a map** (M) — photos with a location in them on a map; the same map as *Bucket list on a map* and
  *Places*.
- Already listed: Rotate, crop, find duplicates.

### CV builder

- [ ] **Fit it to a job ad** (S–M) — paste a job ad: the words it asks for that your CV has, the ones it doesn't, and the
  sections worth moving up. Offline, before you send it.
- [ ] **Skills from the Skills tab** (S) — a CV's skill levels filled in from the hours in Skills.
- [ ] **Interview prep** (S–M) — your stories for "tell me about a time when…" (situation, task, action, result) and the
  likely questions per job, practised with Flashcards.
- Already listed: Cover letters, Job applications, CV as Word.

### Portfolio

- [ ] **A piece from a GitHub repository** (S–M) — a repository brought in as a piece: its README as the story, its
  languages as skills, stars and the latest release, pictures from the README.
- Already listed: Publish the portfolio.

---

## Track

### Reading

- [ ] **Series** (S–M) — books in a series in order, the next one to read, and the next one coming out (Open Library).
- [ ] **A Library document as a book** (S) — reading a document in the Library moves its progress in Reading too.
- Already listed: Imports from other apps (Goodreads), Flashcards from what you've collected (your quotes).

### Learning

- [ ] **A study plan to a date** (S) — an exam or a target date: lessons left ÷ days left = today's share, shown on
  Today, and adjusted when you fall behind or get ahead.

### Skills

- Already listed: Skills: a map, Skills: resources. (Nothing new here — Skills will grow with *Study time* in Gamble
  and *Skills from the Skills tab* in the CV builder.)

### Games

- [ ] **How long to beat** (S–M) — how long each game takes to finish (HowLongToBeat, if the site allows reading it),
  and how many hours the whole backlog would take.
- [ ] **Free games this week** (S) — the free games on Epic and Steam (from their public pages), with *Add to
  wishlist*.
- [ ] **Backlog roulette** (S) — can't decide? A random pick from the backlog, by length, genre or co-op.
- Already listed: Games: Steam wishlist, Steam extras (achievement progress).

### Watching

- [ ] **Where to watch** (M) — which streaming services have a show in your country (TMDb, with a free key of your own),
  and a note when one is about to leave.
- Already listed: Watching extras (trailers, seasons for IMDb-only shows), Watching: drag the sections, Imports from
  Letterboxd / IMDb.

### Collections

- [ ] **What it's worth** (S–M) — a value for each item with its history, the collection's total over time, and what
  you paid against what it's worth now.
- Already listed: CSV import and export.

### Bucket list

- [ ] **Saving for it** (S) — an item with a cost becomes a Money savings goal in one click, its progress on the card.
- Already listed: Bucket list on a map, Bucket list, more.

### Health

- [ ] **Gym log** (M) — workouts as exercises with sets, reps and weight; the last session shown when you start the
  next; personal bests and a chart for each lift.
- [ ] **Symptoms diary** (S–M) — headaches, allergies or pains with how bad and possible triggers, and a view of what
  goes with them (sleep, food, weather).
- [ ] **Water** (S) — glasses a day with a one-click counter on Today.
- Already listed: Import from a phone or a watch, A summary for the doctor.

---

## Media

### Videos

- [ ] ★ **Skip the sponsor bits** (S) — SponsorBlock (a free public service; only the video's id is sent) marks sponsor
  segments, intros and "like and subscribe" parts: skipped, or just shown on the timeline — your choice.
- [ ] **Clips** (S–M) — save part of a video (from–to) with a note, and play your clips one after another.
- [ ] **A daily limit** (S) — minutes of videos a day, with a gentle note when they're up.
- Already listed: a video queue, transcripts, more sites without downloading, the quality when streaming, delete several
  at once, merge the copies, recently deleted, downloads of playlists and channels, subtitles and 4K, sites that want a
  sign-in, FFmpeg offered on the spot, Videos tabs, more.

### Music

- [ ] ★ **Lyrics** (S) — the words of the song that's playing, scrolling in time when they're available (LRCLIB, a free
  public service; only the song's name is sent).
- [x] **Sleep timer** (S) — stop after 30 minutes, or at the end of the song. *(1.5.15)*
- [ ] **Smart lists** (S) — most played, not played for months, added lately — made from your own plays. *(1.5.15: All
  tracks filters and sorts by all of these; keeping one as a list is "Saved filters" in
  [Possible feature addition.md](Possible%20feature%20addition.md).)*
- Already listed: Songs from the drive, saved filters, podcast episodes in the player's window.

### Feeds

- [ ] **Words to hide and words to look for** (S) — mute posts about what you don't care for; highlight the ones that
  mention what you follow.
- [ ] **The morning paper** (S–M) — one page of today's posts from every feed, short and grouped, read top to bottom;
  what you scroll past is marked read.
- Already listed: Full article, Podcasts: queue, sleep timer, downloads.

---

## Tools

### GitHub

- [ ] **Your local copies** (S–M) — tell Satchel where a repository is cloned on this PC: its branch, uncommitted
  changes and whether it's ahead or behind, with *Open in VS Code / Explorer / terminal*.
- [ ] **Snippets as gists** (S) — keep a snippet as a GitHub gist (with your token), and bring gists in as snippets.
- Already listed: GitHub, more (issues and pull requests waiting for you, Dependabot alerts, a release drafted from
  CHANGELOG.md) and After 1.5.3 (Is my copy up to date?, Download the new version, groups, follow what you star, a
  digest, other places).

### Snippets & prompts

- [ ] **Prompt versions** (S) — versions of a prompt with the answer each one got pasted beside it, and a mark on the one
  that works best.
- [ ] **Run it** (S–M) — a PowerShell or shell snippet run with its blanks filled in: shown in full first, run only
  when you say so, the output kept beside it.
- Already listed: Snippets everywhere.

### Cheat sheets

- [ ] **Practise a sheet** (S) — hide what each key does and quiz yourself, or turn a sheet into a Flashcards deck.
- [ ] **The sheet for the app you're in** (M) — a key pressed anywhere shows the cheat sheet for the app in front (VS
  Code, Excel…) on top. Needs *Tray and quick capture* first.
- Already listed (*After 1.5.17*): from a link, a row straight from Ctrl+K, sheets in your order, sections that fold, letter
  size, a sheet on the dashboard or in a window of its own, editing a row in place, from a PDF, rows to Snippets or
  Flashcards.

### Flashcards

- [ ] **Fill-the-gap cards** (S) — write a sentence with gaps ("The capital of {{France}} is Paris"); each gap becomes
  a card.
- [ ] **Pictures and sound** (S–M) — images on cards, and the answer spoken by Windows' voices (for languages).
- [ ] **Type the answer** (S) — type it, then see how close it was.
- Already listed: Flashcards from what you've collected, Imports from other apps (Anki).

### Clock

- [ ] **Alarms** (S) — an alarm at a time on chosen days (while Satchel runs), with snooze.
- [ ] **A meeting across time zones** (S) — pick an hour and see everyone's local time from your world clocks, with
  working hours shaded.
- [ ] **Interval timer** (S) — rounds of work and rest for workouts (HIIT, Tabata), logged in Health.
- Already listed: Clock: focus sessions.

### Insights

- [ ] **What goes with what** (M) — simple patterns across tabs: sleep against mood, workouts against sleep, results at
  the tables against hours slept — each with how sure it is.
- [ ] **Your own charts** (M) — any numbers Satchel keeps, charted over time the way you want (like Spin & Go's
  Studio).
- Already listed: Insights: year in review, Watch time in Insights.

---

## New tabs

### New ideas

- [x] ★ **Meters** (S–M) — electricity, water and gas readings: use per day and per month, the cost from your tariff,
  this year against last, a sudden jump that might be a leak, and a reminder to read them. Ties in with the bills in
  Money and the invoice sections in the File vault. *(1.6.1)*
- [x] ★ **Licenses & keys** (S–M) — software and game keys you own: the key, the version, seats, where it's installed,
  when you bought it and for how much (Money), and renewals with reminders. Unredeemed game keys (bundles, gifts) in a
  list of their own. *(Since 1.5.10 the Software tab knows where each program is installed and links its licence in
  the Vault — this could become a "Licence" part of a Software entry instead of a tab.)*
  *(1.6.1: a tab of its own, and a program's keys in Software)*
- [ ] **Workspaces** (S–M) — one click opens what a kind of work needs: apps, folders, links and a Satchel page
  ("Poker": the client, the session timer, a playlist; "Dev": VS Code, a terminal, GitHub), and closes them after.
- [ ] **Devlog** (S–M) — dated entries per project with screenshots and GIFs, linked to commits and releases on GitHub,
  shown as a timeline and exported as a web page or a post.
- [ ] **Domains & sites** (S) — your domains and websites: registrar, renewal date and cost (Money), the security
  certificate's expiry checked online, up or down, and reminders before anything lapses. (*Homelab* is the local side.)

**Maybe — more niche**

- [ ] **Chess** (S–M) — your games from Lichess or Chess.com (public, by username): rating over time, your openings and
  how you do with each, by time control. Gamble's statistics, for chess.
- [ ] **Screen time** (M) — which apps you use and for how long (read on this PC only, never sent), a day by the hour,
  and focus apps against the rest.
- [ ] **Wardrobe** (S–M) — clothes with photos and sizes, outfits, what you last wore and what to give away; the weather
  suggests what to wear.

**Obscure — parked**

- [ ] **Home PC** (S as a launcher, M inside a tab) — reach your home PC from Satchel. Two ways it could work: a button
  that starts AnyDesk (or RustDesk) with the home PC's address and the password from the Vault, in AnyDesk's own window;
  or the home desktop inside a Satchel tab through Windows' own Remote Desktop (the home PC needs Windows Pro). AnyDesk
  itself can't be put inside Satchel (no free way to embed it). **Parked 2026-11-17: too much security risk for now** —
  remote control of a PC is what attackers want most. If it's ever picked up: only over a private network (Tailscale
  or your own VPN — never Remote Desktop's port 3389 open to the internet), AnyDesk with its access list and two-step
  sign-in, the password only in the Vault, and no remote-control code of Satchel's own.

### Already listed in Possible feature addition.md

Not repeated here, just named so they're all in one place:

- **Picked earlier:** Meals, Home & car.
- **Maybe:** Travel, Goals, Wishlist & price watch, Homelab, Decisions.
- **More niche:** Pets, Plants & garden, Ideas inbox, Time tracking & invoices, Deliveries, Places, Tools, Events &
  tickets, Family, Planner, Writing studio, Voice memos, Clipboard & screenshots, Weather, My teams, Routines,
  Timeline, Inspiration, Breathing & meditation.
- **From the first ideas list:** Habits, Worlds, Pixel studio, Documents, Automations.
- **Gamble:** Sports research, Tips.

Of those, the ones that would do the most with what Satchel already has: **Meals** (the Recipe book and Money's basket
are there), **Home & car** (the File vault, Money and reminders are there), **Travel** (Bucket list, countdowns, the File
vault and Money) and **Habits** (Today, Insights and the reminders are there).
