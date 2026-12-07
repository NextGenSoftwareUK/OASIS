"""Fails when a test project has no test to run: `dotnet test` passes such a project, so nothing else catches it."""
import glob
import os
import re
import sys

SKIP = {'bin', 'obj', 'node_modules', '.git', '.claude', 'Archived', 'External Libs'}
# [Fact], [Theory], [Test], [TestCase], [TestMethod] and derived ones such as [SkippableFact] or [DockerTheory].
ATTRIBUTE = re.compile(r'^\s*\[(?:[\w.]*(?:Fact|Theory|TestMethod)|Test|TestCase(?:Source)?)\b', re.M)
TEST_PACKAGE = re.compile(r'Microsoft\.NET\.Test\.Sdk|Sdk="MSTest\.Sdk|<IsTestProject>\s*true', re.I)
TEST_NAME = re.compile(r'\.(UnitTests?|IntegrationTests?|Tests)\.csproj$', re.I)
COMMENT = re.compile(r'/\*.*?\*/|^\s*//[^\n]*', re.S | re.M)


def projects(root):
    for folder, dirs, files in os.walk(root):
        dirs[:] = [d for d in dirs if d not in SKIP]
        for name in files:
            if name.endswith('.csproj'):
                yield os.path.join(folder, name)


def read(path):
    with open(path, encoding='utf-8-sig', errors='replace') as handle:
        return handle.read()


def sources(project):
    """The project's own .cs files and the files it links with Compile Include."""
    folder = os.path.dirname(project)
    for current, dirs, files in os.walk(folder):
        dirs[:] = [d for d in dirs if d not in SKIP]
        for name in files:
            if name.endswith('.cs'):
                yield os.path.join(current, name)
    text = re.sub(r'<!--.*?-->', '', read(project), flags=re.S)
    for include in re.findall(r'<Compile\s+Include="([^"]+)"', text):
        for part in include.split(';'):
            yield from glob.glob(os.path.normpath(os.path.join(folder, part.replace(chr(92), '/'))), recursive=True)


def is_test_project(project):
    """By what it references or by its name: a *Tests project without a test SDK runs nothing under `dotnet test` too."""
    text = re.sub(r'<!--.*?-->', '', read(project), flags=re.S)
    return bool(TEST_PACKAGE.search(text) or TEST_NAME.search(os.path.basename(project)))


def run_as_program(project, workflows):
    """A console test program (no test SDK) counts when a workflow runs it; it fails by its exit code."""
    text = read(project)
    return ('<OutputType>Exe</OutputType>' in text and not TEST_PACKAGE.search(text)
            and os.path.basename(os.path.dirname(project)) in workflows)


def empty_test_projects(root):
    workflows = ''.join(read(path) for path in glob.glob(os.path.join(root, '.github', 'workflows', '*.yml')))
    empty = []
    for project in projects(root):
        if not is_test_project(project) or run_as_program(project, workflows):
            continue
        if not any(ATTRIBUTE.search(COMMENT.sub('', read(path))) for path in sources(project)):
            empty.append(os.path.relpath(project, root).replace(os.sep, '/'))
    return sorted(empty)


def placeholder_harnesses(root):
    """A *.TestHarness that is still the new-console template runs nothing of the thing it is named after."""
    found = []
    for project in projects(root):
        if not project.lower().endswith('harness.csproj'):
            continue
        program = os.path.join(os.path.dirname(project), 'Program.cs')
        if os.path.exists(program) and 'Hello, World' in COMMENT.sub('', read(program)):
            found.append(os.path.relpath(project, root).replace(os.sep, '/'))
    return sorted(found)


if __name__ == '__main__':
    top = sys.argv[1] if len(sys.argv) > 1 else '.'
    found = empty_test_projects(top)
    hello = placeholder_harnesses(top)
    for path in found:
        print('NO TESTS  ' + path)
    for path in hello:
        print('PLACEHOLDER HARNESS  ' + path)
    print(f'{len(found)} test project(s) with no tests, {len(hello)} placeholder harness(es)')
    sys.exit(1 if found or hello else 0)
