"""Run a command against a disposable WEB4, WEB6, and MongoDB fixture."""
import argparse
from contextlib import ExitStack
import json
from pathlib import Path
import secrets
import subprocess
import tempfile
import time

from qualify_web4_combined_startup import configuration

ROOT = Path(__file__).resolve().parents[2]
NETWORK = "web6-track10-local"
PREFIX = "web6-track10-"
MONGO = PREFIX + "mongo"
MONGO_IMAGE = "mongo:8.0.15"
DATABASE = "OASISAPI_DEV"
PROXY = PREFIX + "host"


def docker(*args):
    return subprocess.run(
        ["docker", *args], check=True, text=True, stdout=subprocess.PIPE,
        timeout=120,
    ).stdout.strip()


def discard(*args):
    subprocess.run(["docker", *args], check=False, stdout=subprocess.DEVNULL, timeout=35)


def await_probe(container, command, expected):
    for _ in range(35):
        result = subprocess.run(
            ["docker", "exec", container, *command], check=False, text=True,
            stdout=subprocess.PIPE, stderr=subprocess.DEVNULL, timeout=8,
        )
        if result.returncode == 0 and result.stdout.strip() == expected:
            return
        time.sleep(1)
    raise RuntimeError(f"{container} failed readiness")


def backend_environment():
    uri = "mongodb://mongo:27017/?replicaSet=rs0"
    env = configuration(ROOT, uri, "web6_track10", "cql-api")
    dna = json.loads(env["OASIS_DNA_JSON"])
    dna["OASIS"]["StorageProviders"]["MongoDBOASIS"]["DBName"] = DATABASE
    # All nine browser projects share one loopback ingress address.
    dna["OASIS"]["Security"]["RateLimiting"]["RequestsPerWindow"] = 600
    env["OASIS_DNA_JSON"] = json.dumps(dna, separators=(",", ":"))
    del env["SUBSCRIPTION_OUTBOX_DATABASE"]
    del env["SUBSCRIPTION_OUTBOX_MONGO_CONNECTION_STRING"]
    env.update(
        ASPNETCORE_ENVIRONMENT="Development",
        SUBSCRIPTION_MONGODB_DATABASE=DATABASE,
        SUBSCRIPTION_SERVICE_KEY_WEB6=secrets.token_hex(32),
        WEB4_API_BASE_URL="http://127.0.0.1:8080",
        OASIS_WEB6_BASE_URL="http://127.0.0.1:8081",
    )
    return env


def start_fixture(stack, web4_image, web6_image):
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
    env = backend_environment()
    with tempfile.TemporaryDirectory(prefix="web6-track10-") as scratch:
        for api, port, image in (("web4", 8080, web4_image), ("web6", 8081, web6_image)):
            name = PREFIX + api
            env_file = Path(scratch) / api
            config = dict(env, PORT=str(port), ASPNETCORE_URLS=f"http://+:{port}")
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
        "run", "-d", "--name", PROXY,
        "-p", "127.0.0.1:18080:18080", "-p", "127.0.0.1:18081:18081",
        "--mount", f"type=bind,source={proxy_source},target=/local-proxy.cjs,readonly",
        "--entrypoint", "node", web6_image, "/local-proxy.cjs",
    )
    stack.callback(discard, "rm", "-fv", PROXY)
    docker("network", "connect", NETWORK, PROXY)
    await_probe(PROXY, ("node", "-e", probe, "http://127.0.0.1:18080/api/health"), "200")
    await_probe(PROXY, ("node", "-e", probe, "http://127.0.0.1:18081/v1/health"), "200")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--web4-image", default="oasis-track10-web4:local")
    parser.add_argument("--web6-image", default="oasis-track10-web6:local")
    parser.add_argument("command", nargs=argparse.REMAINDER)
    args = parser.parse_args()
    command = args.command[1:] if args.command[:1] == ["--"] else args.command
    if not command:
        parser.error("supply a command to run under the fixture after --")
    with ExitStack() as stack:
        start_fixture(stack, args.web4_image, args.web6_image)
        print("Isolated WEB4 and WEB6 are ready on loopback.", flush=True)
        return subprocess.run(command, check=False).returncode


if __name__ == "__main__":
    raise SystemExit(main())
