# Zava Safety: walkthrough

A 15 minute tour of the sample, in the order a site HSE coordinator would use it. Every step was run on 2026-12-24.

## Before you start

- The ZavaSafety solution imported, the scripts run and the agent published (see the README, Getting started).
- Sign in as a user with the Zava HSE Coordinator role in the business unit of the site (Zava Lyon in this tour).
- Have a test email in the mailbox, for example "Hazard at Zava Lyon loading dock" (a forklift reversing without its
  alarm, near miss at 07:40).

## 1. Report an observation from an email (Microsoft 365 Copilot)

1. Open Microsoft 365 Copilot and pick the Zava Safety agent.
2. Attach the email: "+" > Add content > Emails, search on its subject.
3. Ask "Report this email as a safety observation" and accept the read-only consent.
4. The report card comes prefilled from the email: title, what happened, site, area, type, equipment, date and time.
   Check it and select "Submit the report".

Result: "Observation reported", a new observation with status New.

![Report card prefilled from an email](images/EP1d-m365-email-report-card.png)

Where this works: Microsoft 365 Copilot with the email attached. In Outlook the agent reads the email but has no app
tool, and the in-app Copilot panel has the tools but does not find the email.

## 2. See it on the dashboard (app)

1. Open the Zava Safety app, Dashboards, then choose "HSE coordinator" in the dashboard selector.
2. The New observations stream lists the new report at the top; the charts filter by site, risk level, type and week;
   the tiles open overdue actions, high and critical observations, open actions and my open actions.

"Safety overview" is the default dashboard.

![HSE coordinator dashboard](images/dashboard-hse-coordinator-stream.png)

## 3. Triage (Microsoft 365 Copilot)

1. Ask the agent "Triage the observation "<title>"".
2. The agent rates severity and likelihood, then shows the triage card: risk level from the Zava matrix, due date,
   owner, proposed corrective action, similar cases, and a likely duplicate hint when there is one.
3. Select Confirm (or "Close as duplicate" when it is one).

Result: "Triage confirmed", the observation is Triaged and its corrective action is created with the due date of the
matrix. A triage needs an area: when the observation has none, the card asks for it and Confirm waits.

![Triage confirmed in Copilot](images/E2E-triage-confirmed.png)

From the app, "Triage with Copilot" on the observation form opens the Copilot pane on the record, and "Confirm triage"
triages in the app with the same rules.

## 4. Close a corrective action (Microsoft 365 Copilot)

1. Select "Show my corrective actions" in the triage card, or ask the agent for your corrective actions.
2. The card shows open, overdue and next due, then each action with its risk and source observation.
3. Select Mark done, write the completion note, Confirm done.

Result: the action is Done with its completion date and note, and leaves the open list. When it was the last open
action of its observation, the observation closes and the card says so.

![Last action done, observation closed](images/actions-card-observation-closed.png)

## 5. Rules worth showing

- Site scoping: a Rotterdam coordinator sees only Rotterdam observations and cannot triage a Lyon one (T9).
- Due dates: a due date later than the matrix allows for the risk level is refused (T10).
- Every write is made as the signed-in user (T11).
- Anonymous reports go to the site team (T14).
- A good practice is not triaged: "Close" on the form closes it once acknowledged (CL-5, CC-1).
- Flows: high risk alert and action reminders in Teams (T13).

Test ids refer to [test-results.md](test-results.md).

## Known limits to mention

See [test-results.md](test-results.md#known-limits). In short: the agent sometimes repeats the card's proposal in
text; app tools are not offered in Outlook; the duplicate hint also matches two observations whose equipment is
"Other"; a new table's card form must be saved and published once before an interactive dashboard stream can list
its records.
