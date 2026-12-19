# Profile schema (schema 1)

Two files, two owners.

| File | Holds | Committed? |
|---|---|---|
| Team profile: `.github/release-profile.md` | the repo's release process | yes, in the repo |
| Personal preferences: `~/.config/publish-a-release/preferences.md` | one maintainer's habits | never |

Lookup order for the team profile: `.github/release-profile.md`, then `~/.config/publish-a-release/profiles/<owner>__<repo>.md`. A `## publish-a-release` section in the agent's personal instructions file also works for preferences, and it wins over the file if both exist.

## Team profile

Frontmatter:

```yaml
---
schema: "1"
process: "publish-a-release"
skill-version: "1.0.0"   # last skill version that wrote this file
updated: "YYYY-MM-DD"
---
```

Headings, in this order. Each is a list of `- key: value` bullets, plus short prose where a rule needs its reason.

1. `## Packages and tags`: a table with columns package, version group, tag pattern, title pattern, Latest, notes also listed in, path globs.
2. `## Versioning`: semver rules, shared groups, `version source` (`tag` or `files (<list>)`), `changelog` (a path or none), how CI derives the version, the preview version pattern, pre-1.0 rules.
3. `## Classification evidence`: the PR-body section name, labels, API-compat setup, dependency diff, repo rules (for example deprecation removals).
4. `## Release notes`: layout, opening line, hint line, heading rule, highlight rules, thanks, feature order, sections, footer format, size limits.
5. `## Checks`: which checks run, and extra repo checks.
6. `## Docs`: docs repo, URL rule, combine yes or no, draft until release, closing comments, code-docs check.
7. `## Before release`: product checks and screenshots.
8. `## CI gate`: workflow name, what green means, flaky policy, up-to-date rules.
9. `## Publish`: order, discussion category, Latest, `publish trigger` (`push tag` or `release published`), who may run it.
10. `## After publish`: approval gate, approver, coverage celebration, registry checks.
11. `## Next time`: one-time items for the next round only. A rule for every release goes in its own section instead.
12. `## Last round`: date, tags, titles, target SHA, links to releases, discussions, docs PR, runs.
13. `## Decisions`: dated one-liners, newest last.

A value marked `[confirm]` is asked at the next run. Remove the marker once answered.

## Personal preferences

Frontmatter: `schema: "1"`. Keys:

- `opener`: the AI disclosure that starts a post to a person, for example `Hi <first name>! This is <maintainer>'s <agent>.`; and `This is <maintainer>'s <agent>.` when there is no single addressee.
- `footer`: the line that ends release notes and reports, for example `Generated with help from [<agent>](<link>) (<model>)`. When the team profile fixes the footer format, this supplies only its values (agent, link, model).
- `ask`: `before-every-write` (default) or `once-per-round`.
- `questions`: how to ask the maintainer. Default: numbered, in one chat message, each with a suggested answer.
- `work-folder`: a persistent folder; never a temporary one.
- `roles`: judgment, drafter, independent checker and command runner, each mapped to a model.
- `commit-in-checkout`: `ask` (default), `yes` or `never`: whether the agent may commit in your own checkout.
- `docs-fork`: the maintainer's own fork for the combined docs PR.
- `standing-permissions`: free text, for example "may publish once CI is green after I say so in the round".

## Migration

A profile with an older `schema` is upgraded in a separate change. Say what moved. Bump `skill-version` and `updated` whenever the skill writes the file.
