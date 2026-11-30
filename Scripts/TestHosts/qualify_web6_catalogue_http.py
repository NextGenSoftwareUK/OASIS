"""Exercise publication on two owned shipping WEB6 processes with a bound admin session."""

from concurrent.futures import ThreadPoolExecutor
from copy import deepcopy
import ipaddress
import json
from threading import Barrier
from urllib.error import HTTPError
from urllib.parse import urlsplit
from urllib.request import Request, build_opener, HTTPRedirectHandler
from uuid import uuid4


class NoRedirect(HTTPRedirectHandler):
    def redirect_request(self, req, fp, code, msg, headers, newurl):
        return None


def qualify_publication(first, second, restart_and_read, access_token, actor, admin_key,
                       verify_running_peer=False):
    if first == second:
        raise ValueError("Distinct WEB6 listeners are required.")

    def request(base, path, body=None):
        url = urlsplit(base)
        if (url.scheme != "http" or not ipaddress.ip_address(url.hostname).is_loopback
                or not url.port or url.username or url.password or url.path or url.query or url.fragment):
            raise ValueError("An exact owned loopback listener is required.")
        headers = {"Authorization": "Bearer " + access_token, "X-Forwarded-Proto": "https",
                   "X-Web6-Admin-Key": admin_key}
        if body is not None:
            headers["Content-Type"] = "application/json"
        req = Request(base + path, headers=headers,
                      data=json.dumps(body).encode() if body is not None else None)
        try:
            with build_opener(NoRedirect()).open(req, timeout=25) as response:
                return response.status, json.load(response)
        except HTTPError as error:
            with error:
                if error.headers.get_content_type() not in ('application/json', 'application/problem+json'):
                    return error.code, None
                try:
                    return error.code, json.load(error)
                except (json.JSONDecodeError, UnicodeDecodeError):
                    return error.code, None

    def read(base, route):
        status, body = request(base, "/v1/admin/config/" + route)
        if status != 200:
            raise AssertionError(f"WEB6 {route} read returned HTTP {status}.")
        return body

    initial = read(first, "catalogue")
    assert read(second, "catalogue")["version"] == initial["version"]
    if verify_running_peer:
        candidate = deepcopy(initial)
        candidate["version"] = "owned-running-peer-" + uuid4().hex
        for model in candidate["models"]:
            if model["minPlan"] in (0, "Free"):
                model["minPlan"] = "Bronze" if isinstance(model["minPlan"], str) else 1
        result, publication = request(first, "/v1/admin/config/catalogue/publish", {
            "catalogue": candidate, "reason": "owned live pricing convergence"
        })
        assert result == 200 and publication["activeVersion"] == candidate["version"]
        peer = read(second, "catalogue")
        assert peer["version"] == candidate["version"]
        assert not any(model["minPlan"] in (0, "Free") for model in peer["models"])
        # A stale peer reaches the ledger, where the absent idempotency key stops it
        # before reservation or execution. A fresh peer rejects on catalogue policy.
        code, rejection = request(second, "/v1/complete", {
            "freeOnly": True,
            "messages": [{"role": "user", "content": "Catalogue admission probe"}],
            "maxTokens": 1,
        })
        assert code == 400 and rejection is not None
        assert rejection["code"] == "INVALID_PRICED_REQUEST"
        assert rejection["message"] == "No approved zero-price completion route exists."
        return

    first_version = "owned-race-" + uuid4().hex
    second_version = "owned-successor-" + uuid4().hex

    def publish(base, version, reason):
        candidate = deepcopy(initial)
        candidate["version"] = version
        return request(base, "/v1/admin/config/catalogue/publish", {"catalogue": candidate, "reason": reason})

    barrier = Barrier(2)

    def compete(base, reason):
        barrier.wait(timeout=10)
        return publish(base, first_version, reason)

    listeners = (first, second)
    reasons = ("owned publication A", "owned publication B")
    with ThreadPoolExecutor(max_workers=2) as workers:
        pending = [workers.submit(compete, url, reason) for url, reason in zip(listeners, reasons)]
        outcomes = [future.result() for future in pending]

    acknowledgements = [index for index, (code, _) in enumerate(outcomes) if code == 200]
    assert len(acknowledgements) == 1, f"Expected one acknowledgement, got {[code for code, _ in outcomes]}."
    winner, = acknowledgements
    loser = 1 - winner
    assert outcomes[winner][1]["activeVersion"] == first_version
    assert outcomes[loser][0] in (400, 409)
    active = read(listeners[winner], "catalogue")
    assert active["version"] == first_version and active["reason"] == reasons[winner]
    assert active["createdBy"] == actor

    def publication_audits(base):
        return [entry for entry in read(base, "audit") if entry["action"] == "PublishModelCatalogue"]

    assert len(publication_audits(listeners[winner])) == 1
    assert not publication_audits(listeners[loser])

    status, payload = publish(listeners[loser], second_version, "owned successor")
    assert status == 200 and payload["activeVersion"] == second_version
    successor, = publication_audits(listeners[loser])
    assert successor["actor"] == actor
    assert successor["previousValue"] == first_version and successor["newValue"] == second_version
    final = restart_and_read(lambda url: read(url, "catalogue"))
    assert final["version"] == second_version and final["reason"] == "owned successor"
    assert final["models"] == initial["models"] and final["unitPrices"] == initial["unitPrices"]
