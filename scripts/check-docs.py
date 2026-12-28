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
measurements = root / "docs/measurements/0.1.1"


def add_launch(times, row, case):
    if int(row["samples"]) != 8 or int(row["launch"]) != len(times) // 8 + 1:
        raise SystemExit(f"Unexpected sample set: {case}")
    times.extend(Decimal(row[f"ns_{i}"]) for i in range(1, 9))


def read_comparisons(runtime):
    pairs = defaultdict(list)
    allocations = defaultdict(list)
    with (measurements / f"{runtime}.tsv").open(encoding="utf-8") as data:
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
        if not decision and len(pairs[suite, "ZenValidation.Tokens", "ZenValidation"]) != count:
            raise SystemExit(f"Missing token measurements: {runtime} {suite}")
    return pairs, allocations


read_comparisons("net10")
samples, allocations = read_comparisons("net11")


def cell(suite, method):
    times = [t for (case, name, _), values in samples.items() if (case, name) == (suite, method) for t in values]
    timing = mean(times).quantize(Decimal(".01"), rounding=ROUND_HALF_UP)
    return f"{timing:,} ns / {median(allocations[suite, method]):,.0f} B"


expected = [[cell(suite, method) for method in methods] for suite in suites]
for doc in readmes:
    text = doc.read_text(encoding="utf-8")
    if f"| ZenValidation {measurements.name} |" not in text:
        raise SystemExit(f"Wrong benchmark version in {doc}")
    rows = [line.removesuffix(" |").split(" | ")[1:] for line in text.splitlines()
            if line.startswith("| ") and " ns / " in line]
    if rows != expected:
        raise SystemExit(f"Benchmark table differs from the .NET 11 measurements in {doc}")

integration = defaultdict(list)
with (root / "docs/measurements/0.2.0/zendiator.tsv").open(encoding="utf-8") as data:
    for row in csv.DictReader(data, delimiter="\t"):
        key = row["runtime"], row["suite"], row["method"]
        add_launch(integration[key], row, key)
        if Decimal(row["B/op"]):
            raise SystemExit(f"Expected zero allocation: {key}")


def integration_cell(runtime, suite, method):
    times = sorted(integration[runtime, suite, method])
    if len(times) != 32:
        raise SystemExit(f"Expected 32 samples: {runtime} {suite} {method}")
    return f"{median(times):.2f} ({median(times[16:]) - median(times[:16]):.2f})"


runtimes = ["net10.0", "net11.0"]
expected = [[integration_cell(tf, suite, "Inline") for tf in runtimes] for suite in ("Send/Accepted", "Send/Rejected")]
expected.append(["—", integration_cell("net11.0", "Send/Rejected", "Reference")])
for count in (0, 1, 8, 32):
    expected.append([integration_cell(tf, f"Topic/{count}", mode) for tf in runtimes for mode in ("PerSubscriber", "Once")])
report = (root / "docs/benchmarks-0.2.0.md").read_text(encoding="utf-8")
rows = [line.removesuffix(" |").split(" | ")[1:] for line in report.splitlines() if line.startswith("| ") and "(" in line]
if rows != expected:
    raise SystemExit("Zendiator tables differ from the 0.2.0 integration measurements")

print(f"Verified {len(docs)} documents, both README benchmark tables and the Zendiator tables.")
