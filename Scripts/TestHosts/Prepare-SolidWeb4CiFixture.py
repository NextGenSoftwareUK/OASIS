"""Provision a disposable SOLID Pod for the isolated WEB4 workflow."""
import json
import os
from pathlib import Path
import secrets
import urllib.error
import urllib.parse
import urllib.request

BASE = "http://localhost:13000/"


class RejectRedirects(urllib.request.HTTPRedirectHandler):
    def redirect_request(self, request, fp, code, message, headers, url):
        raise urllib.error.HTTPError(request.full_url, code, "Redirect rejected", headers, fp)


def main():
    if os.environ.get("GITHUB_ACTIONS") != "true":
        raise RuntimeError("This fixture runs only on GitHub Actions")
    fixture = Path(os.environ["RUNNER_TEMP"]) / "oasis-solid-web4"
    fixture.mkdir(mode=0o700)
    opener = urllib.request.build_opener(urllib.request.ProxyHandler({}), RejectRedirects())

    def request(url, body=None, token=None):
        parsed = urllib.parse.urlsplit(url)
        if parsed.scheme != "http" or parsed.netloc != "localhost:13000" or not parsed.path.startswith("/.account/"):
            raise RuntimeError("SOLID account operation is outside the isolated fixture")
        headers = {"Accept": "application/json"}
        if token is not None:
            headers["Authorization"] = f"CSS-Account-Token {token}"
        data = None
        if body is not None:
            headers["Content-Type"] = "application/json"
            data = json.dumps(body).encode()
        with opener.open(urllib.request.Request(url, data=data, headers=headers), timeout=10) as response:
            return json.loads(response.read(64 * 1024))

    discovery = request(BASE + ".account/")
    token = request(discovery["controls"]["account"]["create"], {})["authorization"]
    controls = request(BASE + ".account/", token=token)["controls"]
    request(controls["password"]["create"], {
        "email": "solid-web4-ci@example.invalid", "password": secrets.token_urlsafe(32),
    }, token)
    pod = request(controls["account"]["pod"], {"name": "oasis-ci"}, token)
    if not pod["webId"].startswith(BASE + "oasis-ci/"):
        raise RuntimeError("SOLID returned a WebID outside the new Pod")
    client = request(controls["account"]["clientCredentials"], {
        "name": "oasis-web4-ci", "webId": pod["webId"],
    }, token)
    if not client["id"] or not client["secret"]:
        raise RuntimeError("SOLID returned an incomplete client credential")
    (fixture / "environment.json").write_text(json.dumps({"demoPodName": "oasis-ci"}))
    (fixture / "private-pod.json").write_text(json.dumps({"webId": pod["webId"]}))
    (fixture / "private-client.json").write_text(json.dumps({"id": client["id"], "secret": client["secret"]}))
    (fixture / "storage-key.bin").write_bytes(secrets.token_bytes(32))


if __name__ == "__main__":
    main()
