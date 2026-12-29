from hashlib import sha256
from pathlib import Path
from subprocess import check_output
from sys import argv
from xml.etree import ElementTree
from zipfile import ZipFile

root = Path(__file__).resolve().parents[1]
feed = Path(argv[1])
version = ElementTree.parse(root / "Directory.Build.props").findtext("PropertyGroup/Version")
commit = check_output(["git", "rev-parse", "HEAD"], cwd=root, text=True).strip()
source = f"https://raw.githubusercontent.com/Htkym/zenvalidation/{commit}/".encode()
packages = {
    "ZenValidation.Abstractions": [],
    "ZenValidation": [
        "analyzers/dotnet/cs/ZenValidation.SourceGenerator.dll",
        "buildTransitive/ZenValidation.props",
        "buildTransitive/ZenValidation.targets",
    ],
    "ZenValidation.AspNetCore": ["buildTransitive/ZenValidation.AspNetCore.props"],
    "ZenValidation.Blazor": [],
    "ZenValidation.Zendiator": [
        "analyzers/dotnet/cs/ZenValidation.Zendiator.Analyzer.dll",
        "buildTransitive/ZenValidation.Zendiator.props",
        "buildTransitive/ZenValidationModule.cs",
    ],
    "ZenValidation.Zendiator.PubSub": [],
    "ZenValidation.CodeFixes": [
        "analyzers/dotnet/cs/ZenValidation.CodeFixes.Analyzers.dll",
        "analyzers/dotnet/cs/ZenValidation.CodeFixes.dll",
    ],
}


def require(condition, message):
    if not condition:
        raise SystemExit(message)


files = [feed / f"{name}.{version}.{ext}" for name in packages for ext in ("nupkg", "snupkg")
         if name != "ZenValidation.CodeFixes" or ext == "nupkg"]
unexpected = set(feed.glob("*nupkg")) ^ set(files)
require(not unexpected, f"Missing or unexpected release artifacts: {unexpected}")
for name, assets in packages.items():
    with ZipFile(feed / f"{name}.{version}.nupkg") as package:
        metadata = ElementTree.fromstring(package.read(f"{name}.nuspec")).find("{*}metadata")
        for key, expected in (("id", name), ("version", version), ("license", "MIT"), ("readme", "README.md")):
            require(metadata.findtext(f"{{*}}{key}") == expected, f"{name} has incorrect {key}")
        repo = metadata.find("{*}repository")
        require(repo.get("commit") == commit, f"{name} does not point to HEAD")
        require(package.read("README.md") == (root / "src" / name / "README.md").read_bytes(), f"{name} README differs")
        build_assets = {f for f in package.namelist() if f.startswith(("analyzers/", "buildTransitive/"))}
        require(set(assets) == build_assets, f"Unexpected build assets for {name}: {build_assets ^ set(assets)}")

        if name == "ZenValidation.CodeFixes":
            require(metadata.findtext("{*}developmentDependency") == "true", "Mark the editor package as development-only")
            require(not metadata.findall(".//{*}dependency"), "Editor dependencies must stay private")
            require(not any(n.startswith(("lib/", "ref/", "runtimes/")) for n in package.namelist()),
                    "The editor package must not expose runtime assets")
            continue
        for framework, web in (("net10.0", "10.0.16"), ("net11.0", "11.0.0")):
            base = f"lib/{framework}/{name}"
            require(base + ".dll" in package.namelist(), f"{name} is missing {framework}")
            with ZipFile(feed / f"{name}.{version}.snupkg") as symbols:
                pdb = symbols.read(base + ".pdb")
            require(pdb.startswith(b"BSJB") and source in pdb, f"{base}.pdb lacks Source Link for HEAD")
            group = metadata.find(f"{{*}}dependencies/{{*}}group[@targetFramework='{framework}']")
            require(group is not None, f"{base} lacks its dependency group")
            deps = {d.get("id"): d.get("version") for d in group}
            expected = {
                "ZenValidation.Abstractions": {},
                "ZenValidation": {"ZenValidation.Abstractions": version},
                "ZenValidation.AspNetCore": {"ZenValidation": version, "Microsoft.AspNetCore.OpenApi": web},
                "ZenValidation.Blazor": {"ZenValidation": version, "Microsoft.AspNetCore.Components.Forms": web},
                "ZenValidation.Zendiator": {"ZenValidation": version, "Zendiator": "2.2.0"},
                "ZenValidation.Zendiator.PubSub": {"ZenValidation": version, "Zendiator.PubSub": "2.2.0"},
            }
            if framework == "net10.0":
                expected["ZenValidation"]["Microsoft.Extensions.DependencyInjection.Abstractions"] = "10.0.0"
            require(deps == expected[name], f"Unexpected dependencies for {base}: {deps}")

manifest = "".join(f"{sha256(file.read_bytes()).hexdigest()}  {file.name}\n" for file in files)
(feed / "SHA256SUMS").write_text(manifest, encoding="utf-8", newline="\n")
print(f"Verified {len(packages)} packages and {len(files) - len(packages)} symbol packages at {commit}")
