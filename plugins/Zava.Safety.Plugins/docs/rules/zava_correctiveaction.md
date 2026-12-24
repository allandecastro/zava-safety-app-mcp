# Rules - zava_correctiveaction

### CA-001 - A corrective action's risk level always follows its observation
Since: zava-triage-risk-rules (2026-12-22)

Given a corrective action whose observation has a severity and a likelihood
When the action is created, or updated with its risk level, due date or observation sent
Then its risk level is the matrix risk level of the observation's severity and likelihood, whatever was sent
Otherwise (the observation has no severity or no likelihood) nothing is recomputed or checked, and it is traced;
          a pair with no matrix row refuses the save (traced "ZAVA-REJECT")

Cases (each test carries its id as [Trait("Case", "<id>")]):
  - CA-001/C1 Given an observation S4 L3 (High), When an action is created with risk level Low, Then it is saved High
  - CA-001/C2 Given an observation S4 L3 (High), When an action is created without a risk level, Then it is saved High (the action has a due date, CA-007; amended 2026-12-24)
  - CA-001/C3 Given an action of an S4 L3 observation, When it is updated with risk level Low, Then it stays High
  - CA-001/C4 Given an action, When it is moved to an observation S1 L1 (Low), Then its risk level becomes Low
  - CA-001/C5 Given an observation without severity, When an action is created with risk level Medium and a due date far in the future, Then it is saved as sent
  - CA-001/C6 Given an action, When it is updated with only its name, Then the rule does not run
  - CA-001/C7 Given an observation whose pair has no matrix row, When an action is created, Then it is refused, "ZAVA-REJECT" is traced and nothing is saved

### CA-002 - A corrective action's due date cannot be later than the matrix allows
Since: zava-triage-risk-rules (2026-12-22)

Given a corrective action whose observation has a severity and a likelihood, and the matrix due days of that pair
When the action is created, or updated with its risk level, due date or observation sent
Then its due date (the one sent, else the stored one) must not be later than start + due days, where start is today
     (UTC date) on Create and the action's created-on date (UTC) on Update
Otherwise the save is refused with a user-readable message, after a trace line starting "ZAVA-REJECT"
An earlier due date is always accepted (a missing due date is CA-007's, 2026-12-24)

Cases (each test carries its id as [Trait("Case", "<id>")]):
  - CA-002/C1 Given S4 L3 (14 days), When an action is created due today + 14, Then it is saved
  - CA-002/C2 Given S4 L3 (14 days), When an action is created due today + 15, Then it is refused, "ZAVA-REJECT" is traced and nothing is saved
  - CA-002/C3 Given S4 L3 (14 days), When an action is created due today or in the past, Then it is saved
  - CA-002/C4 Given an action created 10 days ago on S4 L3 (14 days), When its due date is set to created-on + 15, Then it is refused
  - CA-002/C5 Given an action created 10 days ago on S4 L3 (14 days), When its due date is set to created-on + 14, Then it is saved
  - CA-002/C6 Superseded by CA-007/C2 (2026-12-24): clearing the due date is refused
  - CA-002/C7 Given an action due created-on + 14 on S4 L3 (14 days), When it is moved to an observation S5 L5 (3 days) without sending a due date, Then it is refused (the stored due date is checked against the new window)
  - CA-002/C8 Superseded by CA-007/C1 (2026-12-24): a create without due date is refused

Exceptions / assumptions:
  - Runs as the calling user, PreOperation Sync: a refusal rolls back the whole operation
  - zava_duedate is DateOnly; dates are compared as UTC dates
See also OBS-001 (zava_observation) - zava_ConfirmTriage creates actions that must pass CA-001 and CA-002.

Implementation: CorrectiveActionRulesPlugin.OnCreateEnforceRiskRules · Create · PreOperation · Sync; CorrectiveActionRulesPlugin.OnUpdateEnforceRiskRules · Update · PreOperation · Sync (pre-image zava_observation, zava_duedate, createdon)
Tests: CorrectiveActionRulesPluginTests

### CA-003 - A user sees the summary of their own open corrective actions (zava_GetMyCorrectiveActions)
Since: zava-my-corrective-actions (2026-12-23)

Given the caller's corrective actions (the caller is the user the call runs as): for a member of one or more site
      owner teams (the owner team named "<site name> team", a site supervisor), the actions whose observation's site is
      one of those sites; for any other caller, the actions they own
When zava_GetMyCorrectiveActions is called (no input)
Then OpenCount is the number of those actions with status Open
  And OverdueCount is the number of those Open actions whose due date is before today (UTC date)
  And NextDueDate is the earliest due date, today or later (UTC date), among those Open actions, as "yyyy-MM-dd", or ""
      when none is due today or later (all dated ones overdue, or none has a due date); overdue actions are counted in
      OverdueCount only (changed 2026-12-24, zava-next-due-not-overdue)
  And Message is ""
Otherwise (no Open action) the outputs are 0, 0 and ""
When the caller holds no Read privilege on corrective actions (e.g. Zava Field Worker), the call does not fail: the
     outputs are 0, 0, "" and Message "You do not have access to corrective actions."
Actions out of the caller's scope, actions the caller's security role does not let them read, and actions that are not
Open are never counted

Cases (each test carries its id as [Trait("Case", "<id>")]):
  - CA-003/C1 Given the caller owns 3 Open actions (due yesterday, due today + 5, no due date) and 1 Done action, and another user and a team each own an Open action due 10 days ago, When called, Then OpenCount 3, OverdueCount 1, NextDueDate = today + 5 (changed 2026-12-24: was yesterday)
  - CA-003/C2 Given the caller owns an Open action due today, When called, Then OverdueCount 0 and NextDueDate = today
  - CA-003/C3 Given the caller owns no Open action (none at all, or only Done ones), When called, Then 0, 0, ""
  - CA-003/C4 Given the caller owns 2 Open actions without due date, When called, Then OpenCount 2, OverdueCount 0, NextDueDate ""
  - CA-003/C5 Given the Custom API definition, Then it is a global, non-private action named zava_GetMyCorrectiveActions, no custom processing step allowed, with no request parameter and the response properties OpenCount int, OverdueCount int, NextDueDate string, Message string
  - CA-003/C6 Given a Zava Field Worker (Basic User + Zava Field Worker, no privilege on corrective actions), When called, Then 0, 0, "" and Message "You do not have access to corrective actions.", without error and without reading corrective actions (added 2026-12-23, zava-corrective-action-scope)
  - CA-003/C7 Given a site supervisor of Lyon (member of "Zava Lyon team", which holds Zava Site Supervisor) and Open actions of Lyon and of Rotterdam observations owned by their HSE leads in the site business units, When called, Then only the Lyon actions are counted (OpenCount 2, OverdueCount 1, NextDueDate = today + 3), and Message is "" (added 2026-12-23, NextDueDate changed 2026-12-24)
  - CA-003/C8 Given a site supervisor of Rotterdam, When called with the same data, Then the Lyon actions are not counted (added 2026-12-23)
  - CA-003/C9 Given the Lyon HSE lead (Zava HSE Coordinator, member of no site owner team), When called, Then the actions they own are counted, not the Rotterdam ones (NextDueDate = today + 3, not the overdue one) (added 2026-12-23, NextDueDate changed 2026-12-24)
  - CA-003/C10 Given a site supervisor of Lyon and a Lyon action owned in another business unit than the Lyon team's (as the Lyon HSE lead of the test data is, in the root business unit), When called, Then it is not counted (the Zava Site Supervisor role reads corrective actions at business unit level; not worked around), and it is counted once shared with "Zava Lyon team" (OBS-001) (added 2026-12-23)
  - CA-003/C11 Given the caller owns Open actions due 4 days ago, due today + 7 and due today + 2, When called, Then OpenCount 3, OverdueCount 1, NextDueDate = today + 2 (the earliest not overdue) (added 2026-12-24)
  - CA-003/C12 Given the caller owns Open actions due 4 days ago, due today and due today + 2, When called, Then OverdueCount 1 and NextDueDate = today (an action due today is not overdue) (added 2026-12-24)
  - CA-003/C13 Given the caller owns Open actions due 2 days ago, due 5 days ago and without due date, When called, Then OpenCount 3, OverdueCount 2, NextDueDate "" (added 2026-12-24)

### CA-004 - A user lists their own open corrective actions (zava_GetMyCorrectiveActionDetails)
Since: zava-my-corrective-actions (2026-12-23)

Given the caller's corrective actions, as in CA-003 (a site supervisor: the actions of their sites; any other caller:
      the actions they own)
When zava_GetMyCorrectiveActionDetails is called (no input)
Then ActionsJson is a JSON array of at most 50 of their Open actions: overdue ones first, then by due date ascending,
     those without due date last (ties by title, then id)
  And each item is {id, title, description, observationId, observationTitle, siteName, dueDate, overdue, riskLevel}:
      dueDate "yyyy-MM-dd" or "", overdue true when the due date is before today (UTC date), riskLevel the English
      label ("Low", "Medium", "High", "Critical") or "", every other missing text ""
  And AppRecordBaseUrl is the current value of the environment variable zava_AppRecordBaseUrl: its value when one is
      set, else its default value, else ""
  And OpenCount, OverdueCount and NextDueDate are those of CA-003, computed the same way over all the caller's Open
      actions (not only the 50 listed), so a client that reloads this API after a completion shows what Dataverse holds
  And Message is "", or, for a caller with no Read privilege on corrective actions, ActionsJson "[]", the counts 0, 0,
      "" and Message "You do not have access to corrective actions." (no error; AppRecordBaseUrl is still returned)
Otherwise (no Open action) ActionsJson is "[]" and the counts are 0, 0 and ""

Cases (each test carries its id as [Trait("Case", "<id>")]):
  - CA-004/C1 Given the caller owns Open actions due 3 days ago, due today + 2, without due date and due 10 days ago, plus a Done action and another user's Open action, When called, Then ActionsJson lists the 4 Open actions in the order due 10 days ago, due 3 days ago, due today + 2, no due date, and overdue is true for the first two only; actions with the same due date (or both without) come by title (ordinal), then id
  - CA-004/C2 Given an Open action of an observation at a site, with description and risk level High, When called, Then its item carries its id, title, description, observation id and title, site name, dueDate "yyyy-MM-dd", overdue and "High"; an action without description, due date or risk level gets "" for each
  - CA-004/C3 Given the caller owns 55 Open actions, When called, Then ActionsJson holds the first 50 in that order
  - CA-004/C4 Given the caller owns no Open action, When called, Then ActionsJson is "[]"
  - CA-004/C5 Given a title and description with quotes, backslashes, line breaks, a tab and non-ASCII letters, When called, Then ActionsJson is valid JSON whose parsed values equal the stored texts
  - CA-004/C6 Given zava_AppRecordBaseUrl with a value and a default, When called, Then AppRecordBaseUrl is the value; with only a default, the default; with neither, or no such variable, ""
  - CA-004/C7 Given the Custom API definition, Then it is a global, non-private action named zava_GetMyCorrectiveActionDetails, no custom processing step allowed, with no request parameter and the response properties ActionsJson string, AppRecordBaseUrl string, OpenCount int, OverdueCount int, NextDueDate string, Message string
  - CA-004/C8 Given the caller owns 55 Open actions (the earliest due 3 days ago, 2 overdue in all), Done actions, and another user's and a team's Open overdue actions, When called, Then OpenCount 55, OverdueCount 2 and NextDueDate = today (the earliest not overdue, one action is due today), the same values zava_GetMyCorrectiveActions returns for that data; without Open action, 0, 0 and "" (added 2026-12-23; NextDueDate changed 2026-12-24: was 3 days ago)
  - CA-004/C9 Given a Zava Field Worker and zava_AppRecordBaseUrl with a value, When called, Then ActionsJson "[]", 0, 0, "", Message "You do not have access to corrective actions." and AppRecordBaseUrl the value, without error (added 2026-12-23, zava-corrective-action-scope)
  - CA-004/C10 Given a site supervisor of Lyon and Open actions of Lyon and Rotterdam observations, When called, Then ActionsJson lists only the Lyon actions, with their site name, the counts are theirs (NextDueDate = today + 3) and Message is "" (added 2026-12-23, NextDueDate changed 2026-12-24)
  - CA-004/C11 Given the caller owns Open actions due 2 days ago, due today + 6 and due today + 4, When called, Then NextDueDate = today + 4 and OverdueCount 1, equal to what zava_GetMyCorrectiveActions returns; with only overdue Open actions, NextDueDate "" in both, OverdueCount unchanged (added 2026-12-24)

### CA-005 - A user completes an open corrective action (zava_CompleteCorrectiveAction)
Since: zava-my-corrective-actions (2026-12-23)

Given an Open corrective action the calling user can read, and the caller is its owner or a site supervisor of its site
      (a member of the owner team "<site name> team" of its observation's site)
When zava_CompleteCorrectiveAction is called with its CorrectiveActionId and a CompletionNote
Then the action gets, in one update as the caller, status Done, the completion note (trimmed) and completed on = now (UTC)
  And the response gives Status "Done" and CompletedOn (that date and time)
  And the response gives ObservationClosed: true only when this completion made OBS-005 close the action's observation
      (it was Triaged and this was its last Open action), else false (added 2026-12-24, zava-observation-closure)
Otherwise the call is refused with a clear message, traced "ZAVA-REJECT <reason>", before any write:
  - CorrectiveActionId is not a GUID
  - the completion note is empty or whitespace ("A completion note is required.")
  - the completion note is longer than 2000 characters once trimmed
  - the caller holds no Read privilege on corrective actions ("You do not have access to corrective actions.")
  - no corrective action with that id, or the caller cannot read it
  - the caller is neither its owner nor a site supervisor of its site ("Only the owner of this corrective action or a
    site supervisor of its site can complete it."), checked before its status
  - the action is not Open (the message gives its current status: "Only an Open corrective action can be completed.")
CA-001 and CA-002 do not run on this update (it sends none of their columns), so they neither refuse nor alter it

Cases (each test carries its id as [Trait("Case", "<id>")]):
  - CA-005/C1 Given an Open action of the caller, When it is completed with "  Replaced the seal.  ", Then it is Done with note "Replaced the seal." and completed on now (UTC), and the response is "Done" and that date and time
  - CA-005/C2 Given a CorrectiveActionId that is not a GUID, When it is completed, Then it is refused and nothing is written
  - CA-005/C3 Given a CorrectiveActionId with no corrective action, When it is completed, Then it is refused
  - CA-005/C4 Given an action owned by another user and a caller who reads only their own actions, When it is completed, Then it is refused as not found and the action is unchanged
  - CA-005/C5 Given an action that is Done (or has no status), When it is completed, Then it is refused with "is Done" (or "has no status") and "Only an Open corrective action can be completed.", and it is unchanged; a repeated call is refused the same way
  - CA-005/C6 Given an empty or whitespace completion note, When it is completed, Then it is refused with "A completion note is required." and the action stays Open
  - CA-005/C7 Given a completion note of 2001 characters once trimmed, When it is completed, Then it is refused and the action stays Open; 2000 characters (with spaces around) are accepted
  - CA-005/C8 Given an Open action whose stored risk level differs from its observation's matrix level and whose due date is beyond the matrix window, with CorrectiveActionRulesPlugin registered, When it is completed, Then it is Done, its risk level and due date are unchanged and CA-001 and CA-002 did not change or refuse it; the plug-in's PreOperation runs are CA-006, which keeps the API's completion date, and OBS-005's reopen guard (Done: not checked); OBS-005's closing step runs PostOperation (amended 2026-12-24, twice)
  - CA-005/C9 Given the Custom API definition, Then it is a global, non-private action named zava_CompleteCorrectiveAction, no custom processing step allowed, with the request parameters CorrectiveActionId string and CompletionNote string (both required) and the response properties Status string, CompletedOn DateTime, ObservationClosed bool (ObservationClosed added 2026-12-24)
  - CA-005/C10 Given a Zava Field Worker, When they complete an action, Then it is refused with "You do not have access to corrective actions." before any read of corrective actions or write (added 2026-12-23, zava-corrective-action-scope)
  - CA-005/C11 Given a site supervisor of Lyon who does not own a Lyon action, When they complete it, Then it is Done (added 2026-12-23)
  - CA-005/C12 Given a site supervisor of Rotterdam, When they complete a Lyon action, Then it is refused (out of their read scope: not found) and unchanged (added 2026-12-23)
  - CA-005/C13 Given a Zava HSE Coordinator of the Lyon business unit who can read and write a Lyon action but neither owns it nor is a member of "Zava Lyon team", When they complete it (Open, or Done with a note, CA-006), Then it is refused with "Only the owner of this corrective action or a site supervisor of its site can complete it." and unchanged (added 2026-12-23)
  - CA-005/C14 Given the Lyon HSE lead who owns the action (with the real roles), When they complete it, Then it is Done (added 2026-12-23)
  - CA-005/C15 Given a site supervisor of Lyon and a Lyon action owned by an HSE lead of the root business unit, When they complete it, Then it is Done when the action is shared with "Zava Lyon team" (Read, Write: what zava_ConfirmTriage now does), and refused as not found otherwise (added 2026-12-23)
  - CA-005/C16 Given the only Open action of a Triaged observation, When it is completed, Then the observation is Closed (OBS-005) and the response says ObservationClosed true (added 2026-12-24, zava-observation-closure)
  - CA-005/C17 Given a Triaged observation with another Open action, When one action is completed, Then the observation stays Triaged and ObservationClosed is false; for an action of a Duplicate observation, or of an observation already Closed, ObservationClosed is false and the observation is unchanged (added 2026-12-24)
  - CA-005/C18 Given an HSE lead of the root business unit who owns the only Open action of a Lyon observation and can neither read nor write that observation, When they complete it, Then it is Done, the observation is Closed and ObservationClosed is true (system context, OBS-005) (added 2026-12-24)

Exceptions / assumptions (CA-003, CA-004, CA-005):
  - Called by Copilot (MCP tools), flows and the Web API as global Actions; every read and the write run as the
    calling user (ctx.Service), never as SYSTEM, so a user sees and completes only what their security role lets them;
    except, for CA-005, the observation status reads behind ObservationClosed and OBS-005's closing step, which run as
    SYSTEM (see below; amended 2026-12-24, zava-observation-closure)
  - The caller is the user the call runs as (ctx.UserId), the identity ctx.Service uses; in a Copilot call it is the
    initiating user. "Owns" is ownerid = that user. A site supervisor is a member of an owner team named
    "<site name> team" (SiteOwnerTeamService's convention, SITE-002); the team names are read as the caller
  - "No Read privilege" is decided before any read of corrective actions, with RetrieveUserPrivilegeByPrivilegeName
    (prvReadzava_correctiveaction, team roles included), as the caller: a failed read inside the plug-in would end the
    transaction, so the platform's privilege fault is never caught and swallowed
  - Corrective actions stay owned by the site HSE lead; zava_ConfirmTriage shares each new one with its site owner team
    (OBS-001), so a site supervisor reaches it whatever business unit the HSE lead is in
  - Dates are compared as UTC dates
  - CA-005's ObservationClosed: the observation's status is read as SYSTEM before and after the completion update (the
    caller may not read the observation); only that boolean comes out (added 2026-12-24)
See also OBS-001 (zava_observation) - zava_ConfirmTriage creates the Open actions these APIs list and complete.
See also OBS-005 (zava_observation) - completing the last Open action of a Triaged observation closes it; no action is
created on, reopened on or moved (Open) onto a Closed observation.

Implementation: GetMyCorrectiveActionsPlugin (zava_GetMyCorrectiveActions), GetMyCorrectiveActionDetailsPlugin
(zava_GetMyCorrectiveActionDetails), CompleteCorrectiveActionPlugin (zava_CompleteCorrectiveAction), main operation;
MyCorrectiveActionsService (the caller's scope, Open actions and counts, shared by CA-003, CA-004 and CA-005),
CorrectiveActionAccessService (the Read privilege check)
Tests: GetMyCorrectiveActionsPluginTests, GetMyCorrectiveActionDetailsPluginTests, CompleteCorrectiveActionPluginTests

### CA-006 - A corrective action can be Done only with a completion note
Since: zava-required-fields-guards (2026-12-24)

Given a corrective action created or updated by anyone (app, Copilot, Web API, import, flow,
      zava_CompleteCorrectiveAction)
When the action the save leaves (the values sent, else the stored ones) has the status Done
Then it must have a completion note (not empty, not blank)
  And when it has no Completed on, Completed on is set to the current UTC date and time in the same operation; a
      Completed on sent or stored is kept
Otherwise the save is refused with "A corrective action can be set to Done only with a completion note. Write what
          was done in the completion note.", traced "ZAVA-REJECT", and nothing changes
An Open action is not checked and gets no date

Cases (each test carries its id as [Trait("Case", "<id>")]):
  - CA-006/C1 Given an Open action without note, When it is updated to Done with no note, an empty or a blank one, Then it is refused and stays Open without date
  - CA-006/C2 Given an Open action, When it is updated to Done with a note (sent, or stored and only the status sent), Then it is Done and Completed on is now (UTC); the step runs on Update, PreOperation
  - CA-006/C3 Given an update to Done that sends Completed on, or a Done action with a stored Completed on whose note is edited, Then that date is kept
  - CA-006/C4 Given the matrix, When an action is created Done without note, Then it is refused and nothing is saved; created Done with a note, Then it is saved with Completed on set
  - CA-006/C5 Given a Done action, When its note is cleared or made blank, Then it is refused and the note is kept
  - CA-006/C6 Given a Done action, When it is set back to Open with its note and date cleared, Then it is saved (not checked)
  - CA-006/C7 Given zava_CompleteCorrectiveAction, When it completes an Open action, Then it passes and the stored Completed on is the one the API returns

Exceptions / assumptions:
  - PreOperation Sync: the date is set on the Target (same write, no recursion); a refusal rolls the whole operation back
  - The Create step filters on the status only: a create that does not send it gets the default, Open
  - Clearing Completed on of a Done action stamps it again with the current date and time
See also CA-005 (Mark done in Copilot), OBS-005 (a Done action may close its observation).

Implementation: CorrectiveActionRulesPlugin.OnCreateCheckDone · Create · PreOperation · Sync (filter zava_status); CorrectiveActionRulesPlugin.OnUpdateCheckDone · Update · PreOperation · Sync (filter and pre-image zava_status, zava_completionnote, zava_completedon)
Tests: CorrectiveActionDoneGuardTests, CompleteCorrectiveActionPluginTests

### CA-007 - A corrective action always has a due date
Since: zava-required-fields-guards (2026-12-24)

Given a corrective action
When it is created without a due date, or updated with its due date sent empty
Then the save is refused with "A corrective action needs a due date. Set the due date before saving.", traced
     "ZAVA-REJECT", and nothing changes
An update that does not send the due date is not checked

Cases (each test carries its id as [Trait("Case", "<id>")]):
  - CA-007/C1 Given S4 L3, When an action is created without a due date (with or without observation), Then it is refused and nothing is saved (supersedes CA-002/C8)
  - CA-007/C2 Given an action due created-on + 14, When its due date is cleared, Then it is refused and the date is kept (supersedes CA-002/C6)
  - CA-007/C3 Given an action saved before the rule without due date, When it is updated without sending the due date, Then it is saved

Exceptions / assumptions:
  - Checked first in the CA-001/CA-002 steps; their Create filter now includes the name (the primary column every
    create sends), so a Web API, import or flow create without due date and without observation reaches it. A create sending none of name, risk level, due date and observation is not checked (known limit)
  - zava_ConfirmTriage always sets the due date (today + matrix due days), so a triage passes
  - An action saved before the rule without due date stays as is until someone sets one; it can still be completed
    (zava_CompleteCorrectiveAction does not send the due date)
See also CA-002 (the latest due date).

Implementation: CorrectiveActionRulesPlugin.OnCreateEnforceRiskRules · Create · PreOperation · Sync; CorrectiveActionRulesPlugin.OnUpdateEnforceRiskRules · Update · PreOperation · Sync
Tests: CorrectiveActionRulesPluginTests
