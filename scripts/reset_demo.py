"""Create the demo records R1 to R8 used in the walkthrough, or put them and the seed data back to their starting state,
by deleting and recreating them.

Why recreate instead of reopen: since rule OBS-005 an action cannot be reopened, created or moved
onto a Closed observation, and an observation closes with its last open action. Putting a record back by editing it
would need status changes the rules now refuse, so a record that differs from its starting state is deleted with its
corrective actions and created again from its definition. Everything is written as the signed-in user (dvapi.py), so
the plug-in rules apply to every write.

What it does (only for records that differ from their starting state, so it is idempotent):
1. Test email observations (EMAIL_TITLES) and test records (TEST_TITLES):
   deleted with their corrective actions. Matched by title, never by id.
2. Demo records R1 to R8 (data/demo_records.json): a missing record is created; a record that is not New, has severity, likelihood, risk level,
   justification, a duplicate target or a corrective action, or whose area differs (R3 has none), is deleted with its
   actions and created again: status New, same title, type, site, area, equipment, description, event date and time,
   anonymous flag and created on.
3. Seed observations (data/observations.json, O01 to O40, O10 included): an observation whose status, severity,
   likelihood, justification, area, duplicate target or set of corrective actions (title and status) differs from the
   seed is deleted with its actions and created again from the seed. Values kept from the current rows: event date and
   time, created on, and for each action with the same title its due date, completion note and completed on (a Done
   action needs a note, CA-006; a seed Done action without one gets "Completed (seed data)."). Owner: the site's owner
   team for the observation, anonymous or not (as scripts/load_sample_data.py), the site's HSE lead for the actions,
   each action shared with the site team with Read and Write (as zava_ConfirmTriage does). R1 to R8 are created by the signed-in user and stay owned by them, as when
   they were first created (none is anonymous; an anonymous one would go to the site team). A Closed seed
   observation is created Triaged, gets its actions, then is set to Closed (an action cannot be created on a Closed
   observation). An observation linked to a recreated one by "duplicate of" is recreated with it.
Not touched, listed at the end: other records that are not New.
After --apply, every recreated record is read back and its owner and shares are printed.
Record ids change for every recreated record.

Usage:
  python3 scripts/reset_demo.py            # dry run: prints what would change, writes nothing
  python3 scripts/reset_demo.py --apply    # deletes and recreates the demo records
"""
import datetime as dt
import json
import os
import sys

from dvapi import call, get

DATA = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "data")
TODAY = dt.datetime.now(dt.timezone.utc).date()
DEFAULT_NOTE = "Completed (seed data)."

# Observations created from the test email (report card title, and the title taken from the prompt words).
EMAIL_TITLES = [
    "Forklift reversing alarm failure and near miss",
    "Hazard at Zava Lyon loading dock",
]
# Test records from the 2026-12-23 and 2026-12-24 test runs, deleted with their actions.
TEST_TITLES = [
    "Command test: extension lead across the canteen corridor",
    "Test GP: visitor escorted along the marked walkway in the warehouse",
    "Pallet jack obstructing pedestrian walkway",
    "Trailing cable across the walkway by the dispatch desk",
    "Oil dripping from the conveyor C2 gearbox onto the walkway",
]

OBS_SELECT = ("zava_name,zava_status,zava_severity,zava_likelihood,zava_risklevel,zava_justification,"
              "zava_eventdatetime,createdon,_zava_duplicateof_value,_zava_area_value")
ACT_SELECT = "zava_name,zava_status,zava_duedate,zava_completionnote,zava_completedon"
TRIAGE_COLS = ("zava_severity", "zava_likelihood", "zava_risklevel", "zava_justification")


def load(name):
    with open(os.path.join(DATA, name), encoding="utf-8") as f:
        return json.load(f)


def esc(text):
    return text.replace("'", "''")


def choices(table, column):
    """{label: value} of a choice column, read from the metadata (never hardcoded)."""
    path = (f"EntityDefinitions(LogicalName='{table}')/Attributes(LogicalName='{column}')"
            "/Microsoft.Dynamics.CRM.PicklistAttributeMetadata?$select=LogicalName"
            "&$expand=OptionSet($select=Options),GlobalOptionSet($select=Options)")
    m = get(path)
    opts = (m.get("OptionSet") or m.get("GlobalOptionSet"))["Options"]
    return {o["Label"]["UserLocalizedLabel"]["Label"]: o["Value"] for o in opts}


def observations_named(title):
    return get(f"zava_observations?$select={OBS_SELECT}&$filter=zava_name eq '{esc(title)}'")["value"]


def actions_of(obs_id):
    return get(f"zava_correctiveactions?$select={ACT_SELECT}&$filter=_zava_observation_value eq {obs_id}")["value"]


class Plan:
    def __init__(self, apply):
        self.apply = apply
        self.count = 0
        self.created = []  # (label, entity set, id) of every created row, read back after --apply

    def do(self, text, method, path, body=None):
        """Writes (with --apply). Returns the id of a created row, or a placeholder in a dry run."""
        self.count += 1
        print(("  WRITE  " if self.apply else "  would  ") + text, flush=True)
        if not self.apply:
            return "<new id>"
        out = call(method, path, body, headers={"If-Match": "*"} if method == "PATCH" else None, solution=False)
        if method == "POST" and path in ("zava_observations", "zava_correctiveactions"):
            rid = out["_entityid"].rsplit("(", 1)[1].rstrip(")")
            self.created.append((text, path, rid))
            return rid
        return None


class Ref:
    """Ids of sites, areas, site owner teams and site HSE leads, read once."""
    def __init__(self):
        self.site, self.team, self.lead, self.area, self.names = {}, {}, {}, {}, {}
        for s in get("zava_sites?$select=zava_name,_zava_hselead_value")["value"]:
            self.site[s["zava_name"]] = s["zava_siteid"]
            self.lead[s["zava_name"]] = s["_zava_hselead_value"]
            t = get(f"teams?$select=teamid&$filter=name eq '{esc(s['zava_name'])} team' and teamtype eq 0")["value"]
            self.team[s["zava_name"]] = t[0]["teamid"] if t else None
            if t:
                self.names[t[0]["teamid"]] = s["zava_name"] + " team"
        me = get("WhoAmI")["UserId"]
        for u in get("systemusers?$select=fullname&$filter=isdisabled eq false")["value"]:
            # The signed-in user is shown by role, never by name.
            self.names[u["systemuserid"]] = "the signed-in user" if u["systemuserid"] == me else u["fullname"]
        for a in get("zava_areas?$select=zava_name")["value"]:
            self.area[a["zava_name"]] = a["zava_areaid"]


def delete_with_actions(plan, label, o, acts):
    oid = o["zava_observationid"]
    for a in acts:
        plan.do(f"{label}: delete action '{a['zava_name']}'", "DELETE",
                f"zava_correctiveactions({a['zava_correctiveactionid']})")
    plan.do(f"{label}: delete observation ({oid})", "DELETE", f"zava_observations({oid})")


def demo_records(plan, ref, ostatus, otype, equip, touched):
    demo = load("demo_records.json")["records"]
    current = {d["key"]: [(o, actions_of(o["zava_observationid"])) for o in observations_named(d["title"])] for d in demo}
    to_recreate = []
    for d in demo:
        rows = current[d["key"]]
        want_area = ref.area.get(d["area"]) if d["area"] else None
        if len(rows) == 1:
            o, acts = rows[0]
            if (o["zava_status"] == ostatus["New"] and not acts and o.get("_zava_duplicateof_value") is None
                    and all(o.get(c) is None for c in TRIAGE_COLS) and o.get("_zava_area_value") == want_area):
                touched.add(o["zava_observationid"])
                print(f"  {d['key']}: in its starting state, nothing to change")
                continue
        reasons = "not found" if not rows else f"{len(rows)} rows" if len(rows) > 1 else "differs"
        print(f"  {d['key']} '{d['title']}': {reasons}")
        to_recreate.append(d)
    # Referrers first: an observation pointing at another one (duplicate of) is deleted before its target.
    for d in sorted(to_recreate, key=lambda d: 0 if any(o.get("_zava_duplicateof_value") for o, _ in current[d["key"]]) else 1):
        for o, acts in current[d["key"]]:
            touched.add(o["zava_observationid"])
            delete_with_actions(plan, d["key"], o, acts)
    for d in to_recreate:
        body = {"zava_name": d["title"], "zava_description": d["description"], "zava_type": otype[d["type"]],
                "zava_site@odata.bind": f"/zava_sites({ref.site[d['site']]})",
                "zava_eventdatetime": d["event"], "zava_anonymous": d["anonymous"], "zava_status": ostatus["New"],
                "overriddencreatedon": d["created"]}
        if d["equipment"]:
            body["zava_equipment"] = equip[d["equipment"]]
        if d["area"]:
            body["zava_area@odata.bind"] = f"/zava_areas({ref.area[d['area']]})"
        if d["anonymous"] and ref.team.get(d["site"]):
            body["ownerid@odata.bind"] = f"/teams({ref.team[d['site']]})"
        owner = f"{d['site']} team" if "ownerid@odata.bind" in body else "the signed-in user"
        plan.do(f"{d['key']}: create '{d['title']}' (New, owner {owner})", "POST", "zava_observations", body)


def seed_records(plan, ref, ostatus, astatus, otype, equip, touched):
    seed = load("observations.json")
    seed_obs = {o["key"]: o for o in seed["observations"]}
    seed_acts = {}
    for a in seed["correctiveactions"]:
        seed_acts.setdefault(a["observation"], []).append(a)
    rows_by_key = {k: observations_named(o["title"]) for k, o in seed_obs.items()}
    key_by_id = {r["zava_observationid"]: k for k, rows in rows_by_key.items() for r in rows}
    acts_by_key = {k: (actions_of(rows[0]["zava_observationid"]) if len(rows) == 1 else []) for k, rows in rows_by_key.items()}
    differs = {}
    for k, so in seed_obs.items():
        rows, reasons = rows_by_key[k], []
        if len(rows) != 1:
            reasons.append(f"{len(rows)} rows with this title")
        else:
            o = rows[0]
            if o["zava_status"] != ostatus[so["status"]]:
                reasons.append("status")
            for col, key in (("zava_severity", "severity"), ("zava_likelihood", "likelihood"), ("zava_justification", "justification")):
                if o.get(col) != so.get(key):
                    reasons.append(key)
            want_area = ref.area.get(so["area"]) if so.get("area") else None
            if o.get("_zava_area_value") != want_area:
                reasons.append("area")
            dup = o.get("_zava_duplicateof_value")
            if (key_by_id.get(dup) if dup else None) != so.get("duplicate_of"):
                reasons.append("duplicate of")
            have = sorted((a["zava_name"], a["zava_status"]) for a in acts_by_key[k])
            want = sorted((a["title"], astatus[a["status"]]) for a in seed_acts.get(k, []))
            if have != want:
                reasons.append("corrective actions")
        if reasons:
            differs[k] = reasons
    # A seed observation linked to a recreated one by "duplicate of" is recreated with it (its id changes).
    changed = True
    while changed:
        changed = False
        for k, so in seed_obs.items():
            t = so.get("duplicate_of")
            if t and (t in differs) != (k in differs):
                for x in (k, t):
                    if x not in differs:
                        differs[x] = ["linked by duplicate of"]
                        changed = True
    if not differs:
        print("  every seed observation matches the seed")
        return set(key_by_id) | {"title:" + so["title"] for so in seed_obs.values()}
    keep = {}
    for k in sorted(differs, key=lambda k: (0 if seed_obs[k].get("duplicate_of") else 1, k)):
        print(f"  {k} '{seed_obs[k]['title']}': differs ({', '.join(differs[k])})")
        for o in rows_by_key[k]:
            acts = actions_of(o["zava_observationid"])
            keep[k] = (o, {a["zava_name"]: a for a in acts})
            touched.add(o["zava_observationid"])
            delete_with_actions(plan, k, o, acts)
    new_ids = {}
    for k in sorted(differs, key=lambda k: (1 if seed_obs[k].get("duplicate_of") else 0, k)):
        so = seed_obs[k]
        old, old_acts = keep.get(k, (None, {}))
        if old:
            event, created = old["zava_eventdatetime"], old["createdon"]
        else:
            hh, mm = map(int, so["time"].split(":"))
            e = dt.datetime.combine(TODAY - dt.timedelta(days=so["days_ago"]), dt.time(hh, mm), dt.timezone.utc)
            event, created = e.strftime("%Y-%m-%dT%H:%M:%SZ"), (e + dt.timedelta(hours=1)).strftime("%Y-%m-%dT%H:%M:%SZ")
        first_status = "Triaged" if so["status"] == "Closed" and seed_acts.get(k) else so["status"]
        body = {"zava_name": so["title"], "zava_description": so["description"], "zava_type": otype[so["type"]],
                "zava_site@odata.bind": f"/zava_sites({ref.site[so['site']]})", "zava_equipment": equip[so["equipment"]],
                "zava_eventdatetime": event, "overriddencreatedon": created,
                "zava_anonymous": bool(so.get("anonymous", False)), "zava_status": ostatus[first_status],
                "ownerid@odata.bind": f"/teams({ref.team[so['site']]})"}
        if so.get("area"):
            body["zava_area@odata.bind"] = f"/zava_areas({ref.area[so['area']]})"
        if "severity" in so:
            body.update({"zava_severity": so["severity"], "zava_likelihood": so["likelihood"],
                         "zava_justification": so["justification"]})
        if so.get("duplicate_of"):
            target = new_ids.get(so["duplicate_of"]) or rows_by_key[so["duplicate_of"]][0]["zava_observationid"]
            body["zava_duplicateof@odata.bind"] = f"/zava_observations({target})"
        new_ids[k] = plan.do(f"{k}: create '{so['title']}' ({first_status}, owner {so['site']} team)", "POST", "zava_observations", body)
        for sa in seed_acts.get(k, []):
            prev = old_acts.get(sa["title"]) or {}
            due = (prev.get("zava_duedate") or (TODAY + dt.timedelta(days=sa["due_in_days"])).isoformat())[:10]
            ab = {"zava_name": sa["title"], "zava_description": sa["description"], "zava_duedate": due,
                  "zava_status": astatus[sa["status"]],
                  "zava_observation@odata.bind": f"/zava_observations({new_ids[k]})",
                  "ownerid@odata.bind": f"/systemusers({ref.lead[so['site']]})"}
            if sa["status"] == "Done":
                ab["zava_completionnote"] = prev.get("zava_completionnote") or DEFAULT_NOTE
                if prev.get("zava_completedon"):
                    ab["zava_completedon"] = prev["zava_completedon"]
            lead = ref.names.get(ref.lead[so["site"]], "site HSE lead")
            aid = plan.do(f"{k}: create action '{sa['title']}' ({sa['status']}, due {due}, owner {lead})", "POST", "zava_correctiveactions", ab)
            plan.do(f"{k}: share that action with {so['site']} team (Read, Write)", "POST", "GrantAccess", {
                "Target": {"@odata.type": "Microsoft.Dynamics.CRM.zava_correctiveaction", "zava_correctiveactionid": aid},
                "PrincipalAccess": {"Principal": {"@odata.type": "Microsoft.Dynamics.CRM.team", "teamid": ref.team[so["site"]]},
                                    "AccessMask": "ReadAccess, WriteAccess"}})
        if first_status != so["status"]:
            plan.do(f"{k}: set to {so['status']}", "PATCH", f"zava_observations({new_ids[k]})",
                    {"zava_status": ostatus[so["status"]]})
    return set(key_by_id) | {"title:" + so["title"] for so in seed_obs.values()}


def main():
    apply = "--apply" in sys.argv
    print("Mode:", "APPLY (writes)" if apply else "dry run (nothing is written; add --apply to write)")
    plan = Plan(apply)
    ref = Ref()
    ostatus = choices("zava_observation", "zava_status")
    astatus = choices("zava_correctiveaction", "zava_status")
    otype = choices("zava_observation", "zava_type")
    equip = choices("zava_observation", "zava_equipment")
    touched = set()

    print("\n1. Test email observations and test records")
    for title in EMAIL_TITLES + TEST_TITLES:
        rows = observations_named(title)
        if not rows and title in TEST_TITLES:
            print(f"  '{title}': not found (already deleted)")
        for o in rows:
            touched.add(o["zava_observationid"])
            delete_with_actions(plan, f"'{title}'", o, actions_of(o["zava_observationid"]))

    print("\n2. Demo records R1 to R8")
    demo_records(plan, ref, ostatus, otype, equip, touched)

    print("\n3. Seed observations that differ from the seed")
    seed_ids = seed_records(plan, ref, ostatus, astatus, otype, equip, touched)

    print("\nNot touched (listed only): other observations that are not New")
    rows = get(f"zava_observations?$select=zava_name,zava_status&$filter=zava_status ne {ostatus['New']}")["value"]
    for o in rows:
        if (o["zava_observationid"] not in touched and o["zava_observationid"] not in seed_ids
                and "title:" + o["zava_name"] not in seed_ids):
            print(f"  - {o['zava_name']} ({o['zava_observationid']})")

    if apply and plan.created:
        print("\nRead back: owner and shares of every recreated record")
        for text, es, rid in plan.created:
            col = "zava_observationid" if es == "zava_observations" else "zava_correctiveactionid"
            row = get(f"{es}({rid})?$select=_ownerid_value,zava_name")
            target = es + "(" + rid + ")"
            shares = call("GET", "RetrieveSharedPrincipalsAndAccess(Target=@t)?@t={'@odata.id':'" + target + "'}",
                          None, solution=False).get("PrincipalAccesses", [])
            sh = ", ".join(f"{ref.names.get(pa['Principal'].get('teamid') or pa['Principal'].get('systemuserid') or pa['Principal'].get('ownerid'), '?')} ({pa['AccessMask']})"
                           for pa in shares) or "none"
            print(f"  {row['zava_name']} ({rid}): owner {ref.names.get(row['_ownerid_value'], row['_ownerid_value'])}; shares: {sh}")

    print(f"\n{plan.count} change(s) {'written' if apply else 'to write'}.")


if __name__ == "__main__":
    main()
