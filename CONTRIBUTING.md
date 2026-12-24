# Contributing

## Commit messages

This repo uses [Conventional Commits](https://www.conventionalcommits.org/):

```
<type>(<optional scope>): <short imperative summary>

<optional body: what changed and why>
```

Types:

| Type | Use for |
| --- | --- |
| `init` | the very first commit |
| `feat` | a new feature or user-visible capability |
| `fix` | a bug fix |
| `style` | look and layout (no behaviour change) |
| `perf` | speed or smoothness improvements |
| `refactor` | code changes that don't change behaviour |
| `docs` | README, guides, comments |
| `test` | adding or changing tests |
| `build` | build, packaging and tooling |
| `ci` | GitHub workflows and repository automation (`.github/workflows/`, `dependabot.yml`) |
| `chore` | everything else (version bumps, housekeeping) |

Scopes in use: `release`, `readme`, or the part of SAM changed (`picker`, `game`, `scheduler`, `theme`).
Keep the subject lowercase, under ~72 characters, without a trailing full stop.
Write in British English (behaviour, colour, licence) and dates as 1 December 2026.

## Pull requests

Open a pull request against `master` and fill in the template: summary, changed files, why, impact and testing.
Tick only the checks you actually ran.

Pull requests are squash-merged, so the title becomes the commit message and the line in the release notes: write it as
a Conventional Commit too. Keep a bug fix in its own `fix:` pull request, so the notes list it under Fixes.

## Before committing

Run the same checks as CI:

```
dotnet build SAM.sln -c Release -p:Platform=x86 -p:TreatWarningsAsErrors=true -nologo
dotnet run --project SAM.Tests/ScheduleTests.csproj -c Release
```

## Build output

Everything a build or package step makes goes in `dist/` at the repository root, which Git ignores:

| Path | Contents |
| --- | --- |
| `dist/SteamAchievementManager/` | the portable SAM folder, ready to run |
| `dist/SteamAchievementManager-Debug/` | a debug build |
| `dist/` | the release zip and its checksum |

## Releases

Releases are made by `.github/workflows/release.yml` on each push to `master` that changes `SAM.API`, `SAM.Game`, `SAM.Picker`, `SAM.UI` or `SAM.sln`.
The major and minor version come from `<Version>` in `SAM.Picker/SAM.Picker.csproj`; the patch number is one more than
the latest matching tag. The release notes are grouped from these commit types since the previous tag.
