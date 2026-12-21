# Changelog

What changed in each version of Satchel, newest first. The section of a version is also its "What's new" text:
`release.ps1` copies it into the GitHub release, and Settings → Updates shows it in the app.

Write each version as `## <version> — <date>`, with plain lists under `###` headings.

## 1.7.0 — 2026-12-21

### New

- **Pick several videos and do one thing to all of them** — the tick on a card (it shows under the mouse), Ctrl+click,
  Shift+click for a run of them, or Ctrl+A for the whole list. Once something is picked, a click picks too, and Space
  picks the video you're on. A bar at the bottom says how many and what can be done: *Mark seen*, *Watched*, *Watch
  later*, *Save*, *Download* (the quality is asked once), *Move to tab* (the ones you brought in by their link: a
  channel's videos move with the channel), *Delete* (or Del), *Pick all*, and × (or Esc) to pick none. Marking, saving
  and deleting have Undo. Deleting puts them in Recently deleted as one entry, so one Undo brings them all back. A
  search keeps picked only the videos it still shows, so nothing out of sight goes with the rest.
- **Save from the card** — every card has a *Save* button (under the mouse, with Watch later and the others). It puts
  the video in Saved without opening it: it stays new, and it isn't added to Watch later or downloaded. A saved video
  has Saved's icon on its card, and the button takes it out of Saved again. For the videos you watch in the browser.
- **List and Details views** — two buttons next to the card sizes. *List* shows a line for each video: a small picture,
  the title and channel, its marks, and its buttons under the mouse. *Details* shows each video's description beside its
  picture. The links in it open in the browser, and the times in it (chapters) play the video from there. The links
  are also listed as buttons under it, and *Full description* opens all of it with every link. Descriptions that
  weren't saved yet are read as they come into sight (with online features on). Your view is kept, and switching
  keeps your place in the list.
- **Tidy up** — the broom next to *Follow channel*. The videos you won't come back to can go, by rules you pick: seen
  but never watched for a while, watched long ago, new and never opened, Shorts older than, and only the newest so many
  of each channel. Each rule shows how many videos it finds as you change it, and how much room their pictures take.
  Saved, Watch later, downloaded, in a playlist, on a board, with notes, half-watched or playing videos always stay.
  It all goes into Recently deleted as one entry (one Undo), and their channels won't bring them back. *Tidy up on its
  own, once a day* (off unless you turn it on) does the same with your rules, with a note in the bell and Undo there.
- **Links and times in the player's description** — the links in a video's description open in the browser, and the
  times in it jump the video there.

### Faster

- **Videos with thousands of videos** — with 5,000 videos the tab opens on New in under a second (6.6 s before),
  switching lists takes 0.2–0.3 s (3.5 s before), and scrolling stays smooth. The tab keeps about 18 MB in memory
  instead of 176 MB, plus the pictures shown last (48 MB at most). *Mark all seen* (1,500 at once) takes 0.2 s (5 s
  before), deleting a video 0.2 s (3.7 s before), and Watch later a moment (1.4 s before). Only the cards in sight
  are made, and their pictures are read as they come into sight. The search box at the top (Ctrl+K) is ready sooner:
  it no longer reads the videos' pictures.

### Fixed

- Videos: a playlist with one video said "1 videos".
- Videos: *Save a video* still said that sites that want you signed in (Vimeo, Reddit) can't be read. Since 1.6.2
  they're read with your browser's sign-in, if you allow it.

## 1.6.2 — 2026-12-09

### New

- **Audiobooks** (in Music) — books from your drive, a folder of sound files or one file (MP3, M4B, M4A, FLAC, Ogg,
  WAV): their chapters read from the files (or one per file), their names, authors and covers from the tags or the
  folder; a shelf of the books you're listening to, haven't started and have finished, with what's left; a book's
  chapters, played from any of them. They play in the music player (the top bar, its own window, the lock screen):
  Previous and Next by chapter, 10 s back and 30 s forward, each book at its own speed (up to 3×), the sleep timer at
  the end of a chapter, and your place kept as you listen.
- **Software: installers on the drive** — keep a program's installer in Satchel's data on your drive (*Keep an
  installer…*, or drop it on the program): the version it installs is read from it and its signature checked by Windows
  (who signed it, or that it changed since). *Install* runs the newest from the drive, on any computer and without the
  internet, and so does *Install what's missing*; each installer can also be installed on its own, given switches for a
  quiet install, and compared with the version installed here. A deleted one waits in Recently deleted with its file.
- **Files where they make sense** — contacts, projects, tasks, Home & car things, meters, licences and trips have a
  *Files* box: add a file (or drop it there) and it's kept in the File vault — encrypted, in Satchel's data on your drive
  — and with that thing, opened from there in its app. Pick one that's in the File vault already, or take one off (it
  stays in the File vault). The same file is never stored twice; a private thing's files are private too.
- **Your pictures: Satchel's own picture gallery** — the pictures you customise things with (covers, posters, photos of
  contacts, a project's or a trip's picture, icons, logos) are kept in Satchel's data, and wherever a picture is chosen
  the gallery comes first: the latest used first, or one from this computer (it joins the gallery). Settings →
  Appearance → *Your pictures* to add, rename or take some out. Trips can have a picture now too.
- **More dashboard widgets**, for the tabs that had none: *Habits today* (tick them there), *Meters* (the one to read
  first, this month's use and cost, Read), *Next trip* (its picture, how soon, the packing), *Licences & keys* (what ends
  or renews next), *Home & car* (the jobs late or due soon, Done with Undo), *Meals* (today's and tomorrow's, ticked as
  cooked), *A highlight*, *Recently changed* and *Continue listening* (audiobooks, ▶ where you stopped). Add them from
  the dashboard's Customize bar.
- **A gallery to add widgets** — Customize → *Add widgets* shows each widget as a small preview with a line on what it
  shows, grouped like your sidebar (one group at a time); a click adds it.
- **Bills paid automatically** — a bill or subscription set to *Paid automatically* pays itself on its due date: the
  payment is logged on that date (into the ledger too), with a toast and Undo. Due dates that came while Satchel was
  closed are caught up when it opens.
- **Will the money be there?** — Upcoming bills shows each account that pays something in the week or month: what's
  in it now and what's left after. A payment that would take an account below zero, below the floor you set for it
  (*Warn me below*, in the account) or a card past its limit gets a ⚠, and the bell says so a week ahead.
- **Pay a loan instalment from Upcoming bills** — the ✓ is on a loan's row too: the interest on what's still owed, the
  rest off the loan, an entry in the ledger, with Undo. An instalment paid a few days early (here or in Money → Loans)
  now counts for it — the next one due is the one after.
- **Upcoming bills until payday** — a third choice next to Week and Month: up to the day your money month starts
  (Money → Setup), so you see what still has to go out before the next salary.
- **Videos from more sites without downloading** — videos whose picture and sound come as separate files (Bilibili,
  Instagram, some news sites) play in the player, the two kept in step (pause, jumps, speed, volume). Sites that want
  you signed in (Vimeo, Reddit, Instagram) are read with your browser's sign-in if you allow it — asked once per site;
  Videos → Downloads lists them, to forget one. Satchel keeps no sign-in: yt-dlp takes it from the browser as it reads.

### Fixed

- Tasks: a task made elsewhere and opened from Recently changed opened Tasks but not the task, when Tasks had been open
  before.
- Software: a change made a moment before the list was read again (opening a program made elsewhere) could be lost.
- Software: a script's file typed while Software was still looking for the files (just after a place became a drive,
  say) could show "No file yet" until the next look.

## 1.6.1 — 2026-12-08

### New

- **Tags across tabs** — one set of tags for everything that has them: notes, tasks, bookmarks, files, snippets,
  projects, songs, contacts, recipes and the rest. The new **Tags** tab, under Organize, shows them together.
  - **All tags** lists them by how much they're used, with the tabs each one is in. "#car", "car" and "Car" are one
    tag.
  - **A page per tag**: everything that has it, in every tab, grouped by tab. Pick a tab above the list to see only its
    things. A click opens the thing where it is: the task in Tasks, the note in Notes, the song in Music.
  - **×** on a row takes the tag off that one thing. **Rename** renames the tag on everything that has it; a name
    another tag has puts the two together. **Take off everything** takes it off everything at once, and the tag waits
    in Recently deleted for 30 days. Each has **Undo**, which leaves alone what you've changed since.
  - **Pin** puts the tag's page in the sidebar, under Pinned. The pin follows a rename.
  - A tag shown on a note, a snippet, a song, a contact, a profile or account in the Vault, or a file is a link now: a
    click opens its page, **Ctrl+click** opens it beside the tab you're in.
  - **Suggestions** in every tag box: as you type, the tags you already use come up, the most used first, with where
    they're used. ↑ ↓ choose one, Enter or Tab takes it, and Esc keeps what you typed. ↓ in an empty box lists them
    all.
  - **Projects have tags** too: a box under a project's goal, and its tags on its card.
  - In **Ctrl+K**, "#car" goes to that tag's page (Shift+Enter: beside), and tags come up as you search.
  - Private things stay hidden here while private items are hidden, and so does everything from a private tab. Things
    in a trash aren't listed. The Tags tab can be private too.
  - Renaming a tag or taking it off everything doesn't put each thing in Recently changed; taking it off one thing
    does.

- **A clean-up pass** — the new **Clean-up** page, under Tools, lists what went stale, the longest stale first:
  - **Tasks overdue for weeks** (three weeks or more, not done), **feeds you don't read** (followed two months, five
    posts or more and none read, or nothing new for half a year), **channels you stopped watching** (followed three
    months, three videos or more and none watched), **bookmarks never opened** (saved half a year ago; favourites
    aren't asked about) and **notes untouched for a year** (pinned notes, journal pages and the archive aren't).
  - **Keep** it, and it isn't asked about again for half a year. Or put it away in one click: a task's date comes off
    (a task that repeats **catches up** to its next date from today), a feed or a channel is unfollowed (Recently
    deleted keeps it for 30 days; a channel's saved, downloaded and playlist videos stay), a bookmark moves into an
    "Archive" group, a note into the Notes archive. Tasks, bookmarks and notes can be deleted from here too.
  - Every one has **Undo**. **Keep all** and **Unfollow all** or **Archive all** do a whole section (asked first).
  - A click on a row opens the thing where it is. A chip per kind shows only that kind.
  - **Once a month** a note in the bell says how many things went stale; looking at the page starts the month again.
    Settings → General → *A clean-up pass once a month* turns the note off.
  - A tab taken off the sidebar isn't asked about, and private things stay hidden while private items are hidden.
- **Templates** — start a note, a project or a board from a template:
  - **Ready-made**: a weekly review, a game idea, a trip plan and meeting notes. As notes they're headings to fill in
    (the trip plan is a checklist: before you go, packing, the day before). As projects — a trip, a game idea, moving
    house, an event — they bring milestones and tasks dated from today (and the trip's checklist, the game's design
    note and board). As boards: four columns for the week, the game's pitch with seven notes around it, a trip, a meeting.
  - **Your own**: *Save as a template…* on a note (right-click it, or ⋯ in it), a project (⋯) or a board (Board options).
    A project keeps what it's about, its milestones and tasks (their dates as days from its start; tasks come back
    undone), its notes and its board; a board keeps its notes and the lines between them (not pictures or live cards).
  - Find them under New note ▾ and New project ▾ → *From a template…*, Board options → *New board from a template…*,
    and in Ctrl+K ("template").
  - {date}, {weekday}, {week}, {month}, {year} and {time} in a template become the day's.
  - Rename or delete yours in the picker (Recently deleted keeps them for 30 days, with Undo). A template saved from
    something private is private, and so is what you make from it.
  - Beside another tab, Projects' Active/Ideas/Done/All filter goes under the title, which keeps its room.
- **GitHub → Following: one issue or pull request** — the bug you're waiting on, or the feature you asked for:
  - Paste its link (an issue's or a pull request's — one of its comments or its files will do) or type owner/name#123
    in the box where you follow a project.
  - You're told when it's **closed** (done, or not planned), **merged** (or closed without merging), **open again** or
    **ready for review**, and of every **new comment** — a toast, as for a project's new release, and a "new" mark.
  - It's listed with the projects you follow — in its project's group when you follow the project — with its title, its
    state, how many comments and when it last changed. The filter finds it by its number (#123), its title, who opened it
    or GitHub's labels.
  - Opened, it shows its state, its comments and last change, GitHub's labels, the latest comments (as plain text) and
    what happened to it, with a link to its project and *Follow the project too*.
  - One request a check (more only when there are new comments); its project isn't read again when you follow it.
- **GitHub → Following: is it alive?** — at a glance, whether a project you follow is still looked after:
  - Opened, it says **Active**, **Slowing down**, **Quiet for a year** (or more) or **Archived**, and why — "The last
    commit 3 days ago; 18 releases in the last year; most new issues get a reply."
  - Its tiles: the last commit and who made it, the latest release, releases a year, stars lately ("+15 in 30 days"),
    open issues apart from pull requests (GitHub counts them together), and how many of its newest issues got a reply
    (and how long the closed ones took). A chart of its commits a week, the last year.
  - Quiet and archived ones are marked in the list and on the dashboard's widget, and the filter finds them ("quiet",
    "archived"). A search's or a profile's projects say "quiet for a year" too.
  - You're told when a project you follow is archived.
  - It's read when you follow it, then once a day (every three days without a token); what hasn't changed answers "not
    modified".
  - Its language, licence and age are a line under its description now.
- **GitHub → Following: many at once** — paste a list of links, or an awesome list's address:
  - Paste several links (or lines of owner/name) into the box: they're listed, and **Follow all** follows them together.
    The box takes several lines now (Shift+Enter starts one).
  - An awesome list's address — a project called awesome-something, or a link to a README or a Markdown file — lists the
    projects it names, with what it says of each and the heading it's under. Find in the list, then *Follow these*;
    *Follow awesome-… itself* follows the list's own project.
  - Without a token they're read a few at a time, as GitHub's hourly limit allows — the rest at the next check, first.
    One GitHub doesn't have isn't followed (you're told which). Following more than 20 at once asks first.
- **GitHub → Following: snooze a project** — no toasts for a week, a month or three months, or until its next real
  release (an issue or a pull request: until it's closed or merged):
  - Right-click it → *Snooze*, or the Snooze line in its panel; *Wake it up* ends it.
  - It stays in the list and is still checked; its news wait there without counting as new, and the list says
    "Snoozed until …". A release (not a pre-release, a tag or a commit) wakes one snoozed till then — with a toast.
- **GitHub → Following: everything since your version** — tell Satchel which version you have, and read every release
  note since it on one page before you update:
  - *Your version* in a project's panel: type it, or *From the program…* reads it from the app's .exe (again at each
    check, so it follows your updates).
  - It says how many releases are out since yours (the list too: "You have 1.21 — 4 newer"), marks the release
    that's yours, and *Everything since 1.21* shows their notes in full — newest or oldest first, with pre-releases if
    you like, and how many speak of breaking changes.
- **GitHub: who visits your repositories** — GitHub shows only the last 14 days of a repository's traffic; Satchel
  now keeps every day it reads:
  - Open one of your repositories: *Visitors* has its views and clones (and by how many people), a chart of every
    view or clone kept (a day each, a week each past 13 weeks) and the busiest day.
  - Where visitors came from and what they looked at — a site that drops out of GitHub's top ten stays, faint, with
    its best two weeks. Click one to open it.
  - Each of your repositories is read once a day while Satchel is open, even the ones you don't open. It needs a
    token that can push to it (a fine-grained one: Administration, read-only); without one, the panel says so.
- **GitHub → Following: the list as a file** — ⋯ → *Save the list as a file…* and *Add from a file…*:
  - Satchel's .json keeps everything — groups and their colours, and each one's group, tags, note, what counts as
    news, toasts and the version you have — to add back here or on another computer.
  - Markdown is to read or share: a heading for each group, a line for each with its link and your tags, your note
    under it. Satchel reads it back too, with its groups, tags and notes.
  - Adding one back asks first. One you follow already keeps its own and gets the list's tags (and its note and
    group when it has none). Any other file with links to GitHub lists its projects to follow all or some.
- **Tasks: many at once** — Ctrl-click tasks to pick them, Shift-click to pick every one in between:
  - A bar in place of the quick add gives them all one date (today, tomorrow, next week or one you pick — a task with
    a time keeps its time — or none), one list, one priority, a tag or a few, or takes a tag off; Done and Delete too.
  - Each says how many it changed, with Undo. Esc lets them go, Ctrl+A picks every task shown. The board too.
- **Notes: an outline beside long notes** — a text note with two headings or more that doesn't fit on the
  screen lists its headings beside the text (in focus mode or on a wide window) or under an *Outline* button by the
  toolbar. A click on one goes there; the one you're in is marked as you scroll. Its ✕ hides it, ⋯ brings it back.
- **Notes: text from a picture** — Windows reads the text in a picture, on this computer and offline: New note ▾ →
  *Text from a picture…* or *Text from a copied picture* (a screenshot: Win+Shift+S) makes a note of it; the note's ⋯
  menu puts it into the note that's open (at the caret; in a checklist, as items).
- **Tasks: streaks on repeating tasks** — a repeating task counts the times in a row it was done on time (by the end of
  its due day) and your best: a flame and the count by it on Tasks and Today, a line in its pane, and the toast says
  it ("5 times in a row, your best yet"; done late, it starts again). The ones you have were counted from what you'd
  done before.
- **Projects: a budget** — a Money entry can be for a project (Item, count, tags, project…); the project's overview
  shows what's spent against its budget, with a bar that turns amber near it and red over it, the newest entries,
  *Add an expense*, and *All of them in Money*.
- **Contacts: gift ideas** — write gift ideas on a contact's page whenever you think of one; mark one given (when, for
  what, and added in Money if you like) and see what you gave before and what it cost. Contacts have a name day too
  (calendar, Birthdays, the dashboard), and a reminder comes a week before a birthday or name day with the ideas.
- **Software: settings files** — keep the config files you care about (a PowerShell profile, .gitconfig, VS Code's or
  Windows Terminal's settings, any file) with copies from each computer: how each stands here, what changed line by
  line, a change kept by itself, the newest (or any) copy put in place with Undo — and all of them at once on a new
  computer.
- **Software: what starts with Windows** — what Windows starts as you sign in on this PC (the Run keys, the Startup
  folders, apps' startup tasks), each with what it's for from its Software entry, the ones turned off and those whose
  file is gone marked, and one that isn't in Software added in a click. Only read: nothing is changed.
- **Software: PATH and environment variables** — PATH's folders in the order Windows looks, with the ones missing,
  listed twice or empty said; which file a command runs; your variables and every account's (values that look like
  keys hidden until asked); and the variables a script needs — typed, or found in its file — each set here or not.
  Only read.
- **Habits** (a new tab) — daily habits (every day or some days, once or so many times a day) and weekly ones (so many
  times a week), ticked in the tab or on Today: the streak, the best run, how often lately, the last seven days and
  the year as squares (a click puts a forgotten day right), a reminder with Done on it, pause, delete with Undo.
- **Meters** (a new tab) — electricity, water, gas and heating meters: readings (two rates too), the use between them
  and a day, this month at the pace of late, this year against last, month by month beside last year, the cost from
  the price and a monthly amount, the bill in Money beside it, a jump that might be a leak, a reminder on the day it's
  read; a new meter starts again.
- **Licences & keys** (a new tab) — software and game keys: the key (hidden until shown; copied, it clears by itself),
  the account and the store, the computers it may be and is on, what it cost (into Money in a click), when it ends or
  renews, with a reminder; keys still to redeem (bundles, gifts) and those given away in lists of their own; a
  program's keys in Software.
- **Highlights** (a new tab) — every highlight and quote together: the Library's highlights, Reading's quotes, videos'
  notes at a moment and the cheat sheets' rows you mark, each opened where it's kept; a few come back on Today each
  day, further apart each time (sooner when starred), and any one becomes a flashcard in a click.
- **Travel** (a new tab) — trips day by day: plans typed into each day (a time first puts it at that time), flights,
  trains, stays and tickets with their booking codes, the tickets kept in the File vault, a packing list started from
  the usual one or another trip's, and a budget whose costs go into Money in a click; the trip under way and those
  coming up on Today, and a reminder the evening before.

### Fixed

- Notes: a tag typed with its # ("#car") showed as "##car", and "#car" and "car" were listed as two tags.
- Tasks: a repeating task dropped on Done on the board, or checked off in a project, didn't repeat.
- Projects: a project opened from elsewhere that was made after the page loaded didn't open.
- Contacts: a contact opened from elsewhere that was made after the page loaded didn't open.
- Cheat sheets: a sheet opened from elsewhere that the page hadn't read yet (one back from the bin, say) didn't open.
- Software: a program opened from elsewhere that was made after the page loaded didn't open.
- Money: an entry opened from elsewhere that was added after the page loaded didn't open.

## 1.6.0 — 2026-12-04

### New

- **GitHub: several accounts** — connect more than one GitHub account, say a work one beside your own. In GitHub →
  Yours, open the ⋯ menu and pick **Add another GitHub account…** (with two or more accounts, the **+** above the list
  does the same).
  - Above the list, pick one account, or **All accounts** to see every account's repositories together. A repository
    that two accounts can both see (an organization's) shows once.
  - Each account keeps its own token, pins and notes, and has its own hourly limit. A pin or a note added in the
    shared list belongs to that repository's account.
  - Each account is checked on its own schedule and tells you what's new. With several accounts, the note says whose
    news it is.
  - While all accounts are shown, the ⋯ menu's choices (how often to check, whether to tell you) apply to every
    account.
  - **Token or profile…** and **Disconnect** act on the account shown. Disconnecting one leaves the others.
  - The dashboard's GitHub widget lists every account's repositories and releases.
  - The projects you follow are read with the shown account's token, or with another account's if it has none.
  - Your account from 1.5.19 moves into the list by itself, with its token, pins, notes and what was fetched.
- **Invoicing** — a new tab, under Keep, for making your own invoices. Start with **your details** (name, ЕИК and VAT
  number, address, МОЛ, IBAN and bank, a logo), then add clients and invoices.
  - **Clients** keep their own details, language, currency and days to pay. **From your contacts…** fills one in from
    Contacts.
  - **Invoices, proformas, credit and debit notes.** The next number is filled in for you: 10 digits, with invoices and
    notes on one row and proformas on their own ("PF" in front). You can change the prefix, the digits and the first
    number. A number that's already taken stops the invoice from going out, and missing numbers are pointed out.
  - A proforma becomes an invoice in one click. A credit or debit note names the invoice it corrects.
  - **Lines**: quantity, unit, price, discount and VAT per line. The sums and the VAT for each rate add up as you type.
    A line at 0 % asks why there's no VAT (чл. 113, ал. 9 от ЗДДС, reverse charge and others) and prints the reason.
  - **The amount in words** in Bulgarian (Словом), English or both. Euro, leva, dollars and pounds are written by name,
    other currencies by their code; the cents in words or as 50/100.
  - **The page** sits beside the editor and shows the invoice as it will print, as you type. Pick a look (**Classic**,
    the usual Bulgarian layout, **Modern** or **Minimal**), a colour, the font and A4 or US Letter. Choose Bulgarian,
    English or both languages, and Original, Copy or no mark. The logo, the amount in words, the signatures and the
    bank details can each be left off.
  - **Issue** keeps the PDF in the File vault, in "Issued invoices". A change after that is noticed: keep it again and
    the vault adds a version.
  - **Paid** (with Undo). Overdue invoices stand out. **Cancel it** stamps the page "Cancelled" and keeps that copy too.
  - **Print** opens Windows' printer dialog. **PDF** saves a copy wherever you like.
  - The side panel filters by status, client and issuer. Search (and Ctrl+K) finds invoices by number, client, lines
    and notes. A private client hides their invoices too.
  - A wrong ЕИК or ЕГН check digit, or a mistyped IBAN, gets a hint. More than one issuer is fine: your company and
    yourself, say.
  - Ctrl+N starts a new invoice and Esc goes back to the list. In a narrow window, a switch at the top shows the
    editor or the page.
- **Any tab in its own window** — put a tab on your second monitor: the Calendar beside your work, a cheat sheet, Music.
  Right-click a tab in the sidebar and pick **Open in its own window**, drag the tab out of the sidebar and let go
  outside Satchel, or use the new button at the top (beside Refresh) for the tab you're on.
  - The first time, the window opens on your other monitor, if you have one. After that it opens where you left it, at
    its size. Each window lays out for its own width.
  - The tab moves there as it was: the open note, the month, a video where it got to. The main window goes back to the
    tab before it. The sidebar marks the tab, and clicking it, a link to it or search brings its window forward.
  - **In step**: what you change in one window shows in the others. Add a task in the main window and it's on the
    Calendar in its window; rename it and the Tasks window shows the new name (the list you're in and the open task
    stay). Tabs kept in the main window catch up when you open them again. A song's play count or where a video got to
    doesn't count as a change, and a playing video isn't interrupted.
  - Dialogs and messages open in the window you're using, and Esc closes them there. The keys work in each window: F5,
    Ctrl+N, Ctrl+F, Ctrl+1–9, the interface size and your own key bindings. Ctrl+K opens search in the main window.
  - **Back into the main window**: the button at the top of the tab's window, Ctrl+W, or the tab's menu. Closing its
    window puts the tab back in the sidebar too, and the main window stays where it is.
  - Locking Satchel closes the windows and unlocking opens them again; so does starting Satchel, if they were open when
    it closed. *Lock when minimized* waits until every Satchel window is minimized. A private tab's window closes when
    private items are hidden.
  - Music's player stays in the main window; Music's own window shows the song's picture instead. A full-screen video
    fills the monitor of the window it's in.
  - Settings stays in the main window.
- **Notifications in a bell** — a bell at the top right keeps the last 100 messages and reminders, with their buttons.
  - A number on the bell counts what you may have missed: a reminder, a timer or news (mail, GitHub, feeds, videos, a
    price alert, an update) whose message went by itself. Opening the bell clears the number, and what was new stands
    out. Closing a message with its × counts as seen.
  - Each line keeps its button. **Open** goes where it says, as often as you like, also after a restart. A message's
    own button (Undo, Taken, Restart…) works once, from the message or from the bell, until Satchel locks.
  - What you just did (Saved, Deleted…) is kept too, but isn't counted. The same message again adds up (×3). When the
    bell is full, these go first.
  - **Quiet hours** (Settings → General, or the switch at the bottom of the bell): reminders and news don't pop up,
    sound or flash. They wait in the bell, and the moon on the bell says so. When quiet hours end they show, or as one
    message if there are more than three. Timers you set still ring, and messages about what you do still show. Quiet
    hours can go past midnight, as 22:00 to 07:00.
  - The bell is kept encrypted with your data, and none of it stays in memory while Satchel is locked. Lines from a
    private tab, or made while private items were shown, are hidden with them.
- **Home & car** — a new tab, under Keep, for what you own and what it needs.
  - **Things**: the washing machine, the boiler, a laptop — with the serial number, where and when you bought it, the
    price and the warranty (**1**, **2**, **3** or **5 years** from the day it was bought, in one click). **Add a
    receipt…** puts a PDF or a photo into the File vault, in "Receipts", and links it to the thing; **From the File
    vault** links one that's there already. Things are grouped by where they are, and the search finds a serial number.
  - **Vehicles** keep the plate, the year and the VIN. A new vehicle can bring its renewals along: give the dates of the
    insurance, the registration and tax, the technical inspection, the vignette and the next service, and each one
    becomes a job with a reminder.
  - **Jobs that come back**: a service every year or 15,000 km, a new filter, the tyre change, the boiler check,
    cleaning. Each kind starts with its usual rhythm. **Done** asks the day, the reading and what it cost, shows the next
    date before you save, and puts the cost in the log (with Undo). A renewal keeps its date: the insurance ends on the
    same day every year, however early you renew it.
  - **Fuel and costs**: a fill-up with the litres, the reading and whether you filled the tank, or a cost (a repair,
    parts, insurance, tax, parking). A vehicle shows its reading, its fuel use in l/100 km (from one full tank to the
    next) and what a kilometre costs. **Costs** adds it all up by year and by month, for everything or one thing.
  - **Coming up** shows what's late or due soon, warranties that end within three months, and the latest costs.
  - **Reminders** come before a job is due (as early as you choose, a week before, on the day, and up to three days
    late) and when a vehicle's reading comes near a service distance. A warranty is reminded like other things that
    expire (Settings → General → *Things that expire*).
  - **On the calendar**: jobs and warranties have their own layer, "Home & car". Drag one to another day to move it;
    jobs done show as done.
  - **Gone** (sold, given away, thrown out) keeps a thing with its history and stops its reminders. A private thing
    hides its jobs and log too, and the whole tab can be private.
  - Search (and Ctrl+K) finds things by name, brand or serial number, vehicles by plate or VIN, and jobs; Ctrl+K also
    has *New thing you own*, *New vehicle*, *Log fuel* and more. Ctrl+N adds what fits where you are (a thing, a job,
    fuel, a cost), Ctrl+F searches your things, and Esc goes back.
- **Meals** — a new tab, under Keep beside the Recipe book: plan the week's meals, shop for them and see what it cost.
  - **The week**: a row for each day, with breakfast, lunch and dinner (add a snack, or leave one out, under *Meals of
    the day*). **Plan a meal** takes a recipe from the Recipe book or just a name ("Pizza out", "Leftovers"), the day,
    the meal, how many it's for and a note. The **+** in a free spot plans a meal there, and a meal can be dragged to
    another day. **Copy last week** and **Clear the week…** both have Undo, and the arrows go to the week before or after.
  - **Ideas from your recipes**, under the week: favourites you haven't cooked lately and recipes not tried yet. Click
    one, or drag it onto a day.
  - **Cooking for** sets how many a new meal is for. **Cooked** ticks a meal off, and a recipe's meal goes into the
    Recipe book too, as a time you cooked it (with Undo). Right-click a meal for *Again, another day…*.
  - **The shopping list** adds up the week's recipes, each scaled to how many its meal is for. 1 kg and 500 g of flour
    make 1.5 kg, a tin of tomatoes goes under Cupboard, and 1½ onions are 2 at the shop. The lines are grouped by aisle,
    say what they're for ("Lentil soup · Sun") and show what you paid last time in Money. Meals already cooked are left
    out.
    - Tick what you've got, and add lines of your own (kitchen roll goes under Other). Move a line to another aisle and
      it stays there.
    - What's **usually at home** (salt, pepper, water; *Change* to pick yours) is listed apart.
    - The ⋯ menu puts the list on the **Shopping list in Tasks** (only what isn't there yet), copies it as text, or
      unticks everything.
  - **The basket** saves the shopping into Money in one go. The list's lines are there to click: a thing you bought
    before goes in at its last price, any other asks for its price. The week keeps what it cost (with Undo). Without a
    Money account, or while Money is private and hidden, you type what the shopping cost instead.
  - **Baskets** shows each week's cost, a chart of the last 12 weeks, the last 4 weeks together, and what a week and a
    serving cost on average.
  - **On the calendar**: meals have their own layer, "Meals". Drag one to another day to move it; a cooked one shows as
    done.
  - **In the Recipe book**: *Plan it in Meals…* on a recipe. Deleting a recipe keeps its planned meals, under their
    name.
  - A meal can be private. A private recipe hides its meals too, and the whole tab can be private.
  - Ctrl+K has *Plan a meal*, *Shopping list for the week's meals* and *What the basket cost*. Ctrl+N plans a meal (or
    adds a line on the shopping list), and Esc goes back to the week.
  - Recipes written in Bulgarian are read too (кг, г, мл, ч.л., скилидки, глава лук).
- **Satchel in the tray** — turn on **Keep Satchel in the tray** (Settings → General), and closing the window leaves
  Satchel running by the clock: reminders, timers, music and the checks for mail and news go on.
  - Click its icon to open Satchel again. Right-click it for **Quick note…**, **Quick task…**, pausing or playing the
    music, **Lock** and **Quit Satchel** (Quit is in Ctrl+K too). Windows may tuck a new icon under the **^** beside
    the clock: drag it next to the clock to keep it in sight.
  - Tabs in their own windows hide with Satchel and come back with it.
  - Meanwhile its messages (a reminder, a timer, new mail) show in the bottom-right corner, above the clock, without
    taking the keyboard from the app you're in. **Open** on a reminder brings Satchel back on its tab.
  - With **Lock when minimized** on (Settings → Security), closing to the tray locks Satchel too. The icon's tooltip
    says when it's locked.
- **Quick capture** — press **Ctrl+Alt+Space** in any app while Satchel runs, type a note or a task, and press Enter.
  - A note's first line is its title. It goes into Notes, tagged "quick".
  - A task is read as in Tasks: "Call the garage fri 9:00 !high #home" gets its day, time, priority and list, and
    "every monday" repeats. The line under the box shows what was understood. Without a list it goes into the Inbox.
  - Shift+Enter starts a new line: more of the note, or notes under the task. Ctrl+1 and Ctrl+2 switch between a note
    and a task, and the one you used last comes up next time.
  - **From "…"** adds the name of the window you were in (a mail, a web page, a document) to the note or the task.
  - **While Satchel is locked**, quick capture asks for your password, saves, and Satchel stays locked. The line under
    the box can't name your lists then (their names are encrypted), but the task still goes into its list.
  - Esc, or a click elsewhere, closes it. What you typed is still there if you open it again within 10 minutes; locking
    Satchel clears it.
  - An open Notes or Tasks page shows the new note or task at once.
  - Pick other keys in Settings → Key bindings → **Quick capture, from any app**. Since they work in every app, they
    need two of Ctrl, Alt and Shift with a key, or Ctrl or Alt with an F key. If another app already uses them,
    Settings says so. Quick capture is also in Ctrl+K and in the tray icon's menu.
- **Reminders while Satchel is locked** — a locked Satchel still says when a reminder is due (a task's, an event's, a
  medicine's or a visit's): "A reminder is due at 14:30 — unlock Satchel to see it". It doesn't say what it is, and
  **Unlock** opens Satchel. In quiet hours these stay silent.
- **Two tabs side by side** — Tasks beside the Calendar, Notes beside the Board, in the same window.
  - **Ctrl+click** a tab in the sidebar to open it beside the one you're in. You can also drag the tab onto the right
    of the page, use the new side-by-side button in the top bar (it lists the tabs to choose from), right-click a tab
    → *Open beside*, or press **Shift+Enter** on a result in Ctrl+K.
  - The tab on the left is the sidebar's: other tabs, Back, Forward and Ctrl+Tab open there. The tab beside has a bar
    of its own: fold its side panel, **swap sides** (each tab keeps where you were in it), put it in its own window,
    or **×** for one tab again (or **Ctrl+W**).
  - The sidebar marks the tab beside. Opening it (a click, its keys, a link, search) moves the keys to that side.
    Click or type on a side, or press **F6**, and Esc, Ctrl+N, Ctrl+F and Ctrl+Q go to that side's tab.
  - What you change on one side shows on the other straight away: a task added on the left appears on the Calendar
    beside.
  - Drag the line between the sides to give one more room; double-click it for half and half. Each side lays out for
    its own width. If the window gets too narrow for two, the side you're working in fills it (F6 switches).
  - It's still there after a lock or a restart.
- **Pin anything to the sidebar** — a note, a board, a spreadsheet, a playlist, a project or a cheat sheet, one click
  away under the tabs.
  - Open one and click the new pin button in the top bar, or right-click it in its tab → *Pin to the sidebar*, or
    type "pin" in Ctrl+K. The same again unpins it.
  - A click on a pin opens it; **Ctrl+click** opens it beside the tab you're in. A dot marks the one that's open.
    Right-click a pin to open it beside, move it up or down or unpin it — or drag it onto another pin.
  - A pin follows a rename. One in the trash, or made private while private items are hidden, steps aside until it's
    back; one deleted for good goes. The compact sidebar shows pins as icons.
  - Satchel keeps only which thing each pin is, never its name, so nothing of them shows before it's unlocked.
  - In Ctrl+K, a command whose name starts with what you type now comes first.
- **Recently deleted** — what you delete in any tab waits here for 30 days, and comes back as it was.
  - It's under Tools in the sidebar (or type "deleted" in Ctrl+K). Things are listed by day, with the tab each came
    from and the days it has left. Pick a tab to see only its things, or search.
  - **Put back** returns it where it was, with what went with it: a board with its sticky notes and strings, a
    playlist with its songs, a world with its pages, a list with its tasks in it again. Links to it work again, and
    **Open** takes you to it.
  - A tab's own Undo works as before, and what it brings back leaves the list.
  - **Delete for good** lets one go now; **Empty** lets go of everything shown. After 30 days things go by themselves.
  - Notes in the Notes trash and files in the File vault's trash are listed here too.
  - Private things stay hidden here while private items are hidden, and so does everything from a private tab. What's
    kept stays encrypted as it was.
  - If what it belonged to has been deleted for good since (a sticky note's board), it says so and nothing changes.
  - A pinned thing in Recently deleted keeps its pin, hidden, until it's back or gone for good.
- **Recently changed** — what you added or changed lately, in any tab, newest first.
  - It's under Tools in the sidebar, above Recently deleted (or type "changed" in Ctrl+K). Things are listed by day,
    with their tab and the time, and what you added lately says **New**.
  - **Today**, **Week** or **Month** says how far back. Pick a tab to see only its things, or search.
  - A click opens it where it is: the task in Tasks, the note in Notes, the board on the Board. Things saved together
    (four bookmarks added at once, an import) are one row that opens their tab.
  - Only your own changes count. News from feeds and channels, prices, what Money keeps in step with Gamble and Stocks,
    a flashcard's next review, or a tab tidying up as it opens aren't on it. Neither is a save that changes nothing,
    only the order of a list, or puts a thing in a trash.
  - Things in a trash, deleted, private (while private items are hidden) or in a private tab aren't listed. The list
    is kept encrypted like everything else, and a change goes from it after 30 days.
  - **Clear** starts the list again; nothing you changed is undone.
  - Beside another tab, or in its own window, it follows what you change there.

### Fixed

- GitHub: the Repositories tile no longer says "1 forks".
- Recipe book: scaling "1/2 cup" or "1½ cups" works (the amount was read as 1).
- Calendar: in a narrow space (side by side, or a tab's own window) the month's title moves under the Today and arrow
  buttons instead of being cut off.
- Notes: in a narrow space (side by side) the buttons at the top of a note no longer cover the note's type.

## 1.5.19 — 2026-12-03

### New

- **GitHub → Following: groups** — sort the projects you follow into groups of your own. Click **New group** above the
  list, then drag projects onto it, or pick a group in a project's menu (right-click) or in its pane. A group has a
  colour, folds away and moves up or down. Renaming it to another group's name puts the two together. Deleting a group
  keeps its projects (in no group), and has an Undo.
- **Tags** — as many as you like on each project: **Tags…** in its menu (click a tag you already use, or type new ones)
  or in its pane. Right-click a tag's chip to rename the tag everywhere, or to take it off every project (with an Undo).
- **Chips above the list** — show one group, one tag, or both. Click a chip again (or press Esc) for every project. The
  filter box understands "#tag" too.
- **Notes** — a note of your own on each project, in its pane. Its first line shows in the list, the filter finds it,
  and **Note…** in a project's menu takes you straight there.
- **Calendar: holidays** — open **Holidays** in the calendar's side panel.
  - **A country's public holidays**, worked out for every year without going online: Bulgaria, Germany, the United
    Kingdom, the United States, France and Italy. Easter is in there (Western or Orthodox). Where a day off that falls on
    a weekend is given on another day, the calendar shows that day too: the next working day in Bulgaria and the UK, the
    nearest weekday in the US.
  - **Or your own**: a date every year, a weekday of a month (the last Monday of May), a day around Easter, or one year
    only.
  - A day off colours its day; the others (a name day, an observance) only show their name. Each one can last several
    days, have its own colour, be switched off or be private. Saving has an Undo.
  - They show on the month, the week and the agenda, in Coming up, in the little calendars (the side panel's and the date
    pickers') and on the Today page. **Settings → General → Show holidays** hides them all at once.
- **Drag dates from other tabs** — drag an item on the calendar onto another day, and its date changes in its own tab:
  - a bill's or subscription's next payment, and the ones after it;
  - the day a loan is paid each month;
  - a saving goal, a project or a milestone;
  - a countdown (a yearly one stays yearly);
  - a bucket-list date, a course's target, a skill's step or a stock's event;
  - the date a file, a card or an account expires, or an invoice's due date;
  - a health visit. Drop it on the week's hours and it gets that time too.

  Every move has an Undo. Holidays and things already done stay where they are.

### Changed

- **Today, weekends and holidays stand out on the calendars.** Today has a coloured frame in the month, and the accent
  colour in the week, the agenda and the little calendars. Weekends have a light band, with their names and numbers in a
  soft red. Holidays are tinted in their colour, with their name on the day.
- Moving an event or a task on the calendar has an Undo now.
- The agenda names next year's days the way it names this year's ("Fri, 1 Jan"); the year is in the line below.
- The projects you followed in 1.5.18 stay as they were: in no group, with no tags.

## 1.5.18 — 2026-11-25

### Changed

- **The database stays open while Satchel is unlocked.** Satchel used to open and close its file for every single read
  and save: about fifty times for the Dashboard, nearly a hundred for a start. At times a computer's virus protection
  looks through the whole file at every closing (almost two seconds for 25 MB), and everything had to wait for that. Now
  the file is closed once, in the background: when Satchel locks, when the computer goes to sleep or when you quit.
- Reading and saving are quicker at other times too: a small read takes a tenth of the time, a small save less than half.
- **On a flash drive**, a USB disk or a network folder the file is closed three seconds after its last use. A drive is
  also written to far less: every read used to make two small files and delete them again.
- Every save still goes onto the disk at once, into satchel.db itself.
- If a drive disappears or something fails, the next action opens the file afresh.
- A backup doesn't hold anything up while its file is closed. One that fails (a full drive, say) no longer leaves half a
  file behind.
- Settings → Data & backup says how long closing the file took the last time, and when something on the computer is slow
  to let go of it.
- The first start of this version makes a backup, unless the update just made one.

## 1.5.17 — 2026-11-25

### New

- **Cheat sheets: Import** — bring in sheets from files: Markdown, text, CSV, Excel, JSON, a saved web page or Word. Use
  **Import** at the top of the tab, or drop the files anywhere on it. Headings become sections; tables, lists and
  "left | right" lines become rows; the words or the comment before a command say what it does. You see the sheet before
  it's added, and can give it another name and colour. Several files at once work too, and every import has an Undo.
- **Cheat sheets: Paste text** — the same for text from a web page, a document, a spreadsheet or an AI's answer. The
  sheet shows beside the text as you paste. It becomes a new sheet, or is added to the one that's open.
- **The same file again updates its sheet** — change the file and import it again, and the sheet it made gets the new
  rows. Its icon, colour and place stay.
- **Save as a file** (in a sheet's menu) — the sheet as a Markdown file with its name, icon and colour, to keep or to
  import on another computer.
- **Name, icon and colour** (in a sheet's menu).

### Changed

- **Cheat sheets are quick now** — every sheet opens at once, and so does the tab when you come back to it. Satchel's own
  sheet used to take over a second to draw, every time, and a search in every sheet could take seconds for each letter.
- The words you search for are marked. Enter in the search box copies the first match, the down arrow goes to the rows,
  and the arrow keys walk through them. Right-click a row to copy what it does, or the whole line.
- With "In every sheet", click a card's name to open its sheet with the search still on.
- Code and **bold** can be used in a row's words, on the page and in the PDF.
- A long command gets its words below it, instead of both being squeezed into half of the card.
- Single letters beside other keys (R, J / K) are drawn as keys.
- F5, and showing or hiding private items, stay on the sheet you're looking at.

### Fixed

- A row with Ctrl and the key under Esc was drawn as one block of code, in Satchel's own sheet and in VS Code's.
- A few ordinary words, such as "Find in files", were drawn as commands.

## 1.5.16 — 2026-11-24

### New

- **Music without pictures** — the picture button beside rows and tiles hides the songs' pictures on the Music page. The
  rows get lower, and the tiles become small cards with words. The player has its own switch (**Pictures**, in its
  settings) for the top bar, its panel, its window, the dashboard and the board.
- **The songs before, in the player's list** — the list in the player's window and in the top bar's panel is the whole
  queue now. The songs you've heard stay above the one playing, dimmed, and the list follows the song. Click one to play
  it again. The clock above the list (or H) hides them, so only what's up next shows.
- **A slim bar** — the detached player can be one line: the song, the main buttons and the volume, as in the top bar.
  Turn off **Song name** in its menu and only the buttons and the volume are left. Drag it anywhere, over the taskbar
  too. A double click makes it the whole player.
- **A pocket player** — the detached player with a screen and a click wheel. Drag round the wheel to change the volume,
  or to go through its menus: the queue, playlists, all songs, artists, tags and settings. MENU goes back, the middle
  chooses, the sides are previous and next (hold them to go back or forward in the song), and the bottom plays and
  pauses. It comes in nine colours and three sizes.
- The player's window changes from one look to the other with the buttons in its title bar, a right click, V, or in
  Settings → Sidebar & online. It stays where it is and the music goes on.

### Changed

- "Own window" in the top bar's panel offers all three looks. Satchel remembers the last one.

## 1.5.15 — 2026-11-24

### New

- **Music: All tracks** — every song of every playlist in one list, each song once, with the playlists it's in. Search
  it, and filter by playlist, artist, length, how often it was played, newly added, renamed, or in several playlists.
  Sort it, or show it in groups by playlist, artist, tag or length.
- **Music: rows or tiles** — every list can be shown as tiles with the covers (small, medium or large). Lists of
  thousands of songs open and scroll quickly.
- **Music: names of your own** — rename a song or its artist (its menu, the pencil on the playing song, or F2).
  **Tidy up** takes things like "(Official Video) [4K]" out of the name. A song that's in several playlists gets the
  name in all of them, and search still finds it by YouTube's name.
- **Music: tags** — give songs tags (several songs at once too), and filter any list by them: any of the tags, or all of
  them. The side panel lists your tags. Drop songs on a tag to add it, and right-click a tag to play, rename or remove it.
- **Music: move or copy songs between playlists** — drag songs onto a playlist to move them there, or hold Ctrl to copy
  them. **Move to** and **Copy to** are in a song's menu too. Select several with Ctrl+click, Shift+click, their tick or
  Ctrl+A. Everything has an Undo.
- **Music: the player in a window of its own** — the new button on the top bar's player (or on the Music page) takes it
  out into a small window, like the videos' mini player. It has the cover, the seek bar, the buttons and the volume, and
  it stays on top of other apps. The settings and what's up next fold out. The music goes on without a gap. Double-click
  its title (or close it) and it's back in the top bar.
- **Music: the volume is always in sight** — in the top bar, its panel, the player's window, the Music page and on the
  lock screen. Click or drag it, scroll over it, or click the speaker to mute. The arrow on the top bar's player opens
  its settings: speed, a sleep timer (in 15 minutes to two hours, or at the end of the song) and what's up next.
- **Ask before deleting, on or off** — a switch at the bottom of the side panel in Music and in Videos (each has its
  own, in Settings → Sidebar & online too). Off, songs, playlists, tags, videos, channels, groups, video tabs and
  downloaded files are deleted without a window asking first, and Undo brings them back for a few seconds. The window
  itself has "Don't ask again".

### Changed

- **Videos: Undo for more** — removing a channel, a group, a playlist or a tab, and (with asking off) a downloaded file,
  can be undone. A downloaded file is set aside for ten seconds before it's deleted for good.
- **Videos: unfollowing a channel** keeps its videos that are downloaded or in one of your playlists (it kept only the
  saved ones).
- Songs you moved out of a playlist that came from YouTube, or took out of it, stay out when you refresh it. The message
  says so, and can bring them in.
- **Add music** opens as a window with the playlist to add to. The playing song's card on the Music page folds to one
  line, and does so by itself in a low window. Music opens at the list that was open last.
- A song marked private is private in every playlist it's in.
- The messages at the bottom of the window go away when Satchel locks, so a song's name doesn't stay on the lock screen.

### Fixed

- The first song after opening Satchel ignored the volume and played at full volume.
- A playlist's length was too long: an hour and 45 minutes showed as "2 h 45 min".
- Songs added by their link showed no length, even after they were played.
- Turning shuffle off lost your order and the songs you had added to play next.
- A shuffled queue could start its next round with the song that had just played.
- With repeat one, a song that can't be played outside YouTube was tried again and again.
- The same song twice in the queue: the wrong one was highlighted, and Next went wrong.
- A song's play count could be saved over changes made to it meanwhile.
- A song that was hidden as private stayed named in the top bar.
- A video shown over the Music page could cover the Add music box.
- Playing from the queue highlighted both the queue and a playlist in the side panel.

## 1.5.14 — 2026-11-19

### New

- **Notes when you rest the mouse on an entry** — in Software, an entry's notes show when the mouse rests on its row. On
  a tile, and on the dashboard's Scripts widget, you see what it's for, then its notes. Entries without notes show
  nothing.
- **A script's requirements** — a script's "Needs" is its requirements list:
  - **From requirements.txt…** reads a pip requirements file and links each package. It uses the library you already
    have for it, or makes a new pip library. Then it checks them at this place. Versions, extras and comments are left
    out, and so are options, local files and links without a package name.
  - What it needs and isn't installed here has an **Install** button beside it.
  - **Install what's missing** installs them all, one after the other in one window. **Update them** updates them, and
    **Check them** checks whether they're installed here.
- **Updating libraries and programs** — a new **Update command** box, and an **Update** button beside Install. Leave
  the box empty to use the usual command: `pip install --upgrade`, `npm update -g`, `dotnet tool update -g`,
  `Update-Module`, `winget upgrade`, `choco upgrade`, `gem update`… A program with a winget id uses `winget upgrade`.
  Type your own command to use that instead.
- **Places that are drives** — right-click a place → **A USB / removable drive…** and pick the drive from those
  plugged in. Satchel then finds it on any computer by its serial number (or its name), whatever letter it has there.
  - A script saved as `E:\Scripts\backup.py` at home runs from `G:\Scripts\backup.py` at work. The paths you saved
    don't need changing.
  - A drive's scripts run on whichever computer it's plugged into. They say "Ready on Dynamic flash (G:)" in the list,
    and run from the dashboard's Scripts widget too.
  - **Its drive letter on this computer…** sets the letter yourself on one computer (for a copy of the drive, or one
    that can't be found by itself). Each computer keeps its own.
  - The side panel shows where the drive is now ("G:", "Not plugged in"). While it's out, its scripts say "Dynamic flash
    isn't plugged in" — in the list and on the widget — and aren't counted as missing. Running one says so.
  - A computer is never "at" a drive, so drives aren't offered as this computer's place, and Must have shows a tick for
    each place of computers only.

## 1.5.13 — 2026-11-19

### New

- **Data folders as profiles** — a gear on the sign-in window picks which data folder Satchel opens. Each folder is a
  Satchel of its own, with its own password and everything in it — so a folder is a profile: Work, Family, Testing.
  - **New profile…** makes an empty one next to the usual data folder (in Profiles) and opens it; you make its
    password then.
  - **Another folder…** opens any folder: one with Satchel's data in it (a copy, another drive), or an empty one. A
    folder with other things in it gets a folder of its own there, "Satchel data", after asking.
  - The folders used before are listed with their names: open one, rename it, or forget it (its files stay where they
    are). **Back to the default** opens the usual folder again.
  - Opening another folder closes Satchel and opens it again there.
- **When a folder isn't there** — a drive not plugged in, a folder moved: Satchel opens the usual folder instead and
  says so on the sign-in window. The folder stays in the list for when it's back.
- The profile open is named under "Your portable organizer" on the sign-in window, in the sidebar beside the drive,
  and in Settings → Data & backup.
- Which folder is open, and the ones used before, are kept in Satchel.profiles.json next to Satchel.exe (updates
  leave it alone). Folders inside Satchel's own folder are kept so they're found again when the drive letter changes.

### Fixed

- Software's place tags say "For Home" (not just "Home") when you rest the mouse on them.

## 1.5.12 — 2026-11-19

### New

- **Which place each entry is for** — Software's rows and tiles carry a small tag in the place's colour for each place
  an entry is for (Home, Work…; no tag means every place). The panel has a "For" row at the top: click a place to add
  it or take it away — all of them on is every place.
- **One place's entries only** — above Software's list: Every place, Home, Work… each with how many the view has for
  it. Pick one to see only what's for it (Home's scripts, Work's…); what you make while one is picked is for that
  place. More → In groups by place lists everything under its place instead of its category.
- **Categories of your own** — the + beside Categories makes one, with an icon and a colour. Right-click one to rename
  it (its entries take the new name), change its icon or colour, or delete it (its entries stay, without a category —
  Undo puts it back). A new category is in the side panel straight away, even before anything is in it, and the list's
  groups show each category's icon. The category box offers your categories only — the built-in suggestions are gone.
  The categories you already use become yours the first time, the usual ones with their own icon.
- **A place switch on the Scripts widget** — All, Home, Work…: the widget shows the place this computer is at until you
  pick another, and remembers what you picked on each computer. Another place's scripts run with their files at that
  place, and say so when a file isn't on this computer.

### Changed

- A script that isn't for the place you're at says "Not for Work" — it isn't counted as missing there any more.
- An entry is for one place at least: switching its last place off says so, instead of making it an entry for every place.
- Choose on the Scripts widget shows which places each script is for.
- The category you had open in Software opens again next time.

## 1.5.11 — 2026-11-18

### New

- **Scripts on the dashboard** — a new widget (Add widgets → Scripts) with the scripts you choose from Software, in your
  order, as tiles with their icons or as rows. A click runs one the way it's set up in Software — in a window, or inside
  Satchel (its output is in Software: "Show" on the toast opens it) — asking first when it should. Each says how its
  last run went at the place you're at; the ones not meant for that place stay out of sight. A script started on the
  dashboard shows as running in Software, and the other way round — Stop works from either.
- **Tiles** — Software can show everything as tiles with big icons (the button by the search; small, medium or large),
  so you know each one at a glance. Scripts' tiles have their Run button.
- **Icons and pictures of your own** — click an entry's icon (or drop a file on it): a picture (a logo, a screenshot),
  the icon inside a program (.exe), or one of Satchel's icons on a colour. Programs' own icons from Windows are sharper
  now; Check everything here brings the older ones up to date.
- **Lists of what a task needs** — "Edit a video", "Python data work", "A new PC": make a list once and tick what's on
  it (programs, libraries, scripts). Open it whenever you do that task: what's missing at the place you're at comes
  first, Install what's missing installs it, and the list's notes keep the steps. Make a copy for a similar task, put
  an entry on a list from its menu, make a list of what's shown, export one as a Markdown checklist. Lists are in
  search (Ctrl+K) too.
- **Licence tags** — Free, Open source, Freemium, Trial, Paid, Subscription or Company licence, as a coloured tag on
  each entry; the side panel lists them, to see everything paid (or free) at once.
- **Download links** — where to download a program or a library. With no install command, Install opens the link.
- **"Change" for this computer's place** — right on the "At Home" card (it was only in a place's right-click menu).

## 1.5.10 — 2026-11-18

### New

- **Software** — a new tab (under Tools) for what's on your computers and what each thing is for: programs, libraries
  (pip, npm, .NET tools, PowerShell modules, winget, Chocolatey…) and your scripts. Each has a line on what it's for,
  notes, a category, and can be a "must have" — the list of what every computer should get.
- **Places: Home, Work…** — Satchel knows which place it's at by the computer's name (say it once). Each entry keeps
  whether it's installed at each place, and a script can have its own file at each place. Paths in your user folder are
  kept as %USERPROFILE%\…, and on Satchel's flash drive as {Drive}\…, so they're found on another computer too.
- **Scan this PC** shows what Windows lists as installed (it's only read — nothing is changed): tick what you want to
  keep track of. **Check everything here** looks again at this place: programs by their name in Windows' list,
  libraries by their package manager's check (pip show…), scripts by their file. "Missing here" lists the must-haves
  that aren't installed; **Install what's missing** installs them one after the other in one window (winget,
  pip, npm… — it asks first, and checks again when the window is closed).
- **Scripts run from Satchel** — in a window of their own, or inside Satchel with their output beside them, the exit
  code and a Stop button; with their arguments, a folder to run in, as administrator if you like, and a question
  before they run (on by default). A script lists what it needs, and says when one of them isn't installed here.
- **The vaults** — an entry can point at its licence or login in the Vault and at its installer or licence file in
  the File vault. Software entries can be linked from notes ([[) like everything else, and they're in search.

### Fixed

- **Boxes that forgot what was in them** — in Snippets (Folder), Bookmarks (Folder) and Money → Bills (Category), the
  box of the item you had open could go blank when the list beside it was refreshed, and clicking into it and away
  then saved it blank.
- **A file dropped on the Library as it opened** — when the Library was still reading your documents the first time
  it opened, a file imported (or a new document made) in that moment vanished from the list until you refreshed (F5)
  or started Satchel again. The Library now finishes reading first.

## 1.5.9 — 2026-11-18

### New

- **Fold a tab's side panel** — the panel at the left of a tab (Videos' sections and channels, Notes' notebooks, Mail's
  mailboxes, the Library's and Sheets' lists, Settings' sections… 28 tabs in all) folds to a slim rail and gives the
  page its room. Press **Ctrl+Q**, click the panel button at the left of the top bar, or click the rail to bring it
  back. Each tab remembers its own choice. Ctrl+Q can be changed (or cleared) in Settings → Key bindings.
- **Link to more things** — typing [[ in a note or a board note now also finds tasks, contacts, videos, bills and
  subscriptions, accounts in the Vault ("Google · Work") and files in the File vault. A link opens the item where it
  lives: the task, the person, the video (it plays), the bill in Money → Bills, the account in its Vault profile (open
  and lit up for a moment), the file in the File vault.
- **Linked from on those pages too** — a task, a contact, a playing video, a bill, a vault account and a file show the
  notes that link to them.
- **The Links tab** has switches for the new kinds (Tasks, Contacts, Videos, Bills, Vault, Files). "Unlinked too" adds
  the notes and documents nothing links to — tasks, videos and the rest show once something links to them.
- **Updates on the dashboard** — Satchel looks for a new version every time it opens (it was once a day), and when there
  is one, the greeting shows **Update to …** beside New note and New task: it opens Settings → Updates and asks before
  installing anything.

### Fixed

- **Mail showed nothing the first time** — opening Mail for the first time read your mail but left the list hidden
  until you went to another tab and back. It shows straight away now (and the "Connect Gmail" page no longer flashes
  while Mail opens).

## 1.5.8 — 2026-11-17

### New

- **E-books in the Library** — drop or import an EPUB: it becomes a document in the Library's reader, with its title,
  author and cover at the top, then every chapter in reading order with its pictures, lists, quotes and tables. The
  reading themes, fonts, page view and contents work as for any document.
- **PDFs in the Library** — a PDF opens in a built-in viewer (zoom, pages, find and print are the viewer's own). It's
  kept whole and encrypted; Save the PDF writes it out again. The list shows its pages.
- **Highlights with margin notes** — select words in a document and pick a colour (or "With a note"): they're marked in
  the text, in the scroll view and in page view, and listed beside it, each with a note you can type. Show it scrolls
  to it; a highlight follows its words when the text above changes, and says so if the words themselves are gone.
  Delete has Undo; Copy them all into a note puts the quotes and notes in Notes.
- **Notes for a PDF's pages** — beside a PDF, write a note for a page; Show it opens the viewer at that page.

## 1.5.7 — 2026-11-17

### New

- **Pixel studio** — a new tab (under Create) for sprites drawn pixel by pixel. New sprite asks for a size (16 × 16 up
  to 128 × 128); Try an example makes a little slime that bounces.
- Tools: pencil, eraser, fill, line, rectangle and ellipse (filled or not), a colour picker and move. The left button
  draws with the first colour, the right button with the second (or erases, when it's see-through). Mirror draws on
  both sides of the middle at once. The wheel zooms where the mouse is; the middle button or Space+drag looks around.
- Colours: two colours with a hex box and hue, saturation and brightness sliders, and a palette — click for the first
  colour, right-click for the second, Ctrl+click to take it out — with sets to start from.
- **Layers**: add, copy, move up and down, hide, rename, flip, clear. **Frames**: add, copy, move, delete; onion skin
  shows the frame before faintly underneath; Play shows the animation, 1 to 24 frames a second.
- Undo and redo for every stroke and every change to layers and frames.
- **Save as** a PNG of the frame, a sprite sheet (every frame in a row) or an animated GIF, scaled up so the pixels stay
  sharp — or put the frame on a board.
- Keys: B, E, G, L, R, O, I and M for the tools, X swaps the colours, H mirrors, F fills shapes, comma and full stop
  step through the frames, P plays.

## 1.5.6 — 2026-11-17

### New

- **Worlds** — a new tab (under Create) with a wiki for each game idea. A world has a name, a pitch, a genre, a colour,
  an icon and a cover picture, and pages of ten kinds: characters, places, items, factions, creatures, lore, events,
  quests and notes. Each page asks for the details of its kind (a character's role, species, age, goal, flaw and look;
  a place's type, climate and who lives there…), takes a picture, and has text where [[ links to its other pages — or
  to notes, projects, books, boards and documents.
- **Relations** between pages read as sentences — "Wren · apprentice of · Old Tamsin" — and show on both pages; pick
  how they relate from a list or type your own.
- **The Relations view** draws the world as a graph: the strings carry the relations' names, plain strings are links in
  the text, and a double-click opens a page.
- **A game design document** comes with every world: a question to answer under each heading — pillars, core loop,
  mechanics, progression, world and story, art, sound, interface, platforms, business model, and the milestones as a
  checklist.
- **Export to the Library** puts the whole world into one document in a Worlds folder: the design document, then every
  page with its details, picture, relations and text. Exporting again updates the same document.
- **Try an example** makes a small made-up world to look around in. Deleting a page or a world has Undo.
- World pages are in search, in the [[ list, under Linked from and in the Links tab (with a Worlds switch).

## 1.5.5 — 2026-11-17

### New

- **Links between everything** — in a note (or a note on a board), type [[ and pick a note, a project, a book, a board
  or a Library document: what you typed becomes a link with its name. Keep typing after [[ to narrow the list; Enter
  links, Esc leaves the text as it is. Ctrl+click a link to open it. A link points at the thing itself, so renaming it
  doesn't break the link.
- In a Library document, write [[Its title]] — the reader shows it as a link to the note, project, book, board or
  document with that title.
- **Linked from** — notes, projects, books, boards and Library documents show what links to them, each a click away.
- **Links** — a new tab with the graph of what links to what: each thing a dot (bigger the more it's linked), each link
  a string that sags and swings like the corkboard's yarn. Drag dots to arrange them, drag the background to look
  around, the wheel zooms, a double-click opens. Pick one to see what it links to and what links to it; find by name,
  show or hide notes, projects, books, boards and documents, and "Unlinked too" shows everything.
- Private items stay out of the picker, Linked from and the graph while private items are hidden.

## 1.5.4 — 2026-11-17

### New

- **Documents in the File vault** — IDs, passports, driving licences, residence permits, insurance, contracts,
  warranties, receipts, medical papers, certificates, car and home papers. Pick a file and choose what kind of document
  it is (or drop files on a kind in the side panel): it gets the details that kind needs — whose it is, its number, who
  issued it, when, until when — and the side panel's new **Documents** lists them all, grouped by kind.
- Each kind warns as early as it needs: a passport six months before it runs out, an ID card three months, a warranty
  two weeks — or as you choose for each document. A contract or insurance with a notice period also says the last day
  to cancel it ("cancel by 27 Nov if it shouldn't renew"), on its card and as a reminder.
- Warranties and receipts keep what they were for and what they cost; every document has room for how to renew it (what
  to bring, where to go). Documents open in the same preview as every other file, PDFs included.
- **Groups that fold** — the File vault's list can be grouped by section, kind of file, kind of document or month added
  (Group: next to Sort); click a group's heading to fold it, and it stays folded. The side panel's groups (Invoices &
  bills, Documents, Sections, Kinds) fold too, keeping the one that's open in sight.
- **Vault: Collapse all / Expand all** — above a profile's accounts. Folded, each account shows its name with buttons to
  copy the user name and the password without opening it, and profiles keep opening that way. A profile with one
  account always shows it open, and an account the health filter points at opens by itself.

## 1.5.3 — 2026-11-17

### New

- **GitHub → Following** — keep track of other people's projects. The GitHub tab now has two parts at the top:
  Yours (your profile and repositories, as before) and Following. Paste a link to any project on GitHub (a release,
  a file, the clone address all work), type owner/name, paste someone's profile to pick from their projects, search
  by name, or pick from the projects you starred. Satchel checks them while it's open and says when one puts out a
  new release: it moves to the top marked New, the Following button and GitHub in the sidebar show how many have
  news, and a toast says "aurora v2.2.0 is out" with Open.
- Open a project to see its releases with their notes and download links (one click downloads a file), its stars and
  last push, and links to its issues, pull requests and commits. Opening it counts its news as seen.
- For each project you choose what counts as news: releases (the default; a project with no releases is followed by
  its tags), pre-releases too (betas and release candidates), or every commit to its main branch. Each one can be
  quiet (no toast) and can have a note of your own.
- Lately: what the projects you follow put out recently, newest first, each a click from GitHub.
- How often it checks (every 30 minutes, hour or 3 hours, or only when you press Check now) is in the ⋯ menu, with
  Mark everything as seen. Without a token GitHub allows 60 requests an hour, so each project is checked every couple
  of hours; with a token (under Yours) they're all checked each time. A project that hasn't changed costs almost
  nothing: GitHub just answers "not modified".
- Following works without connecting your own profile, and disconnecting keeps the projects you follow.
- **Following on GitHub** — a dashboard widget: the projects you follow, the ones with news first, each with its newest
  release. Click one to open it in the GitHub tab, or the arrow to open the release itself. Add it from Customize →
  Add widgets.
- F5 checks the projects you follow too; Ctrl+N on Following puts the cursor in the box to follow one; the command
  palette has "Follow a project on GitHub".

## 1.5.2 — 2026-11-17

### New

- **Upcoming bills** — a dashboard widget for what you have to pay: bills, subscriptions and loan instalments due in
  the next 7 days or the next month (Week / Month at the top — it remembers your choice). It shows what they come to
  (a bill's amount is a guess, marked ≈; another currency is kept apart), what's overdue in red, a bar for each day so
  you see when the money goes out (hover a day to see what's due), and the payments themselves, overdue first, then
  by date. The ✓ marks one paid right there, the same as Money → Bills: a subscription at once, a bill asks what it
  came to; with an account to pay from, the payment goes into the ledger too, and the message has Undo. Click a
  payment to open it in Money (a loan in Loans). Add it from Customize → Add widgets.

### Fixed

- Paying a bill whose amount changes put the payment into the ledger from your default account even when the bill
  was set to "Not in the ledger". It now stays out.
- The message after paying writes the next due date properly ("next due Sat, 19 Dec", not "sat, 19 dec").

## 1.5.1 — 2026-11-17

### New

- **19 more dashboard widgets** — for the tabs added since the dashboard was made. They wait in Customize → Add
  widgets (none turns on by itself); each fills in the moment you add it, and steps aside while its tab is private and
  hidden.
- **Subscriptions** — what your subscriptions cost a month and a year (another currency is kept apart), a bar of what
  kind of thing the money goes to (Streaming, Software, Gym…), and the next ones to renew with their price — the
  overdue one in red, the ones due within a few days in amber, the logo of their Vault login when one is linked. Click
  one to open it in Money → Bills & subscriptions; + adds one.
- **Net worth** — everything in your accounts minus what you owe, how it moved since the month began, a line of the
  last six months, and each account with its balance (a credit card with how much of its limit is used).
- **Savings goals** — how far along each goal is and what to put aside a month to make its date; + puts money aside
  from the dashboard.
- **Budgets** — every monthly budget at once, with the days left in the month.
- **GitHub** — your repositories, the last pushed first (pinned ones on top), each with its newest release, and the
  latest releases across them with their downloads. Every one opens on GitHub in a click; a repository's name opens
  it in the GitHub tab. ↻ checks GitHub now, and a failed Actions run is pointed out.
- **Up next to watch** — the shows you're in the middle of, with their next episode and how many are left, and a ✓ to
  mark it watched (with Undo); episodes airing this week are counted.
- **From your feeds** — the newest posts and episodes not read yet; an episode plays from the widget.
- **Flashcards** — the cards to review today, deck by deck, each with a Study button; today's reviews and the streak.
- **On this day** — a photo taken on today's date in an earlier year, or one of your favourites each day; Another
  shows a different one.
- **Bookmarks** — your starred bookmarks one click away (the ones you open most fill the rest), and what's waiting to
  be read.
- **What to cook** — an idea from the Recipe book, a new one each day: favourites and well-rated ones first, nothing
  you made in the last two weeks.
- **Snippets** — the snippets and prompts you use most, starred first, each with Copy.
- **Bucket list** — how much of it you've done, and what you're on or planned next.
- **Spin & Go** (only while the Gamble tab is on) — each open bankroll's balance in buy-ins, today's and this month's
  results, the goal and the balance line; Pull new games from the widget.
- **Invoices to pay** — the invoices in the File vault's invoice sections not paid yet, the overdue ones first, with
  what they add up to.
- **Timers** — start a 5, 10, 15, 25 or 45 minute or 1 hour timer in a click (or any length), see the running ones
  count down, pause or stop them; the stopwatch shows too.
- **Boards** — your boards in miniature: every note where it sits, in its colour, with the strings between them —
  corkboards on cork. The one you changed last first.
- **Year progress** — how far through the year, the month, the week and the day you are, and the week number.
- **Storage & backup** — when you last backed up (a warning after a week), Back up now, the database's size, the
  backups, and how much room is left on the drive.

### Changed

- **GitHub reads every repository's releases** — not only those of pinned repositories (or, with a token, the
  recently pushed ones): a few repositories at a time, one request each, again when one is pushed to and twice a day
  otherwise. The GitHub tab shows each repository's newest release too, and a new release of any of them is announced.
- Flashcards can open straight into studying one deck (the widget's Study button).

### Fixed

- A widget that reads data of its own (Money, Stocks) stayed empty until the dashboard was opened again after you
  added it.
- The dashboard could read everything twice at once (opening it while it was still refreshing); refreshes now wait
  for each other.

## 1.5.0 — 2026-11-16

### New

- **Invoices and bills in the File vault** — make sections of your own and name them: "Anthropic bills", "Electricity
  bills", "IDs", "Car"… (the + next to "Invoices & bills" or "Sections" in the side panel). Drop files on the page to
  put them in the section that's open, or drag a card onto a section. In a section for invoices, each file keeps its
  invoice: who it's from, its number, the amount, the date, when it's due and when you paid it ("Paid today" in one
  click). The section shows what it adds up to — invoices this year, what's not paid yet, the next one due — and "All
  invoices" lists every one of them. Due and paid invoices are on the Calendar (layer "Invoices"). Right-click a
  section to rename it, give it an icon and a colour, move it up or down, switch it between invoices and other files, or
  delete it (its files stay in the vault). The folders you had became sections.
- **Documents from the vault in Money** — an entry, a bill or a loan can point at a file in the vault: the invoice,
  the receipt, the contract. In an entry: "Link a document from the vault…" (or add a new file there and then). An
  entry with a document shows a 📎 — click it to see the document. On an invoice in the vault, "Record the payment in
  Money" opens a new entry filled in from it and linked to it, and marks the invoice paid; "Link an entry…" picks one
  that's already there (the closest by amount and date first). The invoice lists the entries that point at it.
- **Watching works like Games** — add sections of your own to the board (Section): Not completed, Rewatch, With
  friends… Drag shows and movies into them; they keep their status. Rename or hide the built-in columns, move your
  sections left or right, or delete them (what's in them goes back to its column). In the posters view there's a chip
  for every column and section, and **Not completed**: everything you haven't marked completed.
- **F5 refreshes every tab** — every tab is read again (anything unsaved is saved first; a mail you're writing is left
  as it is, and an open note opens again) and mail, videos, feeds, stocks and GitHub are checked straight away; a
  message says what came in. The ↻ button next to the search box does the same.
- **The starting hands report** (Spin & Go → Bucket list → PDF report) — every starting hand with its suits on the
  13 × 13 grid, from every session: a page for the pots you won with each, one for how often each was dealt, then every
  hand with each of its suits' counts. It's made when you ask for it.

### Changed

- **Mail and Videos check when you ask** — nothing checks them in the background any more, and nothing when Satchel
  starts. Opening Mail checks for new mail (when it's been two minutes), opening Videos checks your channels (when it's
  been half an hour), and F5 checks both. Settings → Sidebar & online can bring the background checks back.
- **The grid of every starting hand left the bucket list** — it slowed the app down; it's the PDF report now. Cards'
  best and worst hands open a short list of the hand's suits instead (pick one for the game it first won a pot in).

### Faster

- **Checklists** — in a checklist note of about 280 items, a key took about a tenth of a second and ticking an item
  close to a minute; now a key takes a few thousandths of a second and ticking an item about a hundredth. A new item
  (Enter) went from about a third of a second to a fiftieth. Code notes were slowed down the same way and are quick
  again too.
- **Long lists** — when items move, only the ones you can see glide (every row below used to).
- **Notes** keeps its page while you're on other tabs: coming back is instant (it took about a second with 150 notes).
- **Videos** reloads its list only when new videos came in (it did after every check).

### Fixed

- "Open" after saving a cheat sheet as a PDF did nothing.
- In the File vault, a change made right after adding files could be undone by the page reading the vault again.

## 1.4.11 — 2026-11-16

### New

- **Videos from other sites play right away** (Videos) — a video from Dailymotion, the Internet Archive and the many
  other sites yt-dlp reads now plays in Satchel's player straight from the site, without downloading it first. Click
  it: "Getting the video from …" shows for a moment, then it plays, with seeking, speed, notes, full screen and the mini
  player as usual, and a label says where it comes from ("From Dailymotion · 1080p"). Downloading is still there, for
  watching offline. A site that sends picture and sound only as separate pieces, or wants you signed in, still can't
  play this way: then Satchel offers the download or the site, as before.
- **Delete videos** (Videos) — any video can be deleted now: with the bin on its card (it shows when you point at the
  card), from its right-click menu (Delete video…), or with Delete under the player. Its notes and its places in
  playlists go with it, and so does its downloaded file. A video from a channel you follow stays deleted: the channel's
  new videos don't bring it back, and neither does checking a playlist again. Undo (on the message that follows) brings
  it all back except the file. You're asked first when Settings asks before deleting, and always when there's a
  downloaded file (a file can't come back).
- **Clearing the Downloads list** — on the Downloads list, the button on each card takes the download away and keeps the
  video: it deletes the downloaded file (asked first), clears a failed download, forgets a missing copy or cancels one
  that's still downloading. The right-click menu has the same, and Delete video… for the whole video.

### Fixed

- Checking a playlist again (Refresh) brought in all its videos again, so the playlist doubled each time; a video you
  already had (from a channel, say) came in twice when a playlist with it was brought in. Videos you have are found
  again now. Learning had the same problem: a course's videos never showed as watched, and saving them could make
  copies.
- Right after Videos reloaded (when new videos came in), a downloaded video could show no download badge and its menu
  missed "Delete the downloaded file" until you came back to the tab.
- "Clear finished and failed" (Downloads → ⋯) could call a video downloaded when its file was gone.
- When another site's downloaded file couldn't be played, the player tried YouTube instead of the video's own site.

## 1.4.10 — 2026-11-15

### New

- **Every starting hand, suits and all** (Spin & Go → Bucket list) — a grid of all 1,326 starting hands to collect. The
  169 hands sit as the usual chart (pairs on the diagonal, suited above it, offsuit below), and each one is a small square
  of its suits: six for a pair, four suited, twelve offsuit. A suit lights up green once it won you a pot (stronger the
  more often), grey when you were dealt it but haven't won with it yet. Each hand shows how many of its suits are done
  ("9/12"); switch to Dealt to see how often each one came, and pick a size (L has room for the counts in every suit).
  Click a hand for its suits listed one by one: how often you were dealt it, how often it won a pot, the big blinds it
  made and the first win (click for that game). New on the list: win with all 1,326, win with every suit of one
  starting hand, and win with all six pocket aces.
- **Heads-up** view — how your games end. How often you reach heads-up and win it, set against what your chips said
  when it began (a stack wins heads-up about as often as its share of the chips), from way behind to way ahead; the
  first knockout and how games go after it; your knockouts; who knocks you out and who you knock out (click one for head
  to head); when and how you go out (three-handed or heads-up, your stack, ahead or behind when the chips went in, shoved
  or called); games by length; records (the fastest win, the longest game and heads-up, the biggest comeback, heads-ups
  won in a row); and your last exits hand by hand.
- **Cards** view — the cards you were dealt against the odds: pocket pairs, aces, kings, queens, premiums, ace-king, at
  least one ace, two broadway cards, suited hands, suited connectors, the best tenth and the weakest quarter, each with
  how it did for you; how strong your hands were on average against a random hand, and whether that's normal luck; how
  the flops you saw hit your cards (sets, flushes, flush draws, pairs, two pair) against the odds; the longest waits for
  a pair, an ace, a premium, ace-king and aces; and your best and worst starting hands (click one for its suits on the
  bucket list).
- **Board** — new tiles: heads-up beyond your chips, knockouts, your cards, every starting hand, heads-up by your chips
  and what you were dealt.
- **Studio** — two new ways to group games: your chips at heads-up, and who made the first knockout.

### Changed

- Hand histories are worked out in more detail: your exact cards in every hand, the flops you saw, heads-up and the
  knockouts. Hands brought in before are worked out again by themselves once, in the background; the new grid and views
  fill in as that goes (a note says so meanwhile).
- The bucket list's grid of 169 starting hands became the grid of every starting hand with its suits; the list's
  categories sit in two columns below it.

### Fixed

- Right after a pull, Spin & Go could say "Not pulled yet" for a moment.

## 1.4.9 — 2026-11-15

### New

- **Spin & Go bankrolls** — Spin & Go now starts from a bankroll instead of sessions: a name, the site, the currency and
  the amount it starts with. Have as many as you like (one per site, a challenge, a fresh start), each with its own
  games, its own folders for Pull and its own screen names, a goal and a bankroll rule (how many buy-ins a level needs).
  The strip at the top picks one or shows them all. Your games so far go into one bankroll per site, with the folders
  and screen names set up in 1.4.8. Bringing in files puts each game in the bankroll with that screen name (it asks when
  none matches). Close a bankroll you're done with, make one private, or delete it with its games (or move them to
  another bankroll first) — with undo.
- **Deposits, withdrawals and bonuses** — record money going into and out of a bankroll: the amount, a fee, how (Skrill,
  a card…) and a withdrawal still on its way. Bonuses count as money in; *Set the balance* corrects it to what the site
  shows. In Money, a deposit or a withdrawal is a transfer between your account and the site's own account (when the
  site has one: Money → Setup → From other tabs), a fee is money out and a bonus money in; they're locked there and
  change from Spin & Go.
- **Bankroll** view — the balance and what made it (the start, in, out, on its way, bonuses, the games), what you've
  taken out beyond what you put in, the balance over time, every deposit and withdrawal, month by month, how many
  buy-ins you have at each level by your rule, and a variance check: your own games replayed for the next 1,000 to show
  the chance of being up or going broke and the likely range. With every bankroll, a table of them.
- **Days** view — every day you played: games, wins, the win rate (and against break-even), net, return, the result
  without the multiplier luck, pools, hours and pace; a calendar, an average day by weekday, and a day opened shows its
  games with the running total. The overview shows the last seven days.
- **Streaks** view — your longest runs of wins and of games without a win, the run you're on now, the best and worst
  stretches, the biggest drop from a high and the longest wait for a new one, winning and losing days in a row, how long
  you wait for a win, a 5× or 10× pool and winning one, the last 200 games as a strip, and every run set against what
  chance alone gives at your win rate.
- **Hand bucket list** — poker things to do once, ticked off from your hands and games: every made hand up to a royal
  flush, flopping a set or better, winning with aces, 7-2 or 3-2, every pocket pair, the suited aces, suited connectors,
  broadway hands and all 169 starting hands, all-ins won as the underdog (at 20% or less, at 5% or less), against two
  players, five in a row, double knockouts, doubling up from under 3 big blinds, coming back from under 2, a win in 10
  hands or fewer, 10×, 25×, 100× and 1,000× pools, wins in a row, big days, 1,000 and 10,000 games. Each shows when it
  first happened, with the game and hand. Add goals of your own and hide what you don't care about; the 169 starting
  hands you've won with as a grid. Hands brought in before are worked out again by themselves.
- **Their style** (Head to head) — much more on how a player plays: a map of where they sit (how many hands they play,
  how many of those they raise) next to you, the average opponent and the regulars; their type; what stands out (two
  dozen habits against the average opponent at your tables, coloured when the gap is too big to be chance); tips on how
  to play them; street by street; how their play changed month by month; and estimated ranges as grids (their shoves,
  their calls of an all-in, their opens and every hand they play), with the hands they showed ringed. A style shows
  after 20 hands.
- **GitHub** — a new tab (under Tools) to keep an eye on your projects. Connect your profile by user name (public
  repositories) or with a token (private ones too, plus Actions, visits and the contribution calendar). Your
  repositories with stars, forks, issues, languages and when they were last pushed; sort, filter and pin them; open one
  for its commits, releases and their downloads, open issues and pull requests, Actions runs and visits, and notes of
  your own; the latest activity. It checks every 15, 30 or 60 minutes (or only when you refresh) and tells you about
  new stars, releases, failed runs and new repositories. The token is kept encrypted and sent only to GitHub.
- **Bookmark groups** — groups with a name, a colour and an icon; drag cards between groups and into order; fold a
  group, move it up or down, open all its links. Or group the cards by site or by tag.
- **Bookmark cards your way** — full cards, compact rows, big icons or pictures, in three sizes; and each card can have
  its own look: a badge, an accent colour, its own picture, no picture or no description, your notes on it. Every card
  has a button that opens the link at once, and a click can open the link instead of the details (View → Click opens).
- **Videos tabs** — tabs like profiles, each with its own channels, groups, playlists and saved videos (work, poker,
  music…) and its own new-videos count. Name them, give them an icon and a colour, order them, make one private. Move a
  channel or a video to another tab; deleting a tab brings what was in it back to the first.
- **Whole playlists** — Videos and Music bring in a YouTube playlist whole and in order, not just its first 100. Videos
  plays a playlist from the first video you haven't watched, shows how far you've got, refreshes it with what's been
  added and downloads it all; Music's *Refresh from YouTube* adds the songs added since. A link to a video in a
  playlist asks whether you want the playlist.
- **Videos from other sites** — save videos from Dailymotion, the Internet Archive, Bilibili and the many other sites
  yt-dlp reads (playlists too). They play in Satchel once downloaded, and open on their site until then. Sites that send
  video in pieces (Dailymotion does) need FFmpeg: Downloads → Set up. Copy-protected (DRM) videos and sites that want
  you signed in can't be read — at the moment that includes Vimeo and Reddit.

### Changed

- The Spin & Go views are grouped in the picker: results, players, cards, yours.
- The command palette has Spin & Go's withdrawal, deposit, Bankroll, Days, Streaks and Bucket list, and GitHub.

### Fixed

- Bringing in a YouTube playlist (Music, Learning) stopped at the first 100 videos, or found none: YouTube changed its
  playlist pages twice. Both layouts are read now, every page of them.
- Spin & Go: some sections that should hide when there's nothing in them always showed (Buy-ins' comparison and shared
  pools, Countries' styles, Games' all-ins, Head to head's biggest pots).

## 1.4.8 — 2026-11-14

### New

- **Pull in new files** — set up the folders where the poker site saves its files (one for tournament summaries, one for
  hand histories; *Bring in files → Folders for Pull*, which can also find PokerStars' own folders on this PC). Then one
  click reads only what's new or changed since the last pull — subfolders too, either kind of file from either folder.
  A hand history the client is still writing is read again next time, and a hand that's still being played waits for the
  next pull. Optionally pull each time Spin & Go opens. Also in the command palette.
- **Board** — your own page of Spin & Go tiles: figures, charts, tables, findings and your Studio charts. *Arrange*,
  then drag a tile to move it, drag its corner to size it (whole columns; double-click the corner to fit the content),
  hide tiles and add others. It keeps the way you leave it; *Back to the starting tiles* resets it.
- **Studio** — make your own charts. Pick what to show (win rate, win rate against break-even, net, return, results
  without the multiplier luck, games, wins, money in and out, pools, places, heads-up, game length, tables, hands), grouped
  by what (hour, three-hour windows, part of the day, weekday, day, week, month, buy-in, pool, place, tables at once, time
  and game number in a session, session length, games that day, after wins and losses, breaks, opponents' country and
  region, opponents, game by game), and how it's drawn: bars, columns, horizontal bars, a line, an area, dots, a donut, a
  grid (two groupings) or a table. Then how it looks: a colour or green and red by result, values on the chart, grid
  lines, rounded bars, biggest first, a running total, smoothing, the break-even line, only the top few, at least so many
  games, the height. Six charts to start from; save yours and pin them to the Board.
- **More hand statistics** — fold to a 3-bet and 4-bets, isolating limps, big-blind defence (call, re-raise, fold), what
  you do after limping, won when you saw the flop, won without a showdown, check-raises and donk bets, street by street
  (aggression and folding to a bet on the flop, turn and river), three-handed against heads-up, by blind level, your
  shoving and calling ranges as grids (by stack depth too), all-ins by how far ahead you were and by who shoved, bad
  beats and suckouts, showdowns by the hand you made, and your chips hand by hand with the all-in luck taken out. Hands
  brought in with 1.4.7 are worked out again by themselves.
- **Head to head** — a new Spin & Go view: the players you meet most (search, or at least 3, 5, 10 or 25 games), and for
  the one you pick everything between the two of you. From the summaries: how often each of you won, your net with them
  (and without the multiplier luck), who finished higher, heads-up at the end, who went out first, when you meet, the
  games together. From the hand histories: the chips that went between you (each pot and side pot shared out as it was
  taken), the pots you both played, showdowns and all-ins between you, heads-up hands, how each of you answers the
  other's raises, all-ins and c-bets, how they play next to how you play (with them and overall), the hands they showed
  and shoved with, and the biggest pots between you. Opponents has a Head to head button; also in the command palette.
- **Shared prize pools** — bigger pools also pay 2nd (PokerStars pays 80% / 20% at 10×). Buy-ins shows the splits your
  files showed and where you finished in them; logging a game by hand uses them when you haven't set a pay table of
  your own; a new pay table row starts from 10× at 80 / 20.

### Changed

- Hand histories are read even while the poker client still has them open.
- Without the multiplier luck, the average pool is shared out by place the way the site's pools are, and break-even
  counts what shared pools pay 2nd and 3rd. A paid 2nd place in a big pool is mostly luck, so a 2nd-place prize typed in
  for a shared pool now counts as multiplier luck too (before, it stayed in the luck-free result). With only
  winner-takes-all pools nothing changes.
- Chart axes with small steps (a few dollars, half a big blind) keep a decimal.

## 1.4.7 — 2026-11-14

### New

- **Spin & Go from the site's files** — bring in PokerStars tournament summaries (the TS… files) and hand histories
  (HH…): pick files or a whole folder with its subfolders, or drop them anywhere on the Spin & Go page. Bring them in
  batches, as often as you like:
  - The same game or hand is never counted twice (by its tournament and hand numbers).
  - A summary saved before a game ended (the others still playing) is updated by a later one with the final places.
  - Hand histories can come before or after their summaries; they join their game either way.
  - A game you logged by hand is replaced by the same game from the file.
  - Games become sessions by the time between them (a new session after 30 minutes without a game; you can change it),
    with the most tables you had open at once.
  - Buy-ins are shown as people say them: $0.92/$0.08 is a $1 game. The fee is kept too ("Fees paid").
  - Spin & Go shows the games in the site's dollars; Gamble's totals, the monthly limit and Money get them in your
    currency with each day's exchange rate.
  - A preview first: new games, games already in, updates, new hands, files that aren't poker files. Nothing is saved
    until you say so.
- **Spin & Go statistics in seven views** — Overview, Buy-ins, Time, Opponents, Countries, Hands and Games, for a period,
  one buy-in or one site:
  - **Buy-ins**: every buy-in side by side, then each in depth — net and return, how often you win against the
    break-even at the site's average prize pool (36.2% at $1, where the pool averages 2.76 buy-ins), the result with the
    multiplier luck taken out, the pools you drew, your places, a 95% range for your true win rate, pace and game
    length, swings, fees paid, month by month and part of the day.
  - **Time**: when you play best. Plain-language findings with how sure they are (hour, part of the day, weekday,
    weekends, time into a session, game number, tables at once, after wins and losses, after big pools, breaks, session
    length), charts by hour and weekday against break-even, a day × hour grid, day by day, and tables of days, weeks
    and months.
  - **Opponents**: everyone you played — games together, their places, your results against them, head to head and
    heads-up at the end, how they play (from hand histories) and the hands they showed. Search by name or country, sort
    by any column, open a player for everything about them. Regulars against newcomers; the hardest and easiest for you.
  - **Countries**: where your opponents are from, your results against each country and region, how often their players
    win, and how they play.
  - **Hands** (from hand histories): VPIP, PFR, open shoves, called shoves, 3-bets, steals, c-bets, showdowns and big
    blinds per 100 hands; by position and by stack depth; all 169 starting hands as a grid; every all-in with its equity
    and your all-in luck; the win rate your chips say without that luck; the biggest pots; how your opponents play.
  - **Games**: every game, searchable by player, country or tournament number, filtered by place and pool; open one for
    its players with their countries, places and prizes, and its all-ins.
- Tables sort by any column (click its header) and open what a row stands for.
- The command palette has "Bring in Spin & Go files".

### Changed

- Spin & Go's page is now its Overview: the games' own currency, the strongest findings about when you play best, and
  how many games and hands came from files. The running-total chart shows the times when it's all one day.
- The CSV of games has the site, the currency, each game's length and the opponents.
- Goals and pay tables: when games from files start a new session, and your screen names.
- Deleting a Spin & Go session also removes its games' hands (Undo brings them back).

## 1.4.6 — 2026-11-13

### New

- **Stocks** — a new tab (under Keep, after Money) for following and keeping track of shares and funds, built for
  starting out:
  - **Watchlist**: what you follow, with the price, today's move, a month's line and where it sits between the year's low
    and high. Find a company or a fund by name or ticker; with an empty box it shows a few broad index funds (the usual
    first step). A price alert tells you once; a date to watch (results day) goes on the calendar.
  - **Practice money**: a portfolio with play money and real prices — buy, sell and see how your choices do with nothing
    at stake.
  - **Your broker account**: every buy, sale, dividend, fee and money in or out, with the reason you wrote for it.
    Holdings show what each costs and is worth, what it made and its share of the portfolio; the overview shows the value
    against the money you put in, the mix, what moves today and the news. Average-cost results, splits, fees, and
    other currencies turned into yours.
  - **News**: headlines for each stock you follow or own (Yahoo Finance, Google News for funds) and market feeds you pick
    (MarketWatch and CNBC to start), about once an hour.
  - **Plan and rules**: your own rules (a starting set), ticked before every real buy; a warning when one stock is more
    than 10% of a portfolio; checks from Money before investing (an emergency fund, expensive debt, a card balance); a
    "Stock market basics" cheat sheet and three good places to learn.
  - Prices come from Yahoo Finance's public pages, a little delayed — only the tickers are sent. With online features
    off the last prices stay.
- **Stocks in Money** — a broker portfolio gets its own Investments account in Money (made for you). What a sale made or
  lost, dividends, interest and fees land there by themselves; money put in or taken out is a transfer from or to the
  account you pick. Buying shares isn't spending (the money is still yours, as shares), so the account holds the cash
  plus what the shares cost — and net worth adds what they're worth today.
- **Gamble's results in Money** — every settled bet and poker or slots session is one entry in Money: its result, a win as
  money in and a loss as money out (nothing while a bet is open or a session runs). The amount and the date are locked in
  Money — change them in Gamble and Money follows. In Money you pick the account: once for each site (a poker room or a
  bookmaker that holds your money can have an account of its own) in Money → Setup → *From other tabs*, or by opening
  any result. Results you logged before are brought in too.
- A Stocks dashboard widget, two calendar layers (stock dates, and trades under *What you did*), and search finds your
  stocks and the reasons you wrote for trades.

### Fixed

- **Gmail "Quota exceeded … Units per minute per user"** — new Google Cloud projects allow far fewer requests a minute,
  and the first sync asked too fast. Satchel now paces Gmail's requests for each account, waits as long as Google asks
  when it says to slow down, and if it still refuses, says so plainly and catches up a minute later.

### Changed

- New tab: Stocks under Keep (hide it in Settings → Sidebar & online if you don't need it).
- Money: entries from Gamble and Stocks carry their tab's mark; they open their own small window (account, category,
  tags) and can't be copied or deleted in Money.

## 1.4.5 — 2026-11-13

### New

- **Everything with a date is on the Calendar** — bills and subscriptions (and what you paid), loan instalments, saving
  goals, project due dates and milestones, countdowns, the bucket list, files and cards that expire, new episodes of the
  shows you watch, courses, doctor visits and skill milestones, next to your events, tasks and birthdays. Under *From
  your tabs* each one has its own switch (right-click one to show only it; All · None at the top), and *What you did*
  adds your journal, study and practice, workouts, what you cooked and what you played when you want to look back.
  Today and the dashboard's Up next show the same dates. Click one to open it where it lives.
- **Health** — your weight (with a goal line), sleep, workouts, blood pressure, resting pulse and steps; medicine with a
  reminder at each time and *Taken* right on the reminder, a count of what's left and a nudge to refill; doctor visits,
  tests and vaccinations with a reminder before, notes to bring and the results after (a results file goes into the File
  vault). Charts on its overview and in Insights, kilograms or pounds. Everything encrypted, like the rest.
- **Skills** — a tree of what you're getting good at (Music › Guitar › Fingerstyle). Each skill levels up with the hours:
  practice you log or time, the courses linked to it in Learning, and what you had before; a parent grows with its
  sub-skills. Milestones (on the calendar), the next step, a weekly practice goal, and a dashboard widget.
- **New reminders** — loan instalments a few days before (choose how many in the loan), a saving goal a week before its
  date, files and cards that expire (a month, a week and the day before — Settings → General), a new episode on the day it
  airs, and in Learning an evening nudge when today's study goal or your streak is still open.
- **Study goal** in Learning — minutes a day or hours a week, with the streak counting the days (or weeks) you reach it.
- **Spin & Go goals and pay tables** — games a day or a week, a stop-loss for a session and a break reminder every few
  games; each site's fee (for the real break-even win rate) and how it shares big prize pools, so a 2nd or 3rd place
  fills its prize in.
- **Find and replace in Sheets** — Ctrl+F finds in the sheet or the whole workbook (values and formulas, match case,
  whole cell), Ctrl+H replaces one by one or all at once (one Undo takes it all back).
- **Three more dashboard widgets** — Expiring (files, cards and tokens), Health (weight, sleep, exercise, today's
  medicine with Taken) and Skills.

### Improved

- **Checklists fold** — the arrow next to an item with sub-items hides them (Fold all · Unfold all at the top), in the
  note and on a board's checklist card; and dragging an item takes its sub-items along.
- **Board: line up and space evenly** — select a few notes and line up their edges or middles, or space them evenly side
  by side or one under another (one Undo puts them back).
- **Drag tabs in the sidebar** — onto another tab to put it next to it, or onto a group's name; right-click a group's
  name for its icon and colour.
- **File vault** — click the name of the selected card (or press F2) to rename it right there.
- **Recipe amounts in words** — "1 cucumber" doubled is "2 cucumbers", "an onion" doubled is "2 onions", "half a lemon"
  doubled is "1 lemon"; "a pinch of salt" stays a pinch.
- **Games** — the built-in columns can be renamed (Finished instead of Completed) or hidden (their games stay in the
  library) from the ⋯ on a column.
- **Watching** — the episode lists of the shows you watch are refreshed once a day, so new episodes show up by themselves
  (and on the calendar); a show's menu turns its alerts off.
- Courses in Learning can count towards a skill (pick it in the course, or *Link a course* in Skills).
- Search finds medicine, doctor visits and skills; new palette commands (log your weight, a night's sleep, a workout, new
  medicine, new doctor visit, new skill). Insights has weight, sleep, exercise and practice charts, and the auto-diary
  mentions workouts, weigh-ins, visits and practice.

### Changed

- New tabs: Health and Skills under Track (hide them in Settings → Sidebar & online if you don't need them).

## 1.4.4 — 2026-11-12

### New

- **Mail** — your Gmail accounts in Satchel, several at once: one inbox across all of them or one account at a time,
  conversations with the older messages folded, labels, stars, archive, delete and spam, search, reply, reply all,
  forward and new mail with attachments and address suggestions. Mail → task, mail → note, and an attachment → File
  vault in one click; unread counts on the tab, a dashboard widget and a notification for new mail. Pictures from the
  internet wait until you ask, and scripts in mail never run. You sign in on Google's own page in your browser; Satchel
  keeps an encrypted sign-in token and an encrypted copy of recent mail, never your password. *Connect Gmail* walks you
  through making the free Google "app" this needs (about ten minutes, once).
- **Snippets & prompts** — code snippets, shell commands, AI prompts and text you reuse, with syntax colours, tags,
  folders and favourites. `{{blanks}}` you fill in before copying (with defaults and choices), and *Copy and open* for
  Claude, ChatGPT, Gemini, Perplexity or Copilot. Examples to start from.
- **Recipe book** — ingredients that scale with the servings (as written, metric or US), timer buttons on the steps, a
  photo, a rating, an *I cooked it* history, a cook mode with one big step at a time, recipes read from a web page, the
  ingredients as a Shopping list in Tasks, and a PDF.
- **Cheat sheets** — keys as keycaps, commands to copy with a click, in columns; Satchel's own shortcuts as the first
  sheet and ten ready-made ones (Git, PowerShell, Docker, Windows, VS Code, Excel formulas, Markdown, regex, SQL,
  poker). Write your own, search one sheet or all of them, and print one on a single page.
- **Bucket list & countdowns** — things to do once in your life (type them, or pick from ideas), with where each stands,
  a date or year, a place, notes and a photo; ticking one off keeps how it was. Countdowns sit on top, on Today for the
  next two months, and in the dashboard widget.
- **Learning** — courses with lessons done, a study timer and time logged by hand, hours per week and month, a streak,
  and links to a Flashcards deck, a Library document, a YouTube playlist or any page; certificates with their file kept
  in the File vault.
- **Download videos** — keep a YouTube video as a plain MP4 (or its sound as M4A) in a downloads folder you choose, not
  encrypted: 1080p down to 360p or sound only. A downloaded video plays from the file — offline too — and seeks
  instantly. When files are moved, Satchel finds them again inside the folder; ones it can't find are marked *Missing*
  and play from YouTube until *Look in a folder…* or *Find the file…* links them up again. The tools (about 25 MB) are
  fetched once, when you say so.
- **Groups of your own in the sidebar** — right-click a tab → *Move to group* (or a new group); right-click a group's
  name to rename it, move it or remove it. **Ctrl + the key under Esc** (left of 1, whatever it
  types on your keyboard) collapses and expands the sidebar.

### Improved

- Search (`Ctrl+K`) finds mail, snippets, recipes, cheat sheets, bucket-list items and courses, and the palette has new
  commands (write an email, new prompt, recipe from a web page, Satchel's cheat sheet, video downloads…).
- Two new dashboard widgets: Mail (unread across the accounts) and Learning (this week's study and your courses).
- A page that fails to load now writes the error to the log instead of staying empty without a word.

### Changed

- Countdowns moved to the Bucket list (they still show in Clock); the dashboard's Countdowns widget opens the Bucket list.
- New tabs in the sidebar: Mail under Organize, Recipe book under Keep, Learning and Bucket list under Track, Snippets
  and Cheat sheets under Tools — hide the ones you don't need in Settings → Sidebar & online.

## 1.4.3 — 2026-11-12

### New

- **Spin & Go sessions** — Gamble has a Spin & Go section for sessions of many short games, often on several tables at
  once. Start a session and log each game as it ends: the buy-in stays picked, pick the prize pool it drew (2× is ready
  again after every game), then click where you finished — or press 1, 2 or 3. The prize follows (the winner takes the
  pool); type it in for big pools that are shared with 2nd and 3rd. Spin & Go Max (3–8 players) works too.
- **What your games say** — how often you win against what you'd need to break even at the pools you drew, your average
  prize pool, the result with the multiplier luck taken out (and without the pools of 10× and more), games an hour, tables
  at once and streaks, with a running total game by game. Breakdowns by prize pool, where you finished, buy-in, tables at
  once and site.
- **Past sessions, game by game** — log a session you played earlier, open any session to see all its games, fix a prize or
  remove a game, and export every game as CSV. Each game has room for its tournament number, ready for reading hand
  histories in a later version.
- **Board: select several notes** — drag a box on the empty canvas, Ctrl+click notes, or press Ctrl+A. Drag any selected
  note to move them all together, nudge them with the arrow keys, colour or delete them at once (one Undo brings them all
  back).
- **Board: move around with the middle mouse button** — press the wheel and drag, anywhere on the board, over notes too.
- **Board → checklist** — turn a board, or the notes selected on it, into a checklist or a list in Notes. The strings
  between notes become levels: in a mind map the hub comes first and the notes connected to it go under it. A preview
  shows the result before it's made; the board stays as it is.
- **Checklists with sub-items** — Tab makes an item a sub-item (Shift+Tab takes it back out, with everything under it).
  Ticking an item ticks everything under it, and when all the sub-items are ticked, so is the item above. In checklist
  notes, text notes and notes on the board; parents show how many of their sub-items are done.

### Improved

- **Easier checklists** — a "New checklist" button in Notes; typing `[] ` or `[x] ` at the start of a line makes a
  checklist line in any text or board note; Add → Checklist on the board; pasting a list into a checklist keeps its
  indents and understands `- [ ]`, `[x]`, ☐, ☑, bullets and numbers; Tab in the "add an item" box puts the next item
  under the last one.
- **File vault cards show more** — give a file a name of your own (only inside Satchel): the card shows it above the real
  file name, with the size, when it was added and opened, the start of its note, its folder, tags, expiry and versions.
  Saved and opened copies keep the real file name.

### Changed

- Vault names that were only the file name without its extension (how 1.4.2 named every file) are cleared once, so the
  cards show the real file name until you give a name of your own.
- The Gamble side panel has four quick buttons: Spins, Poker, Bet and Slots.

## 1.4.2 — 2026-11-12

### New

- **File vault** — keep small files locked away inside Satchel: a VPN profile, a scan of your ID, a contract, a licence
  key (up to 50 MB each). Drop them anywhere on the page or paste them. They're encrypted with your master password, so
  nobody can open them from the drive. Each file has a note, tags, a folder, a favourite star and an optional expiry date.
- **Taking files out** — preview them inside Satchel (pictures, text and settings, Word and Excel files, PDFs, audio and
  video, what's in a ZIP), save a copy where you choose, drag one out to a folder, or open a temporary copy in its own
  app; temporary copies are wiped when Satchel locks or closes, and if you change one, Satchel offers to keep the
  changes as a new version.
- **Versions and Recently deleted** — replacing a file keeps the earlier versions; deleted files wait 30 days.
- **CV builder** — write your CV once: details and photo, a profile, jobs, schools, skills with levels, languages,
  projects and more. Four looks, ten colours, a live preview of the page, and Save as PDF. Copy a CV to tailor it for a
  job, and pull projects in from your portfolio.
- **Portfolio** — show your work with pictures, the story behind each piece, skills and links. Start a piece from a
  project, keep drafts, feature the best ones, and export everything as a small website (ready for GitHub Pages) or a PDF.
- **Gamble: poker, sports bets and slots** — each with its own page: poker sessions (cash games and tournaments, live
  with a clock and rebuys, or logged afterwards), sports bets (singles and accumulators, free bets, cash-outs, half
  results; your own odds and the closing odds show how good your bets were), and slots sessions (how much of what you
  spun came back). An overview puts them together with a running-total chart.
- **Limits and breaks** — a monthly loss limit, a reminder while a session runs, and a break that closes Gamble for a day
  to three months.
- **Games: numbers from Steam** — a game's reviews, how many play right now, its price and discount, Metacritic score,
  release date and how rare its achievements are. "Find it on Steam" links a game you added by hand, and a link opens its
  price history and player charts on SteamDB.

### Improved

- **Watching finds more** — search now also looks in IMDb's list of titles (nearly every film and series, like *It's All
  Gone Pete Tong*), and fills in the story, genres and running time from Wikipedia and Wikidata. A show found on IMDb
  still gets its episodes from TVmaze.
- Search (Ctrl+K) finds files in the vault, CVs, portfolio pieces, bets and sessions; the palette has "Add files to the
  vault", "New CV", "Add a bet" and more.

### Changed

- **Gamble is off by default.** It leaves the sidebar after this update; turn it on in Settings → Sidebar & online.
  While it's off, search leaves your bets and sessions out too.

## 1.4.1 — 2026-11-11

### New

- **Money is now a full ledger** — write down what you spend and earn, and see where it goes. Money has sections in
  its side panel: Overview, Entries, Bills & subscriptions, Budgets, Accounts, Goals, Loans, Reports and Setup.
- **Quick entry** — the amount first, a category chip, then where or who: a shop you've used before fills in its usual
  category, account and amount, and the amounts you paid there before are one click. "Save and add another" keeps the
  day, the account and the category. Keys on the Money page: N money out, I money in, B a basket, W move money.
- **A basket** — several things at once, like a shopping trip. Pick a group and click what you usually buy there (the
  last price fills in), or type lines like `2x beer 5.40 #drinks`. A receipt total adds what you didn't itemise as one
  "Other items" line.
- **It learns** — every item remembers its group and its price, every payee its usual category and account, and
  keyword rules (lidl → Groceries) file entries you leave uncategorised.
- **Overview** — any month: spent, earned, net and net worth, the last six months as a chart (click a month to look at
  it), where it went, budgets, what's coming up and every balance. Your month can start on payday (Setup).
- **Budgets** — a monthly cap per category or for all spending. Money coming back into a category (a refund, a win)
  counts. Optionally carry over what isn't used. A dot per month shows which months kept to it.
- **Accounts** — cash, current accounts, cards, savings: balances, net worth, moving money between them (not counted as
  spending), and "Check" to compare with what an account really holds and correct the books in one step.
- **Goals** — what you're saving for, how far along, and what to put aside each month to make the date.
- **Loans** — money borrowed or lent: each payment split into interest and principal, the full schedule, and the payout
  recorded so taking a loan doesn't look like a loss.
- **Reports** — any range compared with the one before it: in and out over time, categories both ways, where you spent
  most and what you bought most.
- **Import and export CSV** — the Finance Tracker's export imports as it is (categories and accounts are created).
- **Bills and subscriptions** can be paid from an account: paying one then writes it into the ledger. Paying a bill
  asks what it really came to.
- A **Money widget** for the dashboard (Customize → add it): this month's spending, a budget and what's due.
- Search finds ledger entries, accounts, goals and loans; the palette has "Add an expense", "Move money" and more.

### Fixed

- **Videos:** channels can be dropped on an empty group's "Drag channels here" line (it did nothing before), the group
  a dragged channel will land in lights up, and an empty "Other channels" says "Drop here for no group".

## 1.4.0 — 2026-11-11

### New

- **Mini player** — a video keeps playing in a small window that stays on top, even over other apps. Press I in the
  player, or just leave the Videos tab while a video plays. Play / pause, ten seconds back or forward, speed, a note at
  the current moment, and back to the Videos page at the same moment (double-click its title).
- **Channel groups** — sort your YouTube channels into folders (Study, Music…) with an icon and colour. Drag channels
  onto a group, fold it, click it to see all its videos, or make it private.
- **Video grid** — search, sort (newest, oldest, title, channel), group by channel, channel group or date, and pick the
  thumbnail size. "Continue watching" lists videos you started.
- **In the player** — theater mode (T), real full screen (F, Esc to leave), speed from 0.5× to 2×, autoplay of the next
  video, the video's description and its chapters (click one to jump), and keys: Space or K, J / L, ← / →, N for a note,
  M to mute.
- **Private tabs** — make a whole tab private: right-click it in the sidebar, or Settings → Privacy → Private tabs.
  While private items are hidden it leaves the sidebar, and everything in it is left out of search, the dashboard,
  Today and Insights.
- **Games** — categories of your own as extra board columns (On hold, Co-op, Replay…), and favourites with a heart,
  a Favourites filter and favourites in the library.

### Improved

- **The video player is never cut off** — it is as big as the window allows at 16:9, on a small laptop or an ultra-wide
  monitor.
- **Any screen size** — narrow windows get a compact sidebar and top bar, page headers wrap instead of squeezing
  titles, dialogs taller than the window are scaled to fit, and wide screens use their width better (card grids and
  board columns fill it, lists and Today keep a readable width).
- A window saved on another PC or monitor opens on the screen it's on, at a size that fits.
- Watching a video counts as using Satchel, so auto-lock waits while it plays.
- The wishlist column has a cart; the heart now means favourite.

### Fixed

- A maximized window hung 8 px over the screen edges, so the caption buttons and the edges were slightly cut off.
- A video marked private could come back as "new" from its channel while private items were hidden.
- Opening a video's notes board while that board was private made a second, empty board.

## 1.3.1 — 2026-11-10

### Changed

- **Settings** — each section is now its own sub-tab. Pick Appearance, General, Key bindings, Updates and the rest in
  the list on the left to see just that section, instead of scrolling through one long page.

## 1.3.0 — 2026-11-10

### New

- **Sheets** — a spreadsheet tab: formulas with 100 functions, fill, sort, several sheets per workbook and frozen
  rows. Opens and saves Excel files (.xlsx, .xls) and CSV.
- **Import into the Library** — drop files anywhere on the Library. Markdown and text files, Word documents (.docx,
  .doc) and RTF become Markdown with their pictures; Excel and CSV files become tables.
- **Library folders** — folders and subfolders in the left pane. Drag documents and folders onto a folder, or use
  ⋯ → Move to folder. A private folder hides everything in it.
- **Updates** — Settings → Updates checks for a new version, installs it (after checking the download and backing up
  your data) and shows what changed in each version.
- **Key bindings** — Settings → Key bindings: your own keys for every tab and for showing or hiding private items.
- **Dashboard profiles** — different dashboard setups, each with its own icon as a shortcut at the top. Widgets can
  be resized.
- **Board** — notes with rich text and lists, notes from the Notes tab turned into board notes, and videos, games,
  photos and more from other tabs. Single notes or a whole board can be private.
- **Gamble** — a place for what's coming.

### Improved

- Big documents open much faster in the Library, and coming back to the Library tab is instant.
- The sidebar's sections fold away.
- Customizing the dashboard is smoother.
- "Show private items" moved to Settings → Privacy, and Settings lists every keyboard shortcut.

### Fixed

- The last edits of a document are kept when you switch to another document right away.

## 1.2.0 — 2026-11-09

### New

- Today, Clock, Money, Bookmarks, Photos, Watching, Collections, Music, Feeds, Flashcards and Insights tabs.
- Repeating tasks, live cards and video study on boards, a page view in the Library, a Steam import for Games.
- Every item can be marked private; private items hide until you show them.
- Choose which tabs appear in the sidebar, and in what order.

## 1.1.0 — 2026-11-09

- Projects, Library (Markdown), Reading, Games, Sketch and Videos (YouTube channels and a player with timestamped
  notes).
- The board got rich text, images, link cards, connections and a corkboard with swinging strings.

## 1.0.0 — 2026-11-09

- First version: notes, tasks, calendar, the encrypted password vault, contacts and the board — all in one folder you
  can carry on a flash drive.
