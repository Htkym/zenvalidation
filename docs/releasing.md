# Verify and publish ZenValidation NuGet packages

Normal pull requests and pushes to `main` run [CI](../.github/workflows/ci.yml) on Ubuntu.
Only a successful `main` push produces a release artifact. Creating a version tag starts [publish-nuget.yml](../.github/workflows/publish-nuget.yml).
The publishing job downloads that artifact and never rebuilds it.

## Verify a release candidate locally

Use the SDK in `global.json`, the .NET 10 runtime, Python 3.10 or later, PowerShell 7 and the [Native AOT prerequisites](https://learn.microsoft.com/dotnet/core/deploying/native-aot/).
Run these commands from a clean checkout. Use a new output directory if you still have packages from another version.

```powershell
$env:CI = "true"
python scripts/check-docs.py
dotnet build ZenValidation.slnx -c Release
dotnet test --solution ZenValidation.slnx -c Release --no-build
dotnet pack ZenValidation.slnx -c Release --no-build -o artifacts/release
python scripts/verify-packages.py artifacts/release
pwsh -NoProfile -File scripts/Test-Packages.ps1
```

The two adapters use Zendiator 2.2.0 and Zendiator.PubSub 2.2.0 from nuget.org.
The verifier checks all six runtime packages and their portable PDB symbol packages against the version and Git commit.
It checks package-specific READMEs, generator and MSBuild assets, dependencies and Source Link. It writes `SHA256SUMS` in dependency order.
The consumer checks use a local NuGet source for `ZenValidation*`, a separate cache and no project references.
They restore the core, mediator and topic examples separately and reject unexpected dependencies.
They also run the web tests, code actions and both Native AOT samples on .NET 10 and 11.
The editor package contains only Roslyn assets and has no separate symbol package.
Check the combined sample for both the send checksum and the topic delivery count on each framework.

## Configure NuGet Trusted Publishing

1. On nuget.org, sign in as the publisher and confirm permission to publish all seven [package IDs](../README.md#nuget-packages).
2. Check the [Trusted Publishing policy](https://learn.microsoft.com/en-us/nuget/nuget-org/trusted-publishing) for owner `Htkym`, repository `zenvalidation` and workflow file `publish-nuget.yml`. Leave the environment blank. For 0.3.0, allow the new ID `ZenValidation.CodeFixes` and updates to the six runtime packages.
3. In GitHub, set the Actions repository variable `NUGET_USER` to that account's nuget.org username. Use the profile name shown on nuget.org.
4. Check the policy status and validity window before the first publish. The workflow uses GitHub OIDC and a short-lived key.

## Publish an approved version

1. Set `Version` in [Directory.Build.props](../Directory.Build.props) and review the package READMEs and public dependencies.
2. Merge the approved release changes. Wait for the `push` run of `ci.yml` on that exact `main` commit.
3. Confirm the run has a `nuget-<commit>-<attempt>` artifact containing seven `.nupkg` files, six `.snupkg` files and `SHA256SUMS`. If it expired, rerun the original `main` CI run before tagging.
4. Create and push a new tag named `v` followed by the version on that commit. For version `0.3.0` the tag is `v0.3.0`.
5. Check the publish run and verify each version on nuget.org. Restore from the public feed with a fresh package cache to test discovery.

The tag must still resolve to the current `main` commit. The latest push CI for that commit must have succeeded.
The publisher verifies the downloaded checksums before logging in. It pushes Abstractions first, followed by the core and its integrations.
The [NuGet CLI sends matching symbol packages](https://learn.microsoft.com/en-us/nuget/create-packages/symbol-packages-snupkg) alongside the packages.

A release can stop after some packages have been accepted. Check which IDs and versions reached nuget.org before resuming.
Keep the verified artifacts for any remaining uploads.
