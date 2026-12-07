"""The provider completeness audit must not count a body that only returns a refusal helper as done.

Runs the real script over a throwaway provider tree. Run: python Scripts/test_provider_completeness_audit.py
"""
import json
import os
import shutil
import subprocess
import sys
import tempfile
import unittest

SCRIPT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "provider_completeness_audit.py")

PROVIDER = """
public class SampleOASIS
{
    private static OASISResult<T> NoRecordStore<T>()
    {
        var result = new OASISResult<T>();
        OASISErrorHandling.HandleError(ref result, "Sample holds no records.");
        return result;
    }

    private static Task<OASISResult<T>> NoRecordStoreAsync<T>() => Task.FromResult(NoRecordStore<T>());

    public Task<OASISResult<bool>> AsyncHelper() => NoRecordStoreAsync<bool>();

    public Task<OASISResult<(string A, string B)>> TupleResult() => NoRecordStoreAsync<(string, string)>();

    public OASISResult<bool> ExpressionBodied() => NoRecordStore<bool>();

    public Task<OASISResult<bool>> WrappedInTask() => Task.FromResult(NoRecordStore<bool>());

    public async Task<OASISResult<bool>> AsyncBlock() { await Task.CompletedTask; return NoRecordStore<bool>(); }

    public OASISResult<bool> ReturnBlock()
    {
        return NoRecordStore<bool>();
    }

    public OASISResult<bool> DelegatesElseReadOnly() => _evm != null ? _evm.Delete() : Unsupported<bool>("This service is read-only.");

    public OASISResult<bool> DelegatesWhenConfigured() => _store != null ? _store.Delete() : NoRecordStore<bool>();

    public async Task<OASISResult<bool>> CallsBackendFirst() { if (_store != null) return await _store.DeleteAsync(); return NoRecordStore<bool>(); }
}
"""


class RefusalOnlyBodies(unittest.TestCase):
    def test_refusal_only_bodies_are_not_done(self):
        with tempfile.TemporaryDirectory() as root:
            for folder in ("Scripts", "Docs/Devs", "Providers/Other/NextGenSoftware.OASIS.API.Providers.SampleOASIS"):
                os.makedirs(os.path.join(root, folder))
            shutil.copy(SCRIPT, os.path.join(root, "Scripts"))
            with open(os.path.join(root, "Providers/Other/NextGenSoftware.OASIS.API.Providers.SampleOASIS/SampleOASIS.cs"), "w") as f:
                f.write(PROVIDER)
            matrix = os.path.join(root, "matrix.json")
            subprocess.run([sys.executable, os.path.join(root, "Scripts", "provider_completeness_audit.py"), matrix],
                           check=True, capture_output=True)
            with open(matrix) as f:
                (methods,) = json.load(f).values()

        for name in ("ExpressionBodied", "WrappedInTask", "AsyncBlock", "ReturnBlock", "AsyncHelper", "TupleResult"):
            self.assertEqual("stub", methods[name], name)
        for name in ("DelegatesWhenConfigured", "DelegatesElseReadOnly", "CallsBackendFirst"):
            self.assertEqual("real", methods[name], name)


if __name__ == "__main__":
    unittest.main()
