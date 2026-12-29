# Screenshots of new features

Before release, run each headline new feature once on a real target and look at it. A docs screenshot that is hard to read can point to a real bug: in one round it led to two fix PRs before release.

## Capture

| Target | Command |
|---|---|
| iOS simulator | `xcrun simctl io <udid> screenshot <file>` |
| Android emulator | `adb exec-out screencap -p > <file>` |
| macOS or Mac Catalyst window | `screencapture -l <window id> <file>` |
| Windows | a capture script on the machine or VM |
| Web | a headless browser |

- Navigate to the page by route or deep link: `xcrun simctl openurl <udid> <url>`, `adb shell am start -a android.intent.action.VIEW -d <url>`, or a launch argument. If the sample has none, add one in a PR first.
- Prefer headless simulators and emulators. Capture light and dark themes when the feature is themed. Crop to the control.

## Host the images

Commit the images in the combined docs PR (for example under the docs repo's media folder) and link them from the notes by the commit's raw URL:

`https://raw.githubusercontent.com/<docs repo>/<commit sha>/<image path>`

- Push the images and open the docs PR (draft is fine) before the releases are created; the link works from then on. Linking by commit SHA keeps the image the same if the branch moves.
- Use the docs repo in the URL even when the PR comes from a fork: the PR keeps its commits there after the fork branch is deleted.
- The first time, test the links before creating the releases: `curl -sI <url>` shows `200` and an `image/` content type, and the images show in the `render-check.sh` output opened in a browser. After creating the releases, look at them in the release and the discussion.
- If a link does not render, fall back to an image folder in the code repo linked at the target SHA, or ask the maintainer to drag the images into the release editor.
