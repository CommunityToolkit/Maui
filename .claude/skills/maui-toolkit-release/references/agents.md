# Agents

The playbook is agent-neutral. Facts below are dated 2026-12 and sourced from each tool's documentation; the process was run end to end with Claude Code in December 2026, and this skill's scripts were tested on that round's data. Other agents are untested.

## Where skills load

- Claude Code: `.claude/skills/<name>/` (project) and `~/.claude/skills/<name>/` (personal).
- GitHub Copilot (CLI, VS Code, cloud agent): `.github/skills`, `.claude/skills`, `.agents/skills`; personal `~/.copilot/skills` and `~/.agents/skills`.
- Codex: `.agents/skills` and `~/.agents/skills`; it also reads `AGENTS.md`.
- `gh skill install --agent <host>` can install into about 50 hosts.

A repo that vendors the skill adds one pointer line to `AGENTS.md`, so agents that read only that file find it. Avoid symlinks between skill folders: Windows checkouts without `core.symlinks` turn them into plain files, and a second copy drifts.

## Roles

- Judgment: design, classification, final review.
- Drafter: writes the notes and docs edits, and applies a reviewer's written findings. Always followed by an independent check.
- Independent checker: verifies from raw evidence, in a separate context from the drafter.
- Command runner: builds, tests, watchers, polling. It needs no judgment.

Preferences map each role (judgment, drafter, independent checker, command runner) to a model.

## Parallel work

Per-PR batches, independent checkers and docs batches can run in parallel. The rules are the same either way. Without subagents, run the batches one after another.

## Waiting

The watch scripts return within about 4.5 minutes with a status, so an agent checks in instead of blocking. A cheap model or a plain shell loop can own the waiting. Never hold an expensive agent in a long wait.

## Permission prompts

Posting, closing, creating releases and pushing are write actions. Ask the maintainer and quote the exact command. Never work around a block.

## Subagents that cannot write files

Some subagents cannot write files. They return their result as text, and the main agent saves it.

## Long rounds

Keep `RESUME.md` current, so any agent can continue after a crash or a usage-limit stop. After a stop, read it first, check what is running (watchers, CI runs), then relaunch only the unfinished work.
