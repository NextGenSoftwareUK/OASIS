import os
import tempfile
import unittest

from check_zero_test_projects import empty_test_projects, placeholder_harnesses

SDK = '<Project><PackageReference Include="Microsoft.NET.Test.Sdk" />{}</Project>'


class ZeroTestProjectsTests(unittest.TestCase):
    def write(self, root, path, text):
        full = os.path.join(root, path)
        os.makedirs(os.path.dirname(full), exist_ok=True)
        with open(full, 'w', encoding='utf-8') as handle:
            handle.write(text)

    def test_reports_only_projects_with_nothing_to_run(self):
        with tempfile.TemporaryDirectory() as root:
            self.write(root, 'Empty.IntegrationTests/Empty.IntegrationTests.csproj', SDK.format(''))
            self.write(root, 'Commented.UnitTests/Commented.UnitTests.csproj', SDK.format(''))
            self.write(root, 'Commented.UnitTests/A.cs', '// [Fact]\n/*\n[TestMethod]\n*/\nclass A { }')
            self.write(root, 'NoSdk.Tests/NoSdk.Tests.csproj', '<Project />')
            self.write(root, 'Real.UnitTests/Real.UnitTests.csproj', SDK.format(''))
            self.write(root, 'Real.UnitTests/A.cs', 'class A {\n    [SkippableFact] public void B() { } }')
            self.write(root, 'shared/Shared.cs', 'class S {\n    [TestMethod] public void T() { } }')
            self.write(root, 'Linked.Tests/Linked.Tests.csproj', SDK.format('<Compile Include="..' + chr(92) + 'shared' + chr(92) + 'Shared.cs" />'))
            self.write(root, 'Library/Library.csproj', '<Project />')
            self.write(root, 'Program.Tests/Program.Tests.csproj', '<Project><OutputType>Exe</OutputType></Project>')
            self.write(root, '.github/workflows/ci.yml', 'run: dotnet run --project Program.Tests')

            self.assertEqual(empty_test_projects(root), [
                'Commented.UnitTests/Commented.UnitTests.csproj',
                'Empty.IntegrationTests/Empty.IntegrationTests.csproj',
                'NoSdk.Tests/NoSdk.Tests.csproj',
            ])

    def test_reports_harnesses_that_are_still_the_console_template(self):
        with tempfile.TemporaryDirectory() as root:
            self.write(root, 'A.TestHarness/A.TestHarness.csproj', '<Project />')
            self.write(root, 'A.TestHarness/Program.cs', 'Console.WriteLine("Hello, World!");')
            self.write(root, 'B.TestHarness/B.TestHarness.csproj', '<Project />')
            self.write(root, 'B.TestHarness/Program.cs', '// was Hello, World' + chr(10) + 'return Run();')

            self.assertEqual(placeholder_harnesses(root), ['A.TestHarness/A.TestHarness.csproj'])


if __name__ == '__main__':
    unittest.main()
