import csv
import re
from collections import defaultdict
from decimal import Decimal, ROUND_HALF_UP
from pathlib import Path
from statistics import mean, median

root = Path(__file__).resolve().parents[1]
readmes = [root / "README.md", root / "README.ja.md"]
docs = [*readmes, root / "llms.txt", *root.glob("docs/*.md"), *root.glob("src/*/README.md")]
for doc in docs:
    for link in re.findall(r"\]\(([^)]+)\)", doc.read_text(encoding="utf-8")):
        prefix = "https://github.com/Htkym/zenvalidation/blob/main/"
        base = root if link.startswith(prefix) else doc.parent
        link = link.removeprefix(prefix)
        if link.startswith(("https://", "http://")):
            continue
        path, _, fragment = link.partition("#")
        target = base / path if path else doc
        if not target.exists():
            raise SystemExit(f"Broken link in {doc}: {link}")
        if fragment:
            headings = re.findall(r"^#+ (.+)$", target.read_text(encoding="utf-8"), flags=re.M)
            if fragment not in [re.sub(r"[^\w -]", "", h.lower()).replace(" ", "-") for h in headings]:
                raise SystemExit(f"Missing section in {doc}: {link}")

methods = ["ZenValidation", "Handwritten", "FluentValidation", "ValiCraft", "ZeroAlloc.Validation",
           "Immediate.Validations", "Microsoft.Extensions.Validation"]
suites = ["Flat/0", "Flat/1", "Flat/3", "Complex3/0", "Complex3/1", "Complex3/4",
          "Complex32/0", "Complex32/1", "Complex32/4"]
measurements = root / "docs/measurements/0.3.0"


def add_launch(times, row, case):
    if int(row["samples"]) != 8 or int(row["launch"]) != len(times) // 8 + 1:
        raise SystemExit(f"Unexpected sample set: {case}")
    times.extend(Decimal(row[f"ns_{i}"]) for i in range(1, 9))


def read_comparisons(runtime, directory=measurements):
    pairs = defaultdict(list)
    allocations = defaultdict(list)
    with (directory / f"{runtime}.tsv").open(encoding="utf-8") as data:
        for row in csv.DictReader(data, delimiter="\t"):
            suite, method, peer = row["suite"], row["method"], row["peer"]
            add_launch(pairs[suite, method, peer], row, f"{runtime} {suite} {method} vs {peer}")
            size = Decimal(row["B/op"])
            if size and (suite.endswith("/Decision") or method == "ZenValidation.Tokens"):
                raise SystemExit(f"Expected zero allocation: {runtime} {suite} {method}")
            allocations[suite, method].append(size)

    for suite in suites + [f"{name}/Decision" for name in suites]:
        count = 8 * (30 if suite.startswith("Flat/0") else 6)
        decision = suite.endswith("/Decision")
        peers = ["Handwritten"] if decision else methods[1:]
        for peer in peers:
            zen = pairs[suite, "ZenValidation", peer]
            other = pairs[suite, peer, "ZenValidation"]
            if len(zen) != count or len(other) != count:
                raise SystemExit(f"Missing timing samples: {runtime} {suite} vs {peer}")
            if mean(zen) >= mean(other) or median(zen) >= median(other):
                raise SystemExit(f"Unsupported timing claim: {runtime} {suite} vs {peer}")
            if max(allocations[suite, "ZenValidation"]) > min(allocations[suite, peer]):
                raise SystemExit(f"Unsupported allocation claim: {runtime} {suite} vs {peer}")
        if not decision and (len(pairs[suite, "ZenValidation.Tokens", "ZenValidation"]) != count or
                             len(pairs[suite, "ZenValidation", "ZenValidation.Tokens"]) != count):
            raise SystemExit(f"Missing token measurements: {runtime} {suite}")
    return pairs, allocations


def cell(samples, allocations, suite, method):
    times = [t for (case, name, _), values in samples.items() if (case, name) == (suite, method) for t in values]
    timing = mean(times).quantize(Decimal(".01"), rounding=ROUND_HALF_UP)
    return f"{timing:,} ns / {median(allocations[suite, method]):,.0f} B"


def check_table(runtime, framework):
    read_comparisons(runtime, measurements.with_name("0.1.1"))
    samples, allocations = read_comparisons(runtime)
    expected = [[cell(samples, allocations, suite, method) for method in methods] for suite in suites]
    for doc in readmes:
        text = doc.read_text(encoding="utf-8")
        section = text.split(f"### .NET {framework}\n")
        if len(section) != 2:
            raise SystemExit(f"Expected one .NET {framework} section in {doc}")
        table = section[1].split("\n#")[0]
        manual = "手書き C#" if doc.name == "README.ja.md" else "Handwritten C#"
        headers = [f"ZenValidation {measurements.name}", manual, "FluentValidation 12.2.0", "ValiCraft 1.0.49",
                   "ZeroAlloc.Validation 3.2.0", "Immediate.Validations 3.10.0", f"Microsoft.Extensions.Validation {framework}"]
        if "| " + " | ".join(headers) + " |" not in table:
            raise SystemExit(f"Wrong benchmark versions for .NET {framework} in {doc}")
        rows = [line.removesuffix(" |").split(" | ")[1:] for line in table.splitlines()
                if line.startswith("| ") and " ns / " in line]
        if rows != expected:
            raise SystemExit(f"Benchmark table differs from the .NET {framework} measurements in {doc}")
    return samples, allocations


current = {"net10": check_table("net10", "10.0.16"), "net11": check_table("net11", "11.0.1")}

previous = defaultdict(list)
with (root / "docs/measurements/0.2.0/zendiator.tsv").open(encoding="utf-8") as data:
    for row in csv.DictReader(data, delimiter="\t"):
        key = row["runtime"], row["suite"], row["method"]
        add_launch(previous[key], row, key)
        if Decimal(row["B/op"]):
            raise SystemExit(f"Expected zero allocation: {key}")


def check_integrations(version, samples, runtimes, count):
    def metric(runtime, suite, method):
        times = sorted(samples[runtime, suite, method])
        if len(times) != count:
            raise SystemExit(f"Expected {count} samples: {runtime} {suite} {method}")
        mid = count // 2
        return f"{median(times):.2f} ({median(times[mid:]) - median(times[:mid]):.2f})"

    expected = [[metric(tf, suite, "Inline") for tf in runtimes] for suite in ("Send/Accepted", "Send/Rejected")]
    expected.append(["—", metric(runtimes[1], "Send/Rejected", "Reference")])
    for n in (0, 1, 8, 32):
        expected.append([metric(tf, f"Topic/{n}", mode) for tf in runtimes for mode in ("PerSubscriber", "Once")])
    report = (root / f"docs/benchmarks-{version}.md").read_text(encoding="utf-8")
    rows = [line.removesuffix(" |").split(" | ")[1:] for line in report.splitlines() if line.startswith("| ") and "(" in line]
    if rows != expected:
        raise SystemExit(f"Zendiator tables differ from the {version} integration measurements")


check_integrations("0.2.0", previous, ("net10.0", "net11.0"), 32)
integration = defaultdict(list)
for runtime, (samples, allocations) in current.items():
    for (suite, method, _), times in samples.items():
        if suite.startswith("Send/") or re.fullmatch(r"Topic/\d+", suite):
            if any(allocations[suite, method]):
                raise SystemExit(f"Expected zero allocation: {runtime} {suite} {method}")
            integration[runtime, suite, method].extend(times)
check_integrations(measurements.name, integration, ("net10", "net11"), 48)


def check_projections():
    values = defaultdict(list)
    sizes = {}
    counts = {}
    with (measurements / "projections.tsv").open(encoding="utf-8") as data:
        for row in csv.DictReader(data, delimiter="\t"):
            tf, name, version = row["runtime"], row["operation"], row["version"]
            key = tf, name, version
            size, calls = int(row["B/op"]), int(row["calls_per_batch"])
            if sizes.setdefault(key, size) != size or counts.setdefault((tf, name), calls) != calls or calls <= 0:
                raise SystemExit(f"Projection allocation or call count changed: {key}")
            times = [Decimal(row[f"ns_{i}"]) for i in range(1, 9)]
            if int(row["pair"]) != len(values[key]) + 1 or min(times) <= 0:
                raise SystemExit(f"Incorrect projection samples: {key}")
            values[key].append(median(times))

    def metric(tf, name, version):
        key = tf, name, version
        if version == measurements.name and name in ("Dictionary.Valid", "Dictionary.Filtered") and sizes[key]:
            raise SystemExit(f"Expected zero allocation: {key}")
        if len(values[key]) != 6 or sizes[key] > sizes[tf, name, "0.2.0"]:
            raise SystemExit(f"Expected six pairs without additional allocation: {key}")
        return f"{median(values[key]):.2f} ns / {sizes[key]} B"

    operations = ["Dictionary.Valid", "Dictionary.Filtered", "Dictionary.Error",
                  "Dictionary.Mixed", "Dictionary.All", "Path.TwoIndices"]
    expected = [[metric(tf, op, version) for tf in ("10.0.16", "11.0.1") for version in ("0.2.0", measurements.name)]
                for op in operations]
    report = (root / f"docs/benchmarks-{measurements.name}.md").read_text(encoding="utf-8")
    rows = [line.removesuffix(" |").split(" | ")[1:] for line in report.splitlines() if line.startswith("| ") and " ns / " in line]
    if rows != expected or len(values) != 24:
        raise SystemExit("Projection table differs from the paired measurements")


check_projections()
print(f"Verified {len(docs)} documents, four README tables, error projections and both Zendiator releases.")
