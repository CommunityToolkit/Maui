# Release notes format

The recommended layout is by feature, because no user uses every feature. The profile may choose another. The skeleton is [assets/release-notes-by-feature.md](../assets/release-notes-by-feature.md).

## By-feature layout, in order

1. Opening line: a catchy, fun celebration written fresh for each release, never a copy of an earlier one. A small or secondary release may open with a one-sentence summary instead.
2. Hint line, plain text: `(Scroll down to see <heading text>)`. Never an anchor link: GitHub does not scroll to anchors in release bodies.
3. Intro paragraph that leads with the biggest change, then a bullet per highlight. Multi-package repos: link the sibling releases and say the siblings' changes are also listed here. For a major release, say so and state the new minimum.
4. One `### ` heading per highlight, most important first, no emoji in headings. Each has thanks to the author, 2 to 4 sentences, a short sample that compiles against the target (file name in bold above the fence), and a docs link.
5. The by-feature section, `## Updates, Bug Fixes and Breaking Changes by Feature`. Two lead lines, then:
   - the "All packages" `<details>` first (changes that affect every feature);
   - one `<details>` per feature, alphabetical. Its summary names only what is inside (`Feature: new APIs, bug fixes`);
   - inside each: `<dl><dd>`, a `Docs:` line, then nested `<details>` for New APIs, Bug fixes, API, Behavior, Setup and Smaller changes, closed with `</dd></dl>` and `</details>`;
   - a blank line around every HTML tag, so GitHub renders the markdown inside.
6. `## What's Changed`: `* <PR title> by @<author> in <PR url>`, in merge order. The main notes list every non-housekeeping PR of all packages.
7. `### Housekeeping`: bots, dependency updates, CI, test-only and build infrastructure.
8. `## New Contributors`: main notes only. Check each person is truly new.
9. `**Full Changelog**: <compare url>`, a blank line, then the footer.

## Heading wording rule

The by-feature heading and the hint line name only what the release has:

| Release has | Heading |
|---|---|
| new APIs, fixes and breaking changes | Updates, Bug Fixes and Breaking Changes by Feature |
| no breaking changes | Updates and Bug Fixes by Feature |
| no new APIs | Bug Fixes and Breaking Changes by Feature |
| only fixes | Bug Fixes by Feature |

The hint line uses the same words.

## Bullet formats

- Fix: `- Platform: what no longer happens, in user terms (#PR, fixes #issue). Thanks to @author!`
- Breaking item: `- **Bold one-line lead** (#PR).` Then sub-bullets: the new behavior, the old behavior with its version, and `What to do: ...` with a docs link.

## Writing rules

- Lead with the change. Short sentences. Plain words. Real class, member and platform names.
- No invented jargon, no internal labels, no emoji in headings.
- Only differences a user of the last release can see.
- Recount thanks and numbers in the intro at every late merge.

## Alternatives

- Flat layout: Breaking Changes, then New APIs, then Bug fixes, then What's Changed.
- GitHub's generated notes are the minimum: use them only when the profile says so.
