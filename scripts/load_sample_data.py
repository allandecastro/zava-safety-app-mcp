"""Load the Zava sample data from data/*.json through the Dataverse Web API.

Uses the dependency-free client in dvapi.py (Azure CLI token). Run scripts/setup_security.py first:
anonymous observations are owned by the site teams it creates.

Idempotent: every row is matched on zava_name; existing rows are updated, missing
rows created. Choice values are read from the metadata by label, never hardcoded.
Dates are relative to the load day (UTC), so overdue actions stay overdue.

Usage: python3 scripts/load_sample_data.py
"""
import datetime as dt
import json
import os

from dvapi import call, get

DATA = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "data")
TODAY = dt.datetime.now(dt.timezone.utc).date()


def load(name):
    with open(os.path.join(DATA, name), encoding="utf-8") as f:
        return json.load(f)


def choices(table, column):
    """Return {label: value} for a local or global choice column."""
    path = (f"EntityDefinitions(LogicalName='{table}')/Attributes(LogicalName='{column}')"
            "/Microsoft.Dynamics.CRM.PicklistAttributeMetadata?$select=LogicalName"
            "&$expand=OptionSet($select=Options),GlobalOptionSet($select=Options)")
    m = get(path)
    opts = (m.get("OptionSet") or m.get("GlobalOptionSet"))["Options"]
    return {o["Label"]["UserLocalizedLabel"]["Label"]: o["Value"] for o in opts}


def esc(text):
    return text.replace("'", "''")


def upsert(entity_set, id_col, name, body, create_only=None):
    print(f"  {entity_set}: {name}", flush=True)
    found = get(f"{entity_set}?$select={id_col}&$filter=zava_name eq '{esc(name)}'")["value"]
    if found:
        rid = found[0][id_col]
        call("PATCH", f"{entity_set}({rid})", body, headers={"If-Match": "*"}, solution=False)
        return rid, "updated"
    out = call("POST", entity_set, {**body, **(create_only or {})}, solution=False)
    return out["_entityid"].rsplit("(", 1)[1].rstrip(")"), "created"


def main():
    me = get("WhoAmI")["UserId"]
    sites_data = load("sites.json")
    scales = load("riskscales.json")["riskscales"]
    matrix = load("riskmatrix.json")["riskmatrix"]
    obs_data = load("observations.json")
    counts = {}

    def note(kind, state):
        counts.setdefault(kind, {}).setdefault(state, 0)
        counts[kind][state] += 1

    risk = choices("zava_riskmatrix", "zava_risklevel")
    scale_c = choices("zava_riskscale", "zava_scale")
    otype = choices("zava_observation", "zava_type")
    equip = choices("zava_observation", "zava_equipment")
    ostatus = choices("zava_observation", "zava_status")
    astatus = choices("zava_correctiveaction", "zava_status")

    def user(v):
        # "current_user", "env:NAME" (a systemuserid or a user principal name in that variable,
        # falls back to the current user when unset) or a systemuserid.
        if v.startswith("env:"):
            val = os.environ.get(v[4:])
            if not val:
                print(f"warning: {v[4:]} is not set, using the current user")
                return me
            if "@" in val:
                val = get(f"systemusers?$select=systemuserid&$filter=domainname eq '{esc(val)}'")["value"][0]["systemuserid"]
            return val
        return me if v == "current_user" else v

    # Owner team of each site: "<site name> team", an owner team in the site's business unit
    # with the Zava Site Supervisor role (created by scripts/setup_security.py).
    team = {}
    for s in sites_data["sites"]:
        found = get(f"teams?$select=teamid&$filter=name eq '{esc(s['name'])} team' and teamtype eq 0")["value"]
        if not found:
            raise SystemExit(f"owner team '{s['name']} team' not found: run scripts/setup_security.py first")
        team[s["name"]] = found[0]["teamid"]

    # Sites and areas
    site_ids = {}
    for s in sites_data["sites"]:
        body = {"zava_name": s["name"], "zava_country": s["country"],
                "zava_hselead@odata.bind": f"/systemusers({user(s['hse_lead'])})",
                "zava_sitemanager@odata.bind": f"/systemusers({user(s['site_manager'])})"}
        site_ids[s["name"]], st = upsert("zava_sites", "zava_siteid", s["name"], body)
        note("sites", st)
    area_ids = {}
    for a in sites_data["areas"]:
        body = {"zava_name": a["name"], "zava_site@odata.bind": f"/zava_sites({site_ids[a['site']]})"}
        area_ids[a["name"]], st = upsert("zava_areas", "zava_areaid", a["name"], body)
        note("areas", st)

    # Reference tables
    for r in scales:
        body = {"zava_name": r["name"], "zava_scale": scale_c[r["scale"]], "zava_value": r["value"],
                "zava_definition": r["definition"]}
        note("riskscales", upsert("zava_riskscales", "zava_riskscaleid", r["name"], body)[1])
    by_sl = {}
    for r in matrix:
        body = {"zava_name": r["name"], "zava_severity": r["severity"], "zava_likelihood": r["likelihood"],
                "zava_risklevel": risk[r["risk_level"]], "zava_duedays": r["due_days"]}
        note("riskmatrix", upsert("zava_riskmatrixes", "zava_riskmatrixid", r["name"], body)[1])
        by_sl[(r["severity"], r["likelihood"])] = r

    # Observations
    obs_ids, obs_risk = {}, {}
    for o in obs_data["observations"]:
        hh, mm = map(int, o["time"].split(":"))
        event = dt.datetime.combine(TODAY - dt.timedelta(days=o["days_ago"]), dt.time(hh, mm), dt.timezone.utc)
        body = {"zava_name": o["title"], "zava_description": o["description"], "zava_type": otype[o["type"]],
                "zava_site@odata.bind": f"/zava_sites({site_ids[o['site']]})",
                "zava_equipment": equip[o["equipment"]],
                "zava_eventdatetime": event.strftime("%Y-%m-%dT%H:%M:%SZ"),
                "zava_anonymous": bool(o.get("anonymous", False)),
                "zava_status": ostatus[o["status"]],
                "ownerid@odata.bind": f"/teams({team[o['site']]})"}
        if o.get("area"):
            body["zava_area@odata.bind"] = f"/zava_areas({area_ids[o['area']]})"
        if "severity" in o:
            m = by_sl[(o["severity"], o["likelihood"])]
            body.update({"zava_severity": o["severity"], "zava_likelihood": o["likelihood"],
                         "zava_risklevel": risk[m["risk_level"]], "zava_justification": o["justification"]})
            obs_risk[o["key"]] = m["risk_level"]
        # Created on = reported about one hour after the event (documented overriddencreatedon, create only).
        created = (event + dt.timedelta(hours=1)).strftime("%Y-%m-%dT%H:%M:%SZ")
        obs_ids[o["key"]], st = upsert("zava_observations", "zava_observationid", o["title"], body,
                                       create_only={"overriddencreatedon": created})
        note("observations", st)
    for o in obs_data["observations"]:
        if o.get("duplicate_of"):
            call("PATCH", f"zava_observations({obs_ids[o['key']]})",
                 {"zava_duplicateof@odata.bind": f"/zava_observations({obs_ids[o['duplicate_of']]})"},
                 headers={"If-Match": "*"}, solution=False)

    # Corrective actions, owned by the HSE lead of the observation's site
    hse = {s["name"]: user(s["hse_lead"]) for s in sites_data["sites"]}
    obs_by_key = {o["key"]: o for o in obs_data["observations"]}
    for a in obs_data["correctiveactions"]:
        o = obs_by_key[a["observation"]]
        body = {"zava_name": a["title"], "zava_description": a["description"],
                "zava_observation@odata.bind": f"/zava_observations({obs_ids[a['observation']]})",
                "zava_risklevel": risk[obs_risk[a["observation"]]],
                "zava_duedate": (TODAY + dt.timedelta(days=a["due_in_days"])).isoformat(),
                "zava_status": astatus[a["status"]],
                "ownerid@odata.bind": f"/systemusers({hse[o['site']]})"}
        note("correctiveactions", upsert("zava_correctiveactions", "zava_correctiveactionid", a["title"], body)[1])

    for k, v in counts.items():
        print(f"{k}: {v}")


if __name__ == "__main__":
    main()
