# GitHub release and update test — 2026-11-10

The first real run of the whole flow: putting Satchel on GitHub, publishing a release, installing it like a user
would, and updating it from inside the app. It worked end to end. The step-by-step guide for doing it again is
[GitHub and update instructions.md](GitHub%20and%20update%20instructions.md); this file records what actually happened,
the mistakes that were caught on the way, and what is still open.

---

## Result

| Step | Outcome |
|---|---|
| Repository | `mugen89/Satchel`, **public**, created without README, .gitignore or license |
| First push | commit `6cc27fb` "Satchel 1.3.0" → branch `main`, 275 files |
| Release 1.3.0 | tag `v1.3.0`, zip + `.sha256` attached, notes from CHANGELOG |
| Install by hand | downloaded from the release page into `Test Build\`, ran, Settings → Updates showed 1.3.0, "up to date" |
| Release 1.3.1 | tag `v1.3.1`, Settings sections turned into sub-tabs as the visible change |
| In-app update | Test Build found 1.3.1, downloaded, verified, backed up, restarted as 1.3.1 — **success** |

---

## 1. Choices made

- **Public or private.** The updater reads releases without signing in, so the releases must be public. Two setups
  were possible: one public repository (code and releases), or private code plus a public `Satchel-releases`
  repository. **Chosen: one public repository** — simplest. Personal data never goes up: `.gitignore` excludes
  `Data/`, `*.db*`, every recovery-key file name, `bin/`, `obj/`, `release/` and `Test Build/`.
- **Where updates come from:** `src\Satchel\Satchel.csproj` →
  `<SatchelUpdateRepository>mugen89/Satchel</SatchelUpdateRepository>`. Every build made from now on checks there.

## 2. Git identity

Git 2.54 was installed but had no name or email. Set globally:

```powershell
git config --global user.name "mugen89"
git config --global user.email "16058597+mugen89@users.noreply.github.com"
```

The email is GitHub's private **noreply** address (16058597 is the account's public id), so the real address never
appears in commits. To show a different name: `git config --global user.name "New Name"`.

## 3. First push

```powershell
git init
git add .
git status            # checked before committing — see below
git commit -m "Satchel 1.3.0"
git branch -M main
git remote add origin https://github.com/mugen89/Satchel.git
git push -u origin main
```

**Checked before the commit:** the 275 staged files were source, docs and scripts only. No recovery key, no `Data`,
no database, no build folders (the only "key" matches were source files such as `KeyManager.cs`). The push needed no
sign-in window: Git Credential Manager already had GitHub credentials stored.

## 4. Release 1.3.0

`.\release.ps1` built the portable app and wrote to `release\`:

- `Satchel-1.3.0-win-x64.zip` (69.7 MB; checked: no `Data`, `.db` or recovery file inside)
- `Satchel-1.3.0-win-x64.zip.sha256`
- `release-notes-1.3.0.md`

**Caught on the first try of the GitHub form** (fixed before publishing):

| Field | Was | Must be | Why |
|---|---|---|---|
| Tag | `v0.51011` (GitHub's suggestion) | `v1.3.0` | Satchel reads the version **from the tag**; 0.51011 would count as older than the app |
| Attachments | none | the zip **and** the `.sha256` | the updater skips a release without both |
| Notes | "Only a test app" | contents of `release-notes-1.3.0.md` | this text is the app's "What's new" |
| Label | None | None | a pre-release is ignored by the updater |

The title ("Test Release") doesn't matter to the updater. After publishing, the release was checked through
GitHub's API: tag `v1.3.0`, not a draft or pre-release, both files present, and GitHub's SHA-256 of the zip matched
the local one.

## 5. Installing like a user

1. Release page → Assets → `Satchel-1.3.0-win-x64.zip`.
2. Extract into `D:\01_Organized\Personal Organizer\Test Build` (ignored by git).
3. Run `Test Build\Satchel\Satchel.exe` — a fresh, empty copy with its own `Data` folder.
4. Settings → Updates: **1.3.0**, repository **mugen89/Satchel**, Check for updates → **up to date**.

## 6. Release 1.3.1 — the test update

- **Change:** Settings no longer scrolls as one long page; each section (Appearance, General, Key bindings, Keyboard
  shortcuts, Sidebar & online, Security, Privacy, Data & backup, Updates, About) is its own sub-tab, chosen in the
  list on the left. Section cards share one width. Links into a section (search palette, About → shortcuts) still
  open it. Verified with screenshots on the hidden desktop.
- `<Version>` 1.3.0 → **1.3.1**, a `## 1.3.1` CHANGELOG entry, `.\release.ps1`, published as tag `v1.3.1`.
- In Test Build: Check for updates → Install → it downloaded, checked the SHA-256, made a backup, restarted and
  showed the new Settings. **Test successful.**

---

## Issues and open items

1. **Antivirus flagged the app** as a potential threat. Most likely a false positive: the exe is unsigned, brand new
   (no reputation), packed into one file, downloads from the internet and replaces its own files. Options:
   - restore it and add an exclusion for the `Satchel` folder (this PC only);
   - report a false positive to the vendor (Defender: https://www.microsoft.com/wdsi/filesubmission) — per version;
   - **code-sign releases** (SignPath Foundation is free for open source; Microsoft Trusted Signing ≈ $10/month
     where available) — the lasting fix, and `release.ps1` can sign once there's a certificate.

   *Still needed:* which antivirus, and the detection name it showed.
2. **The 1.3.1 code is not committed or pushed yet.** GitHub's release has the 1.3.1 build, but `main` still holds
   the 1.3.0 code. Commit and push the Settings change, the version bump, the CHANGELOG, `.gitignore`
   (`Test Build/`) and these logs.
3. `release.ps1 -Publish` needs the GitHub CLI (`gh`), which isn't installed; releases are made by hand on the website.
4. Optional: rename the 1.3.0 release title from "Test Release" to "Satchel 1.3.0" (Edit on the release page).

## Lessons for the other project

- Decide public vs private first; the update source must be readable without signing in.
- **The tag is the version.** Always `v<major>.<minor>.<patch>`, matching `<Version>` in the project.
- Always attach the checksum file with the zip, and paste the real notes.
- Check `git status` before the first commit, every time a new kind of file appears.
- Test an update with a separate install (here `Test Build`), never with the real data folder.
- Plan for code signing early: unsigned self-updating apps get flagged.
