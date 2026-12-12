"""Tests for the TestHarness outcome classifier, using lines copied from real harness runs.

Run: python3 -m unittest discover -s Scripts/CI -p 'test_run_testharnesses.py'
"""
import unittest

from run_testharnesses import activates, classify, not_applicable


def status(output, code=0):
    return classify(code, output)[0]


class Passes(unittest.TestCase):
    """A full pass is a verified save and load round trip."""

    def test_pass_lines(self):
        self.assertEqual('pass', status('PASS  activate\nPASS  save avatar\nPASS  load avatar\nDone.'))
        self.assertEqual('pass', status('PASS: Provider activated.\nPASS Save\nPASS Load'))
        self.assertEqual('pass', status("PASS Save: X: Avatar 'a' saved.\nPASS Load: X: Avatar loaded."))

    def test_result_success_lines(self):
        self.assertEqual('pass', status('Is Activated: False\nActivation Result: Success\nSave Result: Success\nLoad Result: Success'))

    def test_result_lines_that_name_the_record(self):
        self.assertEqual('pass', status('Activation Result: Success\nSave Avatar Result: Success\nLoad Avatar Result: Success'))
        self.assertEqual('pass', status('Save Holon Result: Success\nLoad Holon Result: Success'))
        self.assertEqual('errors-reported', status('Save Holon Result: Success\nLoad Holon Result: Failed: not found'))

    def test_storage_summary_line(self):
        self.assertEqual('pass', status('Neo4j V2 native avatar, holon and search checks passed.'))


class ActivationIsNotAFullPass(unittest.TestCase):
    def test_activation_only(self):
        output = 'PLAN provider activated successfully: PLAN provider activated successfully'
        self.assertEqual('no-round-trip', status(output))
        self.assertTrue(activates(output))

    def test_save_without_load(self):
        self.assertEqual('no-round-trip', status('Activation Result: Success\nSave Result: Success'))

    def test_summary_without_storage(self):
        output = '=== All Tests Completed Successfully! ===\nPress any key to exit...'
        self.assertEqual('no-round-trip', status(output))
        self.assertFalse(activates(output))

    def test_activates_even_when_a_later_step_fails(self):
        self.assertTrue(activates('PASS  activate\nFAIL  save avatar'))

    def test_printed_state_is_not_activation(self):
        self.assertFalse(activates('Is Activated: False\nActivation Result: Failed'))


class NoProofIsNotAPass(unittest.TestCase):
    def test_banner_only(self):
        self.assertEqual('no-proof', status('NEXTGEN SOFTWARE IPFSOASIS TEST HARNESS V1.1'))

    def test_no_output(self):
        self.assertEqual('no-proof', status(''))

    def test_commented_out_harness(self):
        self.assertEqual('no-proof', status(
            'NEXTGEN SOFTWARE Neo4jOASIS TEST HARNESS - Entry point (harness code commented out).'))

    def test_finished_without_doing_anything(self):
        self.assertEqual('no-proof', status(
            'NFT Minted: False, Message: Provider is not activated.\n✨ Test completed! Press any key to exit...'))

    def test_asks_for_settings_and_exits_zero(self):
        self.assertNotEqual('pass', status(
            'Set FILECOINOASIS_HOSTURI, _CHAINPRIVATEKEY, _CONTRACTADDRESS and _CHAINID (Lotus FEVM) and try again.'))


class Failures(unittest.TestCase):
    def test_fail_line_without_other_error_words(self):
        self.assertEqual('errors-reported', status('PASS  activate\nFAIL  save avatar'))

    def test_failed_result_after_successes(self):
        self.assertEqual('errors-reported', status('Activation Result: Success\nSave Result: Failed'))

    def test_swallowed_exception(self):
        self.assertEqual('errors-reported', status(
            "PASS  activate\nSystem.FormatException: 'testkey' is not a valid 24 digit hex string."))

    def test_unhandled_exception(self):
        self.assertEqual('crash', status('Unhandled exception. System.NullReferenceException: Object reference', -6))

    def test_timeout_with_successes_is_not_a_pass(self):
        self.assertEqual('timeout', status('PASS  activate', 'timeout'))

    def test_non_zero_exit_with_successes_is_not_a_pass(self):
        self.assertEqual('crash', status('PASS  activate', 1))


class Reasons(unittest.TestCase):
    def test_missing_backend(self):
        self.assertEqual('needs-backend', status('FAIL  activate: Connection refused (localhost:8081)'))

    def test_missing_configuration(self):
        self.assertEqual('needs-config', status('FAIL  activate: Nostr storage requires explicit relays'))


class Applicability(unittest.TestCase):
    def test_only_non_storage_rows_and_non_providers_are_excluded(self):
        matrix = ('| [WakuOASIS](../Waku.csproj) | Non-storage | Yes |\n'
                  '| [RedisOASIS](../Redis.csproj) | Storage | Yes |\n')
        excluded = not_applicable(matrix)
        self.assertIn('WakuOASIS', excluded)
        self.assertIn('AllProviders', excluded)
        self.assertNotIn('RedisOASIS', excluded)

    def test_retired_providers_are_excluded(self):
        matrix = ('| [FaunaOASIS](../Fauna.csproj) | Document | Yes | Retired | Retired 2026-11-29: hosted FaunaDB shut down (2025) |\n'
                  '| [RedisOASIS](../Redis.csproj) | Storage | Yes | Passed | Retired keys are swept nightly |\n')
        excluded = not_applicable(matrix)
        self.assertIn('FaunaOASIS', excluded)
        self.assertNotIn('RedisOASIS', excluded)


if __name__ == '__main__':
    unittest.main()
