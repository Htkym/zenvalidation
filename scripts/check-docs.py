import csv
import re
from collections import defaultdict
from decimal import Decimal, ROUND_HALF_UP
from pathlib import Path
from statistics import mean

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
samples = defaultdict(list)
allocations = {}
measurements = root / "docs/measurements/0.1.1"
with (measurements / "net11.tsv").open(encoding="utf-8") as data:
    for row in csv.DictReader(data, delimiter="\t"):
        key = row["suite"], row["method"]
        samples[key].extend(Decimal(row[f"ns_{i}"]) for i in range(1, int(row["samples"]) + 1))
        allocations[key] = Decimal(row["B/op"])


def cell(key):
    timing = mean(samples[key]).quantize(Decimal(".01"), rounding=ROUND_HALF_UP)
    return f"{timing:,} ns / {allocations[key]:,.0f} B"


suites = ["Flat/0", "Flat/1", "Flat/3", "Complex3/0", "Complex3/1", "Complex3/4",
          "Complex32/0", "Complex32/1", "Complex32/4"]
expected = [[cell((suite, method)) for method in methods] for suite in suites]
for doc in readmes:
    text = doc.read_text(encoding="utf-8")
    if f"| ZenValidation {measurements.name} |" not in text:
        raise SystemExit(f"Wrong benchmark version in {doc}")
    rows = [line.removesuffix(" |").split(" | ")[1:] for line in text.splitlines()
            if line.startswith("| ") and " ns / " in line]
    if rows != expected:
        raise SystemExit(f"Benchmark table differs from the .NET 11 measurements in {doc}")

print(f"Verified {len(docs)} documents and both {len(suites)} x {len(methods)} benchmark tables.")
