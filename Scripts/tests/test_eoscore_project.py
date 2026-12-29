"""EOSNewYork.EOSCore uses Core utilities and its sources also compile into the EOSIOOASIS provider."""
import pathlib
import re
import unittest

ROOT = pathlib.Path(__file__).resolve().parents[2]
PROVIDER = ROOT / "Providers/Blockchain/NextGenSoftware.OASIS.API.Providers.EOSIOOASIS"
EOSCORE = PROVIDER / "EOSNewYork.EOSCore/EOSNewYork.EOSCore.csproj"
CORE = ROOT / "OASIS Architecture/NextGenSoftware.OASIS.API.Core/NextGenSoftware.OASIS.API.Core.csproj"


def versions(project):
    found = re.findall(r'<PackageReference Include="([^"]+)" Version="([^"]+)"', project.read_text(encoding="utf-8-sig"))
    return {name.lower(): tuple(int(part) for part in version.split(".")) for name, version in found}


class EosCoreProjectTests(unittest.TestCase):
    def test_references_core(self):
        reference = re.search(r'<ProjectReference Include="([^"]+NextGenSoftware\.OASIS\.API\.Core\.csproj)"',
                              EOSCORE.read_text(encoding="utf-8-sig"))
        self.assertIsNotNone(reference)
        target = (EOSCORE.parent / reference.group(1).replace("\\", "/")).resolve()
        self.assertEqual(CORE.resolve(), target)

    def test_does_not_downgrade_packages(self):
        own = versions(EOSCORE)
        floors = {"microsoft.extensions.http": (8, 0, 0)}
        if CORE.exists():
            floors.update({name: version for name, version in versions(CORE).items() if name in own})
        for name, floor in floors.items():
            self.assertGreaterEqual(own[name], floor, name)

    def test_provider_excludes_standalone_build_output(self):
        provider = (PROVIDER / "NextGenSoftware.OASIS.API.Providers.EOSIOOASIS.csproj").read_text(encoding="utf-8-sig")
        self.assertIn("EOSNewYork.EOSCore/obj/**", provider)
        self.assertIn("EOSNewYork.EOSCore/bin/**", provider)


if __name__ == "__main__":
    unittest.main()
