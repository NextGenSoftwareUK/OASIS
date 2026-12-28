import tempfile
import unittest
from pathlib import Path

from owned_process import open_links


class OpenLinksTests(unittest.TestCase):
    def test_a_descriptor_that_closes_while_listing_is_left_out(self):
        with tempfile.TemporaryDirectory() as root:
            descriptors = Path(root) / "7" / "fd"
            descriptors.mkdir(parents=True)
            (descriptors / "3").touch()
            (descriptors / "4").touch()

            def readlink(path):
                if path.name == "4":
                    raise FileNotFoundError(path)
                return "socket:[1]"

            self.assertEqual({"socket:[1]"}, open_links(7, proc=Path(root), readlink=readlink))


if __name__ == "__main__":
    unittest.main()
