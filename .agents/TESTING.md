# Verification and Testing Commands

Run checks for the modified area at the end of a task. Run at most 1–2 tests concurrently, and always stop any launched processes after verification.

## YAML / FTL

- Lint prototypes and localization:
  `dotnet run --project Content.YAMLLinter/Content.YAMLLinter.csproj --no-build`
- Build the linter first if needed:
  `dotnet build Content.YAMLLinter/Content.YAMLLinter.csproj --configuration Release --no-restore /m`

## C# Build

- Modified project (Debug):
  `dotnet build <path/to/project.csproj> --configuration Debug`
- CI / strict check (Release):
  `dotnet build <path/to/project.csproj> --configuration Release --no-restore /m`

## Client Runtime & IL Verification

- Launch the client and stop the process once verified:
  `dotnet run --project Content.Client/Content.Client.csproj`
  (or with `--configuration Tools`)

## Automated Tests

- Single test:
  `dotnet test Content.IntegrationTests/Content.IntegrationTests.csproj --configuration DebugOpt --no-build --filter "FullyQualifiedName~GravityGridTest"`
- Unit or integration test project:
  `dotnet test Content.Tests/Content.Tests.csproj --configuration DebugOpt --no-build`
  `dotnet test Content.IntegrationTests/Content.IntegrationTests.csproj --configuration DebugOpt --no-build`
- Full solution:
  `dotnet test SpaceStation14.slnx --configuration DebugOpt --no-build`

## Publish

- Package release build:
  `dotnet publish Content.Packaging/Content.Packaging.csproj --configuration Release -r win-x64`
  (or `-p:PublishProfile=<ProfileName>`)
