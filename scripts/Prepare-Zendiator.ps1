param([string]$Repository = (Join-Path $PSScriptRoot "../../zendiator"))

$ErrorActionPreference = "Stop"
$PSNativeCommandUseErrorActionPreference = $true
$revision = "97e73414e911cb1b33a1fe3973c3280ba0b07805"
$version = "2.1.0-local.97e7341"
$feed = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot "../artifacts/zendiator"))
$source = Join-Path $feed $revision
$projects = "Zendiator.Abstractions", "Zendiator", "Zendiator.AspNetCore", "Zendiator.PubSub"
$missing = @($projects | Where-Object { -not (Test-Path (Join-Path $feed "$_.$version.nupkg")) })
if (!$missing.Count) { return }
New-Item -ItemType Directory -Path $source -Force | Out-Null
git -C $Repository archive --format=zip --output="$source.zip" $revision -- src docs/icon .editorconfig Directory.Build.props global.json
Expand-Archive -LiteralPath "$source.zip" -DestinationPath $source -Force
foreach ($project in $missing) {
    dotnet pack "$source/src/$project/$project.csproj" -c Release -o $feed "-p:Version=$version" -p:EnableSourceControlManagerQueries=false -p:EnableSourceLink=false
}
