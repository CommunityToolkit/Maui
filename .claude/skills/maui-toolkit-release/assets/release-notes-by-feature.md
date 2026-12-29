<!--
Skeleton of a release body in the by-feature layout. Delete every comment before use.
Title and tag come from the profile, for example title "v<X.Y.Z>: <Headline>", tag "<X.Y.Z>".
Secondary packages use the same shape, shorter.
-->

<A catchy, fun celebration line>   <!-- new for each release, never a copy of an earlier one; for a small release, one summary sentence -->

(Scroll down to see Updates, Bug Fixes and Breaking Changes by Feature)   <!-- plain text, NOT a link: GitHub does not scroll to anchors in release bodies. Name only what the release has: no breaking changes, drop "Breaking Changes"; no new APIs, drop "Updates"; only fixes: "Bug Fixes by Feature". -->

<2 or 3 sentences: lead with the biggest change; thank contributors>

- **`FeatureA`** <short phrase>   <!-- one bullet per highlight, most important first -->
- **`FeatureB`** <short phrase>

<Multi-package repos: link the sibling releases, and say their bug fixes, new APIs and breaking changes are also listed here.>

<Major release: "This is a major release: it requires <minimum>, and it has breaking changes. See [<by-feature heading>](#<heading anchor>) below.">

### `FeatureA` is now stable   <!-- one ### per highlight; no emoji in headings -->

Thanks to @<author>, <what it does in 2 to 4 sentences>.

**Sample.cs**

```csharp
// a short sample that compiles against the target
```

Learn more: <docs url>

## Updates, Bug Fixes and Breaking Changes by Feature

Each feature below lists its new APIs, bug fixes and breaking changes.
<One sentence on why code or setup may need to change, and where to look.>

<details><summary>All packages: breaking changes</summary>   <!-- first, always -->

<dl><dd>

Docs: [<page>](<docs url>)

<details><summary>Setup</summary>

- **<Bold one-line lead>** <facts> (#<PR>).
  - What to do: <exact change; a code block when useful>

</details>

<details><summary>Smaller changes</summary>

- **<lead>** (#<PR>). <one or two sentences>

</details>

</dd></dl>

</details>

<details><summary>FeatureA: new APIs, bug fixes, breaking changes</summary>   <!-- one per feature, alphabetical; the summary lists only what is inside -->

<dl><dd>

Docs: [FeatureA](<docs url>)

<details><summary>New APIs</summary>

- `NewType.NewMember`: <what it does> (#<PR>). Thanks to @<author>!

</details>

<details><summary>Bug fixes</summary>   <!-- only differences a user of the LAST release can see -->

- <Platform>: <what no longer happens, in user terms> (#<PR>, fixes #<issue>). Thanks to @<author>!

</details>

<!-- also as needed: <details><summary>API</summary>, <summary>Behavior</summary>, <summary>Setup</summary>, <summary>Smaller changes</summary> -->

</dd></dl>

</details>

## What's Changed
* <PR title> by @<author> in https://github.com/<owner>/<repo>/pull/<n>   <!-- merge order; every non-housekeeping PR -->

### Housekeeping
* <bot, dependency, CI, test-only and build PRs, same format>

## New Contributors
* @<login> made their first contribution in https://github.com/<owner>/<repo>/pull/<n>   <!-- main notes only; check each is truly new -->

**Full Changelog**: https://github.com/<owner>/<repo>/compare/<previous tag>...<new tag>

<footer line from the maintainer's preferences>
