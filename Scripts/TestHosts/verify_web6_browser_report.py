"""Require the expected Playwright pass count separately in every selected project."""

import argparse
from collections import Counter
import json
from pathlib import Path


def collect_tests(suites):
    for suite in suites:
        for spec in suite.get("specs", []):
            for test in spec["tests"]:
                yield spec["title"], test
        yield from collect_tests(suite.get("suites", []))


def verify(report, tests_per_project, full_matrix):
    projects = (
        {f"{engine}-{size}" for engine in ("chromium", "firefox", "webkit")
         for size in ("desktop", "tablet", "phone")}
        if full_matrix else {"chromium-desktop"}
    )
    configured = {project["name"] for project in report["config"]["projects"]}
    if missing := projects - configured:
        raise ValueError(f"Missing configured projects: {', '.join(sorted(missing))}")
    stats = report["stats"]
    if (report["errors"] or stats["expected"] != len(projects) * tests_per_project or
            any(stats[key] for key in ("unexpected", "skipped", "flaky"))):
        raise ValueError("Expected all selected Playwright tests to pass on their first attempt")

    counts = Counter()
    for title, test in collect_tests(report["suites"]):
        project = test["projectName"]
        if (test["expectedStatus"] != "passed" or test["status"] != "expected" or
                [attempt["status"] for attempt in test["results"]] != ["passed"]):
            raise ValueError(f"{project}: {title} did not pass on its first attempt")
        counts[project] += 1
    if counts != {project: tests_per_project for project in projects}:
        raise ValueError(f"Expected exactly {tests_per_project} passes per selected project, got {dict(sorted(counts.items()))}")
    return sum(counts.values()), len(projects)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("report", type=Path)
    parser.add_argument("tests_per_project", type=int)
    parser.add_argument("--full-matrix", choices=("true", "false"), required=True)
    args = parser.parse_args()
    if args.tests_per_project < 1:
        parser.error("tests_per_project must be positive")
    try:
        with args.report.open(encoding="utf-8") as source:
            tests, projects = verify(json.load(source), args.tests_per_project, args.full_matrix == "true")
    except (OSError, ValueError, KeyError, TypeError) as error:
        parser.exit(1, f"{args.report}: {error}\n")
    print(f"{args.report.name}: {tests} browser checks passed across {projects} selected projects.")


if __name__ == "__main__":
    main()
