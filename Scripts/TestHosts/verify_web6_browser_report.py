"""Require the expected Playwright pass count separately in every selected project."""

import argparse
import json
from pathlib import Path


def collect_tests(suites):
    for suite in suites:
        for spec in suite.get("specs", []):
            for test in spec["tests"]:
                yield spec, test
        yield from collect_tests(suite.get("suites", []))


def read_model_matrix(report_path):
    reports = []
    for engine in ("chromium", "firefox", "webkit"):
        for size in ("desktop", "tablet", "phone"):
            path = report_path.with_name(f"model-{engine}-{size}-results.json")
            with path.open(encoding="utf-8") as source:
                reports.append(json.load(source))
    return {
        "config": {"projects": list({project["name"]: project for report in reports
                                       for project in report["config"]["projects"]}.values())},
        "errors": [error for report in reports for error in report["errors"]],
        "suites": [suite for report in reports for suite in report["suites"]],
        "stats": {key: sum(report["stats"][key] for report in reports)
                  for key in ("expected", "unexpected", "skipped", "flaky")},
    }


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

    cases = {project: set() for project in projects}
    for spec, test in collect_tests(report["suites"]):
        project = test["projectName"]
        if project not in cases:
            raise ValueError(f"Unexpected browser project: {project}")
        title = spec["title"]
        if (test["expectedStatus"] != "passed" or test["status"] != "expected" or
                [attempt["status"] for attempt in test["results"]] != ["passed"]):
            raise ValueError(f"{project}: {title} did not pass on its first attempt")
        case = (spec["file"], spec["line"], spec["column"], title)
        if case in cases[project]:
            raise ValueError(f"{project}: duplicated test case {title}")
        cases[project].add(case)

    counts = {project: len(results) for project, results in cases.items()}
    if any(count != tests_per_project for count in counts.values()):
        raise ValueError(f"Expected exactly {tests_per_project} passes per selected project, got {dict(sorted(counts.items()))}")
    desktop_cases = cases["chromium-desktop"]
    if different := sorted(project for project, results in cases.items() if results != desktop_cases):
        raise ValueError("Test cases differ from chromium-desktop in " + ", ".join(different))
    return sum(counts.values()), len(projects)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("report", type=Path)
    parser.add_argument("tests_per_project", type=int)
    parser.add_argument("--full-matrix", choices=("true", "false"), required=True)
    parser.add_argument("--isolated-model-matrix", action="store_true")
    args = parser.parse_args()
    if args.tests_per_project < 1:
        parser.error("tests_per_project must be positive")
    try:
        if args.isolated_model_matrix:
            report = read_model_matrix(args.report)
        else:
            with args.report.open(encoding="utf-8") as source:
                report = json.load(source)
        tests, projects = verify(report, args.tests_per_project, args.full_matrix == "true")
    except (OSError, ValueError, KeyError, TypeError) as error:
        parser.exit(1, f"{args.report}: {error}\n")
    print(f"{args.report.name}: {tests} browser checks passed across {projects} selected projects.")


if __name__ == "__main__":
    main()
