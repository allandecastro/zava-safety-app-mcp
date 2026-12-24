# Rules - zava_observation

### OBS-001 - Confirming the triage of a New observation (zava_ConfirmTriage)
Since: zava-triage-risk-rules (2026-12-22)

Given an observation with status New
When zava_ConfirmTriage is called with a DuplicateOfId of another existing observation
Then the observation becomes Duplicate with zava_duplicateof set, no corrective action is created, and Status is "Duplicate"
When zava_ConfirmTriage is called without a DuplicateOfId
Then the observation gets the severity, likelihood and matrix risk level and becomes Triaged
  And one corrective action is created: name ActionTitle, description ActionDescription, the observation, the risk
      level, due date today (UTC) + matrix due days, status Open, owner the site HSE lead
  And that action is shared, in the same transaction and as the caller, with the owner team of the observation's site
      ("<site name> team", SITE-002) with Read and Write access, so the site supervisors reach it
  And the response gives CorrectiveActionId, RiskLevel ("Low", "Medium", "High", "Critical"), DueDate and Status "Triaged"
Otherwise (an id that is not a GUID or does not exist, an observation of type Good practice (OBS-006, either branch,
checked first), a DuplicateOfId equal to the ObservationId, an observation that is not New, a pair outside the matrix, a site without HSE lead, a triage of a site without exactly one owner team,
a triage without area or equipment (the observation's own or the AreaId and Equipment inputs), an Equipment that is not
a choice label, a triage of an observation without type, event date and time or description)
the call is refused with a clear message,
traced "ZAVA-REJECT <reason>", and nothing is written

Cases (each test carries its id as [Trait("Case", "<id>")]):
  - OBS-001/C1 Given a New observation at a site with an HSE lead and the row S4 L3 = High, 14 days, When it is confirmed with (4, 3), Then it is Triaged with 4, 3, High, one Open action owned by the site's HSE lead is due today + 14, and the response is that action id, "High", that date, "Triaged"
  - OBS-001/C2 Given a New observation and another observation, When it is confirmed with DuplicateOfId of the other (severity 9, likelihood 9), Then it is Duplicate of the other, no action exists, Status is "Duplicate" and the other outputs are unset
  - OBS-001/C3 Given an ObservationId that is not a GUID, When it is confirmed, Then it is refused
  - OBS-001/C4 Given an ObservationId with no observation, When it is confirmed, Then it is refused
  - OBS-001/C5 Given a DuplicateOfId that is not a GUID or has no observation, When it is confirmed, Then it is refused and the observation stays New
  - OBS-001/C6 Given a DuplicateOfId equal to the ObservationId, When it is confirmed, Then it is refused
  - OBS-001/C7 Given an observation that is Triaged, Closed or Duplicate (or has no status), When it is confirmed, Then it is refused with "Observation is already <status>" (or "Observation has no status") and nothing changes
  - OBS-001/C8 Given a severity outside 1 to 5, When it is confirmed, Then it is refused and the observation stays New with no action
  - OBS-001/C9 Given a site without HSE lead, When it is confirmed, Then it is refused and the observation stays New with no action
  - OBS-001/C10 Given the Custom API definition, Then it is a global, non-private action named zava_ConfirmTriage with the 8 request parameters (ObservationId string, Severity int, Likelihood int, ActionTitle string required; ActionDescription string, DuplicateOfId string, AreaId string, Equipment string optional; Equipment added 2026-12-24) and the 4 response properties (CorrectiveActionId string, RiskLevel string, DueDate DateTime, Status string)
  - OBS-001/C11 Given a matrix row of each level, When confirmed, Then RiskLevel is the English label "Low", "Medium", "High" or "Critical"
  - OBS-001/C12 Given a New observation and an active area of its site, When confirmed with that AreaId, Then the area is written with the triage in the same update; without AreaId (or blank) the observation's own area is kept; with DuplicateOfId set, AreaId is ignored (added 2026-12-23, triage widget round 2)
  - OBS-001/C13 Given an AreaId that is not a GUID, does not exist or cannot be read by the caller, is inactive, has no site or belongs to another site, When confirmed, Then it is refused, traced ZAVA-REJECT, before any write (added 2026-12-23)
  - OBS-001/C14 Given a New observation without area, When it is confirmed for triage without AreaId (missing, empty or blank), Then it is refused with "The observation has no area. Choose the area of the observation (AreaId) before confirming the triage.", traced ZAVA-REJECT, before any write; When it is confirmed with DuplicateOfId instead, Then it is marked Duplicate without area (added 2026-12-23, so the chat path refuses what the triage card blocks)
  - OBS-001/C15 Given a New observation of a site whose owner team "<site name> team" exists, When it is confirmed for triage, Then the created action is shared with exactly that team, with Read and Write access only (no other principal); When it is confirmed as a duplicate, Then nothing is shared (no action) (added 2026-12-23, zava-corrective-action-scope)
  - OBS-001/C16 Given a site with no owner team "<site name> team" (or several), When an observation of it is confirmed for triage, Then it is refused with a clear message naming the team, traced ZAVA-REJECT, before any write; the duplicate branch does not need the team (added 2026-12-23)
  - OBS-001/C17 Given a caller who may triage but holds no Share privilege on corrective actions, When an observation is confirmed for triage, Then the call fails and nothing is written (the observation stays New, no action): the share is part of the triage transaction (added 2026-12-23)
  - OBS-001/C18 Given a Zava HSE Coordinator who is not the site HSE lead, When they confirm a triage, Then it succeeds (created, owned by the lead, shared with the site team) when the lead is in their business unit, and fails with nothing written when the lead is in another business unit, as the Lyon HSE lead of the org's test data is (root business unit): the role holds Create, Assign, Read, Write and Share on corrective actions at business unit depth (known limit, recorded, not worked around) (added 2026-12-23)

  - OBS-001/C19 Given a New observation without equipment, When it is confirmed for triage without Equipment (missing, empty or blank), Then it is refused with "The observation has no equipment. Choose the equipment of the observation (Equipment) before confirming the triage.", traced ZAVA-REJECT, before any write; When it is confirmed with DuplicateOfId instead, Then it is marked Duplicate without equipment (Equipment ignored, even an unknown label) (added 2026-12-24, zava-required-fields-guards, M5)
  - OBS-001/C20 Given a New observation, When it is confirmed for triage with Equipment set to a choice label of zava_equipment (Forklift, Conveyor, Press, Crane, Ladder, Chemical storage, Other; trimmed, any case), Then that equipment is written with the triage in the same update, replacing the stored one; When Equipment is any other text (a choice value included), Then it is refused with "The equipment '<input>' is not known. Use one of: Forklift, Conveyor, Press, Crane, Ladder, Chemical storage, Other.", traced ZAVA-REJECT, before any write (added 2026-12-24)
  - OBS-001/C21 Given a New observation without type, event date and time or description (empty or blank), When it is confirmed for triage, Then it is refused with "The observation cannot be triaged yet. Missing: <fields>. Complete the observation before confirming the triage." (the fields OBS-004 requires), traced ZAVA-REJECT, before any write; the duplicate branch does not need them (added 2026-12-24)
Exceptions / assumptions:
  - Runs as the calling user, inside the transaction (any refusal rolls back every write)
  - The corrective action is created after the observation update, so CA-001 and CA-002 agree with it
  - The owner team is found with SiteOwnerTeamService (SITE-002), which reads teams as SYSTEM by design
    zava-anonymous-observation (only the team reference comes out); the GrantAccess itself runs as the caller, who needs
    the Share privilege on corrective actions (Zava HSE Coordinator: Local, Zava HSE Administrator: Global)
Affects: zava_correctiveaction

Implementation: ConfirmTriagePlugin (zava_ConfirmTriage, main operation)
Tests: ConfirmTriagePluginTests

### OBS-002 - An anonymous observation goes to the owner team of its site
Since: zava-anonymous-observation (2026-12-22)

Given an observation created with "Anonymous" = Yes
When it is created (whoever creates it: app, Copilot, flow, script)
Then its owner becomes the owner team of its site (SITE-002), in the same transaction
  And when it is already owned by that team, it is left as is (no second write)
When "Anonymous" is No, or not sent, nothing changes: it stays owned by its creator
Otherwise (no site on the observation, or the site has no single owner team) the create is refused with a clear
message, traced "ZAVA-REJECT <reason>", and nothing is saved: an anonymous report is never left owned by its reporter

Cases (each test carries its id as [Trait("Case", "<id>")]):
  - OBS-002/C1 Given the owner team "Zava Lyon team", When a user creates an anonymous observation at "Zava Lyon", Then the step runs once on Create PostOperation Sync and the saved observation is owned by "Zava Lyon team"
  - OBS-002/C2 Given the owner teams of both sites, When an anonymous observation is created at "Zava Rotterdam", Then it is owned by "Zava Rotterdam team" (its own site's team)
  - OBS-002/C3 Given an observation created with Anonymous = No, When it is saved, Then it stays owned by its creator and no second write happens
  - OBS-002/C4 Given an observation created without Anonymous, When it is saved, Then the step does not run and it stays owned by its creator
  - OBS-002/C5 Given an anonymous observation created already owned by "Zava Lyon team" (as the sample data script does), When it is saved, Then it stays owned by that team and no second write happens
  - OBS-002/C6 Given no owner team for "Zava Lyon", When an anonymous observation is created at "Zava Lyon", Then the create is refused naming "Zava Lyon team", traced ZAVA-REJECT, and no observation is saved
  - OBS-002/C7 Given an anonymous observation without site, When it is created, Then it is refused, traced ZAVA-REJECT, and no observation is saved
  - OBS-002/C8 Given a Zava Field Worker (Basic create/read/append on observations, no Assign, no team read), When they create an anonymous observation at "Zava Lyon", Then it is saved owned by "Zava Lyon team"
  - OBS-002/C9 Given a create request whose site lookup carries the name "Zava Rotterdam" but points to "Zava Lyon", When it is anonymous, Then it goes to "Zava Lyon team" (the stored site name decides)

Exceptions / assumptions:
  - The team lookup, the site read and the owner change run as SYSTEM (the reporter has no Assign privilege)
  - createdby still names the reporter: anonymity is at the owner level only
Affects: zava_site, team

Implementation: AnonymousObservationPlugin.OnAnonymousObservationAssignToSiteTeam · Create · PostOperation · Sync
Tests: AnonymousObservationPluginTests

### OBS-003 - An observation's risk level always follows its severity and likelihood
Since: zava-observation-risk-level (2026-12-23)

Given an observation whose severity and likelihood (the ones sent, else the stored ones) are both set
When it is created, or updated with its severity, likelihood or risk level sent (whoever saves it: app, Copilot,
     Web API, flow, zava_ConfirmTriage)
Then its risk level is the matrix risk level of that pair (RMX-001), whatever was sent: a different level is
     silently replaced, not refused, and the replacement is traced
Otherwise (the severity or the likelihood is empty, sent empty or never set) nothing is recomputed or checked: the
          risk level stays as sent, and it is traced; a value outside 1 to 5 or a pair with no matrix row refuses the
          save (traced "ZAVA-REJECT")

Cases (each test carries its id as [Trait("Case", "<id>")]):
  - OBS-003/C1 Given an observation S5 L5 (Critical), When it is updated with only risk level Low, Then the step runs on Update PreOperation Sync and the risk level stays Critical (test T8)
  - OBS-003/C2 Given an observation S4 L3 (High), When its risk level is cleared, Then it is saved High
  - OBS-003/C3 Given an observation S1 L1 (Low), When only its severity is updated to 5, Then its risk level becomes Medium (likelihood 1 from the stored record)
  - OBS-003/C4 Given the matrix, When an observation is created S5 L5 with risk level Low, Then it is saved Critical; created S4 L3 without risk level, Then it is saved High
  - OBS-003/C5 Given an observation without likelihood, When it is updated with risk level Low, Then it is saved Low and "no severity or likelihood" is traced
  - OBS-003/C6 Given an observation S4 L3 (High), When an update clears its severity or likelihood and sends risk level Low, Then it is saved Low with that value cleared (no recompute)
  - OBS-003/C7 Given the matrix, When an observation is created with a severity only and risk level Medium, Then it is saved as sent
  - OBS-003/C8 Given an observation, When it is updated with only its name or status, Then the step does not run (OBS-004 and OBS-005's Closed guard do, on the status; amended 2026-12-24)
  - OBS-003/C9 Given an observation S4 L3, When its severity is updated to 6 (or its likelihood to 0), Then the update is refused with "Severity must be between 1 and 5" (or "Likelihood must be between 1 and 5"), traced ZAVA-REJECT, and nothing changes
  - OBS-003/C10 Given no matrix row for (2, 2), When an observation is created S2 L2, Then it is refused naming the pair, traced ZAVA-REJECT, and nothing is saved
  - OBS-003/C11 Given a New observation with an area and an equipment (a triage needs both, OBS-001/C14, C19), When zava_ConfirmTriage confirms it with (4, 3), Then the step runs once on that update (depth 2, beside OBS-004 and OBS-005's Closed guard), the observation and its action are High and the response says "High"; When it is confirmed as a duplicate, Then the step does not run (amended 2026-12-24)
  - OBS-003/C12 Given the owner team of the site, When an anonymous observation is created (OBS-002), Then the SYSTEM owner update does not run the step
  - OBS-003/C13 Given a Zava Field Worker (no Read on zava_riskmatrix), When they create an observation without severity and likelihood, Then it is saved and the matrix is not read
  - OBS-003/C14 Given a Zava Field Worker (no Read on zava_riskmatrix), When they create an observation S4 L3 with risk level Low, Then it is saved High (the matrix is read as SYSTEM)

Exceptions / assumptions:
  - PreOperation Sync, like CA-001: the risk level is set on the Target (same write, no recursion) and a refusal
    rolls back the whole operation
  - The risk matrix is read as SYSTEM (design decision): a reporter without Read on zava_riskmatrix
    (Zava Field Worker keeps none) still gets the matrix level; only that level reaches the record
  - The risk level is set whenever the pair is known, even when it equals the stored one (no extra write: it rides
    the same update)
See also CA-001 (zava_correctiveaction), the same rule for a corrective action; OBS-001 writes the same level.
Affects: zava_riskmatrix (read)

Implementation: AnonymousObservationPlugin.OnCreateRecomputeRiskLevel · Create · PreOperation · Sync; AnonymousObservationPlugin.OnUpdateRecomputeRiskLevel · Update · PreOperation · Sync (pre-image zava_severity, zava_likelihood)
Tests: ObservationRiskLevelTests

### OBS-004 - An observation can be Triaged only with every field a triage needs
Since: zava-required-fields-guards (2026-12-24)

Given an observation updated by anyone (app, Copilot, Web API, import, flow, zava_ConfirmTriage) with its status,
      severity, likelihood, area, equipment, type, event date and time or description sent
When the observation the update leaves (the values sent, else the stored ones) has the status Triaged
Then it must have a severity, a likelihood, an area, an equipment, a type, an event date and time and a description
     (not blank)
Otherwise the update is refused with "An observation can be set to Triaged only with a severity, a likelihood, an
          area, an equipment, a type, an event date and time and a description. Missing: <fields>. Use Confirm
          triage.", the missing fields named in that order, traced "ZAVA-REJECT", and nothing changes
Any other resulting status (New, Closed, Duplicate) is not checked (a transition to Closed meets OBS-005's guard)

Cases (each test carries its id as [Trait("Case", "<id>")]):
  - OBS-004/C1 Given a New observation with every field but the equipment, When it is updated to Triaged, Then it is refused with "Missing: Equipment." and stays New
  - OBS-004/C2 Given a New observation as reported, without any of the seven fields, When it is updated to Triaged, Then it is refused naming "Severity, Likelihood, Area, Equipment, Type, Event date and time, Description"
  - OBS-004/C3 Given a New observation with the seven fields, When it is updated to Triaged, Then it is saved; the step runs on Update, PreOperation, Sync
  - OBS-004/C4 Given a New observation without the seven fields, When one update sets Triaged and all of them, Then it is saved (and OBS-003 sets its risk level)
  - OBS-004/C5 Given a Triaged observation with the seven fields, When an update clears any one of them (or sends a blank description), Then it is refused naming that field and nothing changes
  - OBS-004/C6 Given an observation without the seven fields, When it is updated to Closed, Duplicate or New (or a Triaged one to Closed), Then it is saved
  - OBS-004/C7 Given the intake, When an observation is created without those fields, even as Triaged, Then it is saved: there is no Create step (intake stays lenient, by design)
  - OBS-004/C8 Given a Triaged observation, When only its name or justification is updated, Then the step does not run; Given a Triaged observation without equipment saved before the rule, When only its severity is updated, Then it is refused, and When the same update also sets the equipment, Then it is saved
  - OBS-004/C9 Given zava_ConfirmTriage, When it confirms a New observation with the Equipment input (or with AreaId and the stored equipment), Then the update passes and the observation is Triaged; When it closes a bare observation as a duplicate, Then it passes

Exceptions / assumptions:
  - PreOperation Sync on Update, with a pre-image of the eight columns: a refusal rolls the whole operation back
  - No Create step, by design (intake stays lenient): an observation created directly as
    Triaged (an import, the Web API) is not checked; its next save of a checked column is (C8)
  - zava_ConfirmTriage checks the area, the equipment and the report fields first (OBS-001/C14, C19, C21), so on that
    path the refusal comes from the API with a message about the triage, and OBS-004 always passes
  - Known limit: a Triaged observation saved before the rule with a field missing cannot have a checked column saved
    until the missing fields come in the same save (C8)
See also OBS-001 (the way to triage).

Implementation: AnonymousObservationPlugin.OnUpdateCheckTriagedFields · Update · PreOperation · Sync (pre-image zava_status, zava_severity, zava_likelihood, zava_area, zava_equipment, zava_type, zava_eventdatetime, zava_description); ObservationFields (field names, merge)
Tests: ObservationTriagedGuardTests

### OBS-005 - An observation is closed with its last open corrective action, and only then
Since: zava-observation-closure (2026-12-24)

Given a Triaged observation
When its last Open corrective action becomes Done (whoever saves it: app, Web API, flow, zava_CompleteCorrectiveAction)
Then the observation becomes Closed in the same transaction (a refusal later in the operation rolls both back)
  And the closing update runs in the system context: the user completing the action may have no write access (nor
      read access) on the observation; the open actions are counted in the system context too, so an action the
      caller cannot read still keeps the observation Triaged
Only a Triaged observation is closed this way: a Duplicate is never touched, a New one stays New, and an observation
already Closed is not written again
When another corrective action of the observation is still Open, the observation stays Triaged

Given an observation updated by anyone (app, Web API, import, flow) to the status Closed from another status
When it still has Open corrective actions (counted in the system context)
Then the update is refused with "The observation cannot be closed: it still has <N> open corrective action(s). Complete
     them first.", traced "ZAVA-REJECT", and nothing changes
An observation without Open corrective action can be closed from any status (New included: a Good practice, OBS-006)

Given a Closed observation
When a corrective action is created on it, or an action of it is set back to Open, or an Open action is moved onto it
     (its observation lookup changed)
Then the save is refused, traced "ZAVA-REJECT", and nothing changes, with:
  - create: "A corrective action cannot be added to a Closed observation."
  - reopen: "This corrective action cannot be reopened: its observation is Closed."
  - move: "An Open corrective action cannot be moved to a Closed observation."

Cases (each test carries its id as [Trait("Case", "<id>")]):
  - OBS-005/C1 Given a Triaged observation with one Open action, When the action is updated to Done (with a note), Then the observation is Closed; the closing step runs on zava_correctiveaction Update, PostOperation, Sync
  - OBS-005/C2 Given a Triaged observation with two Open actions, When one is updated to Done, Then the observation stays Triaged; When the second is updated to Done too, Then it is Closed
  - OBS-005/C3 Given a Triaged observation with one Open action and a Done one, When the Open one is updated to Done, Then the observation is Closed
  - OBS-005/C4 Given a Lyon observation (owned by "Zava Lyon team", Lyon business unit) and its only Open action owned by an HSE lead of the root business unit, who can neither read nor write the observation, When that lead updates the action to Done, Then the observation is Closed (system context)
  - OBS-005/C5 Given a Lyon observation with an Open action the Lyon site supervisor can read and another Open action they cannot read (owned in the root business unit, not shared), When the supervisor sets the first to Done, Then the observation stays Triaged (counted in the system context)
  - OBS-005/C6 Given a Duplicate observation with an Open action, When the action is set to Done, Then the observation stays Duplicate and is not written
  - OBS-005/C7 Given a Closed observation with an Open action (saved before the rule), When the action is set to Done, Then the observation is not written again
  - OBS-005/C8 Given a New observation with an Open action, When the action is set to Done, Then the observation stays New
  - OBS-005/C9 Given a Triaged observation with one Open action, When it is updated to Closed, Then it is refused with "The observation cannot be closed: it still has 1 open corrective action(s). Complete them first.", traced ZAVA-REJECT, and stays Triaged; with two Open actions the message says 2; an Open action the caller cannot read counts too
  - OBS-005/C10 Given a Triaged observation whose actions are all Done (or that has none), When it is updated to Closed, Then it is saved; the guard runs on zava_observation Update, PreOperation, Sync
  - OBS-005/C11 Given a Closed observation, When a corrective action is created on it (Open or Done), Then it is refused with "A corrective action cannot be added to a Closed observation.", traced ZAVA-REJECT, and nothing is saved; on a Triaged observation it is saved
  - OBS-005/C12 Given a Done action of a Closed observation, When it is set back to Open, Then it is refused with "This corrective action cannot be reopened: its observation is Closed.", traced ZAVA-REJECT, and stays Done; When only its note is edited, Then it is saved
  - OBS-005/C13 Given an Open action of a Triaged observation and a Closed observation, When the action is moved onto the Closed one, Then it is refused with "An Open corrective action cannot be moved to a Closed observation.", traced ZAVA-REJECT, and keeps its observation; a Done action can be moved onto it; an Open action can be moved onto another Triaged observation; an update that reopens a Done action and moves it onto a Closed observation is refused with the move message
  - OBS-005/C14 Given zava_CompleteCorrectiveAction, When it completes the last Open action of a Triaged observation, Then the observation is Closed and the response says ObservationClosed true (CA-005/C16)

Exceptions / assumptions:
  - Sync, inside the transaction: the observation closes with the action or not at all
  - The closing update, the read of the observation's status and the count of Open actions run as SYSTEM (design
    decision): the user completing an action may have no access to the observation. Only the
    status Closed is written; only a count reaches a message
  - The closing update sends zava_status only: OBS-004 does not check Closed, the Closed guard finds no Open action,
    OBS-003 does not run
  - "Becomes Done" is an update whose resulting status is Done while the stored one was not; an action created Done,
    deleted, or moved away does not close its observation (not asked)
  - The Closed guard checks a transition to Closed only, on Update (an observation created Closed has no action yet)
  - The action guards read the observation's status as SYSTEM; a Done action may be moved onto a Closed observation;
    when an update both reopens and moves an action onto a Closed observation, the move message is given
  - No other restriction on New to Closed (OBS-006)
See also CA-005 (zava_CompleteCorrectiveAction returns ObservationClosed), CA-006 (Done needs a note).
Affects: zava_correctiveaction

Implementation: CorrectiveActionRulesPlugin.OnUpdateCloseObservationWhenLastActionDone · Update · PostOperation · Sync (filter zava_status; pre-image zava_status; post-image zava_status, zava_observation); AnonymousObservationPlugin.OnUpdateCheckNoOpenActionsBeforeClosed · Update · PreOperation · Sync · rank 3 (filter and pre-image zava_status); CorrectiveActionRulesPlugin.OnCreateRefuseOnClosedObservation · Create · PreOperation · Sync · rank 3 (filter zava_observation); CorrectiveActionRulesPlugin.OnUpdateRefuseOpenOnClosedObservation · Update · PreOperation · Sync · rank 3 (filter and pre-image zava_status, zava_observation); ObservationClosure (SYSTEM reads, count and close)
Tests: ObservationClosureTests, CompleteCorrectiveActionPluginTests

### OBS-006 - A good practice is not triaged, it is closed
Since: zava-observation-closure (2026-12-24)

Given an observation of type Good practice
When zava_ConfirmTriage is called on it, whatever the branch (triage or DuplicateOfId) and whatever its status
Then the call is refused with "A good practice is not triaged: close it once acknowledged.", traced "ZAVA-REJECT",
     before any write
When it is updated from New to Closed directly (no triage, no corrective action)
Then it is saved: OBS-004 checks only a Triaged observation, and OBS-005 allows a Closed observation without Open action

Cases (each test carries its id as [Trait("Case", "<id>")]):
  - OBS-006/C1 Given a New Good practice with every triage field, When zava_ConfirmTriage is called for triage, Then it is refused with "A good practice is not triaged: close it once acknowledged.", traced ZAVA-REJECT, it stays New and no action exists
  - OBS-006/C2 Given a New Good practice and another observation, When zava_ConfirmTriage is called with DuplicateOfId of the other, Then it is refused with the same message and stays New without zava_duplicateof
  - OBS-006/C3 Given a New Good practice without severity, likelihood, area or equipment, with AnonymousObservationPlugin and CorrectiveActionRulesPlugin registered, When it is updated to Closed, Then it is saved Closed

Exceptions / assumptions:
  - The type is checked right after the observation is found, before its status, so it is the message whatever the status
See also OBS-001 (zava_ConfirmTriage), OBS-004, OBS-005.

Implementation: ConfirmTriagePlugin (zava_ConfirmTriage, main operation)
Tests: ConfirmTriagePluginTests (OBS-006/C1, C2), ObservationClosureTests (OBS-006/C3)
