#!/usr/bin/env python3
"""Warehouse.Core's coverage from a Cobertura report (BUILD_PLAN.md › Portfolio-ready checklist).

Prints it, adds it to the job summary in CI, and fails below the floor. The generated API client is
left out: Kiota writes code for every field, and the app uses a few.

    scripts/coverage.py coverage/**/coverage.cobertura.xml --floor 85
"""
import argparse
import os
import sys
import xml.etree.ElementTree as ET

parser = argparse.ArgumentParser()
parser.add_argument("report")
parser.add_argument("--floor", type=float, required=True, help="minimum line coverage, in percent")
args = parser.parse_args()

core = next(p for p in ET.parse(args.report).getroot().iter("package") if p.get("name") == "Warehouse.Core")
lines = float(core.get("line-rate")) * 100
branches = float(core.get("branch-rate")) * 100
line = f"Warehouse.Core: {lines:.1f}% of lines, {branches:.1f}% of branches (floor: {args.floor:g}% of lines)"
print(line)
if summary := os.environ.get("GITHUB_STEP_SUMMARY"):
    with open(summary, "a", encoding="utf-8") as f:
        f.write(f"## Coverage\n\n{line}\n")
if lines < args.floor:
    sys.exit(f"Line coverage {lines:.1f}% is below the {args.floor:g}% floor.")
