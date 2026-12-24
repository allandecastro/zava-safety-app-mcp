# Rules - zava_site

### SITE-001 - The HSE lead of an observation's site owns its corrective actions
Since: zava-triage-risk-rules (2026-12-22)

Given an observation whose site has an HSE lead
When the HSE lead of the observation is requested
Then it is the site's zava_hselead
Otherwise (no such observation, no site on it, or no HSE lead on the site) the request is refused with a clear message

Cases (each test carries its id as [Trait("Case", "<id>")]):
  - SITE-001/C1 Given an observation at a site with an HSE lead, When its HSE lead is requested, Then it is that user
  - SITE-001/C2 Given an id with no observation, When its HSE lead is requested, Then it is refused
  - SITE-001/C3 Given an observation with no site, When its HSE lead is requested, Then it is refused
  - SITE-001/C4 Given an observation at a site with no HSE lead, When its HSE lead is requested, Then it is refused

Exceptions / assumptions:
  - Read as the calling user
Affects: zava_observation, zava_correctiveaction

Implementation: RiskMatrixService.GetSiteHseLead
Tests: RiskMatrixServiceTests

### SITE-002 - The owner team of a site
Since: zava-anonymous-observation (2026-12-22)

Given a site
When its owner team is requested
Then it is the one owner team (team type Owner) named "<site name> team" (exact name, compared without regard to case, as Dataverse compares names)
Otherwise (the site does not exist, no owner team has that name, or several do) the request is refused with a
clear message naming the expected team

Cases (each test carries its id as [Trait("Case", "<id>")]):
  - SITE-002/C1 Given the sites "Zava Lyon" and "Zava Rotterdam" with the owner teams "Zava Lyon team" and "Zava Rotterdam team", When the owner team of "Zava Lyon" is requested, Then it is "Zava Lyon team" (and Rotterdam gives "Zava Rotterdam team")
  - SITE-002/C2 Given a site "Zava Lyon" and no team named "Zava Lyon team", When its owner team is requested, Then it is refused with a message naming "Zava Lyon team"
  - SITE-002/C3 Given two owner teams named "Zava Lyon team", When the owner team of "Zava Lyon" is requested, Then it is refused (ambiguous)
  - SITE-002/C4 Given only an access team named "Zava Lyon team", When the owner team of "Zava Lyon" is requested, Then it is refused
  - SITE-002/C5 Given a site id with no site, When its owner team is requested, Then it is refused
  - SITE-002/C6 Given an owner team "Zava Lyon team 2" or "Zava Lyon", When the owner team of "Zava Lyon" is requested, Then they are not taken (exact name only; letter case is not significant)

Exceptions / assumptions:
  - Read as SYSTEM: field workers may not read teams; the site name is read as SYSTEM so the stored name decides for any creator
Affects: zava_observation

Implementation: SiteOwnerTeamService.GetOwnerTeam
Tests: SiteOwnerTeamServiceTests
