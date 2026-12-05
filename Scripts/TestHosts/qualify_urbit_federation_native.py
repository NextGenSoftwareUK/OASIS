"""Actual Urbit + canonical Mongo federation on one owned internal network."""
import json
import os
from pathlib import Path
import re
import subprocess
import sys

from owned_urbit_mongo import owned_mongo
from owned_urbit_tls import owned_contacts_https, qualify_contacts_https
from qualify_urbit_contacts_book import load_fixture, qualify_book
from qualify_urbit_contacts_http import native_http
from qualify_urbit_contacts_install import main
from qualify_urbit_web4_native import run_native_case


def qualify_shipping_browser(context, code):
    source_root = Path(os.environ['OASIS_URBIT_BROWSER_API_ROOT']).resolve(strict=True)
    digest = os.environ['OASIS_URBIT_BROWSER_API_DIGEST']
    assert re.fullmatch(r'sha256:[a-f0-9]{64}', digest)
    with owned_contacts_https(context) as (host, port, certificate):
        token = subprocess.run(context['http_command']([
            sys.executable, '-B', str(Path(__file__).with_name('owned_urbit_tls.py')),
            'token', host, port, str(certificate)]), input=code, capture_output=True, text=True, timeout=30)
        if token.returncode != 0 or not re.fullmatch(r'0v[0-9a-v]+(?:\.[0-9a-v]+)*', token.stdout.strip()):
            raise RuntimeError('Native Urbit source did not issue the owned login token.')
        plan = {'host': host, 'port': int(port), 'certificate': str(certificate),
                'token': token.stdout.strip(), 'network': context['report']['owner'] + '-http'}
        result = subprocess.run(
            [sys.executable, '-B', 'Scripts/TestHosts/qualify_web4_combined_startup.py',
             '--digest', digest, '--profile', 'cql-api'],
            cwd=source_root, env=dict(os.environ, OASIS_SANDBOX_URBIT_BROWSER_SOURCE=json.dumps(plan)),
            timeout=640)
        result.check_returncode()
        context['report']['shippingOwnerBrowserVerified'] = True


def federation_phase(context, phase, code, mongo):
    context['report'][phase + 'HttpsContacts'] = qualify_contacts_https(context, code)
    proof = run_native_case(context, phase, code,
        'UrbitNativeWeb4FederationReadsOwnedMongoCopies', 'federation',
        dict(mongoUri=mongo['mongoUri'], mongoDatabase=mongo['database'], owner=mongo['owner']))
    for key, expected in dict(phase=phase, nativeFederationQualified=True, fullCount=5, subsetCount=4,
                              nativePointReadCount=6, unrelatedCanonicalCopyExcluded=True,
                              rejectedRequestsReadNeitherSource=True, sourceDocumentsPreserved=True,
                              copySeedCount=3 if phase == 'beforeRestart' else 0,
                              ownedDatabaseAbsent=phase == 'afterRestart', controlledIdentityAndOutbox=True,
                              productionJwtQualified=False, durableBillingQualified=False,
                              cqlQualified=False, liveDeployment=False).items():
        assert proof[key] == expected, key
    for key in ['canonicalSourceSha256', 'federationProjectionSha256']:
        assert re.fullmatch('[0-9a-f]{64}', proof[key])
    if phase == 'beforeRestart' and os.environ.get('OASIS_URBIT_BROWSER_API_ROOT'):
        qualify_shipping_browser(context, code)
    return {key: proof[key] for key in ['nativeFederationQualified', 'canonicalSourceSha256',
                                       'federationProjectionSha256', 'copySeedCount', 'ownedDatabaseAbsent']}


def initialized(context):
    with owned_mongo(context) as mongo:
        qualify_book(context, http_reader=lambda current, phase: native_http(current, phase,
            web4_reader=lambda active, step, code: federation_phase(active, step, code, mongo)))


if __name__ == '__main__':
    main(on_initialized=initialized, http_transport=True, fixture_loader=load_fixture)
