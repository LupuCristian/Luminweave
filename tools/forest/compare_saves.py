"""Compare two preserved native expedition snapshots without modifying player data."""

import argparse
import base64
import hashlib
import hmac
import json
import math
from pathlib import Path


def read_snapshot(path: Path) -> dict:
    header, digest, payload = path.read_bytes().split(b"\n", 2)
    expected = base64.b64encode(hashlib.sha256(payload).digest())
    if header != b"FOREST-SNAPSHOT-1" or not hmac.compare_digest(digest, expected):
        raise ValueError(f"Invalid snapshot header/checksum: {path}")
    value = json.loads(payload)
    if not isinstance(value, dict):
        raise ValueError(f"Snapshot is not an object: {path}")
    return value


def compare(before: dict, after: dict, allow_generation_upgrade: bool) -> dict:
    differences = []
    maximum_drift = 0.0
    generation_added = allow_generation_upgrade and before.get("Generation") is None and isinstance(after.get("Generation"), dict)
    if generation_added and after["Generation"].get("Version") != 2:
        differences.append("Generation.Version: expected validated version 2 upgrade")

    def visit(left, right, path):
        nonlocal maximum_drift
        if isinstance(left, dict) and isinstance(right, dict):
            for key in sorted(left.keys() | right.keys()):
                if not path and (key == "SavedUtc" or (generation_added and key == "Generation")):
                    continue
                name = f"{path}.{key}" if path else key
                if key not in left or key not in right:
                    differences.append(f"{name}: missing field")
                else:
                    visit(left[key], right[key], name)
        elif isinstance(left, list) and isinstance(right, list):
            if len(left) != len(right):
                differences.append(f"{path}: array length changed")
            else:
                for index, (a, b) in enumerate(zip(left, right)):
                    visit(a, b, f"{path}[{index}]")
        elif type(left) is int and type(right) is int:
            if left != right:
                differences.append(f"{path}: integer changed")
        elif type(left) in (int, float) and type(right) in (int, float):
            if not math.isfinite(left) or not math.isfinite(right):
                differences.append(f"{path}: nonfinite number")
                return
            drift = abs(left - right)
            maximum_drift = max(maximum_drift, drift)
            if drift > 1e-12:
                differences.append(f"{path}: numeric drift {drift}")
        elif type(left) is not type(right) or left != right:
            differences.append(f"{path}: value changed")

    visit(before, after, "")
    return {
        "passed": not differences,
        "method": "Checksum-verified native snapshots; compare every field except save time and an explicitly allowed first terrain-profile upgrade.",
        "generationAdded": generation_added,
        "generationPreserved": not generation_added and before.get("Generation") == after.get("Generation"),
        "maximumNumericRoundtripDrift": maximum_drift,
        "numericTolerance": 1e-12,
        "differences": differences,
    }


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("before", type=Path)
    parser.add_argument("after", type=Path)
    parser.add_argument("--report", type=Path, required=True)
    parser.add_argument("--allow-generation-upgrade", action="store_true")
    args = parser.parse_args()
    if args.report.resolve() in (args.before.resolve(), args.after.resolve()):
        parser.error("The report must not replace either input snapshot.")
    report = compare(read_snapshot(args.before), read_snapshot(args.after), args.allow_generation_upgrade)
    args.report.parent.mkdir(parents=True, exist_ok=True)
    args.report.write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8")
    print(json.dumps(report, indent=2))
    return 0 if report["passed"] else 1


if __name__ == "__main__":
    raise SystemExit(main())
