# Repository Agent Instructions

Always-on rules for `sunrise-station`. Subsystem skills live in `.agents/skills/<skill-name>/SKILL.md` (bridges in `.claude/skills`, `.cursor/skills`, `.github/skills`; policy in `.agents/skills/AUTHORING_POLICY.md`).

## Skills & Working Notes

- **Progressive Disclosure**: Load only skills from `.agents/skills` whose `description` matches the touched subsystem or task. Include needed skills in plans.
- For large research or multi-step edits, keep a temporary notes file and delete it before finishing.
- If a task needs more than about 2000 changed lines, propose how to split it into several PRs before starting.

## Sunrise Fork & Upstream Markers

- Active fork prefix: `Sunrise`, fork folder: `_Sunrise`, new fork prototype ID prefix: `Sunrise*`.
- Keep only minimal hooks with `Sunrise edit` / `Sunrise added` markers in vanilla files; place new features in `_Sunrise` (preserve local structure in `_Starlight`, `_RMC14`, `_Fish`, `_Afterlight`, `_FarHorizons`).
- No markers in `ru-RU` FTL: new fork strings go to `_strings/_sunrise`, `ent-*` keys to `_prototypes` by the prototype path (entities of other forks may stay in `_prototypes/_sunrise`), a vanilla translation is corrected in place.
- Read `ss14-upstream-maintenance` before editing vanilla/inherited files or adding fork content.

## C# Invariants & Documentation

- Interactions must follow `OnEvent -> TryDo -> CanDo -> Do` (`CanDo` must not mutate component state).
- Feedback to a player action (popup, sound, verb, `DoAfter`, `CanDo` checks) belongs in `Content.Shared`, otherwise it is not predicted. A popup, sound, or `GetVerbsEvent` handler in `Content.Server` is allowed only when the client cannot predict it: state why in a `// Server-only: ...` comment (a verb handler that checks admin rights needs none). Read `ss14-prediction` before adding one.
- Declare `EntityQuery<T>` via `[Dependency]` only in `EntitySystem` / `GameRuleSystem` (never in commands, HTN operators, UI, overlays, or helpers), and do not mix it with `EntityQueryEnumerator`.
- Subscribe with `[SubscribeLocalEvent]` or `[SubscribeNetworkEvent]` on the handler. A call in `Initialize()` is only for what attributes do not support: generics, lambdas, a base event type, `Subs.*`. Only one subscription per component and event may exist on each side: search the repository for the pair first. Read `ss14-events` before adding one.
- A class with `[Dependency]` fields must be `partial`, and the fields must not be `readonly`.
- At most six conditions in one `if`: split a longer one into early returns grouped by meaning or into a named method. Omit braces of a loop only when its body is a single line.
- No `internal` in `_Sunrise`: use `private` or `public`.
- Add nothing for the future: a new event needs a subscriber, a `DataField` needs code that reads it, a method needs a caller. Do not check for what cannot happen, such as `float.IsFinite` on a prototype value, unless the field allows infinity, or `IsQueuedForDeletion` next to `TerminatingOrDeleted`; validate data that comes from the client.
- Do not use `Timer.Spawn`: store the time and check it in `Update()`. Use `try/finally` only to release a resource or with a `// Try-finally: ...` comment.
- UI: styles live in `_Sunrise/Sheetlets` and `SunriseStyleClass`, controls clean up in `ExitedTree()` and never in `Dispose()`, BUI data comes from component state. Read `ss14-ui-xaml` and `ss14-ui-bui` before writing UI.
- Read `ss14-ecs-systems` when writing or modifying C# systems or components.
- Write comments, XML docs, and marker reason phrases in `_Sunrise` and `Sunrise edit`/`added` blocks in Russian; keep upstream comments, logs, identifiers, APIs, loc-keys, and canonical markers in English; use `"спонсор"` (not `donor`/`donator`) for `Sponsor*`.
- Write `<summary>` for a private method only when its name does not explain it. Read `ss14-documentation-writing` when documenting C#, SWSL, YAML, or FTL.

## Verification

- Verify changed areas at the end (run at most 1–2 tests at a time, and stop any launched processes).
- After changing C#, build the client and run `dotnet run Tools/_sunrise/check_startup.cs`. It finds duplicate subscriptions and code forbidden by the client sandbox: both compile, but crash the game at startup.
- Build with `-clp:ErrorsOnly`: a full build prints about a thousand old warnings.
- Fix compiler warnings in the lines you changed and remove `using` directives that became unused. `check_build_warnings.py` lists only those.
- Do not add tests by default. Add one only if the user asks, if a fixed bug would come back unnoticed, or if the rule is expensive to check by hand. Never test copied numbers, that a prototype from YAML exists, or engine behavior. Read `ss14-tests-authoring` before adding one.
- Before opening a PR, follow `Before a PR` in `.agents/TESTING.md`. Read `ss14-pr-review` only to review a PR or a diff.
- Read `.agents/TESTING.md` before running build, lint, client, test, or publish commands.
