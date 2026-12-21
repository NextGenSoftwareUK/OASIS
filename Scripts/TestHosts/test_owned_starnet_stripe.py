"""Tests the protected Stripe Sandbox and DNA database configuration without provider traffic."""
import json
import os
from pathlib import Path
import unittest
import tempfile
from uuid import uuid4
from unittest.mock import patch

from qualify_web4_combined_startup import configuration, prepare_starnet_billing, starnet_stripe_sandbox
from owned_starnet_stripe import applied_receipt, event_release_date, owned_event, rejection_category


class OwnedStarnetStripeConfigurationTests(unittest.TestCase):
    test_key = 'sk_test_fixtureNotARealCredential'
    test_prices = {'bronze': 'price_testBronze', 'silver': 'price_testSilver', 'gold': 'price_testGold'}

    def test_api_mismatch_reports_only_release_date(self):
        for version in ('2024-10-28.acacia', '2024-10-28'):
            self.assertEqual('2024-10-28', event_release_date(json.dumps(dict(api_version=version))))
        for version in (None, [], 'private', '2024-10-28.acacia private', '2024-10-28\n'):
            self.assertEqual('unknown', event_release_date(json.dumps(dict(api_version=version))))

    def test_webhook_proof_requires_the_matching_ledger_outcome(self):
        complete = 'checkout.session.completed'
        expiry = 'checkout.session.expired'
        for kind in (complete, 'customer.subscription.created', 'customer.subscription.updated',
                     'customer.subscription.deleted'):
            for diag in ('applied', 'already_applied'):
                self.assertTrue(applied_receipt(kind, 200, {'processed': True, 'diag': diag}))
        expired = {'processed': True, 'diag': 'checkout_expiry_recorded'}
        self.assertTrue(applied_receipt(expiry, 200, expired))
        self.assertFalse(applied_receipt(complete, 200, expired))
        self.assertFalse(applied_receipt(expiry, 200, {'processed': True, 'diag': 'applied'}))
        self.assertFalse(applied_receipt(expiry, 500, expired))
        for receipt in (None, {'processed': True}, {'processed': 1, 'diag': 'applied'},
                        {'processed': True, 'diag': 'other_ledger_checkout'}):
            self.assertFalse(applied_receipt(complete, 200, receipt))

    def test_only_fixed_categories_leave_the_webhook_bridge(self):
        for message, reason in [('API version mismatch', 'api-version'), ('Invalid signature', 'signature'),
                                ('private details', 'invalid-event')]:
            self.assertEqual(reason, rejection_category(400, {
                'code': 'INVALID_STRIPE_WEBHOOK', 'message': message + ' sensitive data'}))
        self.assertEqual('http-500', rejection_category(500, {'code': 'private details'}))
        self.assertEqual('http-403', rejection_category(403, None))

    def environment(self, key='', prices='', ci='true'):
        return {
            'OASIS_STARNET_STRIPE_TEST_SECRET': key,
            'OASIS_STARNET_STRIPE_PRICE_IDS': prices,
            'GITHUB_ACTIONS': ci,
        }

    def test_missing_and_live_configuration_cannot_admit_stripe(self):
        with patch.dict(os.environ, self.environment()):
            self.assertIsNone(starnet_stripe_sandbox())
        for key, prices, ci in (
            ('sk_live_notAllowed', json.dumps(self.test_prices), 'true'),
            (self.test_key, '', 'true'),
            (self.test_key, json.dumps({'bronze': 'price_testBronze'}), 'true'),
            (self.test_key, json.dumps(self.test_prices), 'false'),
        ):
            with patch.dict(os.environ, self.environment(key, prices, ci)):
                with self.assertRaises(RuntimeError):
                    starnet_stripe_sandbox()

    def test_four_plan_map_only_enables_self_service_prices(self):
        plans = {k.title(): v for k, v in self.test_prices.items()}
        plans['Enterprise'] = 'price_testEnterprise'
        plans['Silver'] = ' price_testSilver '
        with patch.dict(os.environ, self.environment(self.test_key, json.dumps(plans))):
            self.assertEqual((self.test_key, self.test_prices), starnet_stripe_sandbox())
        native = {'STRIPE_PRICE_' + key.upper(): value for key, value in plans.items()}
        with patch.dict(os.environ, self.environment(self.test_key, json.dumps(native))):
            self.assertEqual((self.test_key, self.test_prices), starnet_stripe_sandbox())
        dna = {'Price' + key: value for key, value in plans.items()}
        with patch.dict(os.environ, self.environment(self.test_key, json.dumps(dna))):
            self.assertEqual((self.test_key, self.test_prices), starnet_stripe_sandbox())
        with patch.dict(os.environ, self.environment(self.test_key, json.dumps(dna | {'gold': 'price_other'}))):
            with self.assertRaises(RuntimeError):
                starnet_stripe_sandbox()
        for extra in ({'bronze': 'price_extra'}, {'Other': 'price_other'},
                      {'Gold': plans['Silver']}, {'Enterprise': 'invalid'}):
            with patch.dict(os.environ, self.environment(self.test_key, json.dumps(plans | extra))):
                with self.assertRaises(RuntimeError):
                    starnet_stripe_sandbox()

    def test_duplicate_json_keys_cannot_silently_replace_a_price(self):
        prices = '{"bronze":"price_wrong",' + json.dumps(self.test_prices)[1:]
        with patch.dict(os.environ, self.environment(self.test_key, prices)):
            with self.assertRaisesRegex(RuntimeError, '^Stripe Sandbox plan keys must be unique.$'):
                starnet_stripe_sandbox()

    def test_main_run_records_bad_billing_and_removes_both_inputs_before_continuing(self):
        for prices in ('{}', 'not-json', ''):
            env = self.environment(self.test_key, prices)
            env['OASIS_STARTUP_STARNET_MAIN_NATIVE'] = 'true'
            with patch.dict(os.environ, env, clear=True), patch('builtins.print') as log:
                self.assertEqual({'Stripe': 'sandbox-configuration-rejected'}, prepare_starnet_billing())
                self.assertIsNone(starnet_stripe_sandbox())
                log.assert_called_once_with('STARNET fixture failed: Stripe Sandbox configuration rejected.')

    def test_plans_only_fails_immediately_and_valid_main_keeps_sandbox_enabled(self):
        with patch.dict(os.environ, {'OASIS_STARTUP_STARNET_PLANS': 'true'}, clear=True):
            with self.assertRaisesRegex(RuntimeError, 'Missing protected'):
                prepare_starnet_billing()
        env = self.environment(self.test_key, json.dumps(self.test_prices))
        env['OASIS_STARTUP_STARNET_MAIN_NATIVE'] = 'true'
        with patch.dict(os.environ, env, clear=True):
            self.assertEqual({}, prepare_starnet_billing())
            self.assertEqual((self.test_key, self.test_prices), starnet_stripe_sandbox())

    def test_starnet_billing_keeps_both_stores_on_the_existing_dna_database(self):
        root = Path(os.environ.get('OASIS_TEST_DNA_ROOT', Path(__file__).resolve().parents[2]))
        dna = json.loads((root / 'OASIS Architecture/NextGenSoftware.OASIS.API.DNA/Default/OASIS_DNA.json')
                         .read_text(encoding='utf-8-sig'))
        expected_database = dna['OASIS']['StorageProviders']['MongoDBOASIS']['DBName']
        with patch.dict(os.environ, self.environment(self.test_key, json.dumps(self.test_prices))):
            env = configuration(root, 'mongodb://127.0.0.1:27017', 'owned_fixture', starnet=True)
        metadata_base = json.loads(env['OASIS_DNA_JSON'])['OASIS']['OASISAPIURL']
        self.assertEqual('http://starnet-web4:8080/api', metadata_base)
        self.assertLessEqual(len((metadata_base + '/data/load-file/' + str(uuid4())).encode()), 100)
        self.assertEqual(expected_database, env['SUBSCRIPTION_MONGODB_DATABASE'])
        self.assertEqual(expected_database, env['SUBSCRIPTION_OUTBOX_DATABASE'])
        self.assertEqual(expected_database,
                         json.loads(env['OASIS_DNA_JSON'])['OASIS']['StorageProviders']['MongoDBOASIS']['DBName'])
        self.assertEqual(self.test_key, env['STRIPE_SECRET_KEY'])
        self.assertEqual(self.test_prices['bronze'], env['STRIPE_PRICE_BRONZE'])
        self.assertEqual('false', env['SUBSCRIPTION_USAGE_ENABLED'])
        self.assertEqual('', env['STRIPE_WEBHOOK_SECRET'])

        with patch.dict(os.environ, self.environment()):
            disabled = configuration(root, 'mongodb://127.0.0.1:27017', 'owned_fixture', starnet=True)
        self.assertEqual('', disabled['STRIPE_SECRET_KEY'])
        self.assertEqual(expected_database, disabled['SUBSCRIPTION_MONGODB_DATABASE'])
        self.assertEqual(expected_database, disabled['SUBSCRIPTION_OUTBOX_DATABASE'])


    def test_webhook_admission_requires_exact_run_owner_and_test_mode(self):
        owner = str(uuid4())
        database = 'owned-dna-database'
        event = {'type': 'checkout.session.completed', 'livemode': False, 'data': {'object': {
            'livemode': False,
            'metadata': {'avatar_id': owner, 'oasis_ledger_scope': database, 'plan_id': 'bronze'},
        }}}
        with tempfile.TemporaryDirectory() as directory:
            owners = Path(directory) / 'owners.json'
            self.assertIsNone(owned_event(json.dumps(event).encode(), owners, database))
            owners.write_text(json.dumps([owner]))
            self.assertEqual('checkout.session.completed', owned_event(json.dumps(event).encode(), owners, database))
            for field, value in (('avatar_id', str(uuid4())), ('oasis_ledger_scope', 'other-database'), ('plan_id', 'free')):
                copy = json.loads(json.dumps(event))
                copy['data']['object']['metadata'][field] = value
                self.assertIsNone(owned_event(json.dumps(copy).encode(), owners, database))
            for live_path in (event, event['data']['object']):
                live_path['livemode'] = True
                self.assertIsNone(owned_event(json.dumps(event).encode(), owners, database))
                live_path['livemode'] = False
            event['type'] = 'invoice.paid'
            self.assertIsNone(owned_event(json.dumps(event).encode(), owners, database))
            self.assertIsNone(owned_event(b'not-json', owners, database))


if __name__ == '__main__':
    unittest.main()
