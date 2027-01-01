# Verification and Testing Commands

Run checks for the modified area at the end of a task. Run at most 1–2 tests concurrently, and always stop any launched processes after verification.

Build with `-clp:ErrorsOnly`, then run and test with `--no-build`. Otherwise a full build prints about a thousand old warnings.

## YAML / FTL

- Lint prototypes and localization:
  `dotnet run --project Content.YAMLLinter/Content.YAMLLinter.csproj --no-build`
- Build the linter first if needed:
  `dotnet build Content.YAMLLinter/Content.YAMLLinter.csproj --configuration Release --no-restore /m -clp:ErrorsOnly`

## C# Build

- Modified project (Debug):
  `dotnet build <path/to/project.csproj> --configuration Debug -clp:ErrorsOnly`
- CI / strict check (Release):
  `dotnet build <path/to/project.csproj> --configuration Release --no-restore /m -clp:ErrorsOnly`

## Startup Check

Run after any C# change, before pushing. It takes a few seconds and does not launch the game:

```bash
dotnet build Content.Client/Content.Client.csproj -clp:ErrorsOnly
dotnet run Tools/_sunrise/check_startup.cs
```

- Duplicate subscriptions are searched in the sources, no build is needed for that part.
- The sandbox check is the engine's own `AssemblyTypeChecker` (`res.typecheck`), run on `bin/Content.Client`. It covers `Content.Shared` and `Content.Client` and refuses to run on outdated assemblies.

Typical sandbox violations. All of them compile:

| Forbidden in `Content.Shared` and `Content.Client` | Write instead |
| --- | --- |
| `List<T> x = ["a", "b"]`: compiles to `CollectionsMarshal.SetCount` | `new() { "a", "b" }`. Empty `[]`, arrays and `HashSet` are fine |
| Method or property returning `Span<T>` or `ReadOnlySpan<T>` | Take the span as a parameter, or return an array |
| `ref` return from a block body | Expression body: `=> ref _data[index]` |
| `System.IO.File`, `Process`, `HttpClient`, most of `System.Reflection` | Engine API: `IResourceManager`, `IReflectionManager`; or move the code to `Content.Server` |

The full list of allowed API is in `RobustToolbox/Robust.Shared/ContentPack/Sandbox.yml`. Never edit it: it belongs to the engine.

## Warnings in Your Lines

The build writes all warnings to a file, the script prints only those in the lines you changed:

```bash
dotnet build Content.Server/Content.Server.csproj -clp:ErrorsOnly "-flp:logfile=build.log;warningsonly;encoding=utf-8" "-p:CustomAfterMicrosoftCommonTargets=$PWD/Tools/_sunrise/ci/code_style/build_warnings.targets"
python Tools/_sunrise/ci/code_style/check_build_warnings.py --log build.log --base upstream/master
```

- Do not read `build.log` itself.
- For client code build `Content.Client` the same way.
- Projects that were already up to date are missing from the log. Add `--no-incremental` to include them.

## Client Runtime

- Launch the client and stop the process once verified:
  `dotnet run --project Content.Client/Content.Client.csproj --no-build`
  (or with `--configuration Tools`)

## Automated Tests

- Single test:
  `dotnet test Content.IntegrationTests/Content.IntegrationTests.csproj --configuration DebugOpt --no-build --filter "FullyQualifiedName~GravityGridTest"`
- Unit or integration test project:
  `dotnet test Content.Tests/Content.Tests.csproj --configuration DebugOpt --no-build`
  `dotnet test Content.IntegrationTests/Content.IntegrationTests.csproj --configuration DebugOpt --no-build`
- Full solution:
  `dotnet test SpaceStation14.slnx --configuration DebugOpt --no-build`

## Before a PR

Run the scripts that CI uses. They print only findings in changed lines:

```bash
python Tools/_sunrise/ci/code_style/check_code_style.py --base upstream/master
python Tools/_sunrise/ci/code_style/check_unused.py --base upstream/master
python Tools/_sunrise/ci/code_style/check_locale.py --base upstream/master --wizden wizden/master
python Tools/_sunrise/ci/code_style/check_pr.py --base upstream/master --wizden wizden/master
```

- The first one needs `pip install ast-grep-cli==0.51.4`. New files must be added to git, `check_pr.py` sees commits only.
- Then compare the diff with [fork-maintainers.md](skills/ss14-pr-review/references/fork-maintainers.md). Do not load the rest of `ss14-pr-review`: it is meant for reviewing.

## Publish

- Package release build:
  `dotnet publish Content.Packaging/Content.Packaging.csproj --configuration Release -r win-x64 -clp:ErrorsOnly`
  (or `-p:PublishProfile=<ProfileName>`)
