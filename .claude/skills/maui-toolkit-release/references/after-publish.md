# After publish

Order after creating the releases: mark the docs PR ready and post the closing comments, then tag the approver once the tag builds wait at the gate.

## Tag builds and approver notices

- Watch: `WORKFLOW="<CI workflow name>" bash <skill dir>/scripts/tag-build-watch.sh <owner/repo> <tag>...` (run it about every 2 minutes from a shell loop or a cheap agent). It lists each tag's run and any job whose status is `waiting` at an environment. A tag build can take about 40 minutes to reach the gate.
- When a run waits, comment on each release discussion with [assets/approver-comment-discussion.md](../assets/approver-comment-discussion.md), and once on the docs PR with [assets/approver-comment-docs-pr.md](../assets/approver-comment-docs-pr.md). Use the run URLs. Start with the maintainer's opener.
- Post with `bash <skill dir>/scripts/discussion-tools.sh add_comment <discussion id> <file>`. `<discussion id>` is the GraphQL node id (`D_...`), not the number. Get it with `bash <skill dir>/scripts/discussion-tools.sh discussion_id <owner/repo> <number>`. The number is in `gh api repos/<r>/releases/tags/<tag> --jq .discussion_url`.

## Coverage

See [coverage-celebration.md](coverage-celebration.md).

## Post-publish edits

Edit the release and its discussion from the same file, so they match:

```bash
gh release edit <tag> -R <repo> --notes-file notes.md
bash <skill dir>/scripts/discussion-tools.sh update_discussion <discussion id> notes.md
```

Back up the old body first.

## After the approver publishes

- Registry: versions, dependency ranges, README and icon.
  - NuGet: `https://api.nuget.org/v3-flatcontainer/<id lowercase>/index.json`.
  - PyPI: `https://pypi.org/pypi/<name>/json` (check `info.version` and `releases`).
  - npm: `npm view <name> versions` and `npm view <name> version`.
- Smoke test: create a new project from the current template and add the new packages (see [dotnet.md](dotnet.md)). Run it before publishing with the CI-built packages too.
- Once the docs merge, check the docs pages are live and the notes' docs links resolve.
- Watch new issues that mention the new versions for a few days.
- For a major release, list the open PRs labeled as breaking changes (the profile names the label) and tell the maintainer.
