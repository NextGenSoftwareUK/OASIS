"""Every Docker entrypoint joins OASIS_DNA_JSON, OASIS_DNA_JSON_2, ... into /app/OASIS_DNA.json and hands the whole DNA to
the process it starts as OASIS_DNA_JSON, with the part variables removed (Railway caps one variable at 32,768 characters).

    python3 -m unittest discover -s Scripts -p test_docker_entrypoint_dna.py
"""
import glob, json, os, shutil, subprocess, tempfile, unittest

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), '..'))
ENTRYPOINTS = sorted(glob.glob(os.path.join(ROOT, 'Docker', 'entrypoint*.sh')))
DNA = {"OASIS": {"Note": "x $HOME `id` \\ \"quoted\" é", "Sandbox": {"Enabled": True}}}


def run(entrypoint, environment):
    """Runs the entrypoint's DNA handling with the output file in a temporary folder and the final exec replaced by a
    dump of the OASIS_DNA_JSON* variables the started process would see."""
    folder = tempfile.mkdtemp()
    try:
        out = os.path.join(folder, 'OASIS_DNA.json').replace('\\', '/')
        script = []
        with open(entrypoint, encoding='utf-8') as stream:
            lines = stream.read().split('\n')
        for line in lines:
            line = line.replace('/app/OASIS_DNA.json', out)
            if line.startswith('exec ') or line.lstrip().startswith('exec node'):
                line = 'env | grep "^OASIS_DNA_JSON" | sort; exit 0'
            script.append(line)
        # Stop before the sandbox section of the ONODE entrypoint: only the DNA handling is under test.
        text = '\n'.join(script)
        marker = '# Native sandboxes'
        if marker in text:
            text = text[:text.index(marker)] + 'env | grep "^OASIS_DNA_JSON" | sort; exit 0\n'
        path = os.path.join(folder, 't.sh')
        with open(path, 'w', encoding='utf-8', newline='\n') as stream:
            stream.write(text)
        env = {k: v for k, v in os.environ.items() if not k.startswith('OASIS_DNA_JSON')}
        env.update(environment)
        result = subprocess.run([shutil.which('sh'), path], env=env, capture_output=True, text=True, encoding='utf-8')
        written = None
        if os.path.exists(out):
            with open(out, encoding='utf-8') as stream:
                written = stream.read()
        return result, written
    finally:
        shutil.rmtree(folder, ignore_errors=True)


class EntrypointDna(unittest.TestCase):
    def test_there_are_seven_entrypoints(self):
        self.assertEqual(len(ENTRYPOINTS), 7)

    def test_parts_are_joined_and_exported_whole(self):
        text = json.dumps(DNA, ensure_ascii=False, separators=(',', ':'))
        parts = {'OASIS_DNA_JSON': text[:10], 'OASIS_DNA_JSON_2': text[10:25], 'OASIS_DNA_JSON_3': text[25:]}
        for entrypoint in ENTRYPOINTS:
            with self.subTest(os.path.basename(entrypoint)):
                result, written = run(entrypoint, parts)
                self.assertEqual(result.returncode, 0, result.stderr)
                self.assertEqual(written, text)
                self.assertIn('from 3 part(s)', result.stdout)
                seen = [line for line in result.stdout.splitlines() if line.startswith('OASIS_DNA_JSON')]
                self.assertEqual(seen, ['OASIS_DNA_JSON=' + text])

    def test_single_variable_is_unchanged(self):
        text = json.dumps(DNA, ensure_ascii=False)
        for entrypoint in ENTRYPOINTS:
            with self.subTest(os.path.basename(entrypoint)):
                result, written = run(entrypoint, {'OASIS_DNA_JSON': text})
                self.assertEqual(written, text)
                self.assertIn('from 1 part(s)', result.stdout)
                self.assertIn('OASIS_DNA_JSON=' + text, result.stdout)

    def test_joining_stops_at_the_first_missing_part(self):
        result, written = run(ENTRYPOINTS[0], {'OASIS_DNA_JSON': 'a', 'OASIS_DNA_JSON_2': 'b', 'OASIS_DNA_JSON_4': 'z'})
        self.assertEqual(written, 'ab')
        self.assertIn('OASIS_DNA_JSON_4=z', result.stdout)  # not a contiguous part, so not consumed


if __name__ == '__main__':
    unittest.main()
