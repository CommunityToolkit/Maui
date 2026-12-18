# Late merges

The most repeated step of a round. A PR merges, or a hot fix lands, after the notes were drafted.

## Per merged PR

1. Two independent checks: code facts versus the LAST release, and notes and docs impact.
2. An editor writes exact edits as JSON: `{"notes_edits":[{"file","old_text","new_text"}], "docs_edits":[...], "whats_changed_line":"* ..."}`. `old_text` must occur exactly once.
3. An adversarial reviewer checks the edits from raw evidence.
4. Apply: `python3 <skill dir>/scripts/apply-edits.py edits.json --clone <dir> --verified-head <sha> --merge-sha <sha> --feature-path <path> --notes-dir <dir> --main-notes main.md` (dry run), then add `--apply`.
5. Recount thanks and numbers in the intro. Run the checks. Move the target SHA and watch its CI.

A PR with no user-visible change versus the last release gets a What's Changed line only.

A PR for a sibling package belongs in that package's notes too: add `whats_changed_lines: [{"file","line","after"}]` to the edits JSON, or add its line to the sibling notes as a `notes_edit`.

## Pre-drafts and the code-diff guard

For a PR about to merge, draft the edits against its head and re-check when the head moves. At merge, `apply-edits.py` diffs the PR's feature paths between the verified head and the merge commit. If code changed, it prints the diff and stops: re-verify first. Pass `--reviewed` only after reading a diff that touches comments or docs only.

## Never re-run

An insert script that reads from a backup overwrites reviewed edits. `apply-edits.py` stops when the PR's `pull/<n>` is already in the main notes or the `pre-<sha8>/` backup exists; `--force` overrides, and only after reading the notes. Record "do not re-run" in `RESUME.md` and keep a backup per applied change.

## Moving target

Every merge to the default branch cancels the previous CI run. The target commit's own run is the one that counts. When PRs run in other sessions, ask their owners for the final head SHA and do not touch their branches.
