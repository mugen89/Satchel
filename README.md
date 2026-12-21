# Satchel — portable personal organizer

Notes, tasks, calendar, projects, an **encrypted password vault**, contacts, money (a ledger with budgets, goals and loans, plus subscriptions and bills),
bookmarks, corkboards, a sketchbook, a Markdown library, photos, a reading tracker, a game backlog, shows and movies,
custom collections, a YouTube companion, background music, feeds and podcasts, flashcards, timers and insights —
in one self-contained folder you can carry on a flash drive. No installation, no cloud storage, no accounts.

Built with C# / WPF on .NET 9, SQLite (EF Core), CommunityToolkit.Mvvm, Markdig and WebView2.

---

## Quick start

```powershell
# run from source
dotnet run --project src\Satchel

# build the portable release (self-contained, no .NET needed on the target PC)
.\publish.ps1              # ~165 MB, opens in about a second
.\publish.ps1 -Compress    # ~80 MB, but slower to start and uses about twice the memory
```

Then copy **`release\Satchel\`** to your flash drive and run `Satchel.exe`.

To publish a version that copies of Satchel can update to by themselves, `.\release.ps1` builds and packages it for a
GitHub release — step by step in **[GitHub and update instructions.md](GitHub%20and%20update%20instructions.md)**.
What changed in each version is in [CHANGELOG.md](CHANGELOG.md).
On first launch you create a master password and get a **recovery key** — store it somewhere safe,
away from the drive.

Open `Satchel.sln` in Visual Studio 2022 / Rider if you prefer an IDE.

## Where your data lives

Everything is stored next to the executable:

```
Satchel\
├─ Satchel.exe                 (+ a few native DLLs)
├─ Satchel.profiles.json       ← which data folder opens, and the ones used before (1.5.13; only once you use the gear)
├─ Profiles\<name>\            ← profiles made with New profile… — each laid out like Data\ below
└─ Data\
   ├─ satchel.db               ← all your content (encrypted)
   ├─ satchel.db-wal, -shm     ← only while Satchel has the file open (they're empty between two saves)
   ├─ Backups\                 ← daily automatic backups (last 10 kept) + a copy before every upgrade
   ├─ Logs\                    ← error log (never contains your content)
   ├─ Updates\                 ← the release notes from the last update check (a download sits here briefly)
   └─ WebView2\                ← player cache for videos, music and podcasts (only if you use them)
```

* Nothing is written to AppData or the registry.
* Running from source, the data folder is `src\Satchel\bin\<Config>\net9.0-windows\Data`.
* **Data folders as profiles** (1.5.13): the gear on the sign-in window opens another data folder — each one a Satchel
  of its own, with its own password. *New profile…* makes `Profiles\<name>\` beside `Data\`; *Another folder…* opens
  any folder; *Back to the default* returns to `Data\`. The choice and the folders used before are kept in
  `Satchel.profiles.json` next to `Satchel.exe`; a folder that isn't there (a drive not plugged in) opens `Data\`
  instead, with a notice on the sign-in window.
* `Satchel.exe --data "D:\Somewhere\Else"` uses another data folder for that start (it wins over the gear's choice).
* Re-running `publish.ps1` replaces the app files but **never touches `Data\`**.
* Updating: **Settings → Updates** installs a new version from GitHub (it backs up the database first), or copy the
  new app files over the old ones by hand. Older databases are upgraded automatically on the next start (a backup is
  made first).
* **The database stays open while Satchel is unlocked** (1.5.18) and is closed when it locks, when the computer goes to
  sleep and when you quit. On a disk that can be pulled out (a flash drive, a USB disk, a card) and in a network folder
  it's closed three seconds after its last use. Every save is in `satchel.db` itself before it counts as done. *Settings →
  Data & backup* says how long the last closing took: virus protection can make it slow, but it happens in the background.
* Close Satchel before unplugging the drive.

## Features

**Dashboard** — widgets: greeting and clock, up next, focus tasks, pinned notes, quick capture, vault favorites with
live 2FA codes, password health, calendar, stats, birthdays, active projects, continue reading, new videos, weather,
countdowns, a daily quote and, if you add them, world clocks, *rediscover* (a random old note) and the music player.
More to add from the bar (1.5.1): **upcoming bills** (1.5.2: bills, subscriptions and loan instalments due in the
next week or month — a Week / Month switch it remembers; (1.6.2) *Payday*: up to the day your money month starts, what
still has to go out before the next salary — what they come to, a bar per day, ✓ to mark one paid with
Undo — (1.6.2) a loan's instalment too, the interest worked out as in Money → Loans; (1.6.2) *will the money be there?* — each account that pays something, what's in it now and after, and a ⚠ on a
payment that would take it below zero, below the floor you set in the account (*Warn me below*) or a card past its
limit; the bell says so a week ahead), **subscriptions** (a month and a year, by kind, the next to renew), **net worth**,
**savings goals** (put money aside from the dashboard), **budgets**, **GitHub** (repositories with their newest
release and the latest releases, each one opening on GitHub), **following on GitHub** (1.5.3: other people's projects
you follow, the ones with a new release first), **up next to watch** (✓ for watched, with Undo),
**feeds** (episodes play from it), **flashcards** due with Study, **on this day** (a photo from this date years ago),
**bookmarks**, **what to cook**, **snippets** with Copy, the **bucket list**, **Spin & Go** bankrolls (while Gamble is
on), **invoices to pay**, **timers**, **boards in miniature**, **year progress** and **storage & backup**. And
(1.6.2) **habits today** (ticked there, with their streaks), **meters** (the one to read first, this month's use and
cost, *Read*), **next trip** (its picture, how soon, the packing; the trip under way first), **licences & keys** (what
ends, renews or must be redeemed next), **Home & car** (the jobs late or due soon, *Done* with Undo), **meals** (today's
and tomorrow's, ticked as cooked), **a highlight** (one of the day's few, starred or put to rest), **recently changed**
and **continue listening** (the audiobooks on the go, ▶ where you stopped). A widget reads its own data only while it's
on the dashboard, and steps aside while its tab is private and hidden.
* **Customize** (`Esc` when done): drag a widget to move it — it lands in the spot closest to where you hold it — and
  drag its corner to resize: the width snaps to columns, the height to 10 px (a widget given a fixed height shows more
  rows and scrolls; double-click the corner to fit the content again). Hide widgets or add them back from the bar —
  (1.6.2) a gallery: each widget as a small preview with a line on what it shows, grouped like your sidebar (General,
  Organize, Keep… — a tab moved to another group takes its widgets along), one group at a time.
* **Profiles** — different setups of widgets (say *Work* and *Evening*), each with its own widgets, order and sizes.
  Pick an icon for a profile and it gets a one-click shortcut in the top bar; `Alt+1 … 9` switches between all of them.

**Today** (`Ctrl+Shift+D`) — one page for a day: weather, what's due, events, a mood, and an **auto-diary** that
writes itself from what you did (tasks done, notes, reading, play, videos, episodes…) plus *on this day* memories
from earlier years. Step back through past days.

**Notes** — rich text (formatting, colours, pasted or dropped images, and checklist lines you tick right in the text —
`Ctrl+Shift+C`, or type `[] ` at the start of a line), checklists, lists, code snippets and journal entries. Notebooks,
tags, pinning, colours, archive, trash with undo, Markdown export.
* **An outline beside long notes** (1.6.1): a long text note with two headings or more (H1, H2) lists them beside
  the text — or under an *Outline* button when there's no room — to jump to, with the one you're in marked.
* **Text from a picture** (1.6.1): New note ▾ → *Text from a picture…* or *Text from a copied picture* (a
  screenshot: `Win+Shift+S`) — Windows' own text recognition reads it, offline; the note's ⋯ menu puts the text into
  the note that's open. It reads the languages Windows has text recognition for (Settings → Time & language).
* **Checklists with sub-items**: Tab / Shift+Tab move an item (and everything under it) a level in or out; ticking an item
  ticks everything under it, and an item is ticked when all its sub-items are. Parents show "2/3". Paste a list from
  anywhere: indents become levels and `- [ ]`, `[x]`, ☐ ☑, bullets and numbers are understood. Same rules in text notes
  and on the board.

**Links** (1.5.5) — in a note or a note on a board, type `[[` and pick a note, a project, a book, a board or a Library
document: what you typed becomes a link with its name (keep typing to narrow the list, `Enter` links, `Esc` leaves the
text as it is). `Ctrl+click` a link to open it. A link points at the thing itself, so renaming it doesn't break the
link. In a Library document, `[[Its title]]` does the same. Notes, projects, books, boards and documents show what
links to them under **Linked from**. The **Links** tab draws it all: each thing a dot (bigger the more it's linked),
each link a string that sags and swings like the corkboard's yarn — drag dots, drag the background to look around,
the wheel zooms, a double-click opens; pick one to see what it links to and what links to it, find by name, show or
hide each kind, and *Unlinked too* shows everything. Private items stay out of it while they're hidden.

**Tasks** — My day, Upcoming, lists, natural quick-add (`Call Ana tomorrow 5pm !high #work`), list and kanban views,
subtasks, reminders and **repeating tasks** (daily, weekdays, weekly, every other week, monthly, yearly or every
*n* days/weeks/months — also from quick-add: `Water plants every monday`). Completing one creates the next.
**Streaks** (1.6.1): a repeating task counts the times in a row it was done on time — a flame and the count by it,
and your best in its pane.
**Many at once** (1.6.1): Ctrl-click tasks to pick them, Shift-click to pick every one in between, then give them
all one date, list, priority or tag, take a tag off, mark them done or delete them — each with Undo (`Esc` lets them
go, `Ctrl+A` picks every task shown).

**Calendar** — month/week/agenda, drag to reschedule or resize, recurring events, coloured calendars, tasks and
birthdays on the calendar, `.ics` import/export. **Everything with a date** from the other tabs is there too, each with
its own switch under *From your tabs*: bills and payments, loan instalments, saving goals, project due dates and
milestones, countdowns, the bucket list, files and cards that expire, new episodes, courses, doctor visits and skill
milestones; *What you did* adds the journal, study and practice, workouts, cooking and play. Today and the dashboard's
Up next show the same dates.

**Projects** — a goal, status, dates, colour/icon/cover, milestones (drag to reorder), a task board
(To do / In progress / Done, drag between columns), notes, resources (links with fetched titles), a log of
updates, wins, blockers and decisions — and its own corkboard. A project's task list, notebook and board also
appear in Tasks, Notes and Board.
**A budget** (1.6.1): pick the project in a Money entry (*Item, count, tags, project…*) — the project's overview shows
what's spent against its budget, the newest entries and *Add an expense*.

**Travel** (1.6.1, a tab of its own) — trips day by day, and ideas for some (no dates yet, days to plan). Each day
takes plans typed in (*09:30 The castle* — a time first puts it at that time), ticked off as they're done and moved
by right-click; the bookings — a flight, a train, a bus, a car, a ferry, a stay, a ticket — keep where, when it leaves
and arrives, the booking code (copied like a password) and the tickets, kept in the File vault. A packing list starts
from the usual one or another trip's; the budget adds up what it cost, and the costs go into Money in a click. The
trip under way and those coming up show on Today, with what's left to pack, and a reminder comes the evening before.
A trip can have a picture (1.6.2: click its aeroplane), and *Other files for the trip* under the bookings.

**Mail** — your Gmail accounts, several at once: one inbox across all of them or one account at a time, conversations
with the older messages folded, labels, stars, archive, delete, spam, and search (typing filters the copy on this PC;
Enter searches Gmail). Reply, reply all, forward and new mail with attachments and address suggestions from Contacts.
Mail → task, mail → note and an attachment → File vault in one click; unread counts on the tab, a dashboard widget and a
notification for new mail. Mail is checked when you ask: when you open the tab (if it's been two minutes) or press F5 —
nothing runs in the background unless you choose it in Settings. Pictures from the internet are held back until you ask (they tell the sender you opened the
mail), and scripts in mail never run. You sign in on Google's own page in your browser: Satchel keeps an encrypted
sign-in token and an encrypted copy of recent mail, never your password. Connecting needs a free Google Cloud "app" of
your own — *Connect Gmail* walks through the ten-minute setup. Keys: `J` / `K` next / previous, `R` reply, `A` reply
all, `F` forward, `E` archive, `Delete`, `S` star, `U` unread, `Ctrl+Enter` send.

**Vault** — profiles with any number of accounts, 13 templates, custom fields, live TOTP codes, password
generator, strength meter, history, expiry, password health, CSV import/export. *Collapse all / Expand all* (1.5.4) folds
a profile's accounts to their names, each with quick copy buttons for the user name and password; it's remembered.

**File vault** — small files kept encrypted inside Satchel (up to 50 MB each): VPN profiles, scans of documents, keys
and certificates, contracts. Drop them anywhere on the page (or paste them); each has an optional name of your own (shown
above the real file name, only inside Satchel), a note, tags, a section, a favourite star and an optional expiry date
(*Expiring* lists what runs out within 30 days).
* **Sections** you name yourself, with an icon and a colour (IDs, Car, Work…): drop files on the page while one is open,
  or drag a card onto it; right-click one to rename, move or delete it (its files stay).
* **Invoices & bills** — sections for invoices ("Anthropic bills", "Electricity bills"…): each invoice keeps who it's
  from, its number, the amount, the date, when it's due and when it was paid. The section adds them up (this year, not
  paid yet, the next one due), *All invoices* lists them all, due dates are on the Calendar, and **Money** can point its
  entries, bills and loans at them (*Record the payment in Money* fills in an entry from the invoice).
* They only come out through Satchel: a **preview** inside the app (pictures, text and settings, Word and Excel files,
  PDFs, audio and video, what's in a ZIP — nothing is written to disk), **Save a copy**, or **Open** in its app — a
  temporary copy in `Data\Temp` that's wiped when Satchel locks or closes; if that app changes the copy, Satchel offers to
  keep the changes as a new version. A file can also be dragged out to a folder.
* **Versions**: replacing a file keeps the earlier ones (up to ten); restore or save any of them.
* **Files kept with things** (1.6.2) — a contact, a project, a task, a Home & car thing, a meter, a licence and a trip
  have *Files*: *Add a file…* (or drop one there) keeps it in the File vault, in a section named after the tab, and with
  that thing; *From the File vault…* keeps one that's there already. Each opens from Satchel's data like any vault file;
  *Take it off* leaves it in the File vault (Undo). The same file isn't stored twice, and a private thing's files are
  private too.
* **Recently deleted** keeps deleted files for 30 days. Text-like files are compressed before they're encrypted.
* **Documents** (1.5.4) — a file can be a document of a kind (ID card, passport, driving licence, residence permit,
  insurance, contract, warranty, receipt, medical, certificate, car or home papers, tax letter…) with the details that kind
  needs: whose, number, issued by, issued and valid-until dates, the notice to cancel and "renews by itself" for contracts
  and insurance, what a warranty or receipt was for and its price, and how to renew it. *Documents* in the side panel lists
  them by kind; files dropped on a kind come in as it. Each kind warns in time (a passport six months ahead, a warranty two
  weeks) — or as you set it — and a contract with notice also before the last day to cancel it.
* **Groups that fold** (1.5.4) — group the list by section, kind of file, kind of document or month added; a group's
  heading folds it (remembered), and the side panel's groups fold too.

**Software** (1.5.10) — the programs, libraries (pip, npm, winget… packages) and scripts on your computers, with what
each is for. **Places** (Home, Work…) know which computer you're at by its name: what's installed at each, each script's
file there, Scan this PC, Check everything here, and installing what's missing in one window. Scripts run in a window or
inside Satchel with their output beside them. Tiles with each entry's own icon, lists of what a task needs, licence tags
and download links (1.5.11); tags for the places each entry is for, one place's entries only, and categories of your own
(1.5.12). The dashboard's **Scripts** widget runs the scripts you pick, with a place switch.
* **Notes on hover** (1.5.14) — rest the mouse on an entry and its notes show (on a tile: what it's for, then its notes).
* **A script's requirements** (1.5.14) — *Needs* is the libraries it uses: *From requirements.txt…* links a pip
  requirements file's packages (the libraries you have, new ones for the rest), with **Install** beside what isn't
  installed here, **Install what's missing**, **Update them** and **Check them**.
* **Updates** (1.5.14) — an *Update command* for each library and program (empty: the usual one for its package
  manager, or `winget upgrade` with its winget id) and an **Update** button beside Install.
* **Places that are drives** (1.5.14) — right-click a place → *A USB / removable drive…* and pick the flash drive. It's
  found by its serial number (or name) whatever letter it gets, so a script saved as `E:\Scripts\x.py` runs from
  `G:\Scripts\x.py` on another computer; its scripts run on any computer it's plugged into, and say "Dynamic flash isn't
  plugged in" when it isn't. *Its drive letter on this computer…* sets a letter yourself, per computer.
* **Settings files** (1.6.1) — *Settings files* in the side panel keeps config files (a PowerShell profile, .gitconfig,
  VS Code's or Windows Terminal's settings, any file) with copies from each place: how each stands here, *What changed*
  line by line, a change kept by itself, *Put the newest copy here* (or any copy) with Undo, and all of them at once on
  a new computer.
* **Starts with Windows** (1.6.1) — what Windows starts on this PC as you sign in (the Run keys, the Startup folders,
  apps' startup tasks), each with what it's for from its Software entry; the ones turned off and those whose file is
  gone marked, one that isn't in Software added in a click. Only read.
* **PATH and variables** (1.6.1) — PATH's folders in the order Windows looks (the missing, doubled and empty ones
  said), *Which one runs?* for a command, the variables (secret-looking values hidden until asked), and *Variables it
  needs* on a script — typed, or found in its file — each set here or not. Only read.
* **Installers on the drive** (1.6.2) — *Keep an installer…* on a program (or drop one on *On the drive*) copies it into
  Satchel's data on this drive, with the version it installs (an MSI's own, else from its name or the file's details)
  and who signed it (Windows' check: signed, changed since, not signed). **Install** runs the newest one from there —
  on any computer, without the internet — and so does *Install what's missing*; each one also has its own Install, its
  switches for a quiet install, and how it compares with the version installed here. Deleted, it waits in Recently
  deleted with its file.

**Licences & keys** (1.6.1) — the software and game keys you own: the key itself (hidden but for its end until shown;
copied, it stays out of Windows' clipboard history and is cleared after a while), the account it's on and the store,
the computers it may be on and which ones it is on, when it was bought and for how much (into Money in a click), and
when it ends or renews, with a reminder days before. Keys still to redeem — a bundle's extras, a gift's — have a list
of their own, the day to redeem by first, and so do the ones given away; a program in Software shows its keys.

**Contacts** — phones, emails, address, birthday, photo; vCard import/export.
**Gift ideas** (1.6.1): on a contact's page — mark one given (and add it in Money), see what you gave before and what
it cost; a name day on each contact, and a reminder a week before a birthday or name day.

**Money** — a personal ledger (from the Finance Tracker), with sections in its side panel:
* **Overview** — any financial month (it can start on payday): spent, earned, net, net worth, six months as a chart
  (click a month), where it went, budgets, what's coming up, balances, the latest entries.
* **Entries** — the ledger by day, filtered by period, direction, category, account or text (or an amount); edit, copy,
  delete with undo; CSV export and import (the Finance Tracker's export imports as it is).
* **Quick entry** (N / I / Ctrl+N) — amount first, category chips in your order, payee suggestions that fill in the usual
  category, account and amount, amount chips, an optional item and count (its price is remembered), day chips, tags.
  **Basket** (B) — several things at once: one-click usual items per group, or typed lines (`2x beer 5.40 #drinks`,
  `chips - snacks - 1 - 1.85`, `3 beer 2.50 each`), with a receipt total that saves the rest as "Other items".
  Uncategorised entries are filed by the item's group, the payee's usual category or keyword rules.
* **Bills & subscriptions** — weekly to yearly, every *n* days, or once; what's due next, *mark paid* with a payment
  history (paid from an account, it's written into the ledger; a bill asks for its real amount), totals per currency,
  spending by category, the matching vault profile, a document from the File vault, and a reminder a few days before
  each payment. One *paid automatically* (card / direct debit) pays itself on its due date (1.6.2): the payment is
  logged on that date (into the ledger too, from an account in your currency), a toast says so with Undo; due dates
  that came while Satchel was closed are caught up when it opens (those of the last 45 days), and one you undid waits
  for you.
* **Documents** — an entry, a bill or a loan can point at a file in the File vault (the invoice, the receipt, the
  contract); an entry with one shows a 📎 that opens it.
* **Budgets** — monthly caps per category or for all spending, net of money coming back, optional carry-over, a dot per
  month for how they went, and suggestions for categories without one.
* **Accounts** — balances (opening balance + entries), net worth (minus loans, plus money lent), drag to reorder, move
  money between them (W; not spending unless you say so), *Check* to compare with reality and correct the books,
  archive, a link to the Vault entry with the IBAN or card; (1.6.2) *Warn me below* — what to keep in it, for
  Upcoming bills' warnings.
* **Goals** — savings targets with progress, what to save each month for the date, *Bought it* (optionally into the
  ledger).
* **Loans** — borrowed or lent, payments split into interest and principal, the full schedule, the payout recorded so
  net worth doesn't drop; (1.6.2) an instalment paid a few days early counts for it (the next one due is the one after).
* **Reports** — any range against the one before: in and out over time, categories both ways with the change, top
  payees and items.
* **Setup** — currency, the day the month starts, categories (drag to order; archive), payees (rename / merge), items
  (regroup), keyword rules, import and export.

**Invoicing** (1.6.0) — your own invoices, proformas and credit and debit notes. Your details (ЕИК, VAT number, МОЛ,
IBAN, a logo) and your clients' (or from Contacts), numbers that follow on by themselves (10 digits; proformas on a row of
their own), lines with quantity, unit, price, discount and VAT, the reason for 0 % VAT, and the amount in words in
Bulgarian, English or both. The page beside the editor shows the invoice as it will print: three looks, a colour, A4 or
US Letter, one language or both. *Issue* keeps the PDF in the File vault; *Paid*, overdue and *Cancel it* keep track;
*Print* and *PDF*. A wrong ЕИК or ЕГН check digit, or a mistyped IBAN, gets a hint.

**Home & car** (1.6.0) — what you own and what it needs: things with their serial number, price, warranty and receipt
(kept in the File vault), vehicles with their plate and VIN, and jobs that come back (a service every year or 15,000 km,
the insurance, the vignette, the boiler check), with reminders and a layer on the Calendar. Fuel and costs give a
vehicle's l/100 km and what a kilometre costs; *Coming up* shows what's due, late or about to leave its warranty.

**Meters** (1.6.1) — electricity, water, gas and heating meters: write down what each shows now and then (a day and a
night figure for two rates; a new meter starts again) and see what that comes to — a day, this month at the pace of
late, this year against last up to the same day, month by month beside last year — and what it costs, from the price
per unit and a fixed amount a month, beside what was paid on its bill in Money. A jump in the latest readings (half
as much again as usual, or more — a year before counts, so winter heating isn't one) is said, with a word on what it
might be; a reminder comes on the day it's read.

**Stocks** — for following and keeping track of shares and funds, made for starting out. Prices from Yahoo Finance's
public pages (a little delayed; only the tickers are sent), exchange rates into your currency.
* **Watchlist** — today's move, a month's line, where the price sits in its year; find a stock or a fund by name or
  ticker (a few broad index funds are shown as examples); a price alert that speaks once; a date to watch on the calendar.
* **Portfolios** — practice money (real prices, nothing at stake) or your broker account. A broker portfolio gets its own
  Investments account in Money: a sale's gain or loss, dividends, interest and fees land there; money in and out are
  transfers. Buying isn't spending, so the account holds the cash plus what the shares cost, and net worth adds what
  they're worth today.
* **Overview, Holdings, Trades** — value against the money put in, the mix, what each holding cost, is worth and made,
  every trade with its reason, the year's sums (what a tax return asks for), CSV export.
* **News** — headlines for each stock (Yahoo Finance; Google News for funds) and market feeds you pick.
* **Plan and rules** — your rules, ticked before every real buy; a warning when one stock passes your limit; checks from
  Money before investing; a basics cheat sheet and places to learn.
* **A stock's page** — its chart from a day to five years with your buys and sales on it, the numbers, what you hold,
  your notes, its trades and news.

**Gamble** — off by default (turn it on in Settings → Sidebar & online). A record of poker, sports bets and slots — each
settled result is also an entry in Money (locked there; Money picks the account, for each site):
* **Poker** — cash games and tournaments: buy-in, cash-out, hours; net, an hourly rate, cashes, big blinds per 100 hands;
  start a session live (the clock runs, rebuys add up) or log it afterwards.
* **Spin & Go** — **bankrolls**, each starting with an amount, with its own games, folders and screen names; deposits,
  withdrawals (fees, on its way), bonuses and corrections, which Money shows as transfers, fees and income. Many short
  games, often on several tables at once: log each game as it ends (buy-in, the
  prize pool it drew, where you finished — keys 1–3 work too; shared big pools take a typed prize). Win rate against the
  break-even rate at your pools, average pool, the result without the multiplier luck, games an hour, tables at once,
  streaks, a running total per game; breakdowns by pool, place, buy-in, tables and site; past sessions game by game;
  every game as CSV. Spin & Go Max (3–8 players) too.
  * **From the site's files** — PokerStars tournament summaries and hand histories, files or whole folders (or dropped on
    the page), in batches: duplicates skipped, a later summary with the final places updates its game, hands may come
    before or after their summary, a game logged by hand is replaced by the file's. Games become sessions by the time
    between them; $0.92/$0.08 is shown as a $1 game; the site's dollars are converted for Gamble's totals and Money.
  * **Statistics in views** — Overview, Buy-ins (each in depth: win rate against break-even, luck taken out, pools,
    places, how sure, pace, swings, fees, months), Time (findings with how sure they are; hour, weekday, a day × hour
    grid, time into a session, game number, tables, after wins and losses, breaks), Opponents (your record against each,
    how they play, the hands they showed), Countries (and regions), Hands (VPIP, PFR, shoves, steals, c-bets,
    showdowns, positions, stack depths, the 169 starting hands, all-in luck, biggest pots) and Games (search by player,
    country or tournament; open a game for its players and all-ins). Filter by period, buy-in and site.
  * **Pull in new files** from the folders the site saves to (set once; finds PokerStars' own folders): only new or
    changed files are read, and a hand still being played waits for the next pull.
  * **Board** — your own page of tiles (figures, charts, tables, findings, your charts), moved and sized by dragging.
  * **Studio** — your own charts: what to show, grouped by what (or a grid of two), nine kinds of chart, colours and
    options; saved and pinned to the Board.
  * **Hands** also has 3-bets and 4-bets, limps, big-blind defence, street-by-street aggression, check-raises, your
    shoving and calling ranges, blind levels, all-ins by equity, showdowns by made hand and the chips line without luck.
  * **Head to head** — pick a player you meet often: results between you, who finishes higher, heads-up, and from the
    hands the chips between you, pots, showdowns, all-ins, how you answer each other, their style next to yours, what
    they showed.
  * **Shared prize pools** (PokerStars pays 80% / 20% at 10×) are read from the summaries, shown in Buy-ins and used when
    you log a game by hand.
  * **Bankroll** (the balance over time, deposits and withdrawals, months, buy-ins per level by your rule, a variance
    check over the next 1,000 games), **Days** (every day, a calendar, weekdays), **Streaks** (runs of wins and of games
    without one, stretches, drops, waits, against chance) and a **Hand bucket list** (made hands, flops, starting hands,
    all-ins, pools and milestones ticked off from your hands, plus goals of your own) and, on demand, a **PDF report of
    every starting hand, suits and all** from every session — the 1,326 on the 13 × 13 grid, the pots won with each, how
    often each was dealt, and every suit's counts.
  * **Heads-up** (reaching and winning heads-up against what your chips said, the first knockout, knockouts, who knocks
    out whom, how you go out, game length, records) and **Cards** (what you were dealt and the flops you saw against the
    odds, how strong your hands were, the longest waits, your best and worst starting hands).
  * **Their style** in Head to head: a style map, two dozen habits against the average opponent, tips, street by street,
    month by month, and estimated ranges as grids.
* **Sports bets** — singles, accumulators and bet builders (the legs' odds multiply), free bets, cash-outs, void and half
  results; settle open bets with one click. Yield, hit rate, your own odds (expected value) and closing odds (how good the
  price was); breakdowns by market, sport, bookmaker, competition and odds.
* **Slots** — money in and out, the total wagered (the real return-to-player), spins, the biggest win.
* **Overview** — all three together: net, a running-total chart, month by month, open bets, what's running.
* **Limits and breaks** — a monthly loss limit with a warning, a time check while a session runs, and breaks that close
  the tab for a day to three months (ending one early asks for the master password). CSV export.

**Sheets** — spreadsheets with formulas:
* Open **Excel** (`.xlsx` with formulas, number formats, bold / italic, alignment, column widths and frozen rows; old
  `.xls` with its values) and **CSV**, or drop them on the page. Export to `.xlsx` (opens in Excel, LibreOffice and
  Google Sheets), to CSV for Excel on this PC, or copy into the Library as tables.
* 100 functions: SUM, AVERAGE, COUNT(A), MIN / MAX, ROUND, IF / IFS / IFERROR, AND / OR, SUMIF(S), COUNTIF(S),
  AVERAGEIF(S), VLOOKUP / HLOOKUP / XLOOKUP, INDEX / MATCH, TEXT, TEXTJOIN, LEFT / MID / RIGHT, SUBSTITUTE, DATE, TODAY,
  DATEDIF, EOMONTH, NETWORKDAYS and more. References to other sheets work (`Budget!B6`); a formula that uses its own
  result shows `#CYCLE!`.
* Type numbers the way your Windows region writes them (`1 234,50`), percentages (`12%`), amounts (`12,50 лв`,
  `€12.50`), dates and times.
* Click cells into a formula while typing it; copy, cut and paste — also with Excel — with formulas adjusting; fill
  down / right; AutoSum; sort (a header row stays on top); insert and delete rows and columns (formulas follow);
  number formats; undo / redo; several sheets per file; the sum, average and count of the selection at the bottom.

**Bookmarks** — cards or a list, **groups** (a colour and an icon; drag cards between them and into order; or group by
site or tag), tags, favorites and *read later*; titles, descriptions and icons are fetched for you. Cards as full cards,
compact rows, big icons or pictures in three sizes, each card with its own look if you like (badge, accent, picture,
notes), and a button on every card that opens the link. Import from Chrome / Edge / Brave (read only) or any browser's bookmarks HTML; export HTML. Drop links in.

**Recipe book** — recipes with ingredients (in sections if you like) that scale with the servings — as written, in metric
or in US units — and steps with a timer button wherever a step says "25 minutes". Photo, course, cuisine, tags, notes,
times and a rating. *I cooked it* keeps a history (the date, a rating, a note for next time). **Cook mode** shows one big
step at a time (`→` or `Space`, `←`, `Esc`) with the ingredients beside it, and keeps the screen awake. **From a web
page**: paste a recipe's link and Satchel reads it (most recipe sites publish their recipes in a standard format).
Ingredients → a Shopping list in Tasks (ticked ones count as already at home), and a recipe as a PDF.

**Meals** (1.6.0) — the week's breakfasts, lunches and dinners from the Recipe book (or just a name, such as "Pizza
out"), ideas from your recipes, *Copy last week*, *Cooked*. The **shopping list** adds up the week's recipes, each scaled
to how many it's for, by aisle and with what you paid last time; the **basket** goes into Money in one go, and *Baskets*
shows what each week cost. Meals have their own layer on the Calendar.

**Board** — free canvases of notes, **photos** and **link cards**:
* Notes edit like the Notes tab: a floating toolbar with bold, italic, underline, strike, headings, **checklists**
  (click a box to tick it), bulleted and numbered lists, colours, highlight, code, sizes and images. Double-click a
  note's top bar (or ⤢) to open it large with the full toolbar.
* **Insert from Satchel**: put notes (copied as editable board notes — checklists keep their boxes), photos from the
  gallery, videos, games, books, shows and movies, bookmarks, projects and task lists on the board — several at
  once, from different tabs. Games, books, shows, projects and task lists become live cards; new cards find free space.
* Paste or drop images (photo notes with captions, double-click to enlarge) and links (title and preview image
  are fetched; YouTube links show the thumbnail and open in the Videos player).
* **Connect notes**: drag the dot on a note's edge onto another note. Connections can have a colour, a label and an arrow.
* **Corkboard style**: cork texture, wooden frame, push-pins (pick their colour) and **strings of yarn that sag
  and swing** when you move notes. Drag from a pin to tie a new string.
* **Live cards** that stay up to date: a task list, a note, a project, a countdown, a world clock, the weather,
  what's playing, a game, a book and a show or movie.
* **Private notes**: mark a single note private from its ⋯ menu, or the whole board from the board menu. A private
  note takes its connections with it while private items are hidden.
* **Video study**: dock a YouTube video on the board and press `Enter` to pin a note at the current moment; notes
  with a time chip jump the video there.
* **Several notes at once**: drag a box on empty canvas, Ctrl+click, or Ctrl+A; drag one to move them all, arrow keys to
  nudge, colour or delete them together (one Undo).
* **Move around** with the middle mouse button (anywhere, over notes too), or the scroll bars and wheel.
* **Turn into a checklist**: the board (or the selected notes) becomes a checklist or list in Notes, nested by the strings
  between notes — a mind map's hub first, the notes connected to it under it. Board notes can be checklists with
  sub-items themselves (Add → Checklist).
* Zoom, tidy up, multiple boards.

**Worlds** (1.5.6) — a wiki for each game idea. A world has a name, a pitch, a genre, a colour, an icon and a cover,
and pages of ten kinds — characters, places, items, factions, creatures, lore, events, quests, notes — each with the
details its kind asks for (a character's role, species, age, goal, flaw and look; a place's type, climate, who lives
there…), a picture (choose it or drop it), a line under its name and text where `[[` links to other pages (or to notes,
projects, books, boards and documents). **Relations** read as sentences — *Wren · apprentice of · Old Tamsin* — and
show on both pages. The **Relations** view draws the world as a graph whose strings carry the relations' names (plain
strings are `[[links]]`); a double-click opens a page. Every world starts with a **game design document** — a question
to answer under each heading (pillars, core loop, mechanics, progression, world and story, art, sound, interface,
scope as a checklist…). **Export to the Library** puts the whole world into one document in a *Worlds* folder (the
design document, then every page with its details, picture, relations and text — exporting again updates it). *Try an
example* makes a small made-up world to look around in. Deleting a page or a world has Undo.

**Sketch** — a sketchbook for doodles, diagrams and game-level ideas: pen (pressure-sensitive with a tablet),
marker, eraser, lasso select (move/resize/delete), 12 colours, sizes, undo/redo, paper styles (plain, grid,
dots, lined, dark), a reference image to trace over, PNG export, copy, and *To board* (adds it as a photo note).

**Pixel studio** (1.5.7) — sprites drawn pixel by pixel (16 × 16 up to 128 × 128, or up to 256 in code): pencil,
eraser, fill, line, rectangle and ellipse (filled or not), colour picker and move — left button the first colour,
right button the second (see-through = erase) — and *mirror* to draw both sides of the middle at once. Two colours
with a hex box and hue / saturation / brightness sliders, a palette (click, right-click, Ctrl+click to remove) and sets
to start from. **Layers** (add, copy, move, hide, rename, flip, clear) and **frames** (add, copy, move, delete) with
onion skin and *Play* at 1–24 frames a second; undo for everything. *Save as* a PNG of the frame, a sprite sheet or an
animated GIF (scaled up, crisp), or *Put on a board*. The pixels are stored compressed, layer by layer and frame by
frame. Keys: `B E G L R O I M` for the tools, `X` swaps colours, `H` mirror, `F` filled, `,` `.` frames, `P` play.

**Library** — drop files anywhere on the page (or use *Import*), or write your own:
* **Markdown** (`.md`, with the pictures it points to) and **text** (`.txt` in UTF-8, UTF-16 or an old Windows code
  page such as Cyrillic 1251; line breaks are kept).
* **Word** — `.docx` and old `.doc` become Markdown with headings, bold / italic / strike / code, bulleted and
  numbered lists, links, tables and footnotes (pictures too, for `.docx`). **RTF** works the same way.
* **Excel and CSV** (`.xlsx`, `.xls`, `.csv`, `.tsv`) become tables, one per sheet; the toast offers *Open in Sheets*
  for the real spreadsheet.

* **E-books** (1.5.8, `.epub`) — title, author and cover at the top, then every chapter in reading order with its
  pictures, lists, quotes, tables and links out; read in the same themes as everything else.
* **PDFs** (1.5.8) — kept whole (encrypted) and shown in a built-in viewer, with notes for its pages beside it
  (*Show it* opens the viewer at that page) and *Save the PDF* to write it out again.

The Library itself:
**Highlights** (1.5.8): select words and pick a colour (or *With a note*); they're marked in the scroll and page views
and listed beside the text with a note each — *Show it* scrolls there, a highlight follows its words when the text
above it changes (and says when the words are gone), delete has Undo, and *Copy them all into a note* fills a note.
**Links** (1.5.5): write `[[Its title]]` and the reader shows a link to the note, project, book, board or document of
that title (a document first when two share it); what links to a document shows under its title.
**Folders** in the left pane, as deep as you like: drag documents (and folders) onto a folder, or use ⋯ → *Move to
folder*; a search looks in every folder. A private folder hides everything in it, its folders included. Deleting a
folder keeps what's inside (it moves up a level), with *Undo*. Documents from before folders keep their old
"collection" as a folder. Big documents stay quick: the page is kept while you visit other tabs, and the editor only
loads the text once you start editing.
Reader with themes (*Match app*, *Paper*, *Sepia*, *Night*), fonts, size, line spacing and width, justify +
hyphenation, table of contents, find (Ctrl+F), remembered reading position, edit mode with live preview,
syntax-coloured code, tables, task lists, footnotes. **Page view** lays a document out like a PDF (A4, Letter,
book or fit-to-window, margins, one or two pages side by side) with page turning from the keyboard.
Export `.md` or print / save as PDF.

**CV builder** — CVs written once and printed beautifully: your details and photo, a profile, and sections (experience,
education, skills with levels, languages, projects, certificates, courses, awards, volunteering, interests, references,
or your own) you can reorder, hide and fill. Four looks (Modern, Classic, Compact, Minimal), ten colours, sans or serif,
A4 or Letter, a live preview of the page, and **Save as PDF** (also a web page or Markdown). Copy a CV to tailor it for a
job; pull projects in from the Portfolio.

**Portfolio** — the work you're proud of: pictures (the cover first), the story in Markdown, skills, links, who it was
for and when; featured pieces, drafts and archived ones. Start one from a project. **Export as a website** (a home page
and a page per piece, ready for GitHub Pages or any host) or **as a PDF**.

**Photos** — a gallery for photos and screenshots: add files or whole folders, drop or paste them; grouped by
month, albums, favorites, captions, a viewer with zoom, slideshow, copy / save, *pin to a board*. Pictures are
stored encrypted inside Satchel (up to 2048 px, EXIF date and rotation kept); your originals are never changed.

**Reading** — shelves (reading, want to read, finished, stopped), progress by page with +10/+25 buttons,
reading sessions and a 14-day chart, streak, yearly goal, ratings, notes, quotes (with a quotes wall), and an
online search (Open Library) that fills in the details and the cover.

**Highlights** (1.6.1, a tab of its own) — every highlight and quote in one place: the Library's highlights, Reading's
quotes, the notes at a video's moments and the rows you mark in a cheat sheet (right-click a row), each with its note
and where it's from, opened there (the Library scrolls to it, a video starts at its moment). Three come back on Today
each day — further apart each time (4 days, 10, 25… a year), sooner when starred; *Not again* rests one — and any
one becomes a flashcard in a *Highlights* deck in a click. Lists for today's, starred, each tab's and resting ones.

**Learning** — courses with their provider, lessons done out of the total, a status (studying, planned, paused, done,
dropped) and a target date. A **study timer** (it keeps counting if Satchel closes) or time logged by hand; hours this
week, this month and in all, a streak and an 8-week chart. Link what you learn with: a **Flashcards** deck (with its
cards and how many are due), a **Library** document, a **YouTube playlist** or video (saved in Videos, playing from the
course) or any web page. **Certificates**: the date, credential ID and link, and the file kept in the File vault.
A **study goal** (minutes a day or hours a week) with an evening reminder when the streak is about to break; a course can
count towards a skill in Skills.

**Skills** — a tree of skills (sub-skills under a parent) that level up with the hours: practice you log or time, the
study time of courses linked from Learning, and what you had before; ten levels from Beginner (0 h) to Grandmaster
(1000 h), a parent growing with its sub-skills. Milestones with dates (on the calendar), the next step, notes, a weekly
practice goal, a practice timer that survives a restart, and a dashboard widget.

**Health** — weight (with a goal), sleep, workouts (minutes, distance, calories, effort), blood pressure, resting pulse
and steps, in kilograms or pounds; charts on the overview and in Insights. **Medicine** with times and weekdays, a
reminder at each time with *Taken* on it, doses left and a refill reminder, or taken when needed. **Doctor visits**,
tests, check-ups and vaccinations with a reminder before, what to bring, the results after and a results file in the
File vault. All of it encrypted.

**Habits** (1.6.1) — something you mean to do every day (or on some days, or so many times a day: each tap counts
one) or so many times a week; ticked in the tab or on Today's *Habits* card. Each has its streak (today doesn't break
it until it's over), its best run, how often it was done lately, the last seven days and its year — a square a day,
darker the more of it was done, a click on one putting a forgotten day right. A reminder at its time on a day it's due
and not done yet, with *Done* on it (a weekly one only when the days left are just enough). Pause one for a while (off
Today and its reminder), or delete it — with its days, and Undo.

**Games** — a status board (Playing, Backlog, Wishlist, Completed, Dropped — drag between columns) and a cover
library, hours and completion, ratings, notes, a **session timer**, play log, and Steam search for cover art and genres.
**Categories of your own** (*+ Category*): extra board columns such as *On hold*, *Co-op* or *Replay*, with a name, icon
and colour; drag games into them (they keep their status, so stats still know what you finished), rename, move or delete
them from the column's ⋯ menu, or make one private. **Favourites**: the heart on a cover or a card's menu; *Favourites*
shows only them, and the library can filter by favourites and by category. On wide screens the columns stretch to fill.
**Steam import**: read the games on this PC (no account needed) or your whole Steam library (a Web API key kept in the
Vault), pick which ones to add, and sync play time. **On Steam** (in a game's panel): its reviews, how many play right
now, price and discount, Metacritic, release date, developer and how rare its achievements are — straight from Steam, no
key needed; *Find it on Steam* links a game you added by hand, and *SteamDB* opens its price history and player charts.

**Watching** — shows and movies: search looks in IMDb's title list as well as TVmaze and iTunes (and fills in what's
missing from Wikidata and Wikipedia, matched by the IMDb id), episode tracking by season,
*watched next*, statuses (watching, planned, on hold, completed) as a board or posters. Like Games, the board takes
sections of your own (Not completed, Rewatch, With friends…) that you add, rename and move; shows keep their status in
them. The posters filter by every column and section, and by **Not completed** (everything not marked completed).

**Collections** — your own trackers for anything (wine, plants, LEGO, gear…): pick the fields (text, number, date,
rating, choice, yes/no, link…) or start from a template, then browse as cards or a table.

**Bucket list & countdowns** — things to do once in your life: type one and press Enter, or pick from ideas. Each has a
kind (travel, adventure…), where it stands (someday, planned, doing), a date or a year, a place, notes, a colour and a
photo. Ticking one off asks how it was (and throws confetti); done ones keep the date and your words. **Countdowns** to
the dates that matter (a trip, a release, a match) sit on top, on Today for the next two months and in a dashboard
widget; *Count down to it* makes one for a bucket-list item.

**Videos** — follow **YouTube channels** (paste a link or @handle — no account, no API key; uses the public
RSS feeds) and get their new uploads with a badge and a notification. Channels are checked when you ask: opening Videos
(if it's been half an hour) or F5 — or in the background, if you choose it in Settings. Save any video, *watch later*, *continue
watching*, history, hide Shorts.
* **Tabs** — like profiles: each with its own channels, groups, playlists and saved videos; move a channel or a video
  between them; a tab can be private.
* **Playlists** — a whole YouTube playlist in order (thousands of videos), watched from the first one you haven't seen,
  refreshed, downloaded all at once.
* **Other sites** — Dailymotion, the Internet Archive, Bilibili and the many other sites yt-dlp reads: saved here and
  played in the player straight from the site (yt-dlp finds the video's address when you click it: one file, or an HLS
  stream), or downloaded for offline. (1.6.2) Picture and sound sent as separate files (Bilibili, Instagram, some news
  sites) play together, kept in step; a stream in many small pieces is offered as a download instead. (1.6.2) Sites
  that want you signed in (Vimeo, Reddit, Instagram) are read with your browser's sign-in if you allow it — asked once
  per site (Firefox works best: Chrome and Edge lock theirs while they're open); Videos → Downloads lists them, ✕
  forgets one. Satchel keeps no sign-in: yt-dlp takes it from the browser each time it reads the site.
* **Channel groups** — folders in the side panel (Study, Music…) with an icon and colour: drag channels onto them (or
  *Move to group…*), fold them, click one to see all its videos, mark it private, or switch its notifications.
* **Browse** — search titles and channels, sort (newest, oldest, title, channel), group the grid by channel, channel
  group or date, and pick small, medium or large thumbnails; the grid fills any width. (1.7.0) Two more views: **List**,
  a line for each video, and **Details**, each video with its description — its links open in the browser, its times
  play the video from there, its links are also listed under it, and *Full description* shows all of it. Switching
  keeps your place.
* **Save from the card** (1.7.0) — the *Save* button on every card puts the video in Saved without opening it (it stays
  new; it isn't Watch later or a download): for the videos you watch in the browser.
* **Pick several** (1.7.0) — the tick on a card, Ctrl+click, Shift+click for a run, Ctrl+A for the whole list (then a
  click or Space picks too). The bar at the bottom: *Mark seen*, *Watched*, *Watch later*, *Save*, *Download*, *Move to
  tab*, *Delete* (Del); marking, saving and deleting have Undo, and a delete is one entry in Recently deleted. Esc picks
  none.
* **Tidy up** (1.7.0) — the broom next to *Follow channel*: let old videos go by rules (seen but never watched, watched
  long ago, new and never opened, old Shorts, only a channel's newest so many), each showing how many it finds. Saved,
  Watch later, downloaded, in a playlist, on a board, with notes, half-watched or playing ones always stay. One entry in
  Recently deleted, one Undo; or on its own once a day (off unless you turn it on), with a note in the bell.
* **Watch inside Satchel** — the video is as big as the window allows at 16:9 and is never cut off, on a small laptop
  or an ultra-wide monitor. **Theater** mode (`T`) gives it the whole width, **full screen** (`F`, `Esc` to leave)
  covers the monitor. Speed (0.5×–2×), autoplay of the next video, the description (1.7.0: its links open, its times
  jump there), and **chapters** read from it (click one to jump). **Timestamped notes** (click a time to jump there),
  resume where you stopped, and a **notes board** for a video (a corkboard with the video and your notes, strung
  together).
* **Mini player** (`I`, or just leave the tab while a video plays) — the video keeps playing in a small window that
  stays on top, even over other apps: play / pause, ±10 s, speed, a note at the current moment, and back to the page
  at the same moment (double-click its title). It keeps the video's shape when resized and remembers its place.
* **Downloads** — keep a video as a plain MP4 (or only its sound, as M4A) in a downloads folder of your choice — not
  encrypted, so any player opens it: 1080p, 720p, 480p, 360p or sound only, with the progress on the card. A downloaded
  video plays from the file, offline too, and seeks instantly. Files can move: Satchel finds them again inside the folder
  by the video's id, marks the ones it can't find as *Missing* (they play from YouTube meanwhile), and *Look in a
  folder…* or *Find the file…* links them up again; an unplugged drive is reported as such. The download tools (yt-dlp
  and a small JavaScript runtime, about 25 MB; FFmpeg optional) are fetched once, when you say so, into `Tools\` next to
  the exe. On the Downloads list, each card's button takes the download away and keeps the video (deletes the file,
  clears a failed download, forgets a missing copy, cancels one in progress).
* **Delete a video** — the bin on its card, *Delete video…* in its right-click menu, or *Delete* under the player: its
  notes, its places in playlists and its downloaded file go with it, and *Undo* brings back all but the file (with *Ask
  before deleting* off, the file too). A deleted
  video stays deleted: its channel's new videos and a playlist's next check leave it out (saving it again yourself
  brings it back).
* Keys in the player: `Space`/`K`, `J`/`L`, `←`/`→`, `F`, `T`, `I`, `N` (note), `M` (mute), `Shift+.`/`Shift+,` (speed).
* Watching a video counts as using Satchel, so auto-lock waits while it plays.

The player **blocks ads** (best effort — YouTube changes often; switch it off in Settings if a video misbehaves).

**Music** — play **YouTube and YouTube Music links** in the background: paste songs or whole playlists (every song, and
*Refresh from YouTube* adds the new ones), shuffle, repeat, a queue, speed, a sleep timer, media keys and controls on the
lock screen. A few tracks don't allow playback outside YouTube; those are skipped.
* **All tracks** (1.5.15) — every song of every playlist in one list, each once, with the playlists it's in. Search, and
  filters for playlist, artist, length, plays, newly added, renamed, in several playlists; sorted or in groups.
* **Rows or tiles** (1.5.15) — small, medium or large tiles with the covers; thousands of songs scroll as quickly as ten.
* **Names and tags** (1.5.15) — give a song (or its artist) a name of your own, *Tidy up* takes YouTube's clutter out of a
  title, and tags filter every list (any of them, or all of them). A song in several playlists is one song: its name and
  tags are the same in each.
* **Move and copy** (1.5.15) — drag songs onto a playlist (with `Ctrl`: a copy), or pick *Move to* / *Copy to*; several at
  once, with *Undo*. Songs you moved out of a playlist brought in from YouTube aren't brought back by a refresh.
* **The player** — in the top bar with its volume; ⌄ opens the settings and the queue (with the songs before, 1.5.16).
  *Own window* (1.5.15) puts it in a small window that stays on top, like the videos' mini player: cover, seek bar,
  buttons and volume, with the settings and the queue folding out. While Satchel is locked it shows no titles.
* **Three looks** (1.5.16) — the player, a **slim bar** (only the main buttons and the volume, with or without the song's
  name) and a **pocket player** with a click wheel and menus, in nine colours and three sizes. `V` changes the look.
* **Pictures or not** (1.5.16) — a switch for the Music page's, and one for the player's.
* **Ask before deleting** (1.5.15) — a switch at the bottom of Music's and of Videos' side panel (and in Settings): off,
  nothing asks first, and *Undo* brings it back for a few seconds — in Videos a downloaded file too.
* **Audiobooks** (1.6.2) — *Audiobooks* in Music's side panel: add a book's folder or file from the drive (MP3, M4B,
  M4A, FLAC, Ogg, WAV) or drop it there. Its chapters come from the files (the ones inside an M4B or MP3, else one per
  file), its name, author and cover from its tags or its folder. A shelf of books you're listening to, haven't started
  and have finished, with what's left; a book open lists its chapters (click one to play from there). It plays in the
  music player: *Previous* and *Next* by chapter, 10 s back and 30 s forward, its own speed (up to 3×), the sleep timer
  at the end of a chapter, and your place kept as you listen. A book whose drive isn't plugged in says so.

**Feeds** — follow blogs, news sites and **podcasts** (paste the site; Satchel finds the RSS / Atom feed), unread
and starred, a clean reader, OPML import / export, notifications. Episodes play in the background with speed
control and resume where you stopped.

**Flashcards** — decks with spaced repetition (again / hard / good / easy, learning steps, a daily limit for new
cards), import from text, export, keyboard-only study.

**Snippets & prompts** — code snippets, shell commands, AI prompts and text you reuse, with syntax colours (C#,
PowerShell, Bash, Python, SQL, JSON… 27 languages), tags, folders and favourites. `{{name}}` marks a blank you fill in
before copying — `{{name:default}}` gives it a default, `{{size|S|M|L}}` makes it a choice — and *What you'll copy* shows
the result. *Copy and open* copies a prompt and opens Claude, ChatGPT, Gemini, Perplexity or Copilot. Examples to start
from, Markdown export.

**Cheat sheets** — reference cards in columns: keys drawn as keycaps, commands in code (click a row to copy it), terms and
notes. Satchel's own keyboard shortcuts are the first sheet, with ten ready-made ones to start from (Git, PowerShell,
Docker, Windows, VS Code, Excel formulas, Markdown, regex, SQL, poker). Write your own in a simple text format (`#` starts
a section, `keys | what they do`; `code` and **bold** work in the words) with the preview beside it. Search one sheet or
all of them (the words are marked; Enter copies the first match, the arrow keys walk through the rows), and print a sheet
on one page (PDF).

* **Import** (1.5.17) — sheets from files (Markdown, text, CSV, Excel, JSON, a saved web page, Word), dropped on the tab
  or picked, or from pasted text. Headings become sections; tables, lists, definition lists and code become rows, and the
  words or the comment before a command say what it does (READMEs, AI answers, tldr pages, `cheat` and navi files); a
  table's columns are told apart by their names and by what's in them (keys, commands, sections, Windows / Mac).
  The sheet is shown before it's added; bringing the same file in again updates the sheet it made; every import can be
  undone. **Save as a file** writes a sheet as Markdown that can be imported again.
* A file can say how it should look in a block at its top:

  ```
  ---
  title: Claude Code
  description: Commands, keys and files
  icon: terminal
  color: orange
  columns: 4
  ---

  # Section
  Ctrl+Shift+P | What the keys do
  git status | What the command does
  `a | b` | A left side in backticks is code, whatever is in it
  > A note
  ```

  [Cheat sheets/Claude Code.md](Cheat%20sheets/Claude%20Code.md) is one to try it with: 231 commands, keys, flags and files.
* The sheet is drawn by one control (`Controls/CheatBoard`): only the cards in sight exist and a row's texts are laid out
  once, so a sheet of 384 rows opens in about 50 ms (it was 2.9 s, with 21,900 elements).

**GitHub** — keep an eye on your projects: connect a profile by user name (public) or with a token (private
repositories, Actions, visits, the contribution calendar): repositories with stars, forks, issues and languages, a
repository's commits, releases and downloads, issues and pull requests, runs, your notes; new stars, releases and failed
runs are announced. The token is encrypted and goes only to api.github.com. **Following** (1.5.3, the switch at the top:
Yours / Following) keeps track of other people's projects — paste a project's link (or anything inside it), type
owner/name, pick from someone's profile, a search or your stars. Each is checked while Satchel is open (each one every
couple of hours without a token, all of them each time with one; an unchanged project answers "not modified") and a new
release is announced and marked New (GitHub in the sidebar shows how many have news). Open one for its releases with their notes and download links; per project, what
counts as news: releases (tags when it has none), pre-releases too, or every commit — and whether it tells you. Works
without connecting a profile; disconnecting keeps them.
* **Several accounts** (1.6.0) — connect a work account beside your own (⋯ → *Add another GitHub account…*). Pick one
  above the list, or *All accounts* to see every account's repositories together. Each keeps its own token, pins, notes
  and hourly limit, and is checked on its own schedule.
* **One issue or pull request** (1.6.1) — paste its link, or type owner/name#123, where you follow a project: you're told
  when it's closed or merged, open again or ready for review, and of each new comment. It's listed with the projects you
  follow (in its project's group), with its state and comments; opened, it shows the latest comments and what happened.
* **Is it alive?** (1.6.1) — open a project you follow: it says Active, Slowing down, Quiet for a year or Archived, and
  why (its last commit, releases a year, how its issues are answered), with stars lately, open issues apart from pull
  requests and a chart of its commits a week. Quiet and archived ones are marked in the list; you're told when one is
  archived. Read once a day (every three days without a token).
* **Many at once** (1.6.1) — paste a list of links into the box, or an awesome list's address: they're listed (a list's
  projects with what it says of each, under its headings) — find in the list and *Follow all*. Without a token they're
  read a few at a time, as GitHub's hourly limit allows.
* **Snooze** (1.6.1) — right-click a project you follow → *Snooze*: no toasts for a week, a month, three months, or
  until its next release (an issue: until it's closed or merged). It stays in the list and is still checked.
* **Everything since your version** (1.6.1) — type the version you have (or read it from the app's .exe) and every
  release note since it is on one page, with how many speak of breaking changes.
* **Who visits** (1.6.1) — open one of your repositories: its views and clones, where visitors came from and which
  pages they looked at. GitHub keeps 14 days; Satchel keeps every day it reads (each repository once a day, with a
  token that can push to it).
* **The list as a file** (1.6.1) — ⋯ → *Save the list as a file…*: Satchel's .json (everything, to add back here or on
  another computer) or Markdown (to read or share). *Add from a file…* adds one back with its groups, tags and notes —
  or lists the projects in any file with links to GitHub, to pick from.

**Clock** (`Ctrl+T`) — several named timers (`Ctrl+Shift+T`: “25 Focus”), a stopwatch with laps, world clocks and
countdowns to dates (optionally every year and on the dashboard; also in the Bucket list).

**Insights** — charts of what you do: an activity heatmap (click a day to open it), tasks done, pages read, hours
played, things watched, mood, flashcard reviews, weight, sleep, exercise and practice.

**Private items** — mark anything private (a note, task, event, account, photo, bookmark…; a private notebook,
list, calendar, profile, album, deck or board hides everything in it). Show or hide them in **Settings → Privacy** or
with `Ctrl+Shift+H` (pick other keys in Settings → Key bindings); by default they're hidden again every time you unlock,
and showing them can ask for your password.
Hidden items are left out of lists, search, the dashboard, Today and Insights.
**Private tabs** — a whole tab can be private too (right-click it in the sidebar, or Settings → Privacy → Private tabs).
While private items are hidden it leaves the sidebar, its keys and search commands do nothing, and everything in it is
left out of the dashboard, Today, Insights, search and the other tabs; its music, podcast or mini player pauses. While
private items are shown, private tabs carry a small eye mark. The Dashboard and Settings can't be private.

**Everywhere** — `Ctrl+K` palette searches everything (every module, from notes to songs and flashcards) and runs
commands; back / forward between pages (`Alt+←/→` or the mouse side buttons); every keyboard shortcut in a cheat sheet
(`F1`) and, searchable, in Settings → Keyboard shortcuts; **F5** (or the ↻ next to the search box) refreshes every tab and
checks mail, videos, feeds, stocks and GitHub at once; page transitions, animated reordering, toasts with *Undo*.

**Tabs your way** (1.6.0):
* **Any tab in its own window** — right-click a tab in the sidebar → *Open in its own window*, drag it out of the sidebar,
  or use the button at the top. The first time it opens on your other monitor, then where you left it. What you change
  in one window shows in the others; `Ctrl+W` puts the tab back.
* **Two tabs side by side** — `Ctrl+click` a tab in the sidebar (or drag it onto the right of the page, or `Shift+Enter`
  in `Ctrl+K`). `F6` moves between the sides, and `Ctrl+W` goes back to one tab. It's still there after a restart.
* **Pins** — a note, a board, a spreadsheet, a playlist, a project or a cheat sheet one click away under the tabs: the pin
  button in the top bar, right-click → *Pin to the sidebar*, or "pin" in `Ctrl+K`.
* **The bell** — the last 100 messages and reminders with their buttons, and a number for what you may have missed.
  **Quiet hours** (Settings → General) keep reminders and news in the bell until they end.
* **The tray and quick capture** — with *Keep Satchel in the tray* on (Settings → General), closing the window leaves
  reminders, timers, music and the checks running. `Ctrl+Alt+Space` in any app opens a box for a quick note or task. A
  locked Satchel still says that a reminder is due, without saying what it is.

**Recently deleted** (1.6.0, under Tools) — what you delete in any tab waits here for 30 days and comes back as it was,
with what went with it (a board's sticky notes, a playlist's songs, a list's tasks). The Notes trash and the File vault's
trash are listed here too.

**Recently changed** (1.6.0, under Tools) — what you added or changed in any tab lately, by day, newest first; a click
opens it where it is. Refreshes and syncs aren't on it, and a change goes after 30 days.

**Tags across tabs** (1.6.1, under Organize) — one set of tags for every tab. The Tags tab lists them all, and a page per
tag shows everything that has it, in every tab; a click opens it where it is. Rename a tag everywhere (or put two
together), take it off everything (Recently deleted keeps it for 30 days), or pin its page to the sidebar. Tags on notes,
snippets, songs, contacts, accounts and files open their page, every tag box suggests the tags you use as you type, and
`#car` in `Ctrl+K` goes to that tag.

**Clean-up** (1.6.1, under Tools) — what went stale: tasks overdue for weeks, feeds you don't read, channels you stopped
watching, bookmarks never opened and notes untouched for a year. Keep each (not asked about again for half a year) or put
it away in one click — a task's date comes off, a feed or a channel is unfollowed, a bookmark or a note is archived —
each with Undo. Once a month a note in the bell says how many there are (Settings → General).

**Templates** (1.6.1, in Notes, Projects and Board) — start a note, a project or a board from a ready-made weekly review,
game idea, trip plan or meeting notes, or from one of your own (*Save as a template…* on any note, project or board). A
project from a template gets its milestones and tasks dated from today, its notes and its board; {date}, {week} and the
like become the day's. New note ▾ or New project ▾ → *From a template…*, Board options → *New board from a template…*,
or `Ctrl+K`.

## Customization

Settings → Appearance: 9 themes (none purple), 14 accent colours or any hex, font, interface size,
corner roundness, animations, ambient glow, card shadows, collapsed sidebar, and the sidebar going compact by itself on
narrow windows.

**Your pictures** (1.6.2) — Satchel's own picture gallery: every picture you customise something with (a cover, a
poster, a contact's or a CV's photo, a project's or a trip's picture, a program's icon, an invoice logo, a recipe's
photo…) is kept in Satchel's data, and choosing a picture anywhere shows the gallery first — the latest used first, or
*From this computer…*. Settings → Appearance → *Your pictures* adds more, renames them and takes one out (what it was
used for keeps its own copy).

**Any screen** — Satchel adapts to the window: a narrow window (a small laptop, a window beside another) gets the
compact sidebar and a shorter top bar, page headers move their buttons under the title instead of squeezing it, side
panels get narrower, and dialogs taller than the window are scaled to fit. On big and ultra-wide monitors, card grids
and board columns fill the width, while lists and Today keep a readable width. A window remembered from another PC or
monitor is moved and resized onto the screen it opens on, and a maximized window keeps everything on screen.
Settings → General: name, start page, date language/format, clock, first day of week.
Settings → Key bindings: your own keys for any tab (Ctrl or Alt with a key, or F2–F12 on its own) and for showing
private items. Click a box and press the keys; keys Satchel already uses are refused with what they do, keys another tab
had move over, and `Ctrl+1 … 9` can be given to any tab (the rest keep following the sidebar). Sidebar tooltips, the
search palette and the cheat sheet show your keys.
Settings → Keyboard shortcuts: every shortcut, with a search box.
In the sidebar, click a section name (Organize, Keep, Create…) to fold its tabs away; the page you're on stays visible.
``Ctrl+` `` — Ctrl and the key under Esc, on any keyboard layout — or `Ctrl+\` collapses the sidebar to icons and back. **Groups of your own**: right-click a tab → *Move to
group* (or *New group…*); right-click a group's name to rename it, move it up or down, add a group below it or remove it
(its tabs join the group above). *Built-in groups* in Settings → Sidebar & online puts everything back.
Settings → Sidebar & online: choose which tabs are shown and their order (hidden tabs keep their data), section
headers, online features on/off, video and feed checking, notifications, the mini player (when leaving Videos, on top),
ad blocking in the player. Right-click a tab in the sidebar to make it private or hide it.
Settings → Privacy: show private items, hide them again at every unlock, ask for the password to show them, and which
tabs are private.
Settings → Updates: the version, *Check for updates* and *Install*, the GitHub repository updates come from, a daily
automatic check (it only tells you), and *What's new* — the notes of every published version.

## Online features (optional)

Some features use the internet when available: YouTube channel updates, the video and music players, feeds and
podcasts, link and bookmark previews, weather (Open-Meteo), book (Open Library), game (Steam), show (TVmaze) and
movie (iTunes) lookups, the optional Steam library import, recipe pages you import, video downloads (yt-dlp, fetched
from GitHub when you set downloads up) and update checks (GitHub's public releases list). Nothing is uploaded — they
only fetch public pages (the Steam import sends your Steam ID and your own API key to Steam). **Mail** is the exception
you opt into: once you connect a Gmail account, mail goes between Satchel and Google (signed in with your own Google
app; the copy on this PC is encrypted). Turn them all off in
**Settings → Sidebar & online**; everything else works fully offline.

The video, music and podcast players use **Microsoft Edge WebView2** (built into Windows 11, installed on most
Windows 10 PCs). If it's missing, videos open in your browser instead. Its cache and cookies live in `Data\WebView2` (not
encrypted); *Clear player data* removes them.

## Security

* Content is encrypted with **AES-256-GCM** per field (all modules, including images, sketches and documents).
* A random 256-bit data key encrypts the content; it is stored only *wrapped* by your master password
  (**PBKDF2-SHA256, 600,000 iterations**) and by your recovery key.
* The key exists only in memory while unlocked. Auto-lock on inactivity, Windows lock and (optionally) minimize.
* Copied secrets are excluded from clipboard history/cloud sync and wiped after a delay.
* Stored unencrypted: UI settings, the optional password hint, structural data (dates, colours, order,
  positions), and the video player cache.
* While Satchel is locked, quick capture asks for the password, saves and leaves Satchel locked. The bell and Recently
  changed are encrypted like the rest; pins keep only which thing they are, never its name.
* *Private* is about keeping things out of sight (screen sharing, someone looking over your shoulder) — the
  encryption is the same for every item.
* **If you lose both the master password and the recovery key, the data cannot be recovered.** Keep backups.

## Keyboard shortcuts

`F1` (or `Ctrl+/`) shows them all inside the app, and Settings → Keyboard shortcuts lists them with a search box.
Settings → Key bindings changes the keys for tabs and for private items; the defaults are below.

| Keys | Action | Keys | Action |
|---|---|---|---|
| `Ctrl+K` / `Ctrl+P` | Command palette / search | `Ctrl+1 … 9` | Switch page (sidebar order, unless you gave the keys to a tab) |
| `Alt+1 … 9` | Dashboard profile 1 … 9 | `Esc` on the dashboard | Finish customizing |
| `Ctrl+N` | New item on current page | `Ctrl+Tab` | Next page (`+Shift`: previous) |
| `Alt+← / →` | Back / forward | `Ctrl+,` | Settings |
| `Ctrl+F` | Search / find on page | `Ctrl+L` | Lock |
| `Ctrl+Shift+D` | Today | `Ctrl+T` | Clock |
| `Ctrl+Shift+T` | Start a timer | `Ctrl+Shift+H` | Show / hide private items |
| `F5` | Refresh every tab (and check mail, videos, feeds) | `F1` / `Ctrl+/` | Keyboard cheat sheet |
| `Ctrl+Shift+Space` | Music play / pause | `Ctrl+Shift+← / →` | Previous / next song |
| `Ctrl+A`, `F2`, `Delete` in Music | Select all, rename, take out | `M`, `N`, `P`, `Q`, `O` in the player's window | Mute, next, previous, queue, settings |
| `V` in the player's window | Another look | `H` in the player's window | The songs before, or not |
| ``Ctrl+` `` or `Ctrl+\` | Collapse / expand the sidebar | `Ctrl+= / − / 0` | Interface size |
| `Esc` | Close dialog / palette | `Ctrl+B/I/U` | Format text |
| `Ctrl+V` on a board | Paste image, link or text as a note | `Delete` | Remove selected connection |
| `P` `M` `E` `S` in Sketch | Pen, marker, eraser, select | `Ctrl+Z / Ctrl+Y` | Undo / redo (Sketch) |
| `F2` / typing in Sheets | Edit a cell | `Ctrl+D` / `Ctrl+R` in Sheets | Fill down / right |
| `Alt+=` in Sheets | AutoSum | `Ctrl+;` in Sheets | Today's date |
| `Space`, `1–4` in Flashcards | Show answer, grade | `← / →` in Photos and page view | Previous / next |
| `Space` / `K` in a video | Play / pause | `J` / `L`, `← / →` in a video | Back / forward 10 · 5 s |
| `F` / `T` / `I` in a video | Full screen / theater / mini player | `N` / `Shift+. ,` in a video | Note / faster, slower |
| `[[` in a note | Link to a note, project, book, board or document | `Ctrl+click` a link | Open what it links to |
| `Ctrl+Alt+Space` in any app | Quick capture: a note or a task | `Ctrl+click` a tab in the sidebar | Open it beside the tab you're in |
| `F6` | The other side (side by side) | `Ctrl+W` | One tab again / a tab's window back into the main one |
| `↓` in a tag box | The tags you use (`Enter` or `Tab` takes one) | `#car` in `Ctrl+K` | That tag's page |
| `Ctrl+click`, `Shift+click` a task | Pick it, pick every one in between | `Ctrl+A`, `Esc` in Tasks | Pick every task shown, let them go |

## Project structure

```
src/Satchel/
├─ Core/          paths, formatting, colours/palettes, icon glyphs, YouTube link parsing, animation helpers
├─ Security/      AES-GCM crypto, key management, password generator & strength, TOTP, clipboard
├─ Models/        EF entities ([Encrypted] marks encrypted columns)
├─ Data/          DbContext, SchemaUpgrader (adds new tables/columns automatically), DataStore (one piece of work at a
│                 time on a file that stays open)
├─ Services/      settings, themes, session/lock, dialogs, toasts, backups, reminders, search, web access,
│                 Markdown renderer, video feeds, RSS / podcasts, music, timers, weather, Steam, privacy,
│                 spaced repetition, images, CSV / iCalendar / vCard, updates (GitHub releases),
│                 Import/ (Word, RTF, text, Excel → Markdown), Sheets/ (formula engine, xlsx / xls / csv),
│                 Mail/ (Google sign-in, Gmail API, MIME), Downloads/ (yt-dlp, joining MP4s, download queue),
│                 code highlighting, recipe maths and import
├─ ViewModels/    one per page + dialogs + dashboard widgets
├─ Views/         XAML pages and dialog templates (DataTemplates.xaml maps VMs → views)
├─ Controls/      board connectors (rope physics), cork texture, rich text editor, animated panels, charts,
│                 paged reader, YouTube and audio players, weather icons, date/time pickers, avatar, …
├─ Behaviors/     drag & drop engine, attached UI helpers, motion
└─ Themes/        control styles (all colours come from ThemeService at runtime)
```

### Extending

* **Rename the app** — `Core/AppInfo.cs` (`Name`), plus `AssemblyName` in the `.csproj`.
* **Add a theme** — one line in `ThemeService.Themes`.
* **Schema changes** — add properties or entities (and a `DbSet`); `SchemaUpgrader` creates missing tables and
  columns on the next start. New columns get neutral defaults (0, empty, null). New encrypted columns just
  need `[property: Encrypted]`.
* **Add a page** — a `PageViewModel`, a view, a `DataTemplate` in `Views/DataTemplates.xaml` and a `NavItem`
  in `ShellViewModel` (with its sidebar section).
* **Retarget to .NET 10** — change `net9.0-windows` → `net10.0-windows` in the `.csproj` and the publish
  profile, and bump the EF Core / DI packages to 10.x.

### Debug automation (Debug builds only)

Used to verify the UI without clicking through it; compiled out of Release builds.

```powershell
Satchel.exe --data .\testdata --debug-password "test-pass-123" `
  --debug-shots "Dashboard=dash.png;Board:2=board.png;ProjectDetail:Tasks=tasks.png" --debug-exit
```

Seeds: `--debug-seed-vault`, `--debug-seed-contacts`, `--debug-seed-boards`, `--debug-seed-library`,
`--debug-seed-modules` (projects, books, games, a sketch, a followed YouTube channel), `--debug-seed-new`
(bookmarks, subscriptions, shows, a deck, a collection, photos, journal moods), `--debug-seed-feeds` (two real feeds).
Tests: `--debug-modules-test <file>` (drives the newer modules and checks the database), `--debug-dash-test <dir>`
(customize-mode frame rate, drag placement, resizing, profiles, the Settings shortcut list; add `--debug-dash-variants`
to compare kinds of motion and `--debug-software` for WPF's software renderer), `--debug-board-upgrade <dir>` (checklists in
board notes, the large editor, Insert from Satchel, private notes and their connections, folding sidebar sections),
`--debug-keybindings <dir>` (Settings → Key bindings: parsing, refused and moved keys, the listening box, running the keys,
saving and resetting), `--debug-sheets <dir>` with `--debug-fixtures <folder>` (imports every file in the folder into the
Library, then types a spreadsheet through the grid: formulas, fill, sort, insert, undo, tabs, saving, import and export),
`--debug-library-perf <dir>` (timings for big documents: opening, coming back to the tab, live preview, search),
`--debug-library-folders <dir>` (old collections becoming folders, nesting, moving, refused moves, private folders,
deleting), `--debug-update-test <dir>` with `--debug-update-feed <url>` (a published build checks a local stand-in for
GitHub, refuses a damaged download, installs the update and restarts; the new version runs `--debug-after-update <dir>`),
`--debug-privacy-test <file>`,
`--debug-music <dir>`, `--debug-board-new <dir>`, `--debug-steam <file>`, `--debug-drag-test <dir>` (it moves the real
mouse: only with `--debug-real-mouse`),
`--debug-lock-cycle <dir>`, `--debug-richtext-test <dir>`,
`--debug-money-test <dir>` (the Money ledger: shorthand and amount parsing, seeding, learning, the entry and basket
dialogs, transfers, budgets, loans, a balance check, a bill paid into the ledger, CSV round trip, privacy, every section),
`--debug-channel-drag <dir>` (channels dragged between groups with simulated mouse input — WPF's input manager only,
the real cursor is never touched),
`--debug-layout-test <dir>` (the video stage, card grid and board columns at many sizes; chapters; the maximized window),
`--debug-v14-test <dir>` (private tabs, channel groups, video grouping / sorting / search, game categories and favourites,
fitting the window and dialogs, the compact sidebar), `--debug-player-test <dir>` (needs the internet: the real player at
several window sizes, theater, full screen and the mini player), `--debug-pages-pass <dir>` (every tab at 1000×640,
1366×728 and maximized, as contact sheets; `--debug-pages Tasks,Today` to pick some) and `--debug-window 1366x728|max`
(window size before `--debug-shots`),
`--debug-files-test <dir>` (the File vault: kinds, compression, nothing readable in the database file, previews, copies
and temporary copies, versions, folders, expiry, search, Recently deleted, privacy), `--debug-pdf-probe <dir>` (the PDF
viewer), `--debug-gamble-test <dir>` (off by default, every kind of bet and session, live sessions, stats, limits, breaks,
CSV, search), `--debug-cv-test <dir>` (a full CV, every template, live preview, PDFs, Markdown, narrow windows),
`--debug-portfolio-test <dir>` (pieces, pictures, covers, the website and PDF exports, the CV link) and
`--debug-online-test <dir>` (needs the internet: an IMDb-only film in Watching, a show found in two places, a game's
Steam numbers) and `--debug-v143-test <dir>` (checklists with sub-items in notes, text notes and on the board; board box
selection, group moves, Ctrl+click and middle-button panning with a simulated mouse; boards turned into checklists; Spin &
Go sessions, keys, stats, the session dialog; vault names) and `--debug-v144-test <dir>` (the sidebar's Ctrl+` and
groups of your own; snippets and their blanks; every cheat sheet, search and the one-page PDF; recipe maths, a recipe
page read, cooking, the shopping list; the bucket list and countdowns; courses, the study timer and links; Gmail
messages read, mail from the copy offline, reply, mail → task / note; a real video download when the tools are in
`Tools\` — played offline, seeked, moved, missing and found again) and `--debug-v145-test <dir>` (the calendar's layers
from every tab, their switches, Today and Up next; the new reminders; Health and Skills with Learning; the vault rename,
recipe plurals, the study goal, Spin & Go pay tables and goals, Games columns, Sheets find and replace, folding
checklists, board align and space, dragging sidebar tabs with a simulated mouse, new episode lists) and
`--debug-v146-test <dir>` (Stocks' arithmetic, pages and dialogs; Gamble's and Stocks' entries in Money; Gmail's pacing)
and `--debug-v146-online <dir>` (the real price, search, exchange-rate and news sources) and `--debug-v147-test <dir>`
(the PokerStars readers, the import with its duplicates, updates, hands before summaries and hand-logged games, sessions
and exchange rates, the statistics on 240 made-up games, every Spin & Go view with screenshots; all names made up).
`--debug-spin-real <dir> --debug-spin-files <folder;folder>` brings in real files into a throwaway test copy and takes
screenshots of every view (add `--debug-online` for real exchange rates). `--debug-v148-test <dir>` checks Pull (new and
changed files, a hand still being played, a file open in the client), the extended hand counts and their upgrade, the
Board, the Studio, shared prize pools and Head to head, with screenshots. `--debug-v149-test <dir>` checks bankrolls
(made from the sessions, import by screen name, deposits, withdrawals, bonuses, corrections, Money's transfers and fees,
moving, private, delete and undo), the streaks maths, the hand feats and the bucket list, the new views and Their style,
Bookmarks groups and card looks, Videos tabs and playlists, other sites' download plans and GitHub's answers;
`--debug-v149-online <dir>` reads a long YouTube playlist, a Music playlist, GitHub's public `octocat` and videos on
Dailymotion and the Internet Archive (yt-dlp in `Tools\`). `--debug-v1410-test <dir>` checks every exact starting hand,
the flop odds (over every flop), the hand summary's new parts, 160 made-up Spin & Go games played out hand by hand
against what really happened in them, the Heads-up and Cards views, the bucket list's report data, the new Board tiles
and Studio groupings, and an older summary worked out again. `--debug-v1411-test <dir>` checks which stream another site's video plays from (on made-up yt-dlp answers: HLS only, plain
files, HEVC, DASH, picture and sound apart, sound only) and that the ad blocker refuses only ads, then deleting videos (a channel's,
one with notes and a playlist place, one with a downloaded file, the one playing, the one in the mini player; Undo; the
deleted ids kept encrypted and left out of the feed), every way off the Downloads list, the download states kept across
a reload, and that encrypted ids are matched after reading (set `SATCHEL_TEST_VIDEO` to a real MP4 to also delete a file
while it plays); `--debug-v1411-online <dir>` plays a Dailymotion video (HLS) and an Internet Archive film (MP4) straight
from the site (seeking, the mini player taking over), then brings in a real public playlist, checks it again (no video
twice), deletes a video and checks once more (it stays out). `--debug-v150-test <dir>` checks the checklist editor after
its speed-up (the note is written when it saves, ticking moves only the item and what's under it, the hidden rich-text
editor gets nothing), the fewest moves for a new order, mail and videos on demand and F5, Watching's sections and *Not
completed*, the File vault's sections and invoices (encrypted on the drive, the summary, the Calendar layer, renaming and
deleting sections), documents in Money (an entry filled in from an invoice, the 📎, linking by hand, a bill's and a loan's
document) and the starting hands report as a PDF (`--debug-v150-only <part,part>` runs some of it);
`--debug-v150-perf <dir>` times typing, ticking and Enter in a long checklist note, a rich-text checklist, opening the
tabs and what the UI thread does while nothing happens; `--debug-v150-money-probe <dir>` times Money and its bills
right after start-up, and `--debug-v150-db-probe <dir>` opens the tabs in turn while logging every database call (who
asked, how long it waited and held the database). `--debug-v151-test <dir>` fills every new dashboard widget from
made-up data and checks what each shows, that none turns on by itself, that a widget added fills in at once, that
refreshes asked at once wait for each other, what the widgets do (Watched with Undo while Watching holds its own copy,
putting money aside, a timer, a backup, Study, the links into Money), GitHub's releases read on their own (which wins,
what's announced), private tabs and the Gamble switch, with screenshots (`--debug-v151-only <part,part>` runs some).
`--debug-v152-test <dir>` checks Upcoming bills on made-up bills, subscriptions and loans: the week and the month
(totals, another currency, overdue, the day strip, the switch remembered), nothing due, paying from the dashboard (at
once, through the bill's dialog, cancelled, overdue caught up, Undo, Money's kept page let go, a bill kept out of the
ledger), the links into Money and private Money, with screenshots (`--debug-v152-only <part,part>` runs some).
`--debug-v153-test <dir>` checks GitHub → Following against a made-up GitHub inside the app (nothing goes online, links
are caught instead of opening a browser): reading what you type (links, owner/name, a profile, a search), what counts as
news (releases, pre-releases, commits, tags), following, "not modified" answers, a new release with its toast and Open, a
project renamed or gone, GitHub's hourly limit, Undo, privacy, the dashboard widget and what's kept in the vault, with
screenshots (`--debug-v153-only <part,part>` runs some); `--debug-v153-online <dir>` follows real public projects
(read-only, no token) to check GitHub's real answers.
`--debug-v154-test <dir>` checks the Vault's folded accounts (Collapse all / Expand all remembered, one account alone
open, the health filter's account open, the copy buttons — without touching the clipboard) and the File vault's
Documents (kinds and their details, warning times, the documents view grouped by kind, files dropped on a kind, "not a
document" with Undo, a contract's date to cancel by, the reminders, read back from the database), the list in groups
that fold and the side panel's folding groups, with screenshots (`--debug-v154-only <part,part>` runs some).
`--debug-v155-test <dir>` checks Links on made-up notes, a project, a book, a board and a document: links read out of
rich text and Markdown, Linked from and links to (a board through its notes), a note made after a document names it
(and deleted again), lookups at the same time, the `[[` picker in a note (not the note itself, typing narrows it, Enter
links, Esc keeps the text, saved with the note), opening links, Linked from on a project and a board, a document's
`[[Title]]` in the reader, the Links tab (kinds, the item chosen, the layout settling) and private items, with
screenshots (`--debug-v155-only <part,part>` runs some).
`--debug-v156-test <dir>` checks Worlds on a made-up world: the kinds and their details, rich text as Markdown, the
design document's template, the shelf and a new world (named in the prompt), pages (details, a picture, a `[[` link
typed in a page, a relation, a page from the list saved without touching its text, delete + Undo, and after the reload
nothing saved empty), the Relations graph and the design document, the example world, links from elsewhere (the
picker, opening a page or a world, the Links tab), export to the Library (again = the same document), search, privacy
and deleting a world + Undo, with screenshots (`--debug-v156-only <part,part>` runs some).
`--debug-v157-test <dir>` checks Pixel studio: drawing (line, rectangle, ellipse, fill, mirror, shift, flips), layers
blended (opacity, hidden), undo, a sprite stored and read back, the files (a frame, a sprite sheet, an animated GIF —
decoded again and compared pixel by pixel; past 255 colours too), colours as text and HSV, then the tab: a new sprite,
every tool through the canvas (strokes joined, the right button, a shape put down on release, move + Undo), layers and
frames with undo, playing, saved and opened again, the example, a board, search, privacy and delete + Undo, with
screenshots (`--debug-v157-only <part,part>` runs some).
`--debug-v158-test <dir>` checks the Library's e-books and PDFs: a made-up EPUB (named entities, a cover, a picture up a
folder, a list, a quote, a table, links in and out) read as Markdown and opened in the reader; a real two-page PDF made
by the app's PDF printer, shown in the viewer, with a note for page 2 that opens it there; highlights (the second of two
copies of the same words, painted again after a render, found again when the text above changes, lost when its words
change, a note saved, delete + Undo, copied into a note) and privacy, with screenshots (`--debug-v158-only` runs some).
`--debug-v1515-test <dir>` checks Music on made-up songs (nothing goes online): tidied names, the queue (copies, shuffle
and back, a song that can't be played, the sleep timer, the volume, nothing written over), moves, copies and removals
with Undo, what a refresh leaves out, All tracks with every filter, sort and group, tiles, names and tags, selecting,
dragging and menus with a simulated mouse, the player in the top bar, its panel and its own window, *Ask before deleting*
in Music and in Videos (set-aside files too), private songs, the lock, and 3,000 songs, with screenshots
(`--debug-v1515-only <part,part>` runs some). `--debug-v1515-online <dir>` plays two public videos with the sound off at
the browser (the volume asked for, detaching without a gap, the next song while minimized) and brings in a public
playlist; `--debug-v1515-before <dir>` then `--debug-v1515-upgrade <dir>` on the same folder checks data from 1.5.14.
`--debug-v1516-test <dir>` checks Music without pictures (page and player), the songs before in the player's list (3,000
of them too), the slim bar, the click wheel (pressed, held and turned with a simulated mouse), the pocket player's menus,
changing from one look to another, and all of them locked (`--debug-v1516-only <part,part>` runs some).
`--debug-v1517-test <dir>` checks cheat sheets: what a line is read as (keys, commands, backticks), every kind of file on
made-up texts (a workbook and an old Cyrillic file too), the import dialog, updating, adding, undo, pasting, dropping,
the drawn sheet with a simulated mouse and the keyboard (what would be copied is caught, the clipboard isn't touched),
searching, editing, files out and in again, privacy, themes, window sizes and speed; `--debug-v1517-sheet <file>` adds a
real sheet (`--debug-v1517-only <part,part>` runs some). `--debug-v1517-perf <dir>` times opening, switching, searching,
editing, resizing and scrolling; `--debug-v1517-before <dir>` then `--debug-v1517-upgrade <dir>` on the same folder
checks data from 1.5.16; `--debug-v1517-look <dir>` only takes screenshots.
`--debug-v1518-test <dir>` checks the database kept open: opened once for everything, every kind of save in the main file
at once, closed after a while, when locked and when asked, errors and unfinished transactions, a drive pulled out,
backups, putting one back, compacting, a closing that takes long, Settings and speed (`--debug-v1518-only <part,part>`
runs some); `--debug-v1518-before <dir>` then `--debug-v1518-upgrade <dir>` on the same folder checks the first start on
data from 1.5.17 (`--debug-v1518-backup-now` / `-old`: with a backup made just now, or hours ago).
`--debug-v1519-test <dir>` checks holidays and the calendar's dragging on made-up data: the dates (both Easters, a weekday
of a month, days off moved off a weekend), the six countries, the holiday manager (every rule, Save, Cancel, Undo,
private ones), the month, week and agenda, the little calendars and the Today page, every kind of item from another tab
moved and put back, dropping in each view and one drag with made-up mouse input, and GitHub → Following's groups, tags
and notes, with screenshots (`--debug-v1519-only <part,part>` runs some); `--debug-v1519-before <dir>` then
`--debug-v1519-upgrade <dir>` on the same folder checks data from 1.5.18.
`--debug-v200-test <dir>` checks the 2.0.0 work so far (items 1–11 are in 1.6.0, 12–35 in 1.6.1, 36–46 in 1.6.2) on made-up data, a part per feature:
several GitHub accounts, invoices (the amount in words, ЕИК, ЕГН and IBAN checks, numbering, sums, the page), tabs in
their own windows, the bell and quiet hours, Home & car, Meals, the tray and quick capture (no real tray icon or hotkey),
side by side, pins, Recently deleted, Recently changed, tags across tabs (one tag however it's written, rename and
merge, taking one off, a tag's page, pins, suggestions, Ctrl+K), the clean-up pass (what's stale and what isn't,
keep, put away and delete each kind with Undo, the monthly note, the page), templates (the ready-made ones and the
words that become the day's, projects and boards made from them, your own saved, used, renamed and deleted with Undo,
the menus), following one issue or pull request (links read, GitHub's answers, following, comments, closed, merged,
open again, the list, the panel) and whether a project is alive (GitHub's answers read, the words, when it's read again,
"still counting", "not modified", quiet, archived, empty and big projects, the list's marks, kept) and following many at
once (pasted links, awesome lists and Markdown files read, the hour's limit, the next check, ones GitHub doesn't have)
and snoozing (for a time, till its next release or till it's closed, what wakes it, what's counted) and everything
since your version (versions read and compared, the page, pages back, a program's version) and who visits your
repositories (days kept past GitHub's 14, sites and pages that drop out, what a check reads, the panel, kept and
forgotten) and the list as a file (.json and Markdown written and read back, added back, merged, other files, a
damaged one, offline) and tasks many at once (Ctrl- and Shift-click, the list and the board, one date, list, priority
or tag for all, done and deleted, each undone) and the outline beside long notes (which lines are headings, beside
the text or under a button, jumping, where you are) and text from a picture (Windows reads pictures drawn for
it — see-through, too wide, blank, not a picture — into a new note, a text note at the caret, a checklist, a code
note) and streaks on repeating tasks (on time, late, the best; counted once from the ones done before; the flame on
Tasks, the board and Today, the task's pane, the toasts; a drop on Done and a project's tasks repeat) and a project's
budget (an entry for a project, what counts, the card, Add an expense, Money's entries for it) and contacts' gift
ideas (written, given and added in Money, what was given and what it cost, a name day in the calendar, Birthdays and
the dashboard, the reminder a week before) and Software's settings files (the comparison, how a file stands, kept by
itself and by hand, put here with a backup and Undo, a new computer, deleted and put back — only files in the test's
folder) and what starts with Windows (commands split, shortcuts, Task Manager's on and off, the entry each one is, one
added to Software — a made-up list; this PC's only read) and PATH and variables (what's wrong with a folder, which
one runs, secret-looking values, a script's variables typed and found in its file — a made-up PATH; this PC's only
read) and habits (streaks with days off and today not over, counted and weekly ones, the best, lately, the year and a
day put right, ticked in the tab and on Today — each catching up — paused, changed, deleted with Undo, the reminder
with Done) and meters (the use between readings and a day, a new meter, two rates, months shared out by days, this year
against last, a jump — not winter's heating — the bill beside it, the reminder on its day) and licences and keys (the next
renewal, near and past, the seats, a key hidden and copied — caught, never on the clipboard — added in Money, redeemed,
given away, the same key twice, a pasted key found, a program's keys in Software, the reminder) and highlights (three
back on Today each day, the same all day, further apart each time and sooner when starred, put to rest and back, a
cheat sheet's row marked, a flashcard made once, each opened where it's kept — the Library scrolled to it — a private
book's quotes left out) and trips (plans typed with a time, moved between days and to the ideas, a booking's times
and nights, a night train arriving the next day, a ticket in the File vault, shorter dates, the usual packing list
and another trip's, the budget into Money and back, the trip on Today, the evening before), with screenshots in light
and dark (`--debug-v200-only <part,part>` runs some, such as `Meal`, `Recent`, `Tag`,
`Clean`, `Template`, `Issue`, `Alive`, `Many`, `Snooze`, `Since`, `Visit`, `AsFile`, `Pick`, `Outline`, `Ocr`,
`Streak`, `Budget`, `Gift`, `Settings`, `Startup`, `Env`, `Habit`, `Meter`, `License`, `Highlight` or `Travel`).
`--debug-io-probe <dir>` times opening, reading, writing and closing a database file in that folder — at times virus
protection makes closing a file that was opened for writing thousands of times slower (the larger, the slower).
`--debug-db-trace` records every database call from start-up (the Library speed test then lists the ones that waited
or held the database over 250 ms, with who made them); `--debug-sql-log <file>` writes every SQL command with its time.
Other flags: `--debug-theme <key>` (a theme's key, such as `graphite` for a dark one), `--debug-bindings <log>`, `--debug-schema-log <file>`, `--debug-tree` (writes the
visual tree next to each screenshot).

Screenshots use `RenderTargetBitmap`, which draws nothing while Windows is locked — run them on an unlocked session.
Special shot targets: `BoardFocus`, `BoardSwing`, `BoardLink`, `LibrarySepia/Night/Edit/Find`, `ProjectDetail:<tab>`,
`ReadingDetail`, `ReadingQuotes`, `GamesDetail`, `GamesLibrary`, `SketchEdit`, `VideoPlay`.
