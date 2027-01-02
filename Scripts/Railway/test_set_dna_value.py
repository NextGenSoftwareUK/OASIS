"""Tests for set_dna_value.edit. Usage: py -3 -B Scripts/Railway/test_set_dna_value.py (no network, no secrets)."""
import json
import unittest

import set_dna_value as s

FAILOVER = "OASIS.StorageProviders.AutoFailOverProviders"
BALANCE = "OASIS.StorageProviders.AutoLoadBalanceEnabled"


def dna(failover):
    return json.dumps({"OASIS": {"StorageProviders": {
        "AutoFailOverProviders": failover, "AutoLoadBalanceEnabled": True,
        "AutoReplicationProviders": "MongoDBOASIS, SolanaOASIS", "Other": "kept"}}}, indent=2)


class SetDnaValueTests(unittest.TestCase):
    def test_removes_providers_from_a_comma_string_keeping_order_and_form(self):
        text = dna("MongoDBOASIS, SolanaOASIS, Neo4jOASIS, ArbitrumOASIS, IPFSOASIS")
        new, _, values, others = s.edit(text, dict([
            s.parse_change(FAILOVER + "-=ArbitrumOASIS,SolanaOASIS,RootstockOASIS"),
            s.parse_change(BALANCE + "=false")]))
        self.assertEqual("MongoDBOASIS, Neo4jOASIS, IPFSOASIS", values[FAILOVER])
        self.assertEqual(False, json.loads(new)["OASIS"]["StorageProviders"]["AutoLoadBalanceEnabled"])
        self.assertEqual(text.replace("MongoDBOASIS, SolanaOASIS, Neo4jOASIS, ArbitrumOASIS, IPFSOASIS",
                                      values[FAILOVER]).replace('Enabled": true', 'Enabled": false'), new)
        self.assertEqual(2, others)

    def test_removes_from_a_json_list_and_leaves_it_a_list(self):
        _, _, values, _ = s.edit(dna(["MongoDBOASIS", "SolanaOASIS"]),
                                 dict([s.parse_change(FAILOVER + "-=SolanaOASIS")]))
        self.assertEqual(["MongoDBOASIS"], values[FAILOVER])

    def test_nothing_to_remove_changes_nothing(self):
        text = dna("MongoDBOASIS,Neo4jOASIS")
        new, _, _, _ = s.edit(text, dict([s.parse_change(FAILOVER + "-=SolanaOASIS")]))
        self.assertEqual(text, new)

    def test_refuses_to_empty_a_list_or_to_change_how_it_is_stored(self):
        with self.assertRaises(ValueError):
            s.edit(dna("SolanaOASIS"), dict([s.parse_change(FAILOVER + "-=SolanaOASIS")]))
        with self.assertRaises(ValueError):
            s.edit(dna("MongoDBOASIS"), {FAILOVER: ["Neo4jOASIS"]})

    def test_refuses_anything_that_is_not_provider_names(self):
        with self.assertRaises(SystemExit):
            s.parse_change(FAILOVER + '="mongodb://user:pw@host"')


if __name__ == "__main__":
    unittest.main()
