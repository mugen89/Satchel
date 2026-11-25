# Possible feature additions

Ideas for after Satchel 1.2.0, collected 2026-11-09. None of these are built yet.

**How to use it:** tick what you want (`- [x]`) and tell me *"build the ticked items in Possible feature addition.md"*.
Sizes are rough: **S** a small addition · **M** about one tab's worth of work · **L** bigger than that.

Going tab by tab instead: [Possible tab enhancements and new tabs.md](Possible%20tab%20enhancements%20and%20new%20tabs.md)
(2026-11-17) has new ideas for every tab and new tabs, and names the ones already waiting here.

> **Before new features:** the move to .NET 10 (support for .NET 9 ends 2026-11-10) and a visual check of the 1.2
> pages. Both are in [Session log.md](Session%20log.md) under *Open items*.

## After 1.5.17 — Cheat sheets (added 2026-11-25)

1.5.17 made the tab quick and added importing (files, dropped files, pasted text), updating a sheet from its file, a sheet
as a file, and a Claude Code sheet to try it with. Next:

- [ ] **From a link** (S) — paste a web address (a README on GitHub, a gist, a page) and import what's there, like recipes
  do; *Check for a newer one* on a sheet that came from a link.
- [ ] **A row straight from Ctrl+K** (S) — the search palette finds single rows ("git stash — Put changes aside"): Enter
  copies it, and the sheet is one key further.
- [ ] **Sheets in your order** (S) — drag them in the list (today: favourites first, then as they were added), and groups
  that fold.
- [ ] **Sections that fold, and "only these"** (S) — click a card's name to fold it, or keep a few pinned at the top.
- [ ] **Letter size** (S) — S / M / L for the sheets only, for a second monitor across the room.
- [ ] **A sheet on the dashboard** (S–M) — a widget with one sheet, or just some of its sections.
- [ ] **A sheet in a window of its own** (M) — on top of other apps, like the music player's window: the sheet stays in
  sight while you work in the app it's about.
- [ ] **Edit a row in place** (S) — double-click a row to change it, instead of finding it in the text.
- [ ] **From a PDF** (M–L) — most printed cheat sheets are PDFs; their text would have to be put back into columns.
- [ ] **Rows to Snippets or Flashcards** (S) — a row's menu: keep it as a snippet, or make a card of it.

## After 1.5.15 — Music (added 2026-11-24)

1.5.15 added what the user asked for after testing Music: tiles, songs renamed, tags to filter by, All tracks with
filters, moving and copying songs between playlists, the player in a window of its own with the volume always in sight —
and a switch for the question before deleting, in Music and in Videos. Next:

- [ ] **Saved filters** (S) — keep a filter of All tracks as a list in the side panel ("jazz over 10 minutes, not played
  for 3 months"): it fills itself from the tags and plays.
- [ ] **Tidy up many at once** (S) — Tidy up for the songs selected, with the new names listed before anything changes.
- [ ] **An artist for several songs** (S) — select songs and give them one artist's name (today it's one song at a time;
  tags already work on several).
- [ ] **Podcast episodes in the player's window** (S–M) — the same small window for an episode from Feeds.
- [x] **A smaller player** (S) — the window folded to one slim bar: title, buttons and volume only. *(1.5.16: the slim
  bar, with or without the song's name, and a pocket player with a click wheel.)*
- [ ] **The database kept open while it's in use** (M) — measured 2026-11-24 and, better, 2026-11-25. At times the
  computer (most likely its virus protection) makes *closing* a file that was opened for writing slow: about 72 ms for
  each MB — 1.8 s for a database of 25 MB — instead of 0.02 ms. It isn't about Satchel: a plain Python script was just as
  slow, on both drives, whatever was in the file. It comes and goes (2026-11-25: 16:34–16:54 slow, fast from 17:02 at the
  latest). Opening costs nothing, and a file opened only for reading isn't slow. Satchel opens and closes the database for
  every single query: 95–99 times at the start, 52 for the Dashboard, 63–69 for Today, 1 for Cheat sheets. With a made-up
  database of 1.3 MB the Dashboard took 10.6 s in that state, 0.4 s otherwise. Kept open, in that state: a read 0.01 ms, a
  change 0.7 ms, a change put into the main file at once 2 ms.
  So: one connection while Satchel is used, closed in the background after a while without a call — a call that comes
  while it's closing has to wait, so a minute on a fixed disk and a few seconds on a flash drive — and at once when
  locking, backing up, restoring, compacting, updating and quitting. Every save goes into the main file right away, as
  now. After an error the connection is thrown away and the next call opens a new one (a drive pulled out and back in).
  The time one closing takes could be shown in Settings → Data. `--debug-io-probe` measures it.
- [ ] **Song tags on the dashboard** (S) — a widget with your tags or playlists as tiles: a click plays one.
- [ ] **Playlists out and in** (S) — save a playlist as a text file or CSV with its links, and bring one in.
- [ ] **The same song twice** (S–M) — different videos of one song found by their names, to keep one of them.
- [ ] **Text boxes: the typed text's place** (S) — everywhere in Satchel, typed text starts about 10 pixels further in
  than the grey hint it replaces (seen while testing 1.5.15; it was so before).

## After 1.5.10 — Software (added 2026-11-18)

1.5.10 added the Software tab: programs, libraries and scripts with what each is for, places (Home, Work…) with what's
installed where and each script's file there, Scan this PC, Check everything here, installing what's missing, scripts run
in a window or inside Satchel. Next:

- [ ] **A Docker connection** (M–L) — *the user's idea (2026-11-18): "we can be making a docker connection at some point".*
  Containers, images, volumes and compose stacks on this computer (and on a server), with what each is for — start,
  stop, restart, logs, and stacks kept with their compose file like scripts are. Docker's own API (the named pipe on
  Windows) or the docker command; nothing changes until you press a button.
- [ ] **Find it in winget** (S) — "Find with winget" on a new program fills in its winget id, name and version from
  `winget search`, so it can be installed and checked.
- [ ] **Updates for what's installed** (M) — `winget upgrade` (and pip / npm outdated) at this place: which programs and
  libraries have a newer version, and Update for each or for all. *(1.5.14: an Update command and an Update button for
  each, and Update them for a script's requirements. Which ones have a newer version is still open.)*
- [ ] **A script's schedule** (M) — run a script every day / week / at start-up while Satchel is open, with the last
  runs and their exit codes kept (a short history per script).
- [ ] **Script output kept** (S) — the last few runs' output saved with the script (encrypted), not only until Satchel
  closes.
- [x] **Set up a new computer** (S) — a checklist view of the must-haves for a place, ticking itself as they get
  installed; export it as a note. *(1.5.11: lists — make one for "A new PC": what's missing here comes first, Install
  what's missing, Export as Markdown.)*
- [ ] **Licence keys at a glance** (S) — show the linked Vault account's licence fields (or copy them) right in the panel.
- [ ] **Uninstall** (S) — Windows' own uninstaller for a program found in its list (it asks first).
- [x] **Software on the dashboard** (S) — a widget with what's missing here and the scripts you run most. *(1.5.11: the
  Scripts widget, the user's ask — scripts of your choosing, in your order, as tiles or rows. "What's missing here" on
  the dashboard is still open: see a list as a widget, below.)*

## After 1.5.14 — Software: requirements, updates, drive places (added 2026-11-19)

1.5.14 added what the user asked for: an entry's notes when the mouse rests on it, a script's requirements (from a
requirements.txt, with Install beside what's missing, Install what's missing, Update them, Check them), an update command
for libraries and programs, and places that are drives (a flash drive found whatever letter it gets, its scripts run
from it on any computer). Next:

- [ ] **Requirements from other files** (S) — a `package.json` (npm), a PowerShell script's `#Requires -Modules`, a
  `pyproject.toml`'s dependencies, linked the way requirements.txt is.
- [ ] **What a script imports** (S) — the packages a `.py` file imports (`import requests`), offered as what it needs.
- [ ] **Which have a newer version** (M) — `pip list --outdated`, `npm outdated -g`, `winget upgrade`: "update
  available" beside each library and program, and Update for all of them (see "Updates for what's installed" under
  1.5.10 — 1.5.14 did the Update command and button).
- [ ] **Update a list** (S) — "Update them" on a list too, like its Install what's missing.
- [ ] **A drive's folder** (S) — open the drive place's drive in Explorer from the side panel; its free space beside
  its letter.
- [ ] **Copies of a drive** (S) — two flash drives with the same scripts (one a backup): either one counts, the first one
  plugged in is used.

## After 1.5.12 — Software: places and categories (added 2026-11-19)

1.5.12 added what the user asked for after adding a third place ("Dynamic flash") and their first scripts: tags for the
places each entry is for, one place's entries only (with counts), groups by place, categories of their own (+, rename,
recolour, delete with Undo), and a place switch on the Scripts widget. Next:

- [x] **Data folders as profiles** (M) — *the user's idea (2026-11-19): "on the sign window can we add a gear icon that
  can allow us to point to another data folder? essentially that creates a profile structure"* — with the default when
  the folder isn't there, and "back to the default" on the gear. *(1.5.13: the gear on the sign-in window — New
  profile…, Another folder…, the folders used before with names, Back to the default; a folder that isn't there opens
  the default with a notice; kept in Satchel.profiles.json next to Satchel.exe.)*
- [ ] **Switch profile from inside Satchel** (S) — "Switch…" in Settings → Data & backup or the sidebar's drive line:
  locks, then opens the gear's list (now it's Lock, then the gear).
- [ ] **A profile's colour and icon** (S) — shown on the sign-in window and in the sidebar, to tell Work from Home at a
  glance.
- [ ] **Move a profile** (S) — copy a data folder somewhere else (another drive) and open it there, from the gear.
- [ ] **Many at once** (S) — tick several entries and give them a place (or a category) in one go.
- [ ] **Your own order of categories** (S) — drag them in the side panel (they're by name now).
- [ ] **A dashboard profile's place** (S) — the Home and Work dashboard profiles open the Scripts widget on their place.
- [ ] **Merge two categories** (S) — renaming one to another's name moves its entries there (it's refused now).

## After 1.5.11 — Software: tiles, lists, the Scripts widget (added 2026-11-18)

1.5.11 added what the user asked for after trying 1.5.10: the dashboard's Scripts widget, tiles with icons and pictures
of your own, lists of what a task needs, licence tags and download links. Next (the Docker connection above stays the
user's pinned idea):

- [ ] **Steps on a list** (S) — lines that aren't Software entries ("get the API key", "copy the config"), ticked as you
  go, beside the programs and scripts.
- [ ] **A list on the dashboard** (S) — what a task still needs at the place you're at, with Install what's missing.
- [ ] **Start a program from its tile** (S–M) — its .exe from Windows' list (or one you pick), so tiles launch programs
  as well as scripts.
- [ ] **Scripts per dashboard profile** (S) — the Home and Work dashboards each with their own scripts on the widget.
- [ ] **Your own order** (S) — drag tiles (and a list's entries) into the order you want.
- [ ] **Paste a picture** (S) — for an entry's icon, from the clipboard (a screenshot of a logo).

## After 1.5.9 — side panels, more links, updates on the dashboard (added 2026-11-18)

1.5.9 folds every tab's side panel (Ctrl+Q, the top bar's button, the rail), links to tasks, contacts, videos, bills,
vault accounts and files, and offers a new version on the dashboard's greeting. Natural follow-ups:

- [ ] **Resize the side panels** (S) — drag a panel's edge to make it wider or narrower; each tab remembers its width.
- [ ] **Peek at a folded panel** (S) — resting the mouse on the rail slides the panel out over the page, and it slides
  back when the mouse leaves (no need to unfold it to pick another section).
- [ ] **Fold the second column too** (S) — Notes' list of notes, Mail's list, the Vault's list of profiles: a key for
  the middle column, so a note, a mail or a profile gets the whole width.
- [ ] **Focus mode** (S) — one key folds the sidebar and the tab's panel together, and brings both back.
- [ ] **Link to even more** (M) — calendar events, bookmarks, recipes, games, shows, sprites, spreadsheets, sketches and
  snippets in the [[ picker too.
- [ ] **[[ in plain text boxes** (M) — a task's, a bill's, a contact's or an account's notes are plain text: let [[
  work there as well, so those can link out (they can only be linked to now).
- [ ] **A peek at what a link points to** (S) — resting the mouse on a link in a note shows a small card: the task's
  due date, the bill's amount, the video's thumbnail, the file's size.
- [ ] **Updates: install on the next start** (M) — download a new version in the background and install it the next
  time Satchel opens (asking once), instead of while you work.
- [ ] **Updates: skip this version** (S) — "Not this one" on the greeting's button hides it until the next version.

## After 1.5.3 — following other people's projects (added 2026-11-17)

1.5.3 added GitHub → Following: other people's projects checked for new releases (or commits, or tags), a New mark and a
toast when one comes out, the release notes and download links in Satchel, a dashboard widget. Natural follow-ups:

- [ ] **"Is my copy up to date?"** (M) — tell Satchel which version of an app you have installed (or let it read the
  version of an .exe you point at) and it says "you have 1.21, 1.22.3 is out" instead of only "something new".
- [ ] **Download the new version** (M) — a Download button on a release that picks the right file for Windows
  (…win-x64.zip / .msi / .exe), saves it to Downloads and checks its .sha256 when the release has one.
- [ ] **Groups and tags** (S) — sort what you follow into groups (tools, libraries, games) with a filter, like
  Bookmark groups.
- [ ] **Follow the projects you star, by themselves** (S) — with a connected profile, an option to follow every project
  you star on GitHub (and stop when you unstar it).
- [ ] **A digest instead of toasts** (S) — one note a day (or a week) listing what came out, for when a lot is followed.
- [ ] **Other places** (L) — GitLab and Codeberg projects, and PyPI / npm / NuGet packages, in the same list.

## After 1.5.2 — upcoming bills (added 2026-11-17)

1.5.2 added Upcoming bills: bills, subscriptions and loan instalments due in the next week or month (a switch it
remembers), what they come to, a bar per day, ✓ to mark one paid with Undo. Natural follow-ups:

- [ ] **Paid automatically** (S) — a bill or subscription on auto-pay logs its payment by itself on the due date (into
  the ledger too), instead of waiting for the ✓; a toast says so, with Undo.
- [ ] **Will the money be there?** (M) — the widget compares what's due with what's in the account each one is paid
  from, and warns before a payment would take an account below zero (or below a floor you choose).
- [ ] **Pay a loan instalment from the widget** (S) — the ✓ on a loan's row too (Money → Loans' payment, the interest
  worked out), not only on bills and subscriptions.
- [ ] **Until payday** (S) — a third choice next to Week and Month: up to the day your money month starts (Money's
  "month starts on"), so you see what still has to go out before the next salary.

## After 1.5.1 — the dashboard's widgets (added 2026-11-17)

1.5.1 added 19 widgets (Subscriptions, Net worth, Savings goals, Budgets, GitHub repositories and releases, Up next to
watch, feeds, Flashcards, On this day, Bookmarks, What to cook, Snippets, Bucket list, Spin & Go, Invoices to pay,
Timers, Boards in miniature, Year progress, Storage & backup) and GitHub reads every repository's releases. Natural
follow-ups:

- [ ] **Free trials** (S) — a subscription can be a trial with the day it ends: a reminder a few days before the first
  charge, and the widget shows "trial ends Friday" so you can cancel in time.
- [ ] **Price changes** (S) — each subscription keeps its price history; the widget and Bills say when one went up
  ("+2 € since March") and what the year costs now.
- [ ] **Do I still use it?** (S) — a "last used" for each subscription (one click, or from a linked Vault login being
  copied); the widget points out ones you haven't used in a month.
- [ ] **Widget settings** (M) — choose what a widget shows: which board, which bankroll, which deck or feed, how many
  rows; two of the same widget on one profile (two boards side by side).
- [ ] **GitHub, more** (S) — issues and pull requests waiting for you on the widget, the contribution calendar when
  the widget is tall, and pick which repositories it lists.
- [ ] **A week at a glance** (M) — seven days side by side with dots for events, bills, episodes, invoices and
  countdowns; click a day for the Calendar.
- [ ] **Keep in touch** (M) — contacts you haven't been in touch with for a while (a "last talked" date on a contact,
  and how often you'd like to).
- [ ] **A gallery to add widgets** (S) — the Add widgets bar as small previews with a line on what each shows, grouped
  like the sidebar (Money, Track, Media…).

## After 1.5.0 — next steps (added 2026-11-16)

1.5.0 made checklists fast again, Mail and Videos check on demand (F5 refreshes every tab), Watching works like Games,
the File vault has sections you name with invoices in them, Money points at documents in the vault, and the 1,326-hand
grid became a PDF report. Natural follow-ups:

- [ ] **Read the invoice for you** (M) — when a PDF invoice comes into an invoices section, its text is read (on this PC)
  for the amount, the date, the due date and the number, and the fields are filled in for you to check.
- [ ] **Bills ↔ invoice sections** (S) — a bill in Money tied to a section of the vault ("Northwind Energy" ↔
  "Electricity bills"): marking the bill paid asks for its invoice, and the bill shows the latest one.
- [ ] **Remind me about invoices** (S) — a reminder a few days before an unpaid invoice is due (the bills' reminders
  already work this way).
- [ ] **Invoices report** (S) — a year's invoices per section as a table (or a PDF): for tax time and expense claims.
- [ ] **Speed check, everywhere** (M) — the same measuring as the checklists for the other tabs with lots in them
  (Videos with thousands of videos, Mail, Spin & Go with a long history, the Board): first open, coming back, scrolling.
- [ ] **Watching: drag the sections** (S) — reorder your own columns by dragging them (today: Move left / right in
  their menu, as in Games).
- [ ] **A quicker start** (S) — when Satchel opens, the Dashboard reads everything it shows in one go (most of a second
  the first time, measured while testing 1.5.0), and a tab you open meanwhile waits for it. Reading it in a few parts,
  the slow ones last, would let the other tabs in between.

## After 1.4.11 — next steps (added 2026-11-15)

1.4.11 made videos deletable (the bin on a card, the menu, the player; Undo; deleted ones stay deleted), the
Downloads list easy to clear, and other sites' videos play straight from the site. Natural follow-ups:

- [ ] **More sites without downloading** (M) — videos whose picture and sound come as separate pieces (DASH: Bilibili,
  some news sites) played by joining them in the player; sites that want you signed in (Vimeo, Reddit, Instagram) read
  with your browser's sign-in, if you allow it (yt-dlp can borrow it; asked first, per site).
- [ ] **Pick the quality when streaming** (S) — the stream's sizes in the speed menu's style (Auto, 1080p, 720p…), and
  a setting for the largest one on a slow connection.

- [ ] **Delete several at once** (S) — pick videos with Ctrl/Shift-click (or "Select") and delete them, or take their
  downloads away, in one go; "Delete all downloads…" for the whole list (with the space it frees).
- [ ] **Merge the copies** (S) — Refresh on a playlist in 1.4.9 and 1.4.10 made its videos again each time, so a
  playlist (and All videos) may show some twice. A one-off tidy-up: keep the copy with your progress and notes, move the
  playlist places onto it, delete the rest (with a summary first).
- [ ] **Recently deleted** (S) — the deleted videos listed to bring one back, and the list cleared. (1.4.11 keeps only a
  deleted video's id and channel, on purpose; this would keep its title too, for a while.)

## After 1.4.10 — next steps (added 2026-11-15)

1.4.10 brought the grid of every starting hand with its suits (the 1,326 to collect) and two new Spin & Go views,
Heads-up and Cards. Natural follow-ups:

- [ ] **The grid, more** (S) — filter it by position, stack depth or buy-in (aces on the button only, say); show the
  big blinds each hand made as the colour; a note when a hand gets its last suit.
- [ ] **Heads-up, deeper** (S–M) — heads-up by the opponent's style, by the blind level it began at, and a chart of
  your chips through each heads-up; how often you win from each share of the chips, as a curve against equal play.
- [ ] **A hand replayer** (M) — step through a hand street by street (from an exit, an all-in, a record or a big pot),
  with the cards, the bets and each player's chance.
- [ ] **Push/fold check** (M) — your shoves and calls at 15 big blinds and under against a standard chart for three
  players and heads-up: what you shove that the chart folds, and the other way round.
- [ ] **Cards, more** (S) — card luck month by month, a chart of your hands' strength over time, and how often the board
  pairs, brings a flush, or comes all one suit.

## After 1.4.9 — next steps (added 2026-11-15)

1.4.9 brought Spin & Go bankrolls (deposits, withdrawals, the Bankroll, Days, Streaks and Bucket list views, Their
style), Bookmark groups and card looks, Videos tabs, whole playlists and other sites, and the GitHub tab. Natural
follow-ups:

- [ ] **Videos from sites that want a sign-in** (S–M) — Vimeo and Reddit now refuse yt-dlp without one (checked
  2026-11-15). yt-dlp can use a browser's sign-in (Firefox's cookies; Chrome's are locked on Windows) or a cookies
  file you export; the cookies would stay on this PC and only go to that site.
- [ ] **FFmpeg offered on the spot** (S) — when another site sends its video in pieces (Dailymotion does), offer to set
  FFmpeg up right there instead of the message.
- [ ] **Stop-loss and stop-win per bankroll** (S) — a daily limit for each bankroll, a warning while you log games, and
  the bankroll rule saying when to move up or down a level.
- [ ] **Bucket list, more** (S) — a note when something gets ticked off, a Bucket list tile on the Board, a picture of a
  ticked item to share.
- [ ] **GitHub, more** (S–M) — issues and pull requests waiting for you across every repository, Dependabot alerts, a
  GitHub tile on the Dashboard, and a release drafted from CHANGELOG.md.
- [ ] **Videos tabs, more** (S) — settings per tab: hide Shorts, notifications, the download quality.
- [ ] **Bookmarks, more** (S) — find dead links, a group's own sort, a group shared as an HTML page.

## Spin & Go files and statistics — next steps (added 2026-11-14, with 1.4.7)

1.4.7 reads PokerStars tournament summaries and hand histories and shows the statistics in seven views. Natural
follow-ups:

- [ ] **Bring files in by themselves** (S–M) — *1.4.8 has the folders and Pull (by a click, or when Spin & Go opens).*
  Still open: watch the folders while Satchel runs and pull new files as they arrive, with a small note.
- [ ] **More tiles and charts** (S–M) — a tile per buy-in, per opponent or per session; Studio charts with two measures
  (win rate and games together) and a period of their own; export a chart as a picture.
- [ ] **Head to head, next** (S–M) — *1.4.8 has the view; 1.4.9 has their style in depth (a style map, habits against
  the average opponent, tips, estimated ranges).* Notes and a tag per player (regular, loose, shover…) shown
  wherever they appear; two players side by side; head to head on the Board; their ranges by stack depth once enough
  hands are shown.
- [ ] **Hand replayer** (M) — step through any stored hand (seats, cards, every action, the pot), from the all-ins, the
  biggest pots or a game.
- [ ] **Push / fold check** (M–L) — your shoves and calls against a standard chart for the stack depth and position:
  where you shove too wide or too tight, and what it cost.
- [ ] **Player notes and tags** (S–M) — a note and a tag (reg, loose, shover…) on an opponent; shown when you meet them
  again in a game you bring in.
- [ ] **More sites** (M each) — GGPoker Spin & Gold, 888poker Snap / Blast, Winamax Expresso, iPoker Twister: a reader
  per site behind the same import.
- [ ] **PokerStars in other languages** (S) — summaries and hands written in German, Spanish, French or Italian.
- [ ] **The site's multiplier table** (S) — type a site's published prize-pool odds; see how your draws compare (luck in
  the pools themselves).
- [ ] **A tilt warning while you play** (S) — when your own numbers show you do worse after a few losses in a row, the
  live session suggests a break at that point.
- [ ] **Rewards and rakeback** (S) — chests, cash rewards and leaderboard prizes as Spin & Go income, so the real
  return includes them.
- [ ] **Cash games from hand histories** (M) — the same reader for cash tables: sessions, bb/100, positions.

## Stocks, the Money links, Gmail — next steps (added 2026-11-13, with 1.4.6)

1.4.6 built the Stocks tab (watchlist, practice money, broker portfolios linked to Money, trades with reasons, holdings,
news feeds, your rules, a check of your money), Gamble's results in Money, and Gmail's pacing. Natural follow-ups:

- [ ] **Broker statement import** (M) — trades from a CSV export (Trading 212, XTB, Revolut, Interactive Brokers), matched
  to the stocks by ticker or ISIN, duplicates skipped.
- [ ] **Monthly investing plan** (S–M) — "200 € on the 5th into VWCE": a reminder on the day, and one click logs the buy at
  that day's price (dollar-cost averaging made easy).
- [ ] **Dividend calendar** (S–M) — expected payouts from the history (who pays when, about how much), on the calendar.
- [ ] **Earnings and ex-dividend dates** (M) — filled in automatically from a source that allows it (Yahoo's needs a sign-in
  token; Nasdaq has US companies only).
- [ ] **Tax year summary** (S–M) — per calendar year: gains and losses on sales (by stock), dividends with tax held back,
  fees; as a printable page / PDF for the tax return.
- [ ] **Target mix and rebalancing** (M) — say what share each holding (or kind: shares, bonds, cash) should be; see the gap
  and what to buy to close it.
- [ ] **Compare with an index** (S) — the portfolio's line against the S&P 500 or the MSCI World over the same time.
- [ ] **Crypto** (S–M) — BTC-USD and the like already work as tickers; a wallet portfolio without a broker, and coins'
  own news.
- [ ] **Alerts beyond price** (S) — a move of more than X% in a day, a new 52-week high or low.
- [ ] **Gamble: money in and out of a site** (S) — *1.4.9 has it for Spin & Go bankrolls (deposits, withdrawals, fees,
  bonuses as transfers, money out and money in).* Still open: the same for cash games, sports bets and slots sites.
- [ ] **Gmail: slower first sync on new Google projects** (S) — if the pacing still meets the limit on your PC, sync
  fewer messages the first time and the rest in the background.

## Mail and Google Calendar (the user's idea, 2026-11-12)

*The Mail tab with Gmail (several accounts, one inbox, mail → task / note / vault) is built — 1.4.4.*

- [ ] **Outlook / Microsoft 365 in Mail** (M–L) — Outlook accounts next to the Gmail ones, in the same inbox: sign-in
  through Microsoft Graph (an app registration in Entra ID, like the Google one), folders instead of labels, the same
  mail → task / note / vault.
- [ ] **Google Calendar sync** (M–L) — connect one or more Google accounts (Outlook calendars through the same Microsoft
  sign-in): their calendars as layers on the Calendar tab, events you add in Satchel go to the calendar you pick, and
  changes come back. Read-only first, then two-way. Goes further than *Calendar subscriptions* in section 4 (a public
  link, read-only). The Google sign-in from Mail can be reused: the same Google app, with the calendar scope added.

## New tabs — picked (2026-11-12)

The user's picks from the ten tab ideas, plus three of their own (recipe book, skills, cheat sheets), and Bucket list & countdowns from the second batch.
*Recipe book, Learning, Snippets & prompts, Cheat sheets and Bucket list & countdowns are built — 1.4.4. Health and Skills
(with Learning's courses counting towards a skill) are built — 1.4.5.*

- [ ] **Meals** (M) — a week's meal plan from the recipe book, a shopping list made from it, and what the basket cost
  (from Money's basket).
- [ ] **Home & car** (M) — things you own (serial number, warranty end, receipt), recurring jobs (car service, filters,
  boiler check, tyre change), car fuel and costs, insurance and registration renewals in the reminders.

## New tabs — maybe (2026-11-12)

- [ ] **Travel** (M) — trips with an itinerary by day, bookings and tickets (files in the vault), a packing checklist
  (checklist notes), a trip budget (Money's *allocated funds*), and a map of the places.
- [ ] **Goals** (M) — the year's goals by life area, each broken into projects, habits and numbers that fill themselves
  (books read, money saved, hours played), with a quarterly review.
- [ ] **Wishlist & price watch** (M) — things you want to buy, with links; prices checked online and an alert when one
  drops; bought → a payment in Money. The Steam wishlist would live here too.
- [ ] **Homelab** (S–M) — your local services (n8n, Docker containers, the Postgres stack, websites): up or down, open in
  one click, start / stop a container. Pairs with *Automations* in section 4.
- [ ] **Decisions** (S–M) — a decision journal: what you chose, why, what you expected and how sure you were; a reminder
  to look back later, and how often you were right. Fits the bets and trading too.

### Maybe — more obscure (second and last batch, 2026-11-12)

- [ ] **Pets** (S–M) — each pet with a photo, vet visits, vaccines and flea / worm treatments with reminders, weight,
  food and what it costs (Money).
- [ ] **Plants & garden** (S) — watering and feeding schedules, where each plant stands, sowing and harvest dates.
- [ ] **Ideas inbox** (S–M) — catch app, game, business and video ideas in a second; score them (effort, excitement),
  and promote one to a project, a board or a Worlds page. Like this file, inside the app.
- [ ] **Time tracking & invoices** (M) — a timer per project or client, a weekly timesheet, hours × rate → an invoice
  PDF, paid / unpaid into Money.
- [ ] **Deliveries** (S–M) — tracking numbers from shops and couriers, status checked online, "arriving today" on Today.
- [ ] **Places** (M) — restaurants, bars, shops and spots you've been to or want to try: rating, what you had, price,
  photos, a map; shares the map with Travel.
- [ ] **Tools** (S–M) — small everyday helpers in one place: unit and currency converters, date difference, loan and
  percentage calculators, QR codes, colour picker, Base64 / hash / JSON formatting.
- [ ] **Events & tickets** (S–M) — concerts, matches and shows you're going to: the ticket (vault), date and place, who
  goes with you (Contacts), and a log of what you've seen.
- [ ] **Family** (M) — shared lists and milestones for kids or relatives: school dates, sizes, medical notes, gift
  ideas per person (with Contacts' birthdays).
- [ ] **Planner** (M) — plan the day and the week by the hour: drag tasks, bills and calendar events into time blocks,
  see what's left over, and a short evening "how did it go".
- [ ] **Writing studio** (M) — long-form writing (a book, a game script, a blog): chapters you reorder, word-count goals
  and streaks, a distraction-free full screen, and export to Word / PDF / EPUB.
- [ ] **Voice memos** (M) — record a thought from the microphone, play it back, and turn it into text (offline speech
  recognition) → a note or a task.
- [ ] **Clipboard & screenshots** (M) — a history of what you copied (text, images), pinned clips, and a screenshot
  tool with arrows, boxes and blur, saved into Photos.
- [ ] **Weather** (S) — forecast by hour and day for your places, rain and frost warnings on Today, a widget.
- [ ] **My teams** (S–M) — the clubs and players you follow: next fixtures, results, league tables, kick-offs in the
  Calendar. A fan's view, not betting (that's the Sports research tab).
- [ ] **Routines** (S–M) — morning, evening, gym or shutdown routines as guided steps with a timer each; done routines
  count towards Habits.
- [ ] **Timeline** (M) — your life on one line: moves, jobs, trips, big purchases, milestones, photos; partly filled
  from what's already in Satchel (trips, CV, money goals).
- [ ] **Inspiration** (S–M) — images, colours, fonts and art references you save from the web or drop in, in collections;
  palettes picked from images. For Worlds, Pixel studio and the portfolio.
- [ ] **Breathing & meditation** (S) — breathing patterns with an animated guide, timed sits, a log of minutes.

## Mail, the new tabs, downloads, sidebar — next steps (added 2026-11-12, with 1.4.4)

*Built in 1.4.5: recipe amounts in words, Learning ↔ Skills, the study goal, dragging tabs between sidebar groups (plus
a group icon and colour).*

- [ ] **Mail: drafts, undo send, send later** (S–M) — drafts kept in Gmail, a few seconds to take a sent mail back, and
  mail written offline sent when you're back online.
- [ ] **Mail: rich replies and signatures** (S–M) — bold, lists and links in what you write (it's plain text now), and a
  signature per account.
- [ ] **Mail: rules** (M) — a sender or a subject → a label, a task or the vault, automatically; newsletters' unsubscribe
  links in one place.
- [ ] **Recipe book → Meals** (M) — the week's plan picks from the book, and its shopping list adds up the recipes.
- [ ] **Snippets everywhere** (M) — a system-wide key (over any app) that opens a small snippet picker and pastes the
  filled-in snippet where you were typing.
- [ ] **Bucket list on a map** (M) — the places of your bucket list (and where you've been) on a world map.
- [ ] **Downloads: playlists and channels** (M) — download a whole playlist, keep a channel's latest few offline, and
  remove downloads once they're watched (after N days).
- [ ] **Downloads: subtitles, 1440p and 4K** (S–M) — subtitles saved next to the video and shown in the player; bigger
  sizes (AV1 joins without FFmpeg; VP9 needs it).

## Health, Skills, the calendar — next steps (added 2026-11-13, with 1.4.5)

1.4.5 put every tab's dates on the Calendar (with a switch for each), added reminders for loans, goals, expiring files and
cards, new episodes, medicine and visits, and built Health and Skills plus a round of quick wins. Natural follow-ups:

- [ ] **Health: import from a phone or a watch** (M) — weight, sleep, steps and workouts from a Google Fit, Samsung
  Health, Garmin or Apple Health export (their CSV / XML files), without an account here.
- [ ] **Health: a summary for the doctor** (S–M) — one printable page (PDF): the medicine list, blood pressure and weight
  over the last months, recent results.
- [ ] **Skills: a map** (M) — the skill tree drawn as connected cards (like the board), sized by level.
- [ ] **Skills: resources** (S) — links, Library documents and decks on a skill (as courses have them).
- [ ] **Reminders in one place** (S–M) — Settings → Reminders: every kind with its own switch and how long before, and
  *Snooze* on a reminder.
- [ ] **Move a bill on the calendar** (S) — drag a bill or a payment day to another date to change it.
- [ ] **Calendar layers in the .ics export** (S) — export the dates from the other tabs too (bills, visits, milestones).
- [ ] **Sheets: find with wildcards** (S) — * and ? (or a regular expression) in the find box.

## Gamble — pinned for later: parsers, research, tips (the user's plan, 2026-11-12)

Not now — when real sessions start. In the user's words: *"mostly we will be doing parsers, so i can bring sessions data
and analyse it. for bets i want to connect to some stats sites. i need to know upcoming sports events in various sports
and leagues. when i like something i need to pull odds from sites. for the sports section basically we need something
like research tab. later i am planning to make some analyst agents that will be researching sports, analyze and push tips
from API. the tips should be its own tab but that is a later stage implementation."*

- [x] **Hand-history parsers** (L) — *built in 1.4.7 for PokerStars Spin & Go: tournament summaries and hand histories in
  batches (duplicates, updates, hands before summaries), sessions by the gap, and the statistics views (buy-ins, time,
  opponents, countries, hands with all-in luck, games). Next steps in the section at the top.*
- [ ] **Sports research tab** (L) — upcoming events across sports and leagues (fixtures, kick-off times in your zone),
  stats from stats sites, a shortlist ("I like this"), and the odds pulled for what's shortlisted; a pick turns into an
  open bet in one click.
- [ ] **Odds** (M) — pull prices for a shortlisted event from the user's chosen sources; best price, fair price after the
  margin, and how the price moved.
- [ ] **Tips tab** (L, later stage) — tips pushed in by the user's own analyst agents through an API (a local endpoint or
  a watched folder): each tip with its reasoning, price and stake; take it (→ an open bet), skip it, and track how the
  tips do.
- [ ] **Session import from sites** (M) — sports-bet history / casino session exports as CSV, matched to what's already
  logged.

## Checklists, board, Spin & Go, vault — next steps (added 2026-11-12, with 1.4.3)

*Built in 1.4.5: folding sub-items (notes and board cards), dragging a parent with its sub-items, align and distribute
on the board, Spin & Go pay tables and goals, renaming vault files on their card.*

1.4.3 built Spin & Go sessions with a game logger and stats, checklists with sub-items (notes, text notes, the board),
board selection / group moves / middle-button panning / board → checklist, and names of your own on vault files.

- [ ] **Checklist → board** (M) — the other way round: a checklist note laid out as connected notes (a mind map).

## File vault, CV, Portfolio, Gamble — next steps (added 2026-11-12, with 1.4.2)

1.4.2 built the File vault, the CV builder, the Portfolio, Gamble's poker / sports / slots pages with limits and breaks,
Steam numbers in Games and IMDb search in Watching. Natural follow-ups:

- [ ] **Files on other items** (S–M) — attach a vault file to a Vault account, a contact or a project (a VPN profile next
  to its login).
- [ ] **Bigger files** (M) — over 50 MB, stored as encrypted chunks next to the database instead of inside it.
- [ ] **Cover letters** (M) — a letter builder that matches the CV's look, with the job ad pasted next to it.
- [ ] **Job applications** (M) — where you applied, which CV went out, interview dates, the answer.
- [ ] **CV as Word (.docx)** (M) — some job sites ask for Word.
- [ ] **Publish the portfolio** (S–M) — push the exported site to GitHub Pages in one click (with the gh CLI).
- [x] **Gamble ↔ Money** (M) — *built in 1.4.6, the user's way: each settled result is one locked entry in Money, the
  account picked per site in Money.* Deposits to a site and withdrawals stay transfers you add in Money.
- [ ] **Poker tools** (M) — an equity calculator (hand against hand or a range) and notes on hands and opponents.
- [ ] **Sports-bet import** (S–M) — bets from a bookmaker's history export (CSV), and picks from a value analysis turned
  into open bets.
- [ ] **Staking** (S) — units, a staking plan and a bankroll line per kind.
- [x] **Trading** (L) — *built in 1.4.6 as its own tab, Stocks (see the section at the top).*
- [ ] **Steam extras** (S–M) — your wishlist from Steam with price-drop alerts; your own achievement progress (needs a
  Web API key).
- [ ] **Watching extras** (S–M) — trailers from YouTube, and seasons for IMDb-only shows TVmaze doesn't have.

## Money — more from the Finance Tracker (added 2026-11-11, with 1.4.1)

1.4.1 brought over the Finance Tracker's ledger: quick entry with payee / item memory, the basket and its typed shorthand,
accounts and transfers, balance checks, budgets (net, with carry-over), goals, loans with schedules, reports, keyword
rules and CSV import / export. Not brought over yet:

- [ ] **Allocated funds** (M) — take 300 for a trip, say what came back, remember what you can; the rest becomes one
  entry in a category you pick, and shrinks when you remember more.
- [ ] **Receipts as records** (M) — a receipt with its printed total, lines you can price later, a photo or PDF of it,
  and *pending / approved*.
- [ ] **Units** (S) — 1.5 L bottles, 0.4 kg of cheese: price per litre / kilo, to see things getting dearer.
- [ ] **Money calendar** (S–M) — a month grid of daily spending in Money. (Bills, payments and loan instalments are on
  the Calendar tab since 1.4.5.)
- [ ] **Explore and Pulse** (M) — the Finance Tracker's free-form charts: series by category, account, payee or tag; a
  running line per category.
- [ ] **Duplicate check** (S) — flag the same amount at the same payee a few days apart.
- [ ] **Subcategories** (S–M) — Food › Groceries, with budgets that cover the children.
- [ ] **Several currencies in the ledger** (M) — accounts in other currencies, with rates you set.

## Videos, Games and screens — next steps (added 2026-11-11, with 1.4.0)

1.4.0 built the mini player (from the list below), channel groups, the video grid's search / sort / grouping, theater
and full screen, chapters, private tabs, game categories and favourites, and the layout work for small and wide screens.
Natural follow-ups:

- [ ] **A video queue** (S–M) — *Play next* / *Add to queue* on any card, a queue you can reorder, and autoplay that
  follows it.
- [ ] **Transcripts** (M) — fetch a video's captions when it has them: search inside what was said, click a line to
  jump there, copy a passage into a note.
- [ ] **Watch time in Insights** (S) — hours watched per channel and channel group, per week.
- [x] **Mini player for Music and podcasts** (S–M) — the same small window for the song or episode that's playing.
  *(1.5.15: the music player in a window of its own. Podcast episodes are still open: see After 1.5.15.)*
- [ ] **Games: Steam wishlist** (S–M) — bring your Steam wishlist into the Wishlist column (it's public with your profile).
- [ ] **Compact density** (S–M) — a denser look (smaller rows and paddings) for small laptops, next to the interface size.

## Library folders and updates — next steps (added 2026-11-10, with 1.3.0)

- [ ] **Drop files onto a folder** (S) — files dropped on a folder row are imported straight into it (today they go
  into the folder that's open).
- [ ] **Show a document's folder** (S) — in *All documents* and in search results, a small folder name under the title.
- [ ] **Huge documents in under a second** (M) — lay out the first screens first and the rest while you read.
- [ ] **Release from GitHub itself** (M) — a GitHub Action that builds the zip and checksum and publishes the
  release when you push a version tag, so `release.ps1` and the upload aren't needed.
- [ ] **Signed releases** (M) — the updater checks a signature made with your own key, not only the checksum, so even
  someone with access to your GitHub account couldn't publish an update the app would install.
- [ ] **Early versions** (S) — a setting to also get pre-releases, for trying a version before it goes to everyone.

## Sheets and Library — next steps (added 2026-11-10)

The Sheets tab and the Library's Word / Excel import are new. Natural follow-ups:

- [ ] **Charts in Sheets** (M) — a column, line or pie chart from a selected range, kept with the sheet.
- [ ] **Colours, borders and wrapped text in Sheets** (M) — cell fill and text colours, borders, taller rows that wrap.
- [ ] **Formula help while typing** (S–M) — function names to pick from as you type `=VL…`, with their arguments.
- [ ] **Merged cells and filters** (M) — merge across columns; a filter row to show only some rows.
- [ ] **Money ↔ Sheets** (S) — send the Money tab's payments to a spreadsheet for your own sums and charts.
- [ ] **PDF and EPUB in the Library** (M–L) — read them as documents (already in the older ideas below).
- [ ] **Pictures from old .doc files** (M) — they live in a separate drawing format inside the file.

## My picks

1. **Backup to a second place.** On a flash drive, losing or breaking the stick is the biggest real risk, and
   today's automatic backups sit on the same stick.
2. **Tray and quick capture.** 1.2 added bill, task and podcast reminders, but they only go off while Satchel is open.
3. **Save articles to the Library + full articles in Feeds.** One reader that finishes the read-later loop for
   Bookmarks and Feeds.
4. **Year in review.** Cheap now that Insights already gathers everything.

## 1. Finishing touches to 1.2

These were in the original descriptions of things you picked, but didn't make it into 1.2.

- [ ] **Bookmarks: save an article to the Library** (S–M) — keep a page's readable text and pictures as a Library
  document you can read offline.
- [ ] **Insights: year in review** (M) — a yearly recap: books and games finished, hours played, shows watched,
  busiest days, mood across the year.
- [ ] **Flashcards from what you've collected** (M) — make cards from a note's lines or from your book quotes in Reading.
- [ ] **More live cards** (S–M) — a book, game, show or video on a board that stays in sync (progress, next episode,
  hours played).

## 2. New ideas for the 1.2 pages

- [ ] **Podcasts: queue, sleep timer, downloads** (M) — an *up next* list, stop after a set time or at the end of an
  episode, and optional downloads into `Data\` for offline listening (they take space on the drive).
- [ ] **Music: songs from the drive** (M) — play MP3 / M4A / FLAC files kept on the flash drive in the same player
  and queue as the YouTube links.
- [ ] **Feeds: full article** (S–M) — fetch the whole post when a feed only sends a summary. Shares the reader with
  *save an article to the Library* above.
- [ ] **Clock: focus sessions** (S–M) — work / break cycles tied to a task, with focus time in Insights and the auto-diary.
- [ ] **Photos: rotate, crop, find duplicates** (S–M) — fix a sideways photo, trim a screenshot, clean up pictures
  imported twice.
- [ ] **Collections: CSV import and export** (S) — bring in a spreadsheet you already keep, or take a tracker out.
- [ ] **Money: one total in your currency** (S) — totals are per currency today; add exchange rates (typed in, or
  fetched when online).
- [ ] **Imports from other apps** (M) — Goodreads → Reading, Letterboxd / IMDb → Watching, Anki → Flashcards,
  Google Keep → Notes, Todoist → Tasks.

## 3. Other new ideas across the app

- [ ] **Export everything** (S–M) — one button that writes all your content to plain files (Markdown, CSV, iCalendar,
  vCard, images) in a folder you choose, so nothing is ever locked inside Satchel. Unencrypted, with a warning.
- [ ] **Keep two copies in sync** (L) — for example the stick and a home PC, through a shared folder, with a clear
  choice when the same item changed in both places.
- [ ] **Interface in another language** (L) — dates already follow the language you pick; this would translate the
  rest of the app.

## 4. From the 2026-11-09 ideas list, not picked that round

The original descriptions, still possible.

**New tabs**

- [ ] **Habits** (M) — daily or weekly habits, with streaks and a heatmap of the whole year. They would also show on Today.
- [x] **Worlds** (L) — a wiki for game ideas: characters, places, items and lore pages that link to each other, a
  board showing how they relate, and a game design document template. *Built in 1.5.6: ten kinds of page with their
  own details and a picture, [[links]] and named relations, the Relations graph, the design document, export to the
  Library, an example world.*
- [x] **Pixel studio** (M) — a pixel-art editor for sprites, with palettes, layers, frame-by-frame animation and
  sprite-sheet export. *Built in 1.5.7: eight tools with mirror, two colours and palettes, layers, frames with onion
  skin and playback, undo, PNG / sprite sheet / animated GIF, to a board.*
- [x] **Documents** (M) — an encrypted file cabinet for ID scans, contracts, warranties and receipts, with expiry
  reminders and PDF preview. *Built in 1.5.4 as Documents in the File vault (kinds with their own details and warning
  times, notice dates, groups that fold).*
- [ ] **Automations** (S–M) — an n8n tab and a webhook link to your n8n.

**Upgrades to existing tabs**

- [ ] **Board: frames, shapes and drawing** (M) — labelled frames that group notes, shapes for diagrams, drawing
  directly on the board, checklist notes and selecting several notes at once.
- [ ] **Board: presentation mode** (M) — move from note to note along the strings with smooth zooming, plus a
  mini-map and PNG / PDF export.
- [x] **Library: e-books and PDFs** (L) — EPUB books in the same reading themes, PDFs in a built-in viewer, and
  highlights with margin notes. *Built in 1.5.8: EPUB → the reader (cover, chapters, pictures), PDFs in the viewer with
  page notes, highlights in four colours with notes beside the text, copied into a note.*
- [ ] **Calendar subscriptions** (S) — add an online calendar link (public holidays, a shared Google or Outlook
  calendar) as a read-only layer.
- [ ] **Vault: breach check and QR codes** (S–M) — check your passwords against known data breaches without sending
  the passwords themselves, and show Wi-Fi passwords as a QR code your phone can scan.
- [ ] **Sketch: layers and shapes** (M) — layers, lines and shapes, a ruler and mirrored drawing.

**Across the app**

- [ ] **Tray and quick capture** (M) — Satchel keeps running in the system tray, so reminders and checks continue;
  a keyboard shortcut opens a quick note or task box from any app.
- [x] **Links between everything** (L) — type `[[` to link notes, projects, books and boards, see what links back to
  each item, and a graph view that moves like the corkboard strings. *Built in 1.5.5: `[[` in notes and board notes
  (Library documents too, as `[[Title]]`), Linked from on notes, projects, books, boards and documents, and the Links
  tab's graph. 1.5.9 added tasks, contacts, videos, bills, vault accounts and File vault files.*
- [ ] **Templates** (S) — ready-made weekly review, game idea, trip plan and meeting notes for notes, projects and
  boards, plus your own.
- [ ] **Theme studio** (M) — design your own themes (colours, fonts, corner roundness, page backgrounds, subtle
  animation) and share them as files.
- [ ] **Backup to a second place** (M) — automatic encrypted backups to another drive or a cloud folder, plus a
  safe-eject button.
- [ ] **Achievements** (S–M) — points and badges for streaks, finished books and cleared backlogs, with an unlock animation.
- [ ] **Ask Satchel** (M–L) — optional AI help with your own API key: summarize a document, turn a note into tasks,
  or build a board from a brain dump.
