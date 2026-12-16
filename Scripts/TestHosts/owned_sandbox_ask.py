"""Start the real WEB6 Ask backend and a pinned model in an owned CI network."""
import json
import os
from pathlib import Path
import re
import tempfile
import time
from uuid import NAMESPACE_URL, uuid5

_ML_IMAGE = 'ollama/ollama@sha256:2c9595c555fd70a28363489ac03bd5bf9e7c5bdf2890373c3a830ffd7252ce6d'
_MODEL = 'llama3.2:latest'
_MODEL_SHA = 'a80c4f17acd55265feec403c7aef86be0c25983ab279d83f3bcd3abbcb5b8b72'
_WEB6_REPO = 'ghcr.io/nextgensoftwareuk/oasis-web6-places-ci'


def start_model(docker, marker, network, created):
    labels = ('--label', 'oasis.startup.owner='+marker, '--label', 'owner=sandy-gpt')
    container, volume = marker+'_ollama', marker+'_ollama_models'
    docker('system', 'df', timeout=30)
    docker('pull', _ML_IMAGE, timeout=240)
    docker('volume', 'create', *labels, volume)
    created.append(('volume', volume))
    docker('create', '--name', container, *labels, '--network', 'bridge',
           '--volume', volume+':/root/.ollama', '--env', 'OLLAMA_NO_CLOUD=1',
           '--env', 'OLLAMA_CONTEXT_LENGTH=16384', '--env', 'OLLAMA_NUM_PARALLEL=1', '--env', 'OLLAMA_KEEP_ALIVE=20m',
           _ML_IMAGE)
    created.append(('container', container))
    docker('start', container)
    deadline = time.monotonic()+45
    while docker('exec', container, 'ollama', 'list', check=False, timeout=8).returncode:
        if time.monotonic() > deadline:
            raise RuntimeError('Owned Ollama did not start')
        time.sleep(2)
    docker('exec', container, 'ollama', 'pull', _MODEL, timeout=600)
    digest = docker('exec', container, 'sha256sum',
                    '/root/.ollama/models/manifests/registry.ollama.ai/library/llama3.2/latest').stdout.split()[0]
    if digest != _MODEL_SHA:
        raise RuntimeError('Owned Ollama model manifest changed')
    docker('network', 'disconnect', 'bridge', container)
    docker('network', 'connect', '--alias', 'sandbox-ollama', network, container)
    state = json.loads(docker('inspect', container).stdout)[0]
    if set(state['NetworkSettings']['Networks']) != {network}:
        raise RuntimeError('Owned Ollama model must serve only on the internal network')
    return state['NetworkSettings']['Networks'][network]['IPAddress']


def start_web6(docker, processes, marker, api, fixture_env, created, *, validate_storage=None):
    web6 = marker+'_sandbox_web6'
    digest = os.environ.get('OASIS_SANDBOX_ASK_WEB6_DIGEST', '')
    if not re.fullmatch(r'sha256:[a-f0-9]{64}', digest):
        raise RuntimeError('The isolated Ask test requires an immutable WEB6 image digest')
    image = _WEB6_REPO + '@' + digest
    web6_env = {
        'OASIS_DNA_JSON': fixture_env['OASIS_DNA_JSON'],
        'PORT': '8081',
        'ASPNETCORE_ENVIRONMENT': 'Production',
        'ASPNETCORE_FORWARDEDHEADERS_ENABLED': 'true',
        'WEB4_API_BASE_URL': 'http://127.0.0.1:8080',
        'SUBSCRIPTION_USAGE_ENABLED': 'true',
        'SUBSCRIPTION_SERVICE_KEY_WEB6': fixture_env['SUBSCRIPTION_SERVICE_KEY_WEB6'],
        'SUBSCRIPTION_HOLON_OUTBOX_OWNER_ID': str(uuid5(NAMESPACE_URL, f'oasis-owned-web6-ask:{marker}')),
        'OLLAMA_BASE_URL': 'http://sandbox-ollama:11434',
        'OLLAMA_FREE_MODEL': _MODEL.split(':', 1)[0],
    }
    if validate_storage is not None:
        validate_storage(web6_env, 'WEB6')
    docker('pull', image, timeout=240)
    directory = processes.enter_context(tempfile.TemporaryDirectory(prefix='oasis-ask-', dir=os.environ['RUNNER_TEMP']))
    envfile = Path(directory)/'web6-environment'
    envfile.touch(mode=0o600)
    envfile.write_text(''.join(k+'='+v+'\n' for k,v in web6_env.items()))
    docker('create', '--name', web6, '--label', 'oasis.startup.owner='+marker, '--label', 'owner=sandy-gpt',
           '--network', 'container:'+api, '--env-file', str(envfile), image)
    created.append(('container', web6))
    docker('start', web6)
    probe = ('fetch("http://127.0.0.1:8081/v1/health",{signal:AbortSignal.timeout(4000),'
             'headers:{"X-Forwarded-Proto":"https"}}).then(r=>process.exit(r.ok?0:1)).catch(()=>process.exit(1))')
    deadline = time.monotonic()+90
    while docker('exec', web6, 'node', '-e', probe, check=False, timeout=8).returncode:
        if time.monotonic() > deadline or docker('inspect', '--format', '{{.State.Running}}', web6).stdout.strip() != 'true':
            raise RuntimeError('Owned WEB6 Ask endpoint failed readiness')
        time.sleep(2)
