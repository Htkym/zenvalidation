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
    "ZenValidation.Zendiator": ["analyzers/dotnet/cs/ZenValidation.Zendiator.Analyzer.dll"],
}


def require(condition, message):
    if not condition:
        raise SystemExit(message)


files = [feed / f"{name}.{version}.{ext}" for name in packages for ext in ("nupkg", "snupkg")]
unexpected = set(feed.glob("*nupkg")) ^ set(files)
require(not unexpected, f"Missing or unexpected release artifacts: {unexpected}")
for name, assets in packages.items():
    frameworks = ["net10.0", "net11.0"] if name == "ZenValidation.Zendiator" else ["net10.0"]
    with ZipFile(feed / f"{name}.{version}.nupkg") as package, ZipFile(feed / f"{name}.{version}.snupkg") as symbols:
        metadata = ElementTree.fromstring(package.read(f"{name}.nuspec")).find("{*}metadata")
        for key, expected in (("id", name), ("version", version), ("license", "MIT"), ("readme", "README.md")):
            require(metadata.findtext(f"{{*}}{key}") == expected, f"{name} has incorrect {key}")
        repo = metadata.find("{*}repository")
        require(repo.get("commit") == commit, f"{name} does not point to HEAD")
        require(package.read("README.md") == (root / "src" / name / "README.md").read_bytes(), f"{name} README differs")
        require(set(assets) <= set(package.namelist()), f"{name} is missing generator or build assets")

        for framework in frameworks:
            base = f"lib/{framework}/{name}"
            require(base + ".dll" in package.namelist(), f"{name} is missing {framework}")
            pdb = symbols.read(base + ".pdb")
            require(pdb.startswith(b"BSJB") and source in pdb, f"{base}.pdb lacks Source Link for HEAD")
            group = metadata.find(f"{{*}}dependencies/{{*}}group[@targetFramework='{framework}']")
            require(group is not None, f"{base} lacks its dependency group")
            deps = {d.get("id"): d.get("version") for d in group}
            require(not any("-local" in v for v in deps.values()), f"{base} depends on a local build")
            if name == "ZenValidation.Abstractions":
                require(not deps, "Abstractions must be dependency-free")
            elif name == "ZenValidation":
                require(deps == {"ZenValidation.Abstractions": version,
                                 "Microsoft.Extensions.DependencyInjection.Abstractions": "10.0.0"},
                        f"Unexpected core dependencies: {deps}")
            else:
                require(deps.get("ZenValidation") == version, f"{base} uses a different core version")
            if name == "ZenValidation.Zendiator":
                require(deps.get("Zendiator") == "2.0.0", "Release packages require public Zendiator 2.0.0")

manifest = "".join(f"{sha256(file.read_bytes()).hexdigest()}  {file.name}\n" for file in files)
(feed / "SHA256SUMS").write_text(manifest, encoding="utf-8", newline="\n")
print(f"Verified {len(packages)} package and symbol pairs at {commit}")
