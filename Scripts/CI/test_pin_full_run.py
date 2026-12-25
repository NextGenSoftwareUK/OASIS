import unittest

import pin_full_run as full


class PinFullRunTests(unittest.TestCase):
    def test_nothing_is_pending_after_a_completed_run_of_the_same_pins(self):
        self.assertEqual(full.pending({'pins': 'a', 'started': ['x', 'y']}, 'a', ['x', 'y'], False)[0], [])

    def test_an_unfinished_run_is_resumed(self):
        self.assertEqual(full.pending({'pins': 'a', 'started': ['x']}, 'a', ['x', 'y'], False)[0], ['y'])

    def test_new_pins_or_force_start_everything(self):
        state = {'pins': 'a', 'started': ['x', 'y']}
        self.assertEqual(full.pending(state, 'b', ['x', 'y'], False)[0], ['x', 'y'])
        self.assertEqual(full.pending(state, 'a', ['x', 'y'], True)[0], ['x', 'y'])

    def test_only_success_is_green(self):
        latest = {'x': {'conclusion': 'success'}, 'y': {'conclusion': None, 'status': 'queued', 'html_url': 'u'}}
        self.assertEqual(full.not_green(['x', 'y', 'z'], latest), ['- y: queued u', '- z: no run'])


if __name__ == '__main__':
    unittest.main()
