"""Check the S3 contract required by the shipping provider against a local QSS gateway."""

import json
import secrets
import socket
import subprocess
import sys
import tempfile
import time
from pathlib import Path
from xml.etree import ElementTree


def free_port():
    with socket.socket() as sock:
        sock.bind(("127.0.0.1", 0))
        return sock.getsockname()[1]


def observe(binary, root):
    access, secret = secrets.token_hex(10), secrets.token_hex(20)
    metadata = str(root / "metadata")
    try:
        create = subprocess.run(
            [binary, "user", "--meta-root", metadata, "add", "oasis-probe",
         "--admin", "--access-key", access, "--secret-key", secret],
            stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL, timeout=10,
        )
    except subprocess.TimeoutExpired:
        raise RuntimeError("Disposable QSS user creation timed out") from None
    if create.returncode:
        raise RuntimeError("Disposable QSS user creation failed")
    port, metrics = free_port(), free_port()
    while metrics == port:
        metrics = free_port()
    gateway = subprocess.Popen(
        [binary, "server", "--host", "127.0.0.1", "--port", str(port),
         "--metric-host", "127.0.0.1", "--metric-port", str(metrics),
         "--fs-root", str(root / "objects"), "--meta-root", metadata],
        stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL,
    )
    body_file = root / "body"
    response_file = root / "response"
    bucket = "/oasis-qss-probe"
    original, changed = b"owned initial record", b"owned competing record"

    def request(method, path, content=None, headers=()):
        args = ["curl", "--silent", "--noproxy", "*", "--max-time", "5",
                "--config", "-", "--aws-sigv4", "aws:amz:us-east-1:s3",
                "--request", method, "--output", str(response_file),
                "--write-out", "%{http_code}", "http://127.0.0.1:" + str(port) + path]
        for header in headers:
            args.extend(["--header", header])
        if content is not None:
            body_file.write_bytes(content)
            args.extend(["--data-binary", "@" + str(body_file)])
        if method == "HEAD":
            args.extend(["--head"])
        result = subprocess.run(args, input=f'user = "{access}:{secret}"\n',
                                text=True, capture_output=True, timeout=7)
        if result.returncode:
            return 0, b""
        return int(result.stdout), response_file.read_bytes()

    def require(method, path, content=None):
        status, data = request(method, path, content)
        if not 200 <= status < 300:
            raise RuntimeError(f"Local gateway returned {status} for {method} {path}")
        return data

    try:
        for _ in range(30):
            if gateway.poll() is not None:
                raise RuntimeError("Local QSS gateway exited before readiness")
            if request("GET", "/")[0] == 200:
                break
            time.sleep(0.25)
        else:
            raise RuntimeError("Local QSS gateway did not become ready")
        require("PUT", bucket, b"")
        key = bucket + "/record"
        status, _ = request("PUT", key, original, ("If-None-Match: *",))
        if not 200 <= status < 300:
            raise RuntimeError(f"Conditional create of absent object returned {status}")
        create_status, _ = request("PUT", key, changed, ("If-None-Match: *",))
        create_preserved = require("GET", key) == original
        require("PUT", key, original)
        stale = ('If-Match: "00000000000000000000000000000000"',)
        update_status, _ = request("PUT", key, changed, stale)
        update_preserved = require("GET", key) == original
        require("PUT", key, original)
        delete_status, _ = request("DELETE", key, headers=stale)
        status, value = request("GET", key)
        delete_preserved = status == 200 and value == original
        require("PUT", key, original)
        listing = ElementTree.fromstring(require("GET", bucket + "?list-type=2&max-keys=5&encoding-type=url"))
        listing_values = {child.tag.rsplit("}", 1)[-1]: child.text for child in listing}
        keys_returned = len(listing.findall("{*}Contents"))
        return {
            "headBucketStatus": request("HEAD", bucket)[0],
            "headObjectStatus": request("HEAD", key)[0],
            "duplicateCreateStatus": create_status,
            "duplicateCreatePreserved": create_preserved,
            "staleUpdateStatus": update_status,
            "staleUpdatePreserved": update_preserved,
            "staleDeleteStatus": delete_status,
            "staleDeletePreserved": delete_preserved,
            "listingCompleteFlag": listing_values.get("IsTruncated"),
            "listingReportedKeys": listing_values.get("KeyCount"),
            "listingReturnedKeys": keys_returned,
        }
    finally:
        if gateway.poll() is None:
            gateway.terminate()
            try:
                gateway.wait(timeout=5)
            except subprocess.TimeoutExpired:
                gateway.kill()
                gateway.wait(timeout=5)


def main():
    binary, revision, report = sys.argv[1:]
    receipt = {"revision": revision}
    directory = tempfile.TemporaryDirectory(prefix="oasis-threefold-")
    try:
        receipt.update(observe(binary, Path(directory.name)))
    finally:
        directory.cleanup()
        receipt["ownedFixtureRemoved"] = not Path(directory.name).exists()
        Path(report).write_text(json.dumps(receipt, indent=2) + "\n", encoding="utf-8")
    required = (
        receipt["headBucketStatus"] == receipt["headObjectStatus"] == 200
        and all(receipt[name] == 412 for name in ("duplicateCreateStatus", "staleUpdateStatus", "staleDeleteStatus"))
        and all(receipt[name] for name in ("duplicateCreatePreserved", "staleUpdatePreserved", "staleDeletePreserved"))
        and receipt["listingCompleteFlag"] == "false"
        and receipt["listingReportedKeys"] == str(receipt["listingReturnedKeys"]) == "1"
    )
    if not required:
        raise SystemExit("Pinned gateway failed the native S3 admission contract. See the sanitized receipt.")


if __name__ == "__main__":
    main()
