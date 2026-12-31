# Repository Agent Instructions

Always-on rules for `sunrise-station`. Subsystem skills live in `.agents/skills/<skill-name>/SKILL.md` (bridges in `.claude/skills`, `.cursor/skills`, `.github/skills`; policy in `.agents/skills/AUTHORING_POLICY.md`).

## Skills & Working Notes

- **Progressive Disclosure**: Load only skills from `.agents/skills` whose `description` matches the touched subsystem or task. Include needed skills in plans.
- For large research or multi-step edits, keep a temporary notes file and delete it before finishing.

## Sunrise Fork & Upstream Markers

- Active fork prefix: `Sunrise`, fork folder: `_Sunrise`, new fork prototype ID prefix: `Sunrise*`.
- Keep only minimal hooks with `Sunrise edit` / `Sunrise added` markers in vanilla files; place new features in `_Sunrise` (preserve local structure in `_Starlight`, `_RMC14`, `_Fish`, `_Afterlight`, `_FarHorizons`).
- Read `ss14-upstream-maintenance` before editing vanilla/inherited files or adding fork content.

## C# Invariants & Documentation

- Interactions must follow `OnEvent -> TryDo -> CanDo -> Do` (`CanDo` must not mutate component state).
- Feedback to a player action (popup, sound, `DoAfter`, `CanDo` checks) belongs in `Content.Shared`, otherwise it is not predicted. A popup or sound in `Content.Server` is allowed only when the client cannot predict the event: state why in a `// Server-only: ...` comment. Read `ss14-prediction` before adding one.
- Declare `EntityQuery<T>` via `[Dependency]` only in `EntitySystem` / `GameRuleSystem` (never in commands, HTN operators, UI, overlays, or helpers), and do not mix it with `EntityQueryEnumerator`.
- Read `ss14-ecs-systems` when writing or modifying C# systems or components.
- Write comments, XML docs, and marker reason phrases in `_Sunrise` and `Sunrise edit`/`added` blocks in Russian; keep upstream comments, logs, identifiers, APIs, loc-keys, and canonical markers in English; use `"спонсор"` (not `donor`/`donator`) for `Sponsor*`.
- Read `ss14-documentation-writing` when documenting C#, SWSL, YAML, or FTL.

## Rider MCP

- When Rider MCP is available, prefer it over shell/grep for navigation, reading, inspections (`get_file_problems`), and refactoring; never use its terminal, run-config, or project-module/dependency tools.

## Verification

- Verify changed areas at the end (run at most 1–2 tests at a time, and stop any launched processes).
- Read `ss14-pr-review` when reviewing a PR or preparing one for review.
- Read `.agents/TESTING.md` before running build, lint, client, test, or publish commands.
