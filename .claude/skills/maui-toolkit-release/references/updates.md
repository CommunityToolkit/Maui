# Updates and versions of this skill

## Version numbers

`metadata.version` in `SKILL.md` equals the release tag `vX.Y.Z` of the source repo. Semver:

- MAJOR: a profile schema change that needs migration, or a changed hard rule.
- MINOR: a new phase, check, script or option.
- PATCH: wording and script fixes.

## Update check (step 1 of the playbook)

`bash <skill dir>/scripts/check-skill-update.sh <skill dir>/SKILL.md` compares `metadata.version` with the latest release of `metadata.source`. It prints UP_TO_DATE, `NEWER vX.Y.Z <url>` or `SKIPPED <reason>`, and never fails.

## No scheduled check

There is no scheduled update-check workflow in team repos (v1). The check at the start of each run, and the refresh PR it offers, are the only update path.

## Personal install

```bash
gh skill install TheCodeTraveler/publish-a-release-skill publish-a-release --agent <host> --scope user
gh skill update
```

A manual install: clone the repo and link `skills/publish-a-release` into the agent's skills folder (a junction on Windows: `mklink /J`). To hear about new releases, watch this repo (Watch, Custom, Releases). Watching a fork doesn't cover this repo.

## Vendored copy under another name

Every vendored copy comes from `TheCodeTraveler/publish-a-release-skill`: one source and one version line. Its `metadata.source` names that repo, and a refresh reads the upstream release from it, never from another team's copy.

A team repo can keep a copy under its own name (the folder name must equal `name` in the frontmatter). Its frontmatter carries `metadata.upstream-name`. The body is byte-identical to the upstream body.

Create or refresh with:

```bash
python3 <skill dir>/scripts/vendor-skill.py --source TheCodeTraveler/publish-a-release-skill --tag vX.Y.Z --name <vendored name> \
  --description-file description.txt --dest .claude/skills/<vendored name> --go          # create
python3 <skill dir>/scripts/vendor-skill.py --source TheCodeTraveler/publish-a-release-skill --tag vX.Y.Z --refresh --dest .claude/skills/<vendored name> --go
```

`--from-local <dir>` uses a local checkout instead of a download. `--refresh` keeps `name`, `description`, `compatibility` and `upstream-name`, and updates `version`. Without `--go` it prints what would change and the diff only.

Refresh PR, when the upstream is newer:

1. Ask first. Never block the release.
2. Make a branch `skill/refresh-<vendored name>-vX.Y.Z`, run the refresh, and copy the upstream release notes into the PR body.
3. If the profile schema changed, add a second commit that migrates the team profile.

Do not use `gh skill update` on a vendored copy: it carries no tracking metadata, and its name differs from upstream.
