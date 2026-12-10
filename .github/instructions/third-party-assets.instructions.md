---
applyTo: 'samples/**,THIRD-PARTY-NOTICES.txt'
---

# Verify third-party assets

Apply the [contributor policy](../../CONTRIBUTING.md#third-party-assets-in-the-sample-app) when adding, replacing or reviewing a third-party asset.

1. **Identify the exact asset.** Use the PR diff to find new or replaced binary and companion files. Locate the original publisher and pin the upstream release, revision or immutable artifact URL. For an unchanged binary, compare SHA-256 against the publisher's checksum or compute it from the exact upstream file, extracting the matching member if it ships in an archive. For derived assets, verify the source artifact and record the conversion or edits, with checksums for both artifacts when available. If the upstream artifact cannot be inspected, report identity as unverified.
2. **Verify the terms for those bytes.** Read the publisher's licence, model card or release terms for that artifact and revision. Check that the terms permit the intended redistribution and any modifications. Check pretrained weights, companion files such as labels, and any upstream materials incorporated in a conversion individually. A checksum establishes identity. A code licence or a sidecar supplied in the PR alone provides insufficient evidence of coverage for a separately published artifact.
3. **Compare the notices.** Check the submitted licence text, copyright and applicable upstream NOTICE or attribution against the authoritative copies. Flag missing or altered material and record provenance and changes in the root notices. For the sample, check where required notices ship and state whether a published package was inspected.
4. **Report the evidence.** For each asset, give the pinned source, checksum comparison or derivation evidence, the applicable terms and their source, and any missing notice or package check. Flag mismatches, unclear rights or unavailable upstream evidence for maintainers before approval. If an automated check only validates a checksum or the presence of a notice, report only that result.
