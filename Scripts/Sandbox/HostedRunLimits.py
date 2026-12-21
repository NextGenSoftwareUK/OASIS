"""Hard limits for a bounded hosted run, shared by every process through one state directory.

Each request is counted before it is sent, requests are spaced, the total is capped, and the first HTTP 429 stops the run
for good. Nothing is retried. Requests that only remove or read the caller's own fault are still allowed after a stop.
"""
import json
import time

MAXIMUM_CALLS = 60
MINIMUM_SPACING_SECONDS = 2.0


class RunLimits:
    def __init__(self, state, maximum_calls=MAXIMUM_CALLS, spacing=MINIMUM_SPACING_SECONDS, clock=time.time, sleep=time.sleep):
        self.state, self.maximum_calls, self.spacing = state, maximum_calls, spacing
        self.clock, self.sleep = clock, sleep

    def _load(self):
        path = self.state / "run-limits.json"
        return json.loads(path.read_text()) if path.exists() else {"calls": 0, "last": 0.0, "stopped": None}

    def _save(self, value):
        self.state.mkdir(parents=True, exist_ok=True)
        (self.state / "run-limits.json").write_text(json.dumps(value))

    @staticmethod
    def restores_own_fault(route):
        return route == "sandbox/faults" or (route.startswith("sandbox/providers/") and route.endswith("/online"))

    def before(self, route):
        value = self._load()
        if not self.restores_own_fault(route):
            if value["stopped"]:
                raise RuntimeError("Run stopped: " + value["stopped"])
            if value["calls"] >= self.maximum_calls:
                raise RuntimeError("Run call cap of %d reached." % self.maximum_calls)
        wait = value["last"] + self.spacing - self.clock()
        if wait > 0:
            self.sleep(wait)
        value["calls"] += 1
        value["last"] = self.clock()
        self._save(value)

    def after(self, status):
        if status == 429:
            value = self._load()
            value["stopped"] = "HTTP 429 received"
            self._save(value)
            raise RuntimeError("HTTP 429: the run is stopped and nothing is retried.")
