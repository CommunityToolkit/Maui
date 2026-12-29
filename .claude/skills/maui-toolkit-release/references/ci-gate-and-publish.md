# CI gate and publish

## CI gate

0. Version in files (`version source: files`): open a release PR that bumps the version files and the changelog, merge it, and make its merge commit the target. Its CI run is the one to watch.
1. Find the target's run: `gh run list -R <owner/repo> --commit <sha> --workflow "<workflow name>" --branch <default branch> --json databaseId,status,conclusion,event`.
2. Watch it: `bash <skill dir>/scripts/ci-wait.sh <owner/repo> <run id> 270 early <seen-file>`. It prints COMPLETED, NEW_FAILURES (then job names), STILL_RUNNING or GH_ERROR within about 4.5 minutes. Early mode reports a failed job while the others still run, so review it at once.
3. A failed job: read its log. Known flaky test: `gh run rerun <run id> --failed -R <owner/repo>`, once. Anything else: diagnose. A real race or bug gets its own fix PR; the maintainer decides if it blocks the release.
4. Strict up-to-date rules: when the default branch moves, a green PR is BEHIND. Merge the base into the branch (never rebase), rebuild, push once, and expect another full CI cycle.
5. A merge to the default branch cancels the previous run. Watch the target's own run.

Gate: green run URL, target SHA, final bodies, shown to the maintainer.

## Publish

Needs a go-ahead.

```bash
python3 <skill dir>/scripts/publish-releases.py plan.json          # dry run: prints the commands
python3 <skill dir>/scripts/publish-releases.py plan.json --go     # creates releases
```

It runs `gh release create <tag> -R <repo> --target <full sha> --title "<title>" --notes-file <file> --discussion-category "<category>" --latest=<true|false>`, skips a tag that already exists and logs each URL.

- Order comes from the profile. `--latest=true` only for the main package.
- Creating a release creates the tag, and the tag push starts tag-triggered builds. A tag created with `GITHUB_TOKEN` starts none.
- Workflows with `on: release: published` start when the release is created, so the notes and version files must be final first (profile `publish trigger`).

## Verify

- `gh release view <tag> -R <repo> --json name,targetCommitish,body`: title, target, body.
- Each discussion has the full body (`gh api repos/<repo>/releases/tags/<tag> --jq .discussion_url`). A very long body can leave it empty: fix it with `update_discussion` in `<skill dir>/scripts/discussion-tools.sh`.
- Latest: `gh api repos/<repo>/releases/latest --jq .tag_name`.
