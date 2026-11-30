import ipaddress
import json
import os
from pathlib import Path
import re
import secrets
import tempfile
import time
from contextlib import ExitStack

from owned_web5_startup import OwnedApiBridge
from qualify_web6_catalogue_http import qualify_publication


def run_catalogue_publication(docker, absent, created, marker, api, network, image,
                              fixture_env, actor, access_token, verify_running_peer=False):
    if os.environ.get("GITHUB_ACTIONS") != "true" or not re.fullmatch(
            r"oasis_startup_[0-9]+_[0-9]+", marker):
        raise RuntimeError("The owned GitHub Startup fixture is required.")
    if not re.fullmatch(r"sha256:[a-f0-9]{64}", image):
        raise ValueError("The exact locally built WEB6 image ID is required.")
    api_state, = json.loads(docker("inspect", api).stdout)
    network_state, = json.loads(docker("network", "inspect", network).stdout)
    if (api_state["Config"]["Labels"]["oasis.startup.owner"] != marker
            or network_state["Labels"]["oasis.startup.owner"] != marker
            or not network_state["Internal"]):
        raise RuntimeError("The WEB4 and Mongo network must be owned and internal.")
    ip = api_state["NetworkSettings"]["Networks"][network]["IPAddress"]
    if not ipaddress.ip_address(ip).is_private:
        raise ValueError("The WEB4 network address must be private.")
    dna = json.loads(fixture_env["OASIS_DNA_JSON"])
    oasis = dna["OASIS"]
    if (oasis["HyperDriveMode"] != "OASISHyperDrive2"
            or oasis["StorageProviders"]["MongoDBOASIS"]["ConnectionString"]
            != "mongodb://mongo:27017/?replicaSet=rs0"
            or oasis["StorageProviders"]["MongoDBOASIS"]["DBName"] != marker + "_avatars"):
        raise ValueError("The shared native authority must be the owned Mongo database.")
    admin_key = secrets.token_hex(32)
    env = {
        "OASIS_DNA_JSON": json.dumps(dna, separators=(",", ":")),
        "ASPNETCORE_ENVIRONMENT": "Production",
        "ASPNETCORE_FORWARDEDHEADERS_ENABLED": "true",
        "SUBSCRIPTION_USAGE_ENABLED": "false",
        "WEB6_ADMIN_API_KEY": admin_key,
        "WEB6_SYSTEM_AVATAR_ID": actor,
    }
    if verify_running_peer:
        env.update({
            "SUBSCRIPTION_USAGE_ENABLED": "true",
            "WEB4_API_BASE_URL": "http://127.0.0.1:8080",
            "SUBSCRIPTION_SERVICE_KEY_WEB6": fixture_env["SUBSCRIPTION_SERVICE_KEY_WEB6"],
            "SUBSCRIPTION_OUTBOX_MONGO_CONNECTION_STRING": "mongodb://mongo:27017/?replicaSet=rs0",
            "SUBSCRIPTION_OUTBOX_DATABASE": marker + "_web6_catalogue_outbox",
        })
    with ExitStack() as bridges, tempfile.TemporaryDirectory(
            prefix="oasis-catalogue-", dir=os.environ["RUNNER_TEMP"]) as temp:

        def start(port):
            name = marker + "_web6_catalogue_" + str(port)
            if not absent("container", name):
                raise RuntimeError("The owned catalogue container already exists.")
            envfile = Path(temp) / name
            envfile.touch(mode=0o600, exist_ok=False)
            with envfile.open("w", encoding="utf-8") as file:
                for key, value in dict(env, PORT=str(port)).items():
                    if "\n" in value or "\r" in value:
                        raise ValueError("The owned environment must use single-line values.")
                    file.write(f"{key}={value}\n")
            try:
                docker("create", "--name", name, "--label", "oasis.startup.owner=" + marker,
                       "--network", "container:" + api, "--env-file", str(envfile), image, timeout=50)
                created.append(("container", name))
            finally:
                envfile.unlink(missing_ok=True)
            docker("start", name)
            ready = (
                f"fetch('http://127.0.0.1:{port}/v1/health',"
                "{signal:AbortSignal.timeout(3500),headers:{'X-Forwarded-Proto':'https'}})"
                ".then(r=>process.exit(r.ok?0:1)).catch(()=>process.exit(1))"
            )
            deadline = time.monotonic() + 90
            while docker("exec", api, "node", "-e", ready, check=False, timeout=8).returncode:
                running = docker("inspect", "--format", "{{.State.Running}}", name).stdout.strip()
                if running != "true" or time.monotonic() >= deadline:
                    raise RuntimeError("The owned shipping WEB6 Startup did not become ready.")
                time.sleep(1)
            return bridges.enter_context(OwnedApiBridge(ip, port=port)).url

        first, second = start(8081), start(8082)
        qualify_publication(first, second, lambda read: read(start(8083)), access_token, actor,
                            admin_key, verify_running_peer=verify_running_peer)
