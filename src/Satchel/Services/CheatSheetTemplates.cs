using Satchel.Core;

namespace Satchel.Services;

/// <summary>A ready-made cheat sheet to start from (it becomes your own copy to change).</summary>
public sealed record CheatTemplate(string Key, string Title, string Description, string Icon, string Color, int Columns, string Content);

/// <summary>
/// The ready-made sheets. The format: "# Section", then "left | right" rows; a left side in `backticks` is shown as code;
/// a line starting with "&gt;" is a note.
/// </summary>
public static class CheatSheetTemplates
{
    public static IReadOnlyList<CheatTemplate> All { get; } =
    [
        new("git", "Git", "Everyday commands, branches, remotes and undoing things", Glyphs.Code, "orange", 3, """
# Start
git init | Make the current folder a repository
git clone <url> | Copy a repository with its history
git config --global user.name "Name" | Your name on commits
git config --global user.email "you@example.com" | Your email on commits

# Every day
git status | What changed and what's staged
git add <file> | Stage a file (git add . stages everything)
git commit -m "message" | Save the staged changes
git commit --amend | Change the last commit (message or content)
git diff | Changes not staged yet
git diff --staged | What the next commit will contain
git log --oneline --graph --all | History as a compact graph
git show <commit> | One commit's changes

# Branches
git branch | List branches
git switch -c <name> | Make a branch and move to it
git switch <name> | Move to a branch
git merge <branch> | Bring a branch into the current one
git rebase <branch> | Replay your commits on top of another branch
git branch -d <name> | Delete a merged branch

# Remotes
git remote -v | Where the remotes point
git fetch | Get new commits without touching your files
git pull | Fetch and merge
git push | Send your commits
git push -u origin <branch> | Push a new branch and track it

# Undo
git restore <file> | Throw away unstaged changes to a file
git restore --staged <file> | Unstage, keep the change
git reset --soft HEAD~1 | Undo the last commit, keep its changes staged
git reset --hard HEAD | Discard every local change (careful)
git revert <commit> | A new commit that undoes an old one
git stash | Put changes aside
git stash pop | Bring them back
git reflog | Everywhere HEAD has been — to find "lost" commits

# Tags
git tag v1.0 | Tag the current commit
git push --tags | Send tags to the remote
"""),
        new("powershell", "PowerShell", "Files, the pipeline, processes and the network", Glyphs.Terminal, "sky", 3, """
# Finding your way
Get-Help <command> -Examples | Examples for a command
Get-Command *service* | Commands with "service" in the name
`$obj | Get-Member` | What an object has
Get-Location | Where you are (Set-Location / cd to move)

# Files
Get-ChildItem -Recurse -Filter *.log | Files, in subfolders too (ls, dir)
Copy-Item a b -Recurse | Copy files or folders
Move-Item a b | Move or rename
Remove-Item path -Recurse -Force | Delete (careful)
New-Item -ItemType Directory name | Make a folder
Get-Content file -Tail 20 -Wait | Follow the end of a log
Add-Content file "text" | Add a line to a file
Test-Path path | Is it there?

# The pipeline
`Where-Object { $_.Length -gt 1MB }` | Keep what matches
Select-Object Name, Length -First 10 | Pick properties, or the first few
Sort-Object Length -Descending | Sort
Group-Object Extension | Group and count
`ForEach-Object { $_.Name }` | Do something with each
Measure-Object -Sum Length | Count, sum, average
Export-Csv out.csv -NoTypeInformation | Save as CSV
ConvertTo-Json -Depth 5 | Objects to JSON (ConvertFrom-Json back)

# System
`Get-Process | Sort-Object CPU -Descending | Select-Object -First 10` | The busiest processes
Stop-Process -Name notepad | End a process
`Get-Service | Where-Object Status -eq Running` | Running services
Restart-Service <name> | Restart a service (as administrator)
Get-NetIPAddress | IP addresses
Test-NetConnection host -Port 443 | Can I reach that port?

# Settings
`$env:PATH` | An environment variable
`$PSVersionTable` | PowerShell's version
Set-ExecutionPolicy -Scope CurrentUser RemoteSigned | Allow your own scripts to run
"""),
        new("docker", "Docker", "Images, containers, Compose and cleaning up", Glyphs.Box, "blue", 3, """
# Images
docker pull <image> | Download an image
docker images | Images on this machine
docker build -t name . | Build from the Dockerfile here
docker rmi <image> | Remove an image

# Containers
docker run -d -p 8080:80 --name web <image> | Start in the background, port 8080 → 80
docker run -it --rm <image> sh | A throwaway shell in an image
docker ps -a | Containers (running and stopped)
docker stop <name> | Stop (docker start to start again)
docker restart <name> | Restart
docker rm <name> | Remove a stopped container
docker logs -f <name> | Follow a container's output
docker exec -it <name> sh | A shell in a running container
docker cp <name>:/path ./here | Copy a file out
docker inspect <name> | Every detail, as JSON
docker stats | Live CPU and memory per container

# Compose
docker compose up -d | Start the stack in the background
docker compose down | Stop and remove it
docker compose logs -f <service> | Follow one service
docker compose pull | Get newer images
docker compose ps | The stack's containers

# Cleaning up
docker system df | Disk used by Docker
docker system prune | Stopped containers, unused networks, dangling images
docker volume prune | Unused volumes (careful: data)
"""),
        new("windows", "Windows", "Keys for windows, desktops, text and Explorer", Glyphs.Keyboard, "teal", 3, """
# Everyday
Win | Start
Win+E | File Explorer
Win+D | Show the desktop
Win+L | Lock
Win+V | Clipboard history
Win+Shift+S | Snip part of the screen
Win+. | Emoji and symbols
Win+I | Settings
Alt+Tab | Switch windows
Ctrl+Shift+Esc | Task Manager

# Windows
Win+↑ / Win+↓ | Maximize / restore or minimize
Win+← / Win+→ | Snap left / right
Win+Z | Snap layouts
Win+Shift+← | Move the window to the other screen
Win+M | Minimize everything
Win+1 … 9 | Open the taskbar app in that place

# Desktops
Win+Tab | Task view
Win+Ctrl+D | A new virtual desktop
Win+Ctrl+← / Win+Ctrl+→ | Switch desktops
Win+Ctrl+F4 | Close this desktop

# Text, everywhere
Ctrl+Z / Ctrl+Y | Undo / redo
Ctrl+Backspace | Delete the word before
Ctrl+← / Ctrl+→ | Jump a word
Shift+Home / Shift+End | Select to the start / end of the line
Ctrl+Shift+V | Paste as plain text (in many apps)

# Explorer
F2 | Rename
Alt+Enter | Properties
Ctrl+Shift+N | New folder
Alt+↑ | Up one folder
Alt+D | The address bar
"""),
        new("vscode", "VS Code", "Editing, moving around, searching and debugging", Glyphs.Code, "cyan", 3, """
# Everywhere
Ctrl+Shift+P | Command palette
Ctrl+P | Go to a file
Ctrl+, | Settings
Ctrl+` | Terminal
Ctrl+B | Show or hide the side bar
Ctrl+K Ctrl+S | Keyboard shortcuts

# Editing
Alt+↑ / Alt+↓ | Move the line up / down
Shift+Alt+↑ / Shift+Alt+↓ | Copy the line up / down
Ctrl+Shift+K | Delete the line
Ctrl+D | Select the next match too (several cursors)
Alt+Click | Add a cursor
Ctrl+Alt+↑ / Ctrl+Alt+↓ | A cursor above / below
Ctrl+/ | Comment the line
Shift+Alt+F | Format the document
Ctrl+Space | Suggestions
Ctrl+. | Quick fix
F2 | Rename everywhere

# Moving around
F12 | Go to the definition
Alt+F12 | Peek at it
Shift+F12 | Find references
Ctrl+G | Go to a line
Ctrl+Shift+O | Go to a symbol in the file
Alt+← / Alt+→ | Back / forward
Ctrl+Tab | Switch between open files

# Search
Ctrl+F / Ctrl+H | Find / replace in the file
Ctrl+Shift+F | Find in every file

# Debugging
F5 | Start / continue
F9 | Breakpoint
F10 / F11 | Step over / into
Shift+F5 | Stop
"""),
        new("excel", "Excel formulas", "Lookups, sums with conditions, text, dates and keys", Glyphs.Sheet, "green", 2, """
# Lookups
=XLOOKUP(what, look_in, return, "not found") | Find a value, return the matching one
=VLOOKUP(what, table, col, FALSE) | The older way (FALSE = exact match)
=INDEX(range, MATCH(what, column, 0)) | A lookup in any direction
=FILTER(range, condition) | The rows that match (spills)
=UNIQUE(range) | Distinct values
=SORT(range, col, -1) | Sorted (−1 = largest first)

# Counting and sums
=SUMIFS(sum_range, crit_range, crit) | Sum with conditions
=COUNTIFS(range, ">10") | Count with conditions
=AVERAGEIFS(avg_range, crit_range, crit) | Average with conditions
=SUMPRODUCT((A2:A9="x")*B2:B9) | Sum with any condition
=SUBTOTAL(109, range) | Sum of the visible (filtered) rows

# Text
=TEXTJOIN(", ", TRUE, range) | Join with a separator, skipping blanks
=LEFT(text, n) | The first n characters (RIGHT, MID for the others)
=TRIM(text) | Without extra spaces
=TEXT(A1, "dd.mm.yyyy") | A number or date as formatted text
=TEXTSPLIT(text, ",") | Split into cells
=SUBSTITUTE(text, old, new) | Replace text

# Dates
=TODAY() | Today (NOW() with the time)
=EOMONTH(date, 0) | The last day of the month
=NETWORKDAYS(start, end) | Working days between
=DATEDIF(start, end, "y") | Whole years between
=EDATE(date, 3) | Three months later

# Logic and errors
=IF(test, yes, no) | One choice
=IFS(test1, a, test2, b, TRUE, other) | Several choices
=IFERROR(formula, "") | A fallback for errors
=LET(x, A1*2, x+1) | Give a step a name

# Keys
F4 | $A$1 → A$1 → $A1 → A1 while editing a formula
Ctrl+Shift+L | Filter on / off
Ctrl+T | Make a table
Alt+= | AutoSum
Ctrl+; | Today's date
"""),
        new("markdown", "Markdown", "Text, lists, links, code and tables", Glyphs.Document, "slate", 2, """
# Text
`**bold**` | Bold
`*italic*` | Italic
`~~struck~~` | Struck through
`code` | Code inside a sentence

# Structure
`# Title` | Heading 1 (## for 2, ### for 3)
`- item` | Bullet list (indent two spaces to nest)
`1. item` | Numbered list
`- [ ] task` | Checklist item (- [x] when done)
`> quote` | Quote
`---` | A line across

# Links and pictures
`[text](https://example.com)` | Link
`![alt](picture.png)` | Picture
`<https://example.com>` | A bare link

# Code and tables
`~~~lang` | A code block (three backticks work too) — close it the same way
`| A | B |` | A table row, with |---|---| under the header row
"""),
        new("regex", "Regex", "Characters, counts, anchors, groups and handy patterns", Glyphs.Search, "rose", 2, """
# Characters
`.` | Any character except a new line
`\d  \w  \s` | A digit, a word character, white space
`\D  \W  \S` | Not a digit / word character / space
`[abc]` | One of a, b, c
`[^abc]` | Anything but a, b, c
`[a-z0-9]` | A range
`\.  \(  \\` | A real dot, bracket, backslash

# How many
`*` | 0 or more
`+` | 1 or more
`?` | 0 or 1 — after * + ? it means "as few as possible"
`{3}  {2,5}  {2,}` | Exactly 3 / 2 to 5 / 2 or more

# Where
`^  $` | Start / end of the line
`\b` | The edge of a word

# Groups
`(abc)` | A group, captured as $1 or \1
`(?:abc)` | A group that isn't captured
`(?<name>abc)` | A named group
`a|b` | a or b
`(?=x)  (?!x)` | Followed by x / not followed by x
`(?<=x)  (?<!x)` | After x / not after x

# Handy patterns
`^\s*$` | An empty line
`\b[\w.+-]+@[\w-]+\.[\w.]+\b` | An email address (simple)
`\d{4}-\d{2}-\d{2}` | A date like 2026-11-12
`(?i)word` | Ignore case (.NET, Python, PCRE)
"""),
        new("sql", "SQL", "Reading, joining, changing and handy expressions", Glyphs.Database, "amber", 2, """
# Reading
SELECT a, b FROM t WHERE x = 1 ORDER BY a DESC | Rows, filtered and sorted
SELECT DISTINCT country FROM customers | Unique values
SELECT * FROM t LIMIT 10 | The first 10 rows (TOP 10 in SQL Server)
SELECT country, COUNT(*) FROM customers GROUP BY country HAVING COUNT(*) > 5 | Groups with more than 5

# Joining
SELECT * FROM a JOIN b ON b.a_id = a.id | Only rows that match
SELECT * FROM a LEFT JOIN b ON b.a_id = a.id | Every row of a; b where it matches
SELECT * FROM a WHERE NOT EXISTS (SELECT 1 FROM b WHERE b.a_id = a.id) | Rows of a with nothing in b

# Changing
INSERT INTO t (a, b) VALUES (1, 'x') | Add a row
UPDATE t SET a = 2 WHERE id = 7 | Change rows — always with WHERE
DELETE FROM t WHERE id = 7 | Remove rows — always with WHERE

# Tables
CREATE TABLE t (id INTEGER PRIMARY KEY, name TEXT NOT NULL) | A new table
ALTER TABLE t ADD COLUMN age INTEGER | Add a column
CREATE INDEX ix_t_name ON t (name) | Faster lookups by name
DROP TABLE t | Delete a table (careful)

# Handy
COALESCE(a, b, 0) | The first value that isn't NULL
`CASE WHEN x > 0 THEN 'up' ELSE 'down' END` | If / else inside a query
WITH recent AS (SELECT …) SELECT * FROM recent | A named step (a CTE)
`ROW_NUMBER() OVER (PARTITION BY g ORDER BY d DESC)` | Number the rows within each group
`BEGIN; … COMMIT;` | All or nothing (ROLLBACK to cancel)
"""),
        new("poker", "Poker", "Hand ranks, outs, pot odds and starting ranges", Glyphs.Diamond, "red", 3, """
# Hands, best to worst
Royal flush | A K Q J 10 of one suit
Straight flush | Five in a row, one suit
Four of a kind | Four cards of one rank
Full house | Three of a kind and a pair
Flush | Five of one suit
Straight | Five in a row (A-2-3-4-5 counts)
Three of a kind | Three cards of one rank
Two pair | Two different pairs
One pair | Two cards of one rank
High card | None of those — the highest card plays

# Outs → chance (flop to river · turn to river)
Rule of 4 and 2 | Outs × 4 on the flop (two cards to come), × 2 on the turn
15 outs: flush + straight draw | 54.1% · 32.6%
9 outs: flush draw | 35.0% · 19.6%
8 outs: open-ended straight | 31.5% · 17.4%
4 outs: gutshot | 16.5% · 8.7%
2 outs: pocket pair to a set | 8.4% · 4.3%

# Pot odds
Call ÷ (pot + bet + call) | The share of the time a call has to win
Bet ½ pot | You need 25% to call
Bet ⅔ pot | You need 28.6%
Bet the pot | You need 33.3%
Bet 2× pot | You need 40%

# Opening ranges, 6-max (a common start)
UTG | 55+, A9s+, A5s–A4s, KTs+, QTs+, JTs, T9s, AJo+, KQo
CO | 22+, A2s+, K8s+, Q9s+, J9s+, T8s+, 98s, 87s, 76s, ATo+, KJo+, QJo
BTN | 22+, A2s+, K2s+, Q6s+, J7s+, T7s+, 96s+, 86s+, 75s+, 65s, 54s, A2o+, K8o+, Q9o+, J9o+, T9o
> s = suited, o = offsuit, + = and better. Solver ranges vary with the game.

# Spin & Go (3 players, 25 big blinds)
Under 10 big blinds | Push or fold — no small raises
Heads-up, about 8 big blinds | Push well over half of your hands from the button; call tighter
Short-stacked in the big blind | Call shoves wider when the pot already gives you a good price
"""),
        new("stocks", "Stock market basics", "Words you'll meet, order types, costs and habits that help", Glyphs.Market, "blue", 3, """
# What you can buy
Share (stock) | A small piece of one company: you gain if it grows, lose if it shrinks
ETF | A fund traded like a share — one buy holds tens to thousands of companies
Index fund | Follows an index (S&P 500, MSCI World) instead of picking stocks: low fees, wide spread
UCITS | The EU rules for funds. In the EU you buy UCITS ETFs (US-listed funds like SPY usually aren't sold to you)
Accumulating (Acc) | The fund reinvests dividends for you — fewer payouts to declare
Distributing (Dist) | The fund pays dividends out to you
Ticker | The short code: AAPL, VWCE.DE (.DE Xetra, .AS Amsterdam, .L London, .PA Paris)
Bond | A loan to a government or company: steadier, lower return

# Orders
Market order | Buy or sell now at the price on offer (fast; the price can move a little)
Limit order | Only at your price or better (may not fill)
Stop-loss | Sells if the price falls to a level — limits a loss, can sell in a dip
Bid / ask | What buyers pay / what sellers want; the gap is the spread (a hidden cost)
Fractional shares | Part of a share, so a small amount can still buy an expensive stock

# Numbers you'll see
Market cap | Share price × all the shares: the company's price tag
P/E ratio | Price ÷ yearly profit per share: how many years of profit you pay for
Dividend yield | A year's dividends ÷ the price
52-week range | The lowest and highest price of the last year
Volatility | How much the price swings — big swings both ways
Expense ratio (TER) | A fund's yearly fee, taken from its value (0.07–0.25 % is low)

# Your results
Average cost | What you paid per share on average, fees in
Unrealized gain | On paper — the shares are still yours and the price can still move
Realized gain | Locked in when you sell: that's what's taxed in most places
Total return | Price change plus dividends, less fees
Currency effect | A US share in euros moves with the dollar too

# Habits that help
Emergency fund first | Three to six months of spending in cash before investing
Time in the market | Long periods smooth out the ups and downs; nobody times the market well
Spread it out | No single company should be able to sink you (an index fund does this for you)
Regular amounts | A fixed amount every month (dollar-cost averaging) takes the guessing out
Write down why | Before you buy: why, and what would make you sell. Read it before you sell
Fees add up | 1 % a year costs about a fifth of the result over 20 years
> Practice money in Stocks lets you try all of this with real prices and nothing at stake.
"""),
    ];

    public static CheatTemplate? Find(string key) => All.FirstOrDefault(t => t.Key == key);
}
