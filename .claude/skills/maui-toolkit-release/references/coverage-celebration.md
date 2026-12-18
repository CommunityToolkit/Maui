# Coverage celebration

If CI produces a coverage report, celebrate each release with it, on the main release's discussion.

## Recommended layout

- Source: the coverage report artifact of the default-branch CI run at the release target (for example `gh run download <run> -R <owner/repo> -n <artifact name> -D <dir>`).
- Top comment: a line that names the commit and the CI run, then the totals and the per-package tables.
- Use the 60/75/90 scale from Google's coverage guidelines: below 60% red, 60 to 74 yellow, 75 to 89 blue, 90 and up green.
- Keep it to one top comment. A report over 65,536 characters continues as replies to it (`replyToId`), never as extra top-level comments and never as "continued below".
- Strip repeated namespace prefixes from table rows and say so in the intro.
- The final reply holds the scale line and "How this report is made".
- Leave a blank line before the footer after `</details>`.

## Splitting a long report

```bash
python3 <skill dir>/scripts/split-coverage.py summary.md --sha <short sha> --run-url <url> --outdir <dir> \
  --strip-prefix "<namespace prefix>" --reply-match "<regex for the shipped tools>" --footer-file footer.md \
  [--branch <default branch>] [--top-pointer "<text>"] [--reply-intro "<text>"]
```

The script expects the summary shape in its docstring (header with the scale line, one `<details>` per package, "How this report is made" last). Its default wording fits a .NET repo built from `main`; pass the options for other repos. For any other report shape, write the comments by hand from the layout below.

It writes `comment-top.md`, `comment-reply.md` and `comment-key.md` and warns about any file over the limit. Check the output whenever the report's structure changes, then post with `<skill dir>/scripts/discussion-tools.sh` (`add_comment`, then `add_reply` with the top comment's id). `add_comment` needs the discussion's GraphQL node id (`D_...`), not its number: get it with `bash <skill dir>/scripts/discussion-tools.sh discussion_id <owner/repo> <number>`. The number is in `gh api repos/<r>/releases/tags/<tag> --jq .discussion_url`. Posting needs a go-ahead. Skeleton for the last reply: [assets/coverage-key.md](../assets/coverage-key.md).

## Layout in three comments

1. Top: intro, report header and totals, one `<details>` per package, a pointer to the reply, footer.
2. Reply 1: the analyzers, code fixes and source generators that ship inside the packages, footer.
3. Final reply: the scale line (no heading), `<details>How this report is made</details>`, footer.
