---
name: maui-toolkit-release
description: >-
  Release the .NET MAUI Community Toolkit libraries from this repository (CommunityToolkit.Maui, Core, Camera, MediaElement, or CommunityToolkit.Maui.Markup): find every PR since the last releases, classify each as breaking, feature or fix per NuGet package, pick each version, write the release notes by feature, check them, prepare one combined docs PR, wait for green CI, then create the GitHub releases with Announcements discussions, ask for the NuGet approval and celebrate code coverage. Follows the team release profile in .github/release-profile.md and asks before anything is published or posted. Use when asked to "publish the .NET MAUI Toolkit", "create the releases for the latest .NET MAUI libraries", "release the toolkit", "prepare the next round of releases", "generate the release notes", "release day", or to publish, create or cut a release or write release notes in this repository.
license: MIT
compatibility: Needs git, the GitHub CLI (gh) signed in with maintainer access, jq, Python 3, bash (Git Bash on Windows) and the .NET SDK in global.json. ApiCompat needs the Microsoft.DotNet.ApiCompat.Tool .NET tool.
metadata:
  version: "1.0.0"
  source: "TheCodeTraveler/publish-a-release-skill"
  upstream-name: "publish-a-release"
---

# Publish a release

This skill turns the commits since the last release into a published, checked release. It works for any GitHub repository. Nothing leaves the machine without the maintainer's go-ahead.

Run every script from the repo clone as `<skill dir>/scripts/<name>`, and pass the clone wherever a script takes one. `<skill dir>` is this skill's folder; reference and asset paths below are relative to it. `<job>` is the job folder from step 1.5.

## 0. Hard rules

Keep these even when nothing else fits in context.

- Never create a tag or release, publish, post, comment, close, merge, push, mark ready or approve without the maintainer's go-ahead for that action in this round. A go-ahead covers only what it names. Drafts stay local. If an agent permission check blocks a post, ask the maintainer; never work around it.
- Commit in the maintainer's own checkout only as preferences `commit-in-checkout` allows (default: ask first). Otherwise work in a separate clone and hand over code changes (XML docs, fixes) as a staged patch or a branch.
- Describe the net change from the last release to the target commit, and only what a user can see. A change to something added in the same range is not breaking.
- Verify every claim against the code at the target. PR descriptions are evidence, not proof.
- Account for every commit in the range: each is listed, or put in Housekeeping, or explained.
- Size limits: release body 125,000 characters; discussion comment 65,536.
- Save everything to the job folder as you go, and log every action with its time in `<job>/RESUME.md`. A crash must lose minutes, not the round.
- A post addressed to a person starts with the maintainer's disclosure opener (preferences `opener`). Release notes and report-style posts end with the footer instead: the profile's footer format if it sets one, filled in from preferences `footer`.
- Ask before doing anything the profile does not cover, and record the answer in the profile.

## 1. Start

1. Update check, once per run: `bash <skill dir>/scripts/check-skill-update.sh <skill dir>/SKILL.md`. It never fails the run.
   - Personal install and a newer release exists: tell the maintainer in one line, with the update command.
   - Vendored copy (`metadata.upstream-name` is set): offer a refresh PR ([references/updates.md](references/updates.md)).
   - Never block the release on it.
2. If both a vendored copy and a personal install exist, use the vendored copy: the team pinned its version.
3. Find the profile: `.github/release-profile.md` in the repo, then `~/.config/publish-a-release/profiles/<owner>__<repo>.md`. Read the personal preferences (`~/.config/publish-a-release/preferences.md`; see [references/profile-schema.md](references/profile-schema.md)).
4. Profile and preferences:
   - No profile: run the first-run Q&A ([references/first-run.md](references/first-run.md)).
   - Profile found: show the "last time" prompt (same file) and settle every `[confirm]` item. Record changes in the profile's Decisions section with dates.
   - No preferences: ask for them once (opener, footer, work folder, how much to ask, commit in your checkout).
5. Create the job folder `<work folder>/<repo>-release-<YYYY-MM-DD>/` with `RESUME.md` (log and next steps), `notes/`, `evidence/` and `backups/`. The work folder must survive a reboot (never a temp folder).

Gate: profile loaded or saved, preferences known, job folder exists.

## 2. Gather

Details: [references/classify-and-version.md](references/classify-and-version.md).

- Get the previous tag per package from the profile's tag patterns. The range is `PREV..origin/<default branch>`.
- Run `bash <skill dir>/scripts/list-range.sh <owner/repo> <prev-tag> <target> <job>/evidence <clone>`. It finds each commit's PR from a squash subject, a "Merge pull request #N" subject or GitHub's own commit-to-PR link (rebase merges). It saves the first-parent commits, the merged PRs (JSON), direct commits and GitHub's generated notes for comparison (creates nothing).
- Save the previous releases' bodies as the format reference.
- Map each PR to its packages: `python3 <skill dir>/scripts/pkgmap.py <job>/evidence/merged-prs.json --clone <clone> --pkg "Name=glob,glob" --shared "glob,glob"` (globs come from the profile). Direct commits to shared build files count for every package.

## 3. Classify and version

Details: [references/classify-and-version.md](references/classify-and-version.md). .NET repos: [references/dotnet.md](references/dotnet.md).

- Classify per PR and per package: breaking, feature, fix or none.
- Evidence: the PR body's release-notes section, labels, API-compat reports, the package dependency diff, minimum OS and runtime changes, toolchain minimums, deprecation removals.
- Two independent passes. The judgment role classifies; the independent checker verifies from raw evidence, not from the first pass's summary.
- Open decisions go to the maintainer as a short list in chat, each with a recommended default.
- Versions: any breaking change gives a major, else any feature gives a minor, else a patch. Shared-version groups move together. Follow the profile's pre-1.0 rules.
- Where the version lives: the profile's `version source` is `tag` (CI reads it from the tag) or `files` (pyproject.toml, package.json, Cargo.toml, `__version__`, plus a changelog). With `files`, step 9 starts with a release PR.
- Titles follow the profile's pattern. Offer three headline options per release, recommend one, and let the maintainer pick.

Gate: every PR classified; every open decision answered; versions and titles chosen.

## 4. Draft the notes

Details: [references/notes-format.md](references/notes-format.md). Skeleton: [assets/release-notes-by-feature.md](assets/release-notes-by-feature.md).

- Use the profile's layout. The recommended one is by feature:
  - an opening line, then the plain-text scroll hint (never an anchor link);
  - an intro, then highlights ordered by importance, each with thanks, a short compiled sample and a docs link;
  - one section ("Updates, Bug Fixes and Breaking Changes by Feature") whose heading names only what the release has;
  - What's Changed, Housekeeping, New Contributors, the Full Changelog link, and the footer.
- Multi-package repos: the main notes also carry the siblings' changes if the profile says so, and the notes link to each other.
- Writing rules: lead with the change, plain words, real class and member names, no invented jargon, no internal labels, no emoji in headings, short sentences.

## 5. Check

Details: [references/checks.md](references/checks.md).

- Run `python3 <skill dir>/scripts/check-notes.py ...` (every PR listed, tags balanced, fences, size, wording, compare link, in-body anchors) and `bash <skill dir>/scripts/render-check.sh <notes.md> <owner/repo>` (GitHub's own renderer).
- Samples compile against the target. Every docs link and anchor resolves (`<skill dir>/scripts/check-links.py`).
- Recount thanks and numbers in intros.
- Before every edit, back up the file. Apply edits as exact-once replacements. After a restructure, run `python3 <skill dir>/scripts/faithful.py old.md new.md` and explain every MISSING line.

Gate: every check is clean, or each finding is explained in `RESUME.md`.

## 6. Docs

Details: [references/docs.md](references/docs.md).

- Find the docs for every highlight and feature. Assess each docs PR against the code at the target: Ready, Not ready (with a comment draft) or Not in this release.
- Write docs for any feature that has none, if the profile says so.
- Combine the docs PRs into one if the profile says so. Docs PRs stay draft until the releases are created (step 11).
- Code docs vs written docs: deliver fixes as a staged patch.

## 7. Before release

Details: [references/screenshots.md](references/screenshots.md).

- Run each headline new feature once on a real target (device, emulator, browser). Compare it with the docs screenshots.
- A bug found here goes to the maintainer with a choice: fix first, or ship with a known-issue note.
- Build a new-template app with the CI-built packages (the packages artifact of the target's CI run) before publishing.
- Take screenshots of new features if the profile asks for them.

## 8. Late merges

Details: [references/late-merges.md](references/late-merges.md).

Repeat for every PR that merges before publishing:

1. Re-run the per-PR analysis for it against the last release.
2. Apply the edits as exact-once replacements (`<skill dir>/scripts/apply-edits.py`).
3. Update counts in the intro.
4. Run the checks again.
5. Move the target and watch its CI.

Pre-draft PRs that are about to merge, and apply them with the code-diff guard. Never re-run an insert script on a body that was already reviewed.

## 9. CI gate

Details: [references/ci-gate-and-publish.md](references/ci-gate-and-publish.md).

- If the version lives in files (profile `version source: files`): first open a release PR that bumps those files and the changelog, get it merged, and use its merge commit as the target. A tag alone would publish the old version.
- The target commit's own CI run must be green. A newer merge to the default branch can cancel it.
- Watch with `bash <skill dir>/scripts/ci-wait.sh <owner/repo> <run id> 270 early <seen-file>`.
- Rerun a failed job once, and only if it is a known flaky test. Diagnose anything else. A real race or bug gets its own fix PR, and the maintainer decides whether it blocks the release.

Gate: green run URL, target SHA and the final bodies shown to the maintainer.

## 10. Publish

Only with the go-ahead.

1. Write a publish plan ([assets/publish-plan.example.json](assets/publish-plan.example.json)).
2. Dry run: `python3 <skill dir>/scripts/publish-releases.py plan.json`. Show the commands.
3. Publish: `python3 <skill dir>/scripts/publish-releases.py plan.json --go`.
4. Check the profile's `publish trigger`: if CI publishes on `release: published`, creating the release starts the publish, so the notes must be final first. Verify each release (title, target, body), that each discussion has the full body, and that Latest is the intended release: `gh api repos/<owner>/<repo>/releases/latest --jq .tag_name`.

## 11. After publish

Details: [references/after-publish.md](references/after-publish.md), [references/coverage-celebration.md](references/coverage-celebration.md).

Order: create the releases first, then the docs steps, then tag the approver.

1. Mark the combined docs PR ready, and post the closing comments on replaced docs PRs (needs a go-ahead).
2. Watch the tag builds (`WORKFLOW="<CI workflow name>" bash <skill dir>/scripts/tag-build-watch.sh <owner/repo> <tag>...`). Once one waits at an approval gate, notify the approver with the run URL and the docs PR.
3. Post the coverage celebration if the profile asks for it.
4. Apply post-publish edits to the release and its discussion together.
5. After the gate is approved, check the package registry (NuGet, PyPI, npm: see [references/after-publish.md](references/after-publish.md)): versions and dependencies. Build a new-template app with the published packages.
6. After the docs merge, check that the docs pages are live and the notes' links resolve.
7. For a few days, watch new issues that mention the new versions. At a major release, list the open PRs labeled as breaking changes (the profile names the label).

## 12. Close the round

- Update the profile: Last round, new decisions with dates, and Next time items. Stage the change or open a PR, as the maintainer chooses.
- Write the final report: links to the releases, discussions, docs PR, runs and comments, plus anything left for others.
- Stop every watcher you started. Release every lock you hold.

## 13. Roles and agents

Details: [references/agents.md](references/agents.md).

- Four roles: judgment (design, classification, final review), drafter (writes the notes and docs edits, and applies a reviewer's written findings; always followed by an independent check), independent checker (verifies from raw evidence, in a separate context from the drafter) and command runner (builds, watchers, polling).
- Preferences map each role to a model. Without a mapping, use the agent's default.
- Parallelize per-PR batches when the agent supports it.
- Watchers return within about 4.5 minutes. Never hold a long blocking wait.

## 14. Pitfalls

One line each; the reference has the detail.

- Anchor links do not scroll in release bodies: use a plain-text hint ([notes-format](references/notes-format.md)).
- Size limits: 125,000 (release) and 65,536 (comment) ([checks](references/checks.md)).
- A merge to the default branch cancels the previous run ([ci-gate-and-publish](references/ci-gate-and-publish.md)).
- Strict up-to-date rules mean merging the base into PRs, never rebasing ([ci-gate-and-publish](references/ci-gate-and-publish.md)).
- A tag created with `GITHUB_TOKEN` starts no workflows ([ci-gate-and-publish](references/ci-gate-and-publish.md)).
- Raising a dependency floor can break template apps ([dotnet](references/dotnet.md)).
- Strict-mode API-compat "breaks" are often additions ([dotnet](references/dotnet.md)).
- Never re-run an insert script on a reviewed body ([late-merges](references/late-merges.md)).
