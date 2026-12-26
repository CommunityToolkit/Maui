---
schema: "1"
process: "publish-a-release"
skill-version: "1.0.0"
updated: "2026-12-18"
---

# Release profile: CommunityToolkit/Maui

The team's release process for the .NET MAUI Community Toolkit, used by the `maui-toolkit-release` skill. Edit it by hand when the process changes. A value marked `[confirm]` is asked at the next run.

## Packages and tags

| Package | Version group | Tag pattern | Title pattern | Latest | Notes also listed in | Path globs |
|---|---|---|---|---|---|---|
| CommunityToolkit.Maui | Maui + Core | `X.Y.Z` | `vX.Y.Z: <Headline>` | yes | | `src/CommunityToolkit.Maui/**`, `src/CommunityToolkit.Maui.Analyzers/**`, `src/CommunityToolkit.Maui.Analyzers.CodeFixes/**`, `src/CommunityToolkit.Maui.SourceGenerators/**` |
| CommunityToolkit.Maui.Core | Maui + Core (no tag of its own) | `X.Y.Z` | `vX.Y.Z: <Headline>` | with Maui | | `src/CommunityToolkit.Maui.Core/**` |
| CommunityToolkit.Maui.Camera | Camera | `X.Y.Z-camera` | `Camera vX.Y.Z: <Headline>` | no | Maui notes | `src/CommunityToolkit.Maui.Camera/**`, `src/CommunityToolkit.Maui.Camera.Analyzers*/**` |
| CommunityToolkit.Maui.MediaElement | MediaElement | `X.Y.Z-mediaelement` | `MediaElement vX.Y.Z: <Headline>` | no | Maui notes | `src/CommunityToolkit.Maui.MediaElement/**`, `src/CommunityToolkit.Maui.MediaElement.Analyzers*/**`, `src/CommunityToolkit.Maui.MediaElement.SourceGenerators/**` |

Shared build files that count for every package: `Directory.Build.props`, `Directory.Build.targets`, `Directory.Packages.props`, `global.json`. A direct commit to them (for example the MAUI or Roslyn version) changes every package's dependencies.

CommunityToolkit.Maui.Maps released with the `-maps` suffix until it was retired (last: 5.0.0-maps, 2026-11-09). Ignore `-maps` tags.

## Versioning

- Rules: any breaking change gives a major, else a feature gives a minor, else a patch.
- A change of behavior without an API break: a maintainer decides whether it gets the `breaking change` label and needs a major. That depends on the impact on existing apps, and on whether it is a bug fix that only affects apps that used the library incorrectly. If it has no label, ask before you classify it. The notes list it either way, with what to do.
- CommunityToolkit.Maui and Core share one version. A breaking change in either makes both major.
- Version source: `tag`; changelog: none. Publish trigger: `push tag`.
- CI derives the version from the tag (`.github/workflows/dotnet-build.yml`, workflow `Build`): the suffix (`-camera`, `-mediaelement`) is stripped, so `9.0.0-camera` builds Camera `9.0.0`.
- Non-tag builds are `99.0.0-preview<run number>`.
- A pure bug fix that restores the released v17 behavior is not breaking and gets no `breaking change` label.

## Classification evidence

- PR bodies often carry a breaking-changes or release-notes block. Its name varies, so search the body for "breaking" and "release notes". With the `breaking change` label it is strong evidence; verify it against the code.
- ApiCompat in assembly mode for the five target frameworks of the current .NET (net, android, ios, maccatalyst, windows), compat and strict, against the nuget.org baselines. The new packages are the `packages` artifact of the default-branch `Build` run at the target. See `references/dotnet.md` for the false-positive classes.
- Dependency diff of the nuspecs: MAUI, AndroidX and CameraX, Media3. A raised MAUI floor can fail restore in template apps (NU1605): write a Setup bullet with the exact `PackageReference`.
- Roslyn `CodeAnalysisVersion` and other toolchain minimums, `[SupportedOSPlatform]` and OS minimums.
- `[Obsolete]` removals belong only in a .NET major release.
- Open decisions go to the maintainer as a short list with a default each. Camera "Behavior" breaks are decided per item.

## Release notes

- Layout: by feature, exactly as published for 18.0.0.
- Opening line: a catchy, fun celebration, written fresh for each release and never a copy of an earlier one (18.0.0 opened with `This release is packed! 🎉`). Camera and MediaElement open with a one-sentence summary instead.
- Hint line, plain text: `(Scroll down to see Updates, Bug Fixes and Breaking Changes by Feature)`. The wording names only what the release has.
- The main (Maui) notes also carry the Camera and MediaElement highlights, new APIs, bug fixes and breaking changes, because developers read only the main release. The three releases link to each other.
- Highlights: most important first, no emoji in headings, thanks to the author, a compiled sample, a docs link. Thank feature proposers as well as PR authors.
- By-feature section: "All packages" first, then features in alphabetical order. Camera has "All packages" and CameraView.
- Housekeeping holds bots, dependency updates, CI, test-only and build infrastructure. New Contributors appear in the main notes only; check each person is truly new.
- Footer (team rule), after the Full Changelog line and one blank line: `🤖 Generated with help from [<agent>](<agent link>) (<model>)`. Each maintainer fills in their own agent, link and model through their personal preferences. Coverage comments use the same footer. Release notes and coverage posts have no opener. Size limit 125,000 characters.
- Camera and MediaElement list only their own package's PRs in What's Changed.

## Checks

- Always: GitHub render, tag balance (`<details>`, `<dl>`), every first-parent PR since the previous tag listed in the main notes, compare links, docs links and anchors, samples compile against the target, recount thanks and numbers.
- Extra: run the unit tests under tr-TR when the range touches formatting, parsing or casing.

## Docs

- Docs repo: `MicrosoftDocs/CommunityToolkit`. URL rule: `https://learn.microsoft.com/dotnet/communitytoolkit/=docs/{path}.md`.
- One combined docs PR for all releases of the round. The docs repo squash-merges slowly. Maintainers without write access to the docs repo open the PR from their fork (preferences `docs-fork`). It stays draft until the releases are created.
- Title: "Document the CommunityToolkit.Maui vX.Y.Z, Camera vX.Y.Z and MediaElement vX.Y.Z Releases". Branch: `docs/<month>-<year>-releases`.
- Check each docs PR against `.github/instructions/docs.instructions.md`: the right pages, the format, samples that compile and run, tables that match the code.
- Bump `ms.date` on every changed page, and name the release ("From v18.0.0") instead of "now" or "previously".
- Close the maintainer's own replaced PRs with a comment; ask other authors to close theirs.
- Code docs check: CS1591 is an error, so the job is that XML docs carry the facts the written docs state. Deliver as a staged patch with `///` lines only; the maintainer commits it.

## Before release

- Run each headline new control on an Android emulator and an iOS simulator, and look at its docs screenshots.
- Build a new-template app with the CI-built packages before publishing (NU1605 check).
- Every release: the notes show a picture of each new feature (see `references/screenshots.md`). Use the one on the feature's docs page. If the page has none, take one by the "Pictures" rules of `.github/instructions/docs.instructions.md` and commit it in the combined docs PR.

## CI gate

- The `Build` run at the target commit is green.
- A ruleset requires strict up-to-date checks. A merge to the default branch cancels the previous run.
- A failed job: rerun once if it is a known flaky test; a real race gets its own fix PR.

## Publish

- Order: Maui, then Camera, then MediaElement. Discussion category: Announcements. `--latest` only on Maui.

## After publish

- Order: create the releases; then mark the combined docs PR ready and post the closing comments on the old docs PRs; then tag the approver once the tag builds wait at the gate.
- The tag build builds and signs, then the NuGet job waits at the `nuget-release-gate` environment. This takes about 40 minutes after publishing.
- Approver: Gerald Versluis (@jfversluis) approves the NuGet publish at `nuget-release-gate` and merges the docs PR. Tag him on each release discussion and once on the docs PR, after each run is `waiting`. Discussion comments name the package ID; the docs-PR list uses each release's short name ("Camera v9.0.0").
- Coverage celebration on the Maui release discussion, in the layout below.
- After approval: check nuget.org versions, dependencies, README and icon, and build a new-template app with the published packages (NU1605).
- After the docs merge: check the Learn pages are live and the notes' links resolve.
- Watch new issues that mention the new versions for a few days. For a major, list open PRs labeled `breaking change`.

### Coverage celebration layout (approved as the standard)

- Source: the artifact `code-coverage-report` of the default-branch `Build` run at the target, file `summary.md`. Post on the Maui release discussion only.
- Top comment: starts with the line "🎉 **Code coverage of this release**, from `main` at <sha> ([CI run](<url>))." and says that class names in the tables leave out the `CommunityToolkit.Maui.` prefix. Then the report header and totals, one `<details>` each for Maui, Core, Camera and MediaElement, the pointer to the reply, and the footer.
- Reply 1: the analyzers, code fixes and source generators, then the footer.
- Final reply: the scale line (no heading), `<details>How this report is made</details>`, then the footer.
- Always replies (`replyToId`), never extra top-level comments. A blank line before the footer after `</details>`.
- Command: `python3 <skill dir>/scripts/split-coverage.py summary.md --sha <sha> --run-url <url> --outdir <dir> --strip-prefix "CommunityToolkit.Maui." --reply-match "\.(Analyzers|SourceGenerators)" --branch main --top-pointer "The analyzers, code fixes and source generators that ship inside these packages are in the reply below." --reply-intro "**Code coverage of the analyzers, code fixes and source generators** that ship inside the NuGet packages." --footer-file footer.md`. Check its output whenever the report's structure changes.

## Next time

- First release with screenshots: test that the image links render in the release and the discussion (see `references/screenshots.md`).

## Last round

- Date: 2026-12-12. Tags: `18.0.0`, `9.0.0-camera`, `13.0.0-mediaelement`, all at `3b88a34bb6e27249c29b27c4a172e25b949b3446`.
- Titles: `v18.0.0: SegmentedControl, ColorPicker and 11 New Animations`; `Camera v9.0.0: Scenarios, Photo Effects and Live Preview Effects`; `MediaElement v13.0.0: Full-Screen Events, Android Media3 v1.11.1 and 20+ Bug Fixes`.
- Discussion: CommunityToolkit/Maui#3563 (Maui). Docs PR: MicrosoftDocs/CommunityToolkit#697.
- Tag builds: runs 49037099732, 49037107495, 49037111827.
- All three were major releases. Late merges moved the target five times.

## Decisions

- 2026-12-10: versions by breaking, feature and fix; Core takes Maui's version.
- 2026-12-10: titles `vX.Y.Z: <Headline>`; three headline options are offered and the maintainer picks.
- 2026-12-10: Latest is Maui. Camera and MediaElement are not Latest. Every release has an Announcements discussion.
- 2026-12-10: the Maui notes also carry Camera and MediaElement changes.
- 2026-12-10: a dependency bump is breaking when apps must act (MAUI 11.0.0 to 11.0.10 failed restore in template apps with NU1605; the Setup bullet names the `PackageReference`). A Roslyn reference bump was reverted to keep older SDKs working, so no bullet.
- 2026-12-10: one combined docs PR; ready after publishing; close own PRs, ask others to close theirs.
- 2026-12-10: XML docs fixes go to the releasing maintainer as a staged patch.
- 2026-12-11: run each headline control on a device before release; a bug found goes to the maintainer to fix first or ship with a known issue (fix first was chosen).
- 2026-12-12: the maintainer allowed creating the releases once CI is green, with discussions.
- 2026-12-12: coverage celebration on every release, in the three-comment layout above.
- 2026-12-12: notes are organized by feature; the standalone "New APIs in This Release" and "Bug fixes" sections are dropped.
- 2026-12-12: the by-feature heading and hint line name only what the release has.
- 2026-12-12: the scroll hint is plain text, not a link (GitHub does not scroll to anchors in release bodies).
- 2026-12-12: release notes and coverage posts end with the robot footer and carry no opener; comments addressed to a person carry the opener.
- 2026-12-12: milestones are not used.
- 2026-12-12: next release includes screenshots of new features.
- 2026-12-17: the skill checks nuget.org, a template-app smoke test, the live docs pages and new issues after publishing.
- 2026-12-18: screenshots of new features in every release, not only the next one; the opening line is a new celebration each release.
- 2026-12-18: Gerald is the approver and docs merger; any-maintainer publishing line dropped; order: releases, then docs PR ready and closing comments, then tag the approver; the template-app build also runs before publishing; screenshots are committed in the combined docs PR.
