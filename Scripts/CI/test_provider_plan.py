#!/usr/bin/env python3
"""Tests for the provider job plan, against the real backend list and project files."""
import pathlib
import sys
import unittest

import yaml

sys.path.insert(0, str(pathlib.Path(__file__).resolve().parent))
import provider_plan  # noqa: E402

ROOT = pathlib.Path(__file__).resolve().parents[2]
BACKENDS = yaml.safe_load((ROOT / "Scripts/CI/provider_integration_backends.yml").read_text(encoding="utf-8"))


def run(event, *changed):
    chosen, native = provider_plan.plan(event, list(changed), BACKENDS, ROOT)
    return [b["name"] for b in chosen], native


class ProviderPlanTests(unittest.TestCase):
    def test_a_push_runs_everything(self):
        names, native = run("push")
        self.assertEqual(len(BACKENDS), len(names))
        self.assertEqual(provider_plan.NATIVE, native)

    def test_one_provider_runs_only_its_jobs(self):
        names, native = run("pull_request", "Providers/Storage/NextGenSoftware.OASIS.API.Providers.QdrantOASIS/QdrantOASIS.cs")
        self.assertEqual(["Qdrant"], names)
        self.assertEqual(["qdrant"], native)

    def test_a_referenced_provider_also_runs_the_providers_built_on_it(self):
        names, native = run("pull_request", "Providers/Storage/NextGenSoftware.OASIS.API.Providers.RedisOASIS/RedisOASIS.cs")
        self.assertIn("Redis", names)
        for name in names:
            if name.lower() in provider_plan.NATIVE:
                self.assertIn(name.lower(), native)
        print("RedisOASIS change runs", names, native)

    def test_shared_code_runs_the_representative_backend(self):
        names, native = run("pull_request", "OASIS Architecture/NextGenSoftware.OASIS.API.Core")
        self.assertEqual(provider_plan.REPRESENTATIVE, names)
        self.assertEqual([], native)

    def test_unrelated_changes_run_no_provider_job(self):
        self.assertEqual(([], []), run("pull_request", "STAR ODK", "Scripts/Sandbox/a.py"))

    def test_the_workflow_calls_exactly_the_planned_native_workflows(self):
        jobs = yaml.safe_load((ROOT / ".github/workflows/ci-cd.yml").read_text(encoding="utf-8-sig"))["jobs"]
        self.assertEqual(sorted(provider_plan.NATIVE),
                         sorted(j[:-len("-native-cql")] for j in jobs if j.endswith("-native-cql")))


if __name__ == "__main__":
    unittest.main()
