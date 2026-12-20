"""Run a command against a disposable WEB4, WEB6, and MongoDB fixture."""
import argparse
from contextlib import ExitStack
import json
import os
from pathlib import Path
import secrets
import subprocess
import tempfile
import time

from owned_sandbox_ask import _ML_IMAGE as OLLAMA_MODEL_DOWNLOAD_IMAGE, _MODEL, _MODEL_SHA
from qualify_web4_combined_startup import configuration

ROOT = Path(__file__).resolve().parents[2]
NETWORK = "web6-track10-local"
MCP_EGRESS_NETWORK = "web6-track10-mcp-egress"
JUDGE0_NETWORK = "web6-track10-judge0-private"
JUDGE0_IMAGE = "judge0/judge0@sha256:6b5d6a66aa19a8e878a52ea3c6a560afc1086734d96e2885b561fd5c6018f082"
JUDGE0_POSTGRES_IMAGE = "postgres@sha256:4aea012537edfad80f98d870a36e6b90b4c09b27be7f4b4759d72db863baeebb"
JUDGE0_REDIS_IMAGE = "redis@sha256:5a93f6b2e391b78e8bd3f9e7e1e1e06aeb5295043b4703fb88392835cec924a0"
OPENSERV_EGRESS_NETWORK = "web6-track10-openserv-egress"
TELEGRAM_EGRESS_NETWORK = "web6-track10-telegram-egress"
TELEGRAM_TEST_FIELDS = (
    "TRACK10_TELEGRAM_TEST_BOT_TOKEN", "TRACK10_TELEGRAM_TEST_WEBHOOK_SECRET", "TRACK10_TELEGRAM_TEST_SESSION",
    "TRACK10_TELEGRAM_API_ID", "TRACK10_TELEGRAM_API_HASH", "TRACK10_TELEGRAM_TEST_USER_ID",
)
PREFIX = "web6-track10-"
MONGO = PREFIX + "mongo"
MONGO_IMAGE = "mongo:8.0.15"
# Ollama 0.13.5 uses a 999-value chat completion ID space. Pin the
# release with high-entropy IDs so receipts stay distinct at the provider.
OLLAMA_IMAGE = "ollama/ollama@sha256:d7edb5650ebf7affccf385e66c64dd65c73bb4d49b8d56f9d1250f5873ffcc06"
VLLM_IMAGE = "vllm/vllm-openai-cpu@sha256:827ef38187f9b52f2bb838695ef815ec5b65f4bf3e4c061b002b2b0a19cb0701"
VLLM_MODEL = "BAAI/bge-small-en-v1.5"
VLLM_MODEL_REVISION = "5c38ec7c405ec4b44b94cc5a9bb96e735b38267a"
DEV_DNA = ROOT / "OASIS Architecture/NextGenSoftware.OASIS.API.DNA/OASIS_DNA.Development.json"
DATABASE = json.loads(DEV_DNA.read_text(encoding="utf-8-sig"))["OASIS"]["StorageProviders"]["MongoDBOASIS"]["DBName"]
PROXY = PREFIX + "host"


def docker(*args, timeout=120):
    return subprocess.run(
        ["docker", *args], check=True, text=True, stdout=subprocess.PIPE,
        timeout=timeout,
    ).stdout.strip()


def discard(*args):
    subprocess.run(["docker", *args], check=False, stdout=subprocess.DEVNULL, timeout=35)


def ensure_fixture_image(stack, image, timeout, retain_on_hosted_ci=False):
    existing = subprocess.run(["docker", "image", "inspect", image], check=False,
                              stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL, timeout=10)
    if existing.returncode == 0:
        return
    docker("pull", image, timeout=timeout)
    # Hosted GitHub runners discard their disk. Reuse the existing download across suites there.
    if not retain_on_hosted_ci or os.environ.get("RUNNER_ENVIRONMENT") != "github-hosted":
        stack.callback(discard, "image", "rm", image)


def await_probe(container, command, expected, attempts=35):
    for _ in range(attempts):
        result = subprocess.run(
            ["docker", "exec", container, *command], check=False, text=True,
            stdout=subprocess.PIPE, stderr=subprocess.DEVNULL, timeout=8,
        )
        if result.returncode == 0 and result.stdout.strip() == expected:
            return
        time.sleep(1)
    raise RuntimeError(f"{container} failed readiness")


def backend_environment(use_local_model=False, rate_limit_probe=False, use_vllm=False):
    uri = "mongodb://mongo:27017/?replicaSet=rs0"
    env = configuration(ROOT, uri, "web6_track10", "cql-api")
    dna = json.loads(env["OASIS_DNA_JSON"])
    dna["OASIS"]["StorageProviders"]["MongoDBOASIS"]["DBName"] = DATABASE
    # All nine browser projects share one loopback ingress address.
    dna["OASIS"]["Security"]["RateLimiting"]["RequestsPerWindow"] = 600
    if rate_limit_probe:
        dna["OASIS"]["Security"]["RateLimiting"].update(
            Enabled=True, RequestsPerWindow=8, WindowSeconds=8, WindowSegments=2, QueueLimit=0,
        )
    if use_local_model:
        dna["OASIS"]["Web6"]["DefaultProvider"] = "Ollama"
        env.update(OLLAMA_BASE_URL="http://ollama:11434", OLLAMA_FREE_MODEL=_MODEL.split(":")[0])
    if use_vllm:
        env.update(VLLM_BASE_URL="http://vllm:8000", VLLM_EMBEDDING_MODEL=VLLM_MODEL)
    env["OASIS_DNA_JSON"] = json.dumps(dna, separators=(",", ":"))
    del env["SUBSCRIPTION_OUTBOX_MONGO_CONNECTION_STRING"]
    env.update(
        ASPNETCORE_ENVIRONMENT="Development",
        SUBSCRIPTION_MONGODB_DATABASE=DATABASE,
        SUBSCRIPTION_OUTBOX_DATABASE=DATABASE,
        SUBSCRIPTION_SERVICE_KEY_WEB6=secrets.token_hex(32),
        WEB4_API_BASE_URL="http://127.0.0.1:8080",
        OASIS_WEB6_BASE_URL="http://127.0.0.1:8081",
    )
    return env


def prepare_local_model(stack):
    volume = PREFIX + "model-" + secrets.token_hex(6)
    ensure_fixture_image(stack, OLLAMA_IMAGE, timeout=720, retain_on_hosted_ci=True)
    # The download client determines the stored manifest format. Keep the
    # downloader that produced the pinned bytes and serve them with the new runtime.
    ensure_fixture_image(stack, OLLAMA_MODEL_DOWNLOAD_IMAGE, timeout=720, retain_on_hosted_ci=True)
    docker("volume", "create", volume)
    stack.callback(discard, "volume", "rm", volume)
    name = volume + "-download"
    with ExitStack() as download:
        docker(
            "run", "-d", "--name", name,
            "--mount", f"type=volume,source={volume},target=/root/.ollama",
            "--env", "OLLAMA_NO_CLOUD=1", OLLAMA_MODEL_DOWNLOAD_IMAGE,
        )
        download.callback(discard, "rm", "-fv", name)
        for _ in range(35):
            result = subprocess.run(["docker", "exec", name, "ollama", "list"], check=False,
                                    stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL, timeout=8)
            if result.returncode == 0:
                break
            time.sleep(1)
        else:
            raise RuntimeError("The Ollama download service never became ready.")
        docker("exec", name, "ollama", "pull", _MODEL, timeout=900)
    return volume


def start_local_model(stack, volume):
    name = PREFIX + "ollama"
    docker("volume", "inspect", volume)
    docker(
        "run", "-d", "--name", name, "--network", NETWORK, "--network-alias", "ollama",
        "--mount", f"type=volume,source={volume},target=/root/.ollama",
        "--env", "OLLAMA_NO_CLOUD=1", "--env", "OLLAMA_NUM_PARALLEL=1", OLLAMA_IMAGE,
    )
    stack.callback(discard, "rm", "-fv", name)
    model, tag = _MODEL.split(":", 1)
    digest_file = f"/root/.ollama/models/manifests/registry.ollama.ai/library/{model}/{tag}"
    digest = docker("exec", name, "sha256sum", digest_file).split()[0]
    if digest != _MODEL_SHA:
        raise RuntimeError("The Ollama model manifest does not match its pin.")
    for _ in range(35):
        try:
            if docker("exec", name, "ollama", "list").find(_MODEL) >= 0:
                return
        except subprocess.CalledProcessError:
            pass
        time.sleep(1)
    raise RuntimeError("The pinned Ollama model did not become ready.")


def prepare_vllm_model(stack):
    volume = PREFIX + "embedding-" + secrets.token_hex(6)
    ensure_fixture_image(stack, VLLM_IMAGE, timeout=900)
    docker("volume", "create", volume)
    stack.callback(discard, "volume", "rm", volume)
    name = volume + "-download"
    with ExitStack() as downloader:
        downloader.callback(discard, "rm", "-fv", name)
        docker(
            "run", "--name", name,
            "--mount", f"type=volume,source={volume},target=/models",
            "--env", "HF_HOME=/models", "--entrypoint", "python3", VLLM_IMAGE,
            "-c", "from huggingface_hub import snapshot_download; import sys;"
            "snapshot_download(sys.argv[1], revision=sys.argv[2], allow_patterns=['*.json', '*.txt', 'model.safetensors'])",
            VLLM_MODEL, VLLM_MODEL_REVISION, timeout=600,
        )
    return volume


def start_vllm_model(stack, volume):
    name = PREFIX + "vllm"
    docker(
        "run", "-d", "--name", name, "--network", NETWORK, "--network-alias", "vllm",
        "--mount", f"type=volume,source={volume},target=/models",
        "--shm-size", "1g", "--env", "HF_HOME=/models", "--env", "HF_HUB_OFFLINE=1",
        "--env", "VLLM_CPU_KVCACHE_SPACE=1", VLLM_IMAGE,
        "--host", "0.0.0.0", "--model", VLLM_MODEL, "--revision", VLLM_MODEL_REVISION,
        "--runner", "pooling", "--dtype", "float32", "--max-model-len", "512",
    )
    stack.callback(discard, "rm", "-fv", name)
    await_probe(name, (
        "python3", "-c",
        "import json, sys; from urllib.request import Request, urlopen; "
        "body = json.dumps(dict(model=sys.argv[1], input=['embedding readiness probe'], encoding_format='float')).encode(); "
        "request = Request('http://127.0.0.1:8000/v1/embeddings', data=body, "
        "headers={'Content-Type': 'application/json'}); "
        "response = urlopen(request, timeout=6); result = json.load(response); "
        "assert result['id'] and result['model'] == sys.argv[1] and result['usage']['total_tokens'] > 0; "
        "assert len(result['data']) == 1 and result['data'][0]['embedding']; print('ready')",
        VLLM_MODEL,
    ), "ready", attempts=120)


def start_judge0(stack):
    # Judge0 1.13.1 uses isolate's legacy cgroups interface unless both
    # per-process limits are enabled. Allow the wrapper shell and Python
    # interpreter, with two processes and explicit per-process ceilings.
    if os.environ.get("RUNNER_ENVIRONMENT") != "github-hosted":
        raise RuntimeError("Judge0's privileged sandbox is restricted to disposable GitHub-hosted runners.")
    for image in (JUDGE0_IMAGE, JUDGE0_POSTGRES_IMAGE, JUDGE0_REDIS_IMAGE):
        ensure_fixture_image(stack, image, timeout=900, retain_on_hosted_ci=True)
    docker("network", "create", "--internal", JUDGE0_NETWORK)
    stack.callback(discard, "network", "rm", JUDGE0_NETWORK)
    token = secrets.token_hex(32)
    settings = dict(POSTGRES_HOST="db", POSTGRES_USER="judge0", POSTGRES_DB="judge0",
                    POSTGRES_PASSWORD=secrets.token_hex(32), REDIS_HOST="redis",
                    REDIS_PASSWORD=secrets.token_hex(32), AUTHN_TOKEN=token,
                    SECRET_KEY_BASE=secrets.token_hex(64), JUDGE0_TELEMETRY_ENABLE="false",
                    ENABLE_PER_PROCESS_AND_THREAD_TIME_LIMIT="true",
                    ALLOW_ENABLE_PER_PROCESS_AND_THREAD_TIME_LIMIT="true",
                    ENABLE_PER_PROCESS_AND_THREAD_MEMORY_LIMIT="true",
                    ALLOW_ENABLE_PER_PROCESS_AND_THREAD_MEMORY_LIMIT="true",
                    MAX_PROCESSES_AND_OR_THREADS="2", MAX_MAX_PROCESSES_AND_OR_THREADS="2",
                    CPU_TIME_LIMIT="5", MAX_CPU_TIME_LIMIT="5",
                    MEMORY_LIMIT="128000", MAX_MEMORY_LIMIT="128000",
                    ENABLE_NETWORK="false", ALLOW_ENABLE_NETWORK="false", ENABLE_CALLBACKS="false",
                    ENABLE_ADDITIONAL_FILES="false", ENABLE_COMPILER_OPTIONS="false",
                    ENABLE_COMMAND_LINE_ARGUMENTS="false", MAX_WALL_TIME_LIMIT="300",
                    MAX_NUMBER_OF_RUNS="1", COUNT="1")
    database, redis, server, worker = (PREFIX + name for name in
                                        ("judge0-db", "judge0-redis", "judge0", "judge0-worker"))
    with tempfile.TemporaryDirectory(prefix="track10-judge0-") as scratch:
        def write_settings(filename, values):
            path = Path(scratch) / filename
            path.write_text("".join(f"{key}={value}\n" for key, value in values.items()), encoding="utf-8")
            path.chmod(0o600)
            return path

        env_file = write_settings("judge0.env", settings)
        postgres_file = write_settings("postgres.env", {key: settings[key] for key in
                                                       ("POSTGRES_USER", "POSTGRES_DB", "POSTGRES_PASSWORD")})
        redis_file = write_settings("redis.env", {"REDIS_PASSWORD": settings["REDIS_PASSWORD"]})
        docker("run", "-d", "--name", database, "--network", JUDGE0_NETWORK, "--network-alias", "db",
               "--env-file", str(postgres_file), "--tmpfs", "/var/lib/postgresql/data", JUDGE0_POSTGRES_IMAGE)
        stack.callback(discard, "rm", "-fv", database)
        await_probe(database, ("sh", "-c", "pg_isready -U judge0 -d judge0 >/dev/null && echo ready"), "ready")
        docker("run", "-d", "--name", redis, "--network", JUDGE0_NETWORK, "--network-alias", "redis",
               "--env-file", str(redis_file), "--tmpfs", "/data", JUDGE0_REDIS_IMAGE,
               "sh", "-c", 'exec redis-server --save "" --appendonly no --requirepass "$REDIS_PASSWORD"')
        stack.callback(discard, "rm", "-fv", redis)
        await_probe(redis, ("sh", "-c", 'REDISCLI_AUTH="$REDIS_PASSWORD" redis-cli ping'), "PONG")
        for name, command in ((server, "./scripts/server"), (worker, "./scripts/workers")):
            # The release requires privileged containers for isolate. They have no
            # host mounts, published ports, or external network route; provider logs
            # are disabled because the upstream startup script prints its environment.
            docker("run", "-d", "--name", name, "--network", JUDGE0_NETWORK,
                   "--privileged", "--log-driver", "none", "--env-file", str(env_file), JUDGE0_IMAGE, command)
            stack.callback(discard, "rm", "-fv", name)
    docker("network", "connect", "--alias", "judge0", NETWORK, server)
    await_probe(server, ("ruby", "-rnet/http", "-e",
                         'uri = URI("http://127.0.0.1:2358/languages"); '
                         'r = Net::HTTP.get_response(uri); exit 1 unless r.code == "401"; puts "ready"'),
                "ready", attempts=120)
    # Confirm the actual worker can execute code and report its receipt before the UI runs.
    probe = ('require "json"; require "net/http"; '
             'uri = URI("http://127.0.0.1:2358/submissions?base64_encoded=false&wait=true"); '
             'req = Net::HTTP::Post.new(uri); req["X-Auth-Token"] = ENV.fetch("AUTHN_TOKEN"); '
             'req["Content-Type"] = "application/json"; '
             'req.body = JSON.generate({source_code: "print(6 * 7)", language_id: 71}); '
             'r = Net::HTTP.start(uri.host, uri.port, read_timeout: 60) {|h| h.request(req)}; '
             'result = JSON.parse(r.body); '
             'if result.dig("status", "id") == 3 && result["stdout"].to_s.strip == "42" && result["token"]; '
             'puts "ready"; else; puts "Judge0 readiness failed: HTTP #{r.code}, submission status #{result.dig("status", "id")} "; end')
    outcome = docker("exec", server, "ruby", "-e", probe, timeout=90)
    if outcome != "ready":
        raise RuntimeError(outcome)
    return token


def start_fixture(stack, web4_image, web6_image, ollama_model_volume=None, rate_limit_probe=False, vllm_model_volume=None,
                  telegram_test=False, openserv_test=False, judge0_test=False):
    ensure_fixture_image(stack, MONGO_IMAGE, timeout=300, retain_on_hosted_ci=True)
    docker("network", "create", "--internal", NETWORK)
    stack.callback(discard, "network", "rm", NETWORK)
    docker(
        "run", "-d", "--name", MONGO, "--network", NETWORK, "--network-alias", "mongo",
        "--tmpfs", "/data/db", "--tmpfs", "/data/configdb", MONGO_IMAGE,
        "--bind_ip_all", "--replSet", "rs0",
    )
    stack.callback(discard, "rm", "-fv", MONGO)
    await_probe(MONGO, ("mongosh", "--quiet", "--eval", "print(db.runCommand({ping:1}).ok)"), "1")
    docker(
        "exec", MONGO, "mongosh", "--quiet", "--eval",
        "rs.initiate({_id:'rs0',members:[{_id:0,host:'mongo:27017'}]})",
    )
    await_probe(MONGO, ("mongosh", "--quiet", "--eval", "print(db.hello().isWritablePrimary)"), "true")
    if ollama_model_volume:
        start_local_model(stack, ollama_model_volume)
    if vllm_model_volume:
        start_vllm_model(stack, vllm_model_volume)
    judge0_token = start_judge0(stack) if judge0_test else None
    env = backend_environment(bool(ollama_model_volume), rate_limit_probe, bool(vllm_model_volume))
    admin_key = secrets.token_hex(32)
    with tempfile.TemporaryDirectory(prefix="web6-track10-") as scratch:
        for api, port, image in (("web4", 8080, web4_image), ("web6", 8081, web6_image)):
            name = PREFIX + api
            env_file = Path(scratch) / api
            config = dict(env, PORT=str(port), ASPNETCORE_URLS=f"http://+:{port}")
            if api == "web6":
                config["WEB6_ADMIN_API_KEY"] = admin_key
                if judge0_test:
                    config.update(
                        JUDGE0_BASE_URL="http://judge0:2358",
                        JUDGE0_AUTH_TOKEN=judge0_token,
                    )
                if openserv_test:
                    config["SERV_API_KEY"] = os.environ["TRACK10_OPENSERV_TEST_API_KEY"]
                if telegram_test:
                    config.update(
                        TELEGRAM_BOT_TEST_MODE="true",
                        TELEGRAM_TEST_BOT_TOKEN=os.environ["TRACK10_TELEGRAM_TEST_BOT_TOKEN"],
                        TELEGRAM_TEST_WEBHOOK_SECRET=os.environ["TRACK10_TELEGRAM_TEST_WEBHOOK_SECRET"],
                    )
            else:
                config["TRACK10_DISPOSABLE_FIXTURE"] = "true"
            env_file.write_text("".join(f"{key}={value}\n" for key, value in config.items()), encoding="utf-8")
            docker("run", "-d", "--name", name, "--network", f"container:{MONGO}",
                   "--env-file", str(env_file), image)
            stack.callback(discard, "rm", "-fv", name)

    probe = (
        "fetch(process.argv[1],{headers:{'X-Forwarded-Proto':'https'},"
        "signal:AbortSignal.timeout(3000)}).then(r=>console.log(r.status))"
    )
    await_probe(PREFIX + "web4", ("node", "-e", probe, "http://127.0.0.1:8080/api/health"), "200")
    await_probe(PREFIX + "web6", ("node", "-e", probe, "http://127.0.0.1:8081/v1/health"), "200")
    proxy_source = ROOT / "Scripts/TestHosts/Fixtures/web6-isolated-ingress.cjs"
    docker(
        "run", "-d", "--name", PROXY, "--no-healthcheck",
        "-p", "127.0.0.1:18080:18080", "-p", "127.0.0.1:18081:18081",
        "--mount", f"type=bind,source={proxy_source},target=/local-proxy.cjs,readonly",
        "--entrypoint", "node", web6_image, "/local-proxy.cjs",
    )
    stack.callback(discard, "rm", "-fv", PROXY)
    docker("network", "connect", NETWORK, PROXY)
    await_probe(PROXY, ("node", "-e", probe, "http://127.0.0.1:18080/api/health"), "200")
    await_probe(PROXY, ("node", "-e", probe, "http://127.0.0.1:18081/v1/health"), "200")
    return admin_key


def disconnect_fixture_network(network):
    attached = json.loads(docker("network", "inspect", "--format", "{{json .Containers}}", network)) or {}
    if any(container["Name"] == MONGO for container in attached.values()):
        docker("network", "disconnect", "-f", network, MONGO)


def prepare_temporary_egress(stack, network):
    docker("network", "create", network)
    stack.callback(discard, "network", "rm", network)
    stack.callback(disconnect_fixture_network, network)


def report_settlement_failure_counts():
    # The disposable outbox keeps the authoritative WEB4 response in LastError.
    # Aggregate only protocol codes and HTTP status. Never emit the response,
    # provider request, operation ID or identity data.
    script = r"""
    const outbox = db.getSiblingDB(__DATABASE__).getCollection("subscription_usage_outbox_v1");
    const states = ["deadletter", "pending", "recovery-required"];
    const counts = new Map();
    const rows = outbox.find({Service:"WEB6", State:{$in:states}}, {_id:0, State:1, LastError:1}).limit(100);
    for (const row of rows) {
        const match = /^HttpRequestException: WEB4 subscription usage endpoint returned ([45]\d{2}): ([\s\S]+)$/.exec(row.LastError ?? "");
        let code = null;
        if (match) {
            try {
                const data = JSON.parse(match[2]);
                const value = data?.code ?? data?.Code;
                if (typeof value === "string" && /^[A-Z][A-Z0-9_]{1,63}$/.test(value)) code = value;
            } catch {
                // A non-JSON HTTP error still contributes its status to the totals.
            }
        }
        const key = JSON.stringify({state:row.State, status:match ? Number(match[1]) : null, code});
        counts.set(key, (counts.get(key) ?? 0) + 1);
    }
    print(JSON.stringify(Array.from(counts, ([key,count]) => ({...JSON.parse(key),count}))));
    """.replace("__DATABASE__", json.dumps(DATABASE))
    try:
        result = subprocess.run(
            ["docker", "exec", MONGO, "mongosh", "--quiet", "--eval", script],
            check=False, capture_output=True, text=True, timeout=15,
        )
        if result.returncode == 0:
            print("Isolated WEB6 settlement failure counts:", json.dumps(json.loads(result.stdout)), flush=True)
        else:
            print("Could not collect isolated WEB6 settlement failure counts.", flush=True)
    except (OSError, subprocess.TimeoutExpired, json.JSONDecodeError):
        print("Could not collect isolated WEB6 settlement failure counts.", flush=True)


def run_fixture(stack, args, command, volume, embedding_volume, project=None):
    admin_key = start_fixture(stack, args.web4_image, args.web6_image, volume, args.rate_limit_probe, embedding_volume,
                              telegram_test=args.telegram_test, openserv_test=args.openserv_test, judge0_test=args.judge0_test)
    print("Isolated WEB4 and WEB6 are ready on loopback.", flush=True)
    test_env = dict(os.environ, TRACK10_WEB6_ADMIN_KEY=admin_key, TRACK10_FIXTURE_DATABASE=DATABASE)
    # The Judge0 and OpenServ credentials belong to WEB6; only the Telegram journey needs its credentials in Node.
    for key in ("TRACK10_OPENSERV_TEST_API_KEY", "TRACK10_JUDGE0_TEST_TOKEN"):
        test_env.pop(key, None)
    if not args.telegram_test:
        for key in TELEGRAM_TEST_FIELDS:
            test_env.pop(key, None)
    if args.allow_public_mcp:
        prepare_temporary_egress(stack, MCP_EGRESS_NETWORK)
        test_env["TRACK10_MCP_EGRESS_NETWORK"] = MCP_EGRESS_NETWORK
    if args.telegram_test:
        prepare_temporary_egress(stack, TELEGRAM_EGRESS_NETWORK)
        test_env["TRACK10_TELEGRAM_EGRESS_NETWORK"] = TELEGRAM_EGRESS_NETWORK
    if args.openserv_test:
        prepare_temporary_egress(stack, OPENSERV_EGRESS_NETWORK)
        test_env["TRACK10_OPENSERV_EGRESS_NETWORK"] = OPENSERV_EGRESS_NETWORK
    if embedding_volume:
        test_env.update(TRACK10_RECEIPTED_EMBEDDING_PROVIDER="vllm", TRACK10_VLLM_MODEL=VLLM_MODEL)
    if project:
        test_env["TRACK10_MODEL_PROJECT"] = project
        command = [*command, f"--project={project}"]
    status = subprocess.run(command, check=False, env=test_env).returncode
    if status != 0:
        report_settlement_failure_counts()
    return status


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--model-matrix", action="store_true", help="Run each browser project with a fresh model-service and database fixture.")
    parser.add_argument("--rate-limit-probe", action="store_true", help="Use a small real rate-limit window in this disposable fixture.")
    parser.add_argument("--allow-public-mcp", action="store_true", help="Prepare an egress network for the read-only public MCP case.")
    provider = parser.add_mutually_exclusive_group()
    provider.add_argument("--judge0-test", action="store_true", help="Run a disposable Judge0 instance on the GitHub-hosted runner.")
    provider.add_argument("--openserv-test", action="store_true", help="Enable the approved nonpayment OpenServ test account.")
    provider.add_argument("--telegram-test", action="store_true", help="Enable only the dedicated Telegram test-server adapter.")
    parser.add_argument("--web4-image", default="oasis-track10-web4:local")
    parser.add_argument("--web6-image", default="oasis-track10-web6:local")
    model = parser.add_mutually_exclusive_group()
    model.add_argument("--ollama-model-volume", help="Preloaded volume containing the pinned offline Ollama model.")
    model.add_argument("--prepare-ollama", action="store_true", help="Prepare and remove a disposable pinned model volume.")
    model.add_argument("--prepare-vllm", action="store_true", help="Run the pinned vLLM embedding model on the isolated network.")
    parser.add_argument("command", nargs=argparse.REMAINDER)
    args = parser.parse_args()
    command = args.command[1:] if args.command[:1] == ["--"] else args.command
    if not command:
        parser.error("supply a command to run under the fixture after --")
    if args.model_matrix and not args.prepare_ollama:
        parser.error("model matrix requires --prepare-ollama")
    if args.allow_public_mcp and not (args.prepare_ollama or args.ollama_model_volume):
        parser.error("public MCP qualification requires the isolated Ollama model")
    if args.judge0_test:
        if os.environ.get("RUNNER_ENVIRONMENT") != "github-hosted":
            parser.error("The isolated Judge0 worker requires a disposable GitHub-hosted runner")
        if not (args.prepare_ollama or args.ollama_model_volume):
            parser.error("Judge0 qualification requires the isolated Ollama model")
    if args.openserv_test:
        key = os.environ.get("TRACK10_OPENSERV_TEST_API_KEY", "")
        if (os.environ.get("TRACK10_OPENSERV_TEST_PROVISIONED") != "1" or
                not key or any(char.isspace() for char in key)):
            parser.error("OpenServ qualification requires an approved nonpayment test account and test API key")
    if args.telegram_test:
        missing = [key for key in TELEGRAM_TEST_FIELDS if not os.environ.get(key)]
        if missing:
            parser.error("Telegram test fixture is missing " + ", ".join(missing))
        if any(any(char.isspace() for char in os.environ[key]) for key in TELEGRAM_TEST_FIELDS):
            parser.error("Telegram test fixture credentials must be single values without whitespace")
    with ExitStack() as stack:
        volume = prepare_local_model(stack) if args.prepare_ollama else args.ollama_model_volume
        embedding_volume = prepare_vllm_model(stack) if args.prepare_vllm else None
        if not args.model_matrix:
            return run_fixture(stack, args, command, volume, embedding_volume)
        status = 0
        for engine in ("chromium", "firefox", "webkit"):
            for size in ("desktop", "tablet", "phone"):
                project = f"{engine}-{size}"
                print(f"Starting a fresh model fixture for {project}.", flush=True)
                with ExitStack() as project_stack:
                    status |= run_fixture(project_stack, args, command, volume, embedding_volume, project)
        return status


if __name__ == "__main__":
    raise SystemExit(main())
