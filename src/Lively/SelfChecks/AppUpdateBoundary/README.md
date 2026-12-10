# App updater boundary self-check

Run from the repository root on x64 Windows with the .NET 9 runtime and a .NET SDK that supports the target framework.

```powershell
dotnet run --project src/Lively/SelfChecks/AppUpdateBoundary/AppUpdateBoundary.SelfCheck.csproj
```

Each passing case prints `PASS: <behavior>`. An assertion failure exits with a nonzero code.

The check injects offline release fixtures into the real updater. It verifies the repository lookup, version comparison, release and installer validation, and the manual Releases link. GitHub's latest-release endpoint already filters drafts and prereleases. The fixtures also exercise rejection inside the updater. [GitHub Releases API](https://docs.github.com/en/rest/releases/releases#get-the-latest-release)

The console project compiles the real RPC source the same way the wallpaper replacement self-check compiles internal core source. Before invoking each legacy RPC, the check verifies that its compiled body only constructs and returns a completed `Empty` response. It then calls the handler with forged updater state and an inert installer in a temporary working directory. It checks the reply, verifies that the updater was never accessed, and checks that the directory contents stayed intact.

Live GitHub requests, gRPC transport, and installer execution are outside the scope of this check.
