"""Minimal Dataverse Web API client for the Zava Safety sample.

Auth: an Azure CLI token (az account get-access-token) for the environment URL.
Set ZAVA_ENV_URL to the environment URL first, for example https://yourorg.crm.dynamics.com (no default).
"""
import json
import os
import subprocess
import time
import urllib.error
import urllib.parse
import urllib.request

ENV_URL = os.environ.get("ZAVA_ENV_URL", "").rstrip("/")
if not ENV_URL:
    raise SystemExit("Set ZAVA_ENV_URL to the Dataverse environment URL, for example https://yourorg.crm.dynamics.com")
API = ENV_URL + "/api/data/v9.2/"
SOLUTION = "ZavaSafety"
LANG = 1033

_token = None


def token():
    global _token
    if _token is None:
        _token = subprocess.check_output(
            ["az", "account", "get-access-token", "--resource", ENV_URL, "--query", "accessToken", "-o", "tsv"],
            text=True,
        ).strip()
    return _token


class DvError(Exception):
    def __init__(self, status, body):
        super().__init__(f"HTTP {status}: {body[:800]}")
        self.status = status
        self.body = body


def call(method, path, body=None, headers=None, solution=True):
    url = path if path.startswith("http") else API + path
    url = urllib.parse.quote(url, safe=":/?&=$,()'@*;+-._~%")
    h = {
        "Authorization": "Bearer " + token(),
        "Accept": "application/json",
        "OData-MaxVersion": "4.0",
        "OData-Version": "4.0",
        "Content-Type": "application/json; charset=utf-8",
    }
    if solution:
        h["MSCRM.SolutionUniqueName"] = SOLUTION
    if headers:
        h.update(headers)
    data = json.dumps(body).encode("utf-8") if body is not None else None
    for attempt in range(6):
        req = urllib.request.Request(url, data=data, method=method, headers=h)
        try:
            with urllib.request.urlopen(req, timeout=120) as r:
                raw = r.read().decode("utf-8")
                entity_id = r.headers.get("OData-EntityId")
                out = json.loads(raw) if raw else {}
                if entity_id and isinstance(out, dict):
                    out["_entityid"] = entity_id
                return out
        except urllib.error.HTTPError as e:
            err = DvError(e.code, e.read().decode("utf-8", "replace"))
            transient = e.code in (429, 500, 502, 503, 504) or "SqlException" in err.body or "Sql error" in err.body
            if not transient or attempt == 5:
                raise err from None
            wait = int(e.headers.get("Retry-After") or 0) or 10 * (attempt + 1)
            print(f"  (transient HTTP {e.code}, retry in {wait}s)", flush=True)
            time.sleep(wait)
        except (TimeoutError, urllib.error.URLError):
            # No answer: send again only idempotent calls (GET, PATCH, PUT, DELETE), never a POST.
            if method == "POST" or attempt == 5:
                raise
            print(f"  (no answer to {method}, retry {attempt + 1})", flush=True)


def get(path, **kw):
    return call("GET", path, solution=False, **kw)


def exists(path):
    try:
        get(path)
        return True
    except DvError as e:
        if e.status == 404:
            return False
        raise


def label(text):
    return {
        "@odata.type": "Microsoft.Dynamics.CRM.Label",
        "LocalizedLabels": [
            {"@odata.type": "Microsoft.Dynamics.CRM.LocalizedLabel", "Label": text, "LanguageCode": LANG}
        ],
    }


def id_from_entityid(entity_id):
    return entity_id.rsplit("(", 1)[1].rstrip(")")
