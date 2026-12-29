param(
    [string]$PackagesDirectory = (Join-Path $PSScriptRoot "../artifacts/release"),
    [string]$RuntimeIdentifier = $(if ($IsWindows) { "win-x64" } else { "linux-x64" })
)

$ErrorActionPreference = "Stop"
$PSNativeCommandUseErrorActionPreference = $true
$root = Split-Path $PSScriptRoot
$feed = (Resolve-Path $PackagesDirectory).Path
$version = ([xml](Get-Content "$root/Directory.Build.props" -Raw)).Project.PropertyGroup.Version
$hash = (Get-FileHash "$feed/SHA256SUMS").Hash.Substring(0, 16)
$work = (New-Item -ItemType Directory -Path "$root/artifacts/package-tests/$hash" -Force).FullName
$escapedFeed = [Security.SecurityElement]::Escape($feed)
@"
<configuration>
  <packageSources>
    <clear />
    <add key="candidate" value="$escapedFeed" />
    <add key="nuget.org" value="https://api.nuget.org/v3/index.json" />
  </packageSources>
  <packageSourceMapping>
    <packageSource key="candidate"><package pattern="ZenValidation*" /></packageSource>
    <packageSource key="nuget.org"><package pattern="*" /></packageSource>
  </packageSourceMapping>
</configuration>
"@ | Set-Content "$work/NuGet.Config"
@'
<Project>
  <PropertyGroup>
    <RestorePackagesPath>$(MSBuildThisFileDirectory)cache</RestorePackagesPath>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
    <TreatWarningsAsErrors>true</TreatWarningsAsErrors>
    <AllowUnsafeBlocks>false</AllowUnsafeBlocks>
  </PropertyGroup>
</Project>
'@ | Set-Content "$work/Directory.Build.props"
"<Project />" | Set-Content "$work/Directory.Build.targets"

function Test-Example([string]$Package, [string]$Document, [string]$Expected, [string[]]$ExcludedPackages) {
    $app = (New-Item -ItemType Directory -Path "$work/$Package" -Force).FullName
    $code = [regex]::Match((Get-Content "$root/$Document" -Raw), '(?s)```csharp\r?\n(.*?)```').Groups[1].Value
    $code | Set-Content "$app/Program.cs"
    $di = if ($Package -in "ZenValidation.Zendiator", "ZenValidation.Zendiator.PubSub") {
        @'
    <PackageReference Include="Microsoft.Extensions.DependencyInjection" Version="10.0.0" Condition="'$(TargetFramework)' == 'net10.0'" />
    <PackageReference Include="Microsoft.Extensions.DependencyInjection" Version="11.0.0" Condition="'$(TargetFramework)' == 'net11.0'" />
'@
    }
    @"
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFrameworks>net10.0;net11.0</TargetFrameworks>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="$Package" Version="$version" />
$di
  </ItemGroup>
</Project>
"@ | Set-Content "$app/Example.csproj"
    foreach ($tfm in "net10.0", "net11.0") {
        $result = dotnet run --project "$app/Example.csproj" -c Release -f $tfm
        if (!($result -match $Expected)) { throw "$Package on $tfm returned $result" }
        Write-Host "$Package on $tfm passed"
    }
    $libraries = (Get-Content "$app/obj/project.assets.json" -Raw | ConvertFrom-Json -AsHashtable).libraries.Keys
    foreach ($excluded in $ExcludedPackages) {
        $unexpected = $libraries -like "$excluded/*"
        if ($unexpected) { throw "$Package restored an unrelated package: $unexpected" }
    }
    if (Get-ChildItem "$app/obj" -Recurse -Filter ZenValidationPlan.md) { throw "Unexpected validation plan for $Package" }
    if ($Package -eq "ZenValidation") {
        if (Get-ChildItem "$app/obj" -Recurse -Filter ZenValidation.Plan.g.cs) { throw "Default build emitted source" }
        dotnet build "$app/Example.csproj" -c Release --no-restore -p:ZenValidationEmitPlan=true
        foreach ($path in "obj/ZenValidationPlan.md", "obj/Release/net11.0/ZenValidationPlan.md") {
            if (!(Select-String -LiteralPath "$app/$path" -SimpleMatch "Quantity" -Quiet)) { throw "Missing validation plan at $path" }
        }
        dotnet clean "$app/Example.csproj" -c Release
        if (Get-ChildItem "$app/obj" -Recurse -Filter ZenValidationPlan.md) { throw "Stale validation plan" }
        New-Item -ItemType Directory -Path "$app/Generated/Client/Models" -Force | Out-Null
        "internal sealed class ClientDto;" | Set-Content "$app/Generated/Client/Models/ClientDto.cs"
        "internal sealed record RequestBody(ClientDto Data);" | Set-Content "$app/RequestBody.cs"
        dotnet build "$app/Example.csproj" -c Release -f net10.0 --no-restore -p:CompilerGeneratedFilesOutputPath=Generated
    }
}

function Copy-PackageConsumer([string]$Source, [string[]]$Packages) {
    $name = Split-Path $Source -Leaf
    $app = (New-Item -ItemType Directory -Path "$work/$name" -Force).FullName
    Copy-Item "$root/$Source/*.cs" -Destination $app
    $project = [xml](Get-Content "$root/$Source/$name.csproj" -Raw)
    foreach ($item in $project.SelectNodes("//Import | //ProjectReference")) {
        $item.ParentNode.RemoveChild($item) | Out-Null
    }
    $group = $project.SelectSingleNode("//ItemGroup")
    foreach ($package in $Packages) {
        $ref = $project.CreateElement("PackageReference")
        $ref.SetAttribute("Include", $package)
        $ref.SetAttribute("Version", $version)
        if ($package -eq "ZenValidation.CodeFixes") { $ref.SetAttribute("PrivateAssets", "all") }
        $group.AppendChild($ref) | Out-Null
    }
    $project.Save("$app/$name.csproj")
}

Test-Example ZenValidation README.md '^Lines\[1\]\.Quantity POSITIVE$' 'Zendiator*','ZenValidation.Zendiator*'
Test-Example ZenValidation.Zendiator docs/zendiator.md 'Quantity.*greater than' 'Zendiator.PubSub','ZenValidation.Zendiator.PubSub'
Test-Example ZenValidation.Zendiator.PubSub docs/pubsub.md '^Delivered 3, rejected 1$' 'ZenValidation.Zendiator'
Copy-PackageConsumer tests/ZenValidation.Web.Tests ZenValidation.Blazor,ZenValidation.AspNetCore
dotnet test --project "$work/ZenValidation.Web.Tests/ZenValidation.Web.Tests.csproj" -c Release
Copy-PackageConsumer tests/ZenValidation.CodeFixes.Tests ZenValidation.CodeFixes,ZenValidation.Zendiator
@'
<Project>
  <Target Name="ReferencePackagedAnalyzers" BeforeTargets="ResolveAssemblyReferences">
    <ItemGroup>
      <Reference Include="@(Analyzer)" Condition="$([System.String]::Copy('%(Analyzer.Filename)').StartsWith('ZenValidation.'))" />
    </ItemGroup>
  </Target>
</Project>
'@ | Set-Content "$work/ZenValidation.CodeFixes.Tests/Directory.Build.targets"
dotnet test --project "$work/ZenValidation.CodeFixes.Tests/ZenValidation.CodeFixes.Tests.csproj" -c Release
Copy-PackageConsumer samples/ZenValidation.AotSmoke ZenValidation
Copy-PackageConsumer samples/ZenValidation.Zendiator.AotSmoke ZenValidation.Zendiator,ZenValidation.Zendiator.PubSub
& "$PSScriptRoot/Test-NativeAot.ps1" -RuntimeIdentifier $RuntimeIdentifier -SamplesPath $work
