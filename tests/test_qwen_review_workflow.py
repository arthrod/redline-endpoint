#!/usr/bin/env python3
"""Regression checks for the Qwen PR review workflow commands."""

from pathlib import Path
import unittest

REPO_ROOT = Path(__file__).resolve().parents[1]
WORKFLOW = REPO_ROOT / ".github" / "workflows" / "qwen-review.yml"
APPSETTINGS = REPO_ROOT / "appsettings.json"


class QwenReviewWorkflowTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.workflow = WORKFLOW.read_text(encoding="utf-8")
        cls.appsettings = APPSETTINGS.read_text(encoding="utf-8")

    def test_tsc_invokes_the_typescript_compiler_binary(self):
        self.assertIn("bunx --bun --package typescript tsc --noEmit", self.workflow)
        self.assertNotIn("bunx --bun typescript tsc --noEmit", self.workflow)

    def test_clippy_denies_warnings_instead_of_noop_warn_flag(self):
        self.assertIn(
            "cargo clippy --all-targets --all-features -- -D warnings",
            self.workflow,
        )
        self.assertNotIn("-W clippy::all", self.workflow)

    def test_appsettings_does_not_hardcode_an_api_key(self):
        self.assertNotIn("ApiKey", self.appsettings)
        self.assertNotIn("MangaAbacaxi61", self.appsettings)


if __name__ == "__main__":
    unittest.main()
