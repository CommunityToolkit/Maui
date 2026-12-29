---
schema: "1"
---

# Personal preferences for publish-a-release

Never commit this file.

- opener: Hi <first name>! This is <maintainer>'s <agent>.
- opener-without-addressee: This is <maintainer>'s <agent>.
- footer: 🤖 Generated with help from [<agent>](<agent link>) (<model>)
- ask: before-every-write
- questions: numbered, in one chat message
- work-folder: <a persistent folder, never a temporary one>
- roles:
  - judgment: <model>
  - drafter: <model>
  - independent checker: <model>
  - command runner: <model>
- commit-in-checkout: ask
- docs-fork: <your fork of the docs repo, or none>
- standing-permissions: <free text, or none>
