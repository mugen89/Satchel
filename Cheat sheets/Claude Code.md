---
title: Claude Code
description: "Commands, keys, flags and files — for version 2.1 (November 2026)"
icon: Terminal
color: orange
columns: 4
tags: ai, terminal, commands
---

# Start and resume
claude | Start a session in this folder
claude "explain this project" | Start with a prompt
claude -c | Continue the last conversation in this folder
claude -r | Pick a conversation to resume
claude -r "auth work" | Resume one by its name or ID
claude --from-pr 123 | Pick from the sessions linked to a pull request
claude -n "auth work" | Give the new session a name
claude -w feature-x | Start in a git worktree of its own
claude -p "explain this function" | Answer and exit, for scripts
`git diff | claude -p "review this"` | Pipe text in
claude update | Update to the latest version
claude doctor | Check the installation (`/doctor` in a session can fix it too)
claude auth status | Who is signed in (`login`, `logout`)

# Start with
--model opus | The model: `fable`, `opus`, `sonnet`, `haiku` or a full name
--effort high | `low`, `medium`, `high`, `xhigh` or `max`
--permission-mode plan | The permission mode to start in
--add-dir ../lib | Another folder it may read and edit
--agent reviewer | An agent for the whole session
--bg "run the tests" | In the background; the terminal is free at once
--cloud "fix the login bug" | As a new cloud session
--teleport | Bring a cloud session into this terminal
--remote-control | Controllable from claude.ai and the phone
--chrome | With Claude in Chrome (`--no-chrome` without)
--ide | Connected to the editor, if exactly one is open
--append-system-prompt "Use TypeScript" | Add to the system prompt
--settings extra.json | Extra settings for this session
--mcp-config servers.json | MCP servers from a file (`--strict-mcp-config`: only these)
--plugin-dir ./my-plugin | A plugin for this session only
--fork-session | With `-c` or `-r`: go on in a copy
--safe-mode | Without any customizations — to find a broken one
--debug | Write a debug log (`--debug=mcp,hooks` for parts of it)
--dangerously-skip-permissions | Never ask. Only in a container or a VM

# For scripts (claude -p)
--output-format json | `text`, `json` or `stream-json`
--json-schema '{…}' | Answer as JSON that fits a schema
--allowedTools "Bash(git *)" Edit | Tools that run without asking
--disallowedTools WebFetch | Tools that are refused
--tools "Bash,Read,Edit" | Which built-in tools there are at all
--max-turns 5 | Stop after so many turns
--max-budget-usd 2 | Stop at this estimated cost
--permission-prompts none | Refuse what would need a question
--fallback-model sonnet | When the main model is busy
--bare | No hooks, skills, plugins or CLAUDE.md are looked for: starts faster
--no-session-persistence | Don't keep the conversation
claude -c -p "check the types" | Go on with the last conversation

# Keys
Esc | Stop Claude (what's done stays), or close a dialog
Esc Esc | Clear the draft; on an empty line: rewind
Shift+Tab | The next permission mode
Ctrl+C | Stop, or clear the line; twice: quit
Ctrl+D | Quit (twice)
Ctrl+O | Everything that happened (the transcript)
Ctrl+T | Show or hide Claude's checklist
Ctrl+B | Send what's running to the background
Ctrl+R | Search your earlier prompts
Ctrl+S | Put the draft aside; again on an empty line: bring it back
Ctrl+G | Write the prompt in your editor
Ctrl+Enter or Ctrl+X Ctrl+S | Send queued messages now
Ctrl+L | Draw the screen again
Ctrl+X Ctrl+K | Stop every background agent (twice)
Alt+V | Paste a picture (Windows; Ctrl+V elsewhere)
Alt+P | Switch the model
Alt+O | Fast mode on or off
Alt+T | Extended thinking on or off (older models)
↑ / ↓ | Earlier / later prompts; ↑ also takes back queued messages
Tab | Take the suggestion; on a permission question: add a comment
Space | Held down: dictate (with `/voice` on)

# Writing a prompt
Shift+Enter or Ctrl+J | A new line
\ + Enter | A new line in any terminal
Ctrl+A / Ctrl+E | Start / end of the line
Alt+B / Alt+F | A word back / forward
Ctrl+Backspace | Delete the word before (Windows)
Ctrl+W | Delete back to the space before
Alt+D | Delete to the end of the word
Ctrl+U / Ctrl+K | Delete to the start / end of the line
Ctrl+Y | Paste what was deleted (then Alt+Y: what was before it)
Ctrl+_ | Undo

# Begin with
`/` | A command or a skill
`! npm test` | Run a shell command; Claude sees what it prints
`@src/app.ts` | Point at a file or folder
`:rocket:` | An emoji by its name
`?` | The list of keys (on an empty line)

# /commands: the conversation
/clear [name] | Start fresh (`/new`, `/reset`)
/compact [what to keep] | Summarize it to free up context
/context [all] | What fills the context window
/resume [session] | Go back to a conversation (`/continue`)
/rename [name] | Name this conversation
/branch [name] | Try another direction; the original stays
/rewind | Back to an earlier point: code, conversation or both (`/undo`)
/btw [question] | A side question that isn't added to the conversation
/copy [N] | Copy the last answer, or the Nth-latest
/export [file] | The conversation as plain text
/recap | One line about what this session did
/goal [condition] | Keep working until it's true (`/goal clear` ends it)
/focus | Only your prompt, one line of work and the answer (full screen)
/exit | Quit (`/quit`)

# /commands: model and cost
/model [name] | Switch the model (`s` in the list: for this session only)
/effort [level] | `low` to `max`, or `auto`
/fast [on|off] | Fast mode
/advisor [model|off] | A second model that gives advice
/usage | Cost, plan limits and statistics (`/cost`, `/stats`)
/usage-credits | Credits for when a limit is reached
/autocompact [size] | When it summarizes by itself (`500k`, `auto`)
/status | Version, model, account, connection

# /commands: work
/plan [task] | Plan first, change nothing yet
/tasks | What runs in the background (`/bashes`)
/background [prompt] | Send this session to the background (`/bg`)
/fork [prompt] | A copy of the conversation in the background
/subtask <task> | An agent that knows this conversation
/batch <change> | A big change split over many agents
/loop [5m] [prompt] | Repeat a prompt while the session is open
/schedule [what] | Cloud tasks on a schedule (`/routines`)
/deep-research <question> | A report with sources
/workflows | Watch, pause or save workflow runs
/stop | Stop the background session you're in

# /commands: review and ship
/diff | What changed in the working tree
/code-review [level] | Look for bugs in the diff, a PR, a branch or a path (`/review`)
/code-review --fix | …and fix what it finds
/code-review ultra | A deep review in the cloud
/simplify [target] | Tidy the changed code
/security-review | Look for vulnerabilities on this branch
/verify | Build it, run it and see that the change works
/run | Start the app and try it
/ship | Commit, push, open a pull request, review and watch it
/steward | Watch an open pull request and fix what comes up
/autofix-pr | A cloud session that fixes failing checks and comments
/install-github-app | The GitHub app for a repository

# /commands: setting up
/init | Write a CLAUDE.md for the project
/memory | Edit the CLAUDE.md files and auto memory
/permissions | Rules: allow, ask, deny
/fewer-permission-prompts | An allow list from what you usually approve
/config [key=value] | Settings (`/settings`)
/update-config [what] | Say what to change; Claude edits settings.json
/mcp | MCP servers: connect, sign in, turn off
/plugin | Plugins
/skills | Your skills (`t` sorts them by size)
/hooks | The hooks there are
/output-style [style] | How Claude writes
/statusline [what] | The line at the bottom
/theme | Colours (`/color` for this session's prompt bar)
/tui [fullscreen] | The full-screen view, or the classic one
/keybindings | Your own keys
/terminal-setup | Shift+Enter in VS Code, Cursor, Zed…
/voice [hold|tap|off] | Dictation
/import [codex|gemini|cursor] | Bring another tool's setup over
/reload-plugins | Use plugin changes without a restart (`/reload-skills`)
/doctor | Check the setup and fix it (`/checkup`)

# /commands: other places
/ide | Connect to your editor
/chrome | Claude in Chrome
/desktop | Go on in the desktop app
/remote-control | Control this session from the phone or the web (`/rc`)
/teleport | Bring a cloud session here (`/tp`)
/mobile | A QR code for the app
/add-dir <path> | Let it use another folder
/cd <path> | Move the session to another folder
/artifacts | The pages you've published
/design [brief] | Mockups on a canvas (`/slides`, `/whiteboard`)

# /commands: help
/help | Help and every command
/powerup | Short lessons with demos
/insights | A report on how you use Claude Code
/release-notes | What's new
/debug [what] | Read the debug log and find the problem
/bug [report] | Report a bug (`/feedback`)
/login | Sign in (`/logout`)

# Permission modes
`manual` | Asks before edits and commands (also called `default`)
`acceptEdits` | Edits and simple file commands run; the rest asks
`plan` | Reads and plans; changes nothing until you approve
`auto` | Everything, with safety checks in the background
`dontAsk` | Only what's allowed in advance; the rest is refused
`bypassPermissions` | Everything, unchecked. Containers and VMs only

# Permission rules
`Bash(npm test)` | This command
`Bash(git *)` | Commands that start with git
`Edit(src/**)` | Edits under src
`Read(.env)` | Reading a .env file, here or below
`WebFetch(domain:example.com)` | One site
`mcp__github__*` | Every tool of an MCP server

# Background sessions
claude agents | See them, start new ones
claude attach <id> | Open one here
claude logs <id> | What it printed last
claude stop <id> | Stop it (the conversation stays)
claude rm <id> | Take it off the list
claude respawn --all | Restart them on the new version

# MCP servers
claude mcp add --transport http <name> <url> | A server on the web
claude mcp add <name> -- npx my-server | A program on this computer
claude mcp add <name> -e KEY=value -- npx my-server | With an environment variable
claude mcp list | All of them and how they are
claude mcp get <name> | One of them
claude mcp login <name> | Sign in to one
claude mcp remove <name> | Remove one
--scope user | Where it's kept: `local` (usual), `project` (.mcp.json) or `user`

# Plugins
claude plugin marketplace add owner/repo | Add a marketplace
claude plugin install <plugin>@<marketplace> | Install
claude plugin list | What's installed
claude plugin update <plugin> | Update one
claude plugin disable <plugin> | Turn one off (`enable`, `uninstall`)

# Files
CLAUDE.md | The project's instructions, read every time
CLAUDE.local.md | Yours only, for this project
~/.claude/CLAUDE.md | Yours, for every project
.claude/settings.json | The project's settings, shared
.claude/settings.local.json | Your settings for this project
~/.claude/settings.json | Your settings everywhere
.claude/skills/<name>/SKILL.md | A skill: `/name`
.claude/agents/<name>.md | An agent
.claude/rules/*.md | Instructions for some paths only
.mcp.json | The project's MCP servers
~/.claude/keybindings.json | Your keys

# In a skill (SKILL.md)
$ARGUMENTS | Everything typed after the command
$0 | The first argument (`$1` the second…)
`` !`git status` `` | Put a command's output in
${CLAUDE_SKILL_DIR} | The skill's own folder
`description:` | When Claude should use it
`argument-hint: [issue]` | What to type after it
`allowed-tools: Bash(git *)` | Tools it may use without asking
`disable-model-invocation: true` | Only you can start it
`context: fork` | Runs in an agent of its own

# Hooks
`PreToolUse` | Before a tool runs (can stop it)
`PostToolUse` | After a tool has worked
`PermissionRequest` | When a tool needs a decision
`UserPromptSubmit` | When you send a prompt
`Stop` | When Claude has finished
`SubagentStop` | When an agent has finished
`Notification` | When Claude Code wants your attention
`SessionStart` | A session begins or is resumed (`SessionEnd`)
`PreCompact` | Before the conversation is summarized
> Exit code 2 from a `PreToolUse` hook blocks the tool; what it prints to stderr goes to Claude.

# Transcript (Ctrl+O)
? | Its keys
{ / } | The prompt before / after
v | Open it in your editor
q / Esc | Leave

# In VS Code
Ctrl+Esc | Between the editor and Claude
Ctrl+Shift+Esc | A new conversation in a tab
Alt+K | Insert a reference to the file and selection
Ctrl+Shift+T | Reopen the session closed last
Ctrl+Alt+F | Hide or show the tool work
