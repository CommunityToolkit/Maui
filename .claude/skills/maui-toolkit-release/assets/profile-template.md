---
schema: "1"
process: "publish-a-release"
skill-version: "1.0.0"
updated: "YYYY-MM-DD"
---

# Release profile: <owner>/<repo>

Written by publish-a-release. Edit by hand when the process changes. A value marked `[confirm]` is asked at the next run.

## Packages and tags

| Package | Version group | Tag pattern | Title pattern | Latest | Notes also listed in | Path globs |
|---|---|---|---|---|---|---|
| <name> | <group> | `<X.Y.Z>` | `v<X.Y.Z>: <Headline>` | yes | | `<glob>,<glob>` |

Shared build files that count for every package: <globs>.

## Versioning

- Rules: major for any breaking change, minor for a feature, patch for fixes.
- Shared groups: <which packages share one version>.
- Version source: <tag | files (<list of files>)>. With files, a release PR bumps them before the tag.
- Changelog: <path or none>.
- How CI derives the version: <workflow and rule>.
- Preview versions: <pattern>.
- Pre-1.0: <rules or "not applicable">.

## Classification evidence

- PR body section: <name or "none">. Labels: <names>.
- API compatibility: <tool and setup, or "manual review">.
- Dependency diff: <manifests to compare>.
- Repo rules: <for example deprecation removals only in a major>.

## Release notes

- Layout: <by feature | flat | generated>.
- Opening line: <rule, for example a new celebration line each release>. Hint line: plain text "(Scroll down to see <heading>)".
- Highlights: <ordering and thanks rules>.
- Main notes carry the siblings' changes: <yes or no>.
- Footer: <a fixed format whose values come from personal preferences, or "from personal preferences">. Size limit 125,000 characters.

## Checks

- Always: render, tag balance, every PR listed, links, samples, counts.
- Extra for this repo: <list>.

## Docs

- Docs repo: <owner/repo>. URL rule: `<URL prefix>=<docs path pattern with {path}>`.
- Combine docs PRs into one: <yes or no>. Draft until the releases are created: <yes or no>.
- Closing comments: close own PRs, ask other authors to close theirs.
- Code docs check: <yes or no>.

## Before release

- Product checks: <what to run and where>.
- Screenshots of new features: <yes or no>; hosted as images committed in the combined docs PR.

## CI gate

- Workflow: <name>. Green means: <rule>.
- Flaky policy: rerun a failed job once if it is a known flaky test; diagnose anything else.
- Up-to-date rules: <strict or not>.

## Publish

- Publish trigger: <push tag | release published>.
- Order: <tags in order>. Discussion category: <name or "none">. Latest: <package>.
- Who may run it: <names>.

## After publish

- Approval gate: <environment name or "none">. Approver: <login>.
- Coverage celebration: <yes or no>; artifact: <name>.
- Registry checks: <NuGet, PyPI, npm or other, and what to look at>.

## Next time

- <items planned for the next round>

## Last round

- Date: <YYYY-MM-DD>. Tags: <tags>. Target: <sha>.
- Releases: <urls>. Discussions: <urls>. Docs PR: <url>. Tag builds: <urls>.

## Decisions

- <YYYY-MM-DD>: <decision, one line>
