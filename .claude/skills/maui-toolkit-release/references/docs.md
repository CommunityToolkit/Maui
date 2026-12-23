# Docs

## Links in the notes

The profile records the URL rule from a docs file path to its published URL (for example `docs/<path>.md` becomes `https://<host>/<path>`). Build a map of every page, add a docs link per highlight and a `Docs:` line per feature, then run:

```bash
python3 <skill dir>/scripts/check-links.py notes.md --rule "https://host/base/=docs/{path}.md" --docs-clone <docs clone on the docs branch>
```

## Assess every docs PR

List the open docs PRs for the release (`gh pr list -R <docs repo> --state open`, then `gh pr view <n> --json title,state,isDraft,url,mergeable,statusCheckRollup`). For each, check every claim against the code at the target (file and line as evidence) and rate it:

- Ready.
- Not ready (with a comment draft for the author).
- Not in this release (leave untouched).

Write docs for any feature that has none, if the profile says so.

## One combined docs PR

Use it when the docs repo merges slowly or squash-merges, or when PRs conflict pairwise. Stacking does not help under squash.

1. Branch from the docs base. Merge each PR head with a merge commit, in PR-number order, message `Merge <docs repo>#<n>: <title>`. Merge commits keep every original commit and author. Dry run first: `bash <skill dir>/scripts/combine-docs-prs.sh <docs-clone> <base> <branch> <pr>...`.
2. Add a `Co-authored-by: Name <id+login@users.noreply.github.com>` trailer for every other contributor in their merge commit. The docs repo's squash message includes commit messages, so the trailers reach the base branch.
3. Resolve conflicts once. Then add fix-on-top commits per area and bump each changed page's date.
4. Before opening: fetch; if the base moved, merge it in (never rebase) and re-run the link check.
5. Open it as a draft from the maintainer's fork (preferences `docs-fork`). Title names the releases. The body has the releases documented, a table of the docs PRs included, conflicts resolved, fix-on-top changes per area, and credit to the original authors.
6. Screenshots of new features, if the profile asks for them, are committed in this PR and linked from the notes ([screenshots.md](screenshots.md)).
7. Mark it ready right after the releases are created.

## Closing comments on replaced docs PRs

- Comment on each replaced PR and name the combined PR. Close your own PRs; ask other authors politely to close theirs (an account without write access cannot close them).
- Templates: [assets/closing-comment-own-pr.md](../assets/closing-comment-own-pr.md), [assets/closing-comment-other-author.md](../assets/closing-comment-other-author.md).
- Dry run, then post: `python3 <skill dir>/scripts/post-closing-comments.py <combined-pr> --repo <docs repo> --comments <file> --self <your login> [--post]`. Posting needs a go-ahead.

## Code docs vs written docs

Where missing XML or code docs are build errors, the job is different: make the code docs carry the facts the written docs state (exceptions, platform minimums, defaults, behavior) and never contradict the code. Deliver the change as a staged patch that changes only comment lines. The maintainer commits it.
