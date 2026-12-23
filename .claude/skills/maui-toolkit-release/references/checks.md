# Checks on a notes body

Run every check on every body, and again after every edit. Gate: all clean, or each finding explained in `<job>/RESUME.md`.

| Check | Command or method | Clean means |
|---|---|---|
| GitHub render | `bash <skill dir>/scripts/render-check.sh notes.md <owner/repo> > out.html` (creates nothing) | the nested HTML renders as expected; open the HTML |
| Tags balanced | `python3 <skill dir>/scripts/check-notes.py ... --notes f.md` | `<details>` equals `</details>`, `<dl>` equals `</dl>`, code fences are even, no literal `**` left over |
| Every PR listed | `python3 <skill dir>/scripts/check-notes.py --clone <dir> --prev <tag> --target <sha> --repo <owner/repo> --main-notes main.md` | every first-parent PR since the previous tag appears in the main notes (squash, merge-commit and rebase merges); FAIL if the range has commits but no PR was found |
| Compare link | same script with `--compare <file name>=<prev>...<new>` once per notes file | each file's one Full Changelog link is exactly its own compare |
| In-body anchors | same script | every `](#anchor)` link matches a heading in GitHub's anchor form (change it whenever a heading's wording changes) |
| Size | same script | body under 125,000 characters; each discussion comment under 65,536 |
| Hint and heading wording | same script | the hint line text equals a `## ` heading in the body |
| Docs links | `python3 <skill dir>/scripts/check-links.py notes.md --rule "<url prefix>=<docs path pattern>" --docs-clone <dir>` | every docs link and `#anchor` resolves on the docs branch |
| Samples | build each sample in a scratch project against the target | it compiles |
| Counts | recount thanks and numeric claims ("more than 20 fixes") | the numbers match |
| New contributors | `gh api` the contributor's earlier PRs | each person is truly new |
| Culture claims | if the notes mention formatting, parsing or casing, run the unit tests under tr-TR and a comma-decimal culture | the claim holds |
| Restructure | `python3 <skill dir>/scripts/faithful.py old.md new.md` | every MISSING line is explained |

Edit hygiene:

- Back up to `<job>/backups/pre-<change>/` before every edit.
- Apply edits as exact-once replacements (`<skill dir>/scripts/apply-edits.py`).
- Never re-run an insert script after human-reviewed edits: it overwrites them. Record "do not re-run" in `RESUME.md`.
