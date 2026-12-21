#!/usr/bin/env python3
"""Fails when a NuGet package of the solution (direct or transitive) has a known High or Critical vulnerability (ADR-MDA-002).

Reads the JSON of `dotnet list package --vulnerable --include-transitive --format json` from stdin or from the file given as argument.
Lower severities are only listed.
"""
import json
import sys

BLOCKING = {"high", "critical"}


def main() -> int:
    raw = open(sys.argv[1], encoding="utf-8").read() if len(sys.argv) > 1 else sys.stdin.read()
    report = json.loads(raw)
    found = {}
    for project in report.get("projects", []):
        for framework in project.get("frameworks", []):
            for group in ("topLevelPackages", "transitivePackages"):
                for package in framework.get(group, []):
                    for vulnerability in package.get("vulnerabilities", []):
                        key = (package["id"], package["resolvedVersion"], vulnerability["severity"], vulnerability["advisoryurl"])
                        found.setdefault(key, set()).add(project.get("path", "?"))

    blocking = False
    for (name, version, severity, url), projects in sorted(found.items()):
        is_blocking = severity.lower() in BLOCKING
        blocking = blocking or is_blocking
        marker = "::error::" if is_blocking else "::warning::"
        print(f"{marker}{name} {version}: {severity} vulnerability {url} (in {len(projects)} project(s))")

    if not found:
        print("No known vulnerable packages.")
    return 1 if blocking else 0


if __name__ == "__main__":
    sys.exit(main())
