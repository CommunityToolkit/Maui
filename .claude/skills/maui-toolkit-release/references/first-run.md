# First run and "last time" prompt

Goal: learn the repo's release style from its past releases, ask only what cannot be inferred, save a profile. Later runs open with what was done last time.

## 1. Infer first (read-only)

Run these, and keep the output in `<job>/evidence/first-run/`.

| What | Command |
|---|---|
| Tags, titles, Latest, pre-releases | `gh release list -R <owner/repo> --limit 30 --json tagName,name,isLatest,isPrerelease,publishedAt` |
| Last bodies (layout, footer, sections) | `gh release view <tag> -R <owner/repo> --json body,name,tagName,targetCommitish` for the last three releases; list their headings |
| Discussion per release | `gh api repos/<owner>/<repo>/releases/tags/<tag> --jq .discussion_url`; the number N is at the end of that URL. Then its category: `gh api graphql -f query='{repository(owner:"O",name:"R"){discussion(number:N){category{name}}}}'` |
| Packages | packable projects and manifests: csproj with `IsPackable` or `PackageId`, `package.json`, `pyproject.toml`, `Cargo.toml`, `go.mod` |
| Version source and publish trigger | workflows with `on: push: tags` and with `on: release`; read how the version is derived and which job publishes. Then find the last tag's version in the manifests (`pyproject.toml`, `package.json`, `Cargo.toml`, `__version__`, csproj) and the changelog (`CHANGELOG.md`): if it is there, the version source is files, and a release PR must bump it |
| Approval gates | `gh api repos/<owner>/<repo>/environments` (may need admin; if unreadable, ask) |
| Up-to-date rule | `gh api repos/<owner>/<repo>/rulesets` and branch protection |
| Coverage | CI artifacts named `*coverage*`: `gh api repos/<owner>/<repo>/actions/artifacts --jq '.artifacts[].name'` |
| Labels and PR template | `.github/PULL_REQUEST_TEMPLATE.md` (release-notes section), labels such as `breaking change` |
| Docs | docs links in past bodies and the README; the docs repo named in the PR template |
| Rules | `CHANGELOG.md`, CONTRIBUTING (versioning, deprecations) |

## 2. Show what you found

Open with "Here's what I found in your last N releases" and at most 8 bullets in plain words (tag pattern, title pattern, layout, footer, discussions, what the CI does on a tag).

## 3. Ask only what you could not infer

At most 8 questions, in one chat message, numbered, so the maintainer can read them before answering. Each has a suggested answer and its reason, so "ok" accepts.

Question bank (skip any that the repo already answers):

1. After a go-ahead, may the agent create the releases, or should it only prepare the commands?
2. Who approves gated publishing, and should the agent notify them?
3. Multi-package repos: should the main notes carry the siblings' changes? Example: "Suggest yes: your last notes already linked both, and most people read only the main release."
4. Layout: by feature (recommended), flat, or GitHub's generated list.
5. Thank issue proposers as well as PR authors?
6. Docs: where do they live, and combine the docs PRs into one?
7. Celebrate code coverage on each release? Suggest yes. If CI has no coverage report artifact yet, suggest adding one first.
8. Screenshots of new features in the notes on every release?
9. Discussion category, when discussions are on but past releases had none.

Preferences are asked separately, once per maintainer: opener, footer, how much to ask, work folder, roles, commit in your own checkout.

## 4. Save the profile

Show the draft profile (use `assets/profile-template.md`). Then save where the maintainer chooses:

- Team (recommended when more than one person releases): `.github/release-profile.md` as a staged change or PR.
- Personal: `~/.config/publish-a-release/profiles/<owner>__<repo>.md`.

Never commit or push it without a go-ahead.

## 5. The "last time" prompt (later runs)

Show this, filled from the profile's Last round, Decisions and Next time sections:

```
Last time (<date>: <tags>), we:
- <versions and why, one line>
- <notes layout and what the main notes carried>
- <docs: for example one combined docs PR, draft until published>
- <publish: discussions, Latest, approver tagged when tag builds waited>
- <after: coverage celebration, ...>
Planned for this time: <Next time items>
Still to confirm: <[confirm] items>
Keep all of it, or change anything?
```

Rules:

- No more than 8 bullets, plain words, no profile keys.
- Each answer updates the profile. The Decisions section gets a dated entry.
- Remove a `[confirm]` marker once answered.
