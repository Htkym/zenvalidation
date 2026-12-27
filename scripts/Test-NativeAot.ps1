param(
    [string]$RuntimeIdentifier = $(if ($IsWindows) { "win-x64" } else { "linux-x64" }),
    [string]$SamplesPath = (Join-Path $PSScriptRoot "../samples")
)

$ErrorActionPreference = "Stop"
$PSNativeCommandUseErrorActionPreference = $true
$root = Split-Path $PSScriptRoot
$flags = @("-c", "Release", "-r", $RuntimeIdentifier, "-p:TreatWarningsAsErrors=true", "-p:IlcTreatWarningsAsErrors=true", "-p:ILLinkTreatWarningsAsErrors=true")
if ($IsWindows) {
    $where = Join-Path ${env:ProgramFiles(x86)} "Microsoft Visual Studio/Installer/vswhere.exe"
    $vs = & $where -latest -prerelease -products "*" -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
    if (!$vs) { throw "Install MSVC x64 and the Windows SDK." }
    if (!$env:VCToolsInstallDir) {
        $env:Path = "$env:SystemRoot\System32;$env:SystemRoot;$env:ProgramFiles\dotnet;$PSHOME"
        Import-Module "$vs/Common7/Tools/Microsoft.VisualStudio.DevShell.dll"
        Enter-VsDevShell -VsInstallPath $vs -SkipAutomaticLocation -DevCmdArguments "-arch=x64 -host_arch=x64" | Out-Null
    }
    if ((Get-Command link.exe -CommandType Application).Source -notlike "*\VC\Tools\MSVC\*") { throw "Expected the MSVC linker." }
    $flags += "-p:IlcUseEnvironmentalTools=true"
}

foreach ($sample in "ZenValidation.AotSmoke", "ZenValidation.Zendiator.AotSmoke") {
    $name = if ($IsWindows) { "$sample.exe" } else { $sample }
    foreach ($tfm in "net10.0", "net11.0") {
        $destination = Join-Path $root "artifacts/aot-smoke/$RuntimeIdentifier/$tfm/$sample"
        dotnet publish "$SamplesPath/$sample/$sample.csproj" @flags -f $tfm -o $destination
        & (Join-Path $destination $name) --verify
    }
}
