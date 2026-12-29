# Classify and version

## Gather

```bash
bash <skill dir>/scripts/list-range.sh <owner/repo> <prev-tag> <target> <job>/evidence <clone>
python3 <skill dir>/scripts/pkgmap.py <job>/evidence/merged-prs.json --clone <clone> --pkg "Core=src/Core/**,Web=src/Web/**" --shared "Directory.Build.props,global.json"
```

Direct commits count too: a push to a shared build file changes every package.

## What counts as breaking

Breaking means an app that built and worked against the last release must change code, markup, project or setup, or sees different observable behavior it may rely on. Cases:

- removed, renamed or changed public or protected API;
- a new `[Obsolete]` that is an error;
- a newly sealed type, or a new exception for previously accepted input;
- a changed default, or changed event order or timing;
- new required setup (permissions, manifest entries);
- raised OS, runtime, dependency or toolchain minimums;
- analyzers or generators that now produce new errors.

Exceptions:

- A change to something added in the same range is not breaking. Describe only the final state.
- A pure bug fix that restores documented behavior is a fix, unless the author documented an intentional behavior change.
- Something that only adds a warning (a new non-error deprecation) is not breaking.

Feature means new public API or capability. Fix means bugs only. None means tests, CI, samples, docs, formatting or internal refactors.

## Evidence and how to weigh it

- The PR body's release-notes section and labels: strong, but verify against the code.
- API-compat reports: judge every line from the raw log. See `dotnet.md` for .NET and the table below for others.
- The package dependency diff (manifests or nuspecs) and minimum OS or runtime changes.
- Behavior changes can hide in attribute arguments and defaults: read the diff, not only the tool output.

API-compat tools by ecosystem. Use one only if the repo already has it or the maintainer agrees.

| Ecosystem | Tool |
|---|---|
| .NET | Microsoft.DotNet.ApiCompat.Tool or package validation |
| Python | griffe check |
| Rust | cargo-semver-checks |
| Go | gorelease, apidiff |
| TypeScript | api-extractor |
| Java | japicmp, revapi |

## Per-PR record

Keep one record per PR in `<job>/notes/pr-analysis.json`:

- packages and classification per package;
- highlight text, if any;
- new APIs;
- breaking items by feature and kind (API, Behavior, Setup, Smaller changes);
- fixes (what a user of the last release can no longer see go wrong);
- docs PR link;
- open questions.

Two independent passes: the judgment role writes the record, the independent checker verifies it from raw evidence. A PR that changes nothing a user can see versus the last release gets a What's Changed line only.

## Versions

- Any breaking change gives a major, else any feature a minor, else a patch. For a change of behavior alone, the profile can leave the decision to a maintainer; the notes list it either way (kind: Behavior).
- Packages in one version group move together: a break in one makes the group major.
- Pre-1.0 rules come from the profile.
- Where the new version goes: with `version source: tag`, only the tag. With `version source: files`, the release PR bumps every file the profile lists (and the changelog) before the tag, so CI does not publish the old version.

## Titles

Follow the profile's pattern (for example `vX.Y.Z: <Headline>`). Offer three headline options per release, recommend one, and let the maintainer pick.
