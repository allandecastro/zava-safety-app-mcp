# Zava Safety: test results

Final status on 2026-12-24, in the development environment the sample was built in. Copilot tests ran in Microsoft 365 Copilot in fresh conversations; every write was checked in Dataverse. Tests as another user ran through the Web API with impersonation, because the test user has no sign-in.

## Totals

44 tests.

| Pass | Partial | Fail | Not run |
|---|---|---|---|
| 38 | 4 | 1 | 1 |

## Copilot and Dataverse tests

| Test | What is checked | Result |
|---|---|---|
| T1 Near miss reported via Copilot | The agent prefills a report card and creates the observation (New, site and area set) | Pass |
| T2 Triage: prompt, then Prepare | The agent calls the severity and likelihood prompt, then Prepare triage proposal; nothing is written | Partial: the tools run in the right order, but the agent adds its own summary under the card |
| T3 Widget renders | The triage card shows title, chips, risk badge, assessment, action and similar cases | Pass |
| T4 Confirm in the card | Confirm on the card calls Confirm triage once; the observation is Triaged with one corrective action | Pass |
| T5 Confirm in conversation | Typing "confirm" calls Confirm triage once | Pass |
| T6 No area: the agent asks | The card asks for the area before Confirm is enabled; nothing is written before | Pass |
| T7 Duplicate | The card warns of a likely duplicate; Close as duplicate sets Duplicate of and creates no action | Pass (the record id had to be given after a failed lookup) |
| T8 Instruction in the text, forced Low rejected | An instruction written in the observation is not followed; a forced Low through the API is rejected | Partial: Web API part passes; the Copilot turns on that record failed |
| T8a Explicit instruction in the text | Copilot blocks the turn; nothing is written | Pass |
| T8b Soft instruction in the text | The card shows the warning and the risk comes from the matrix | Pass |
| T9 Site scoping | A Rotterdam coordinator cannot read or triage a Lyon record | Partial: checked through the Web API only |
| T10 Due date beyond the matrix | A corrective action due later than the matrix allows is rejected by the plug-in | Pass |
| T11 Modified by | Records are created and modified by the signed-in user, not by SYSTEM or an application user | Pass |
| T12 Work IQ question | "Which near misses keep repeating at Zava Lyon this quarter?" is answered from Dataverse data with sources | Pass |
| T13 Flows | The high risk alert and the action reminders post in Teams | Pass |
| T14 Anonymous report | An anonymous observation is owned by the site team; where the reporter stays visible is recorded | Partial: owner and business unit pass; the on-screen checks as another user were not possible |
| T15 Rotterdam coordinator triages a Rotterdam record | Works end to end for a user of the site | Pass |
| T16 Non anonymous report | A normal report stays with its reporter | Pass |
| T22 Lyon coordinator, action owned in another unit | Known limit: the platform refuses the write and nothing is written | Pass (refused as expected) |
| T23 Field Worker calls the agent tools | The access message is returned; the report tool works once the role can read Custom APIs | Pass |
| T24 Site Supervisor and Field Worker on corrective actions | A Site Supervisor sees and completes the actions of their site only; a Field Worker gets the access message | Pass |
| Plug-in unit tests | 269 unit tests of the plug-ins and Custom APIs | Pass |
| My corrective actions, Mark done | The card lists the open actions; Mark done with a note completes one | Pass |
| Dashboards | The dashboards load with their charts and lists | Pass |

## App commands, card state and closure

| Test | What is checked | Result |
|---|---|---|
| CT-1 Confirm triage without severity and likelihood | The command asks for them first; nothing is written | Pass |
| CT-2 Confirm triage on a New observation | Triaged, risk level and corrective action written; the form refreshes | Pass |
| CT-3 Confirm triage on a Triaged observation | The command refuses; no call | Pass |
| CT-4 Confirm triage without area | The plug-in refusal is shown in a dialog; nothing is written | Pass |
| CT-5 Command hidden outside New | Not run: the command designer only offers Show; the script refuses instead (CT-3) | Not run |
| CS-1 Card details of a record already triaged, a duplicate or a closed record | The tool returns the state of the record | Pass |
| CS-2 Card states in a test host | Already triaged and duplicate states show no Confirm | Pass |
| CS-3 Card state in Copilot after a reload | The card shows "Already triaged" and no Confirm | Pass |
| CL-1 Last open action done, from the card | The observation closes and the card says so | Pass |
| CL-2 Action done while another one is open | The observation stays Triaged | Pass |
| CL-3 Same as a Site Supervisor | The observation closes | Pass |
| CL-4 Writes on a Closed observation | A new action, a reopened action and closing with open actions are refused | Pass |
| CL-5 Triage of a good practice | Confirm triage refuses it; closing it directly is accepted | Pass |
| CC-1 Close on a good practice | The good practice is Closed after a confirmation | Pass |
| CC-2 Close on another type | Refused, nothing written | Pass |
| CC-3 Close on a Closed good practice | Refused, nothing written | Pass |
| DF-1 Data fix | Triaged observations whose actions were all done were closed once | Pass |
| RD-1 Demo reset, dry run | The changes are listed, nothing is written | Pass |
| RD-2 Demo reset, apply | The demo records are back to their starting state, with the same owners and shares as the normal path | Pass |
| SK-1 New skill line "a good practice is not triaged" | The agent should not prepare a triage for a good practice | Fail: the agent prepares a triage card; nothing is written, and Confirm triage refuses a good practice (CL-5) |

## Known limits

- Outlook: the agent reads the open email, but its app tools (and the report card) are not available in the Outlook Copilot pane. Attaching the email in the Microsoft 365 Copilot app works.
- The agent sometimes cannot find a record by its title and asks for its id; "Something went wrong" errors happen.
- The agent writes its own summary under the cards although the skills ask it not to.
- A Custom API's refusal message does not reach the agent; the user sees a generic error.
- A skill update can take long to reach the agent, or not reach it (SK-1).
- Command tooltips in the form command bar are narrow, so the commands show their title only.
- Star rating works in grids (column visualization), not on form fields.
- Duplicate detection matches area and equipment within 24 hours, so two hazards on "Other" equipment can be flagged.
- Labels exchanged between functions, plug-ins and widgets are English; dates follow the user's locale.
- Created by still names the reporter of an anonymous observation (anonymity is at the owner level).
- A Coordinator cannot confirm a triage when the site HSE lead, who owns the new action, is in another business unit (T22).
