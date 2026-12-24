"""Business units and owner teams for Zava Safety, run once after the solution import.

- Child business units "Zava Lyon" and "Zava Rotterdam" under the root business unit (the root is not renamed).
- In each unit, an owner team "<site> team" with the Zava Site Supervisor role (the role comes with the solution;
  Dataverse copies it into every business unit). Anonymous observations are owned by this team, and each corrective
  action is shared with it.
- No role is created and no user is changed. Give users the Zava roles (and Basic User) in the admin center.

Idempotent: a rerun finds what exists and creates only what is missing.

Run: ZAVA_ENV_URL=https://yourorg.crm.dynamics.com python3 scripts/setup_security.py
"""
from dvapi import API, call, get, id_from_entityid

SITES = ["Zava Lyon", "Zava Rotterdam"]
TEAM_ROLE = "Zava Site Supervisor"


def log(m):
    print(m, flush=True)


def esc(v):
    return v.replace("'", "''")


def root_bu():
    bu = get("businessunits?$select=businessunitid,name&$filter=_parentbusinessunitid_value eq null")["value"][0]
    log(f"root business unit: {bu['name']}")
    return bu["businessunitid"]


def child_bu(name, root):
    r = get(f"businessunits?$select=businessunitid&$filter=name eq '{esc(name)}'")["value"]
    if r:
        log(f"business unit {name}: exists")
        return r[0]["businessunitid"]
    out = call("POST", "businessunits", {"name": name, "parentbusinessunitid@odata.bind": f"/businessunits({root})"},
               solution=False)
    log(f"business unit {name}: created")
    return id_from_entityid(out["_entityid"])


def role_in_bu(name, bu):
    r = get(f"roles?$select=roleid&$filter=name eq '{esc(name)}' and _businessunitid_value eq {bu}")["value"]
    if not r:
        raise SystemExit(f"role '{name}' not found in the business unit: import the ZavaSafety solution first")
    return r[0]["roleid"]


def owner_team(name, bu):
    r = get(f"teams?$select=teamid&$filter=name eq '{esc(name)}' and teamtype eq 0")["value"]
    if r:
        log(f"team {name}: exists")
        return r[0]["teamid"]
    out = call("POST", "teams", {"name": name, "teamtype": 0, "businessunitid@odata.bind": f"/businessunits({bu})"},
               solution=False)
    log(f"team {name}: created")
    return id_from_entityid(out["_entityid"])


def assign_role(team, team_name, role, role_name):
    have = get(f"teams({team})/teamroles_association?$select=roleid")["value"]
    if any(r["roleid"] == role for r in have):
        log(f"  {team_name} already has {role_name}")
        return
    call("POST", f"teams({team})/teamroles_association/$ref", {"@odata.id": f"{API}roles({role})"},
         solution=False)
    log(f"  {team_name}: {role_name} assigned")


def main():
    root = root_bu()
    for site in SITES:
        bu = child_bu(site, root)
        team_name = f"{site} team"
        team = owner_team(team_name, bu)
        assign_role(team, team_name, role_in_bu(TEAM_ROLE, bu), TEAM_ROLE)


if __name__ == "__main__":
    main()
