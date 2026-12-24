<div align="center">

<img src="assets/zava-safety-logo.svg" alt="Zava Safety" width="96" />

# Zava Safety

**A model-driven app taken into Microsoft 365 Copilot.**

Report, triage and follow up workplace safety observations from Copilot with interactive cards, on the same Dataverse tables, roles and rules as the app.

[![License: MIT](https://img.shields.io/badge/License-MIT-blue?style=for-the-badge)](LICENSE)
&nbsp;![Power Apps](https://img.shields.io/badge/Power%20Apps-model--driven-742774?style=for-the-badge&logo=powerapps&logoColor=white)
&nbsp;![Dataverse](https://img.shields.io/badge/Microsoft-Dataverse-0B556A?style=for-the-badge&logo=microsoftazure&logoColor=white)
&nbsp;![Microsoft 365 Copilot](https://img.shields.io/badge/Microsoft%20365-Copilot-0078D4?style=for-the-badge&logo=microsoft&logoColor=white)
&nbsp;![MCP Apps](https://img.shields.io/badge/MCP%20Apps-widgets-5C2D91?style=for-the-badge)
&nbsp;![.NET](https://img.shields.io/badge/.NET-plug--ins-512BD4?style=for-the-badge&logo=dotnet&logoColor=white)

[Demo video](#demo) · [What it does](#what-it-does) · [Architecture](#architecture) · [Getting started](#getting-started) · [Test results](#test-results) · [Walkthrough](docs/walkthrough.md)

</div>

A Dataverse model-driven app for workplace safety (observations and corrective actions at Zava, a fictional manufacturer) taken into Microsoft 365 Copilot through the app's own MCP server. A safety coordinator reports, triages and follows up hazards from Copilot with interactive cards, and the same rules hold in Copilot, in the app and through the API. Guided tour: [docs/walkthrough.md](docs/walkthrough.md).

The moving parts: a declarative agent published from the app designer, business skills, the app MCP server with custom tools (an AI prompt, Power Fx functions and Custom APIs), three MCP Apps widgets that render the cards, and Dataverse plug-ins that enforce the rules on every write. Around them: forms, views, dashboards, form commands and two Power Automate flows.

---

## Demo

https://github.com/user-attachments/assets/0b8665df-182d-435b-8d64-fcdca256f3f0

---

## What it does

A safety coordinator at Zava Lyon gets an email about a forklift that reversed close to an operator at the loading dock. They attach it in Microsoft 365 Copilot and ask the Zava Safety agent to report it. A report card comes back, prefilled from the email. They check it and submit; the observation is created in Dataverse.

Then they ask for triage. The agent proposes a severity and a likelihood, a function looks up the risk matrix, and the triage card shows the risk level, the due date, the owner, a proposed corrective action and similar cases on the site. If the area is missing, the card asks for it before Confirm is enabled. If a likely duplicate exists, the card offers to close the observation as a duplicate instead. Confirm writes the triage and creates the corrective action in one call.

Later they ask for their corrective actions. A card lists them; they mark one done with a completion note. When the last action of an observation is done, the observation closes.

In the app, the same work is one click away: "Triage with Copilot" opens the Copilot pane on the record, "Confirm triage" triages in the app with the same rules, and "Close" closes a good practice once acknowledged. High risk observations post an alert in Teams.

---

## Screens

| Report from an attached email | Triage confirmed in Copilot |
|---|---|
| ![Report card prefilled from an email](docs/images/EP1d-m365-email-report-card.png) | ![Triage confirmed in Microsoft 365 Copilot](docs/images/E2E-triage-confirmed.png) |

| Triage card, risk levels | Triage from the app's side pane |
|---|---|
| ![Triage card with the risk levels](docs/images/T03-widget-risk-levels-light-fluent.png) | ![Triage in the Copilot pane of the app](docs/images/EP2-r9-confirmed-sidepane.png) |

| Last action done, observation closed | Card for an already triaged record |
|---|---|
| ![Corrective actions card after the last action](docs/images/actions-card-observation-closed.png) | ![Card for an observation already triaged](docs/images/triage-card-already-triaged.png) |

| HSE coordinator dashboard | Observations view |
|---|---|
| ![HSE coordinator dashboard](docs/images/dashboard-hse-coordinator-stream.png) | ![Observations view](docs/images/views-observations-1440.png) |

| High risk alert in Teams | Star ratings in the risk matrix grid |
|---|---|
| ![Teams alert for a high risk observation](docs/images/flow-high-risk-alert.png) | ![Risk matrix grid with star ratings](docs/images/risk-matrix-grid-stars.png) |

---

## Why it exists

The question was how far a model-driven app goes in Microsoft 365 Copilot with platform features only: the app MCP server, custom tools, skills, widgets and the declarative agent from the app designer, and standard controls in the app. Here, report, triage and follow-up all run from Copilot with cards, on the same tables, roles and records as the app.

The rules are held server side. Plug-ins compute the risk level from the matrix, check the due date, require an area before triage, refuse writes on a closed observation and refuse to triage a good practice. The only tool that writes a triage is a Custom API, and the app's Confirm triage command calls the same one. When the agent did not follow a skill line in testing (SK-1), nothing was written, and the plug-in that refuses to triage a good practice is covered by its own tests.

What did not work, or only in part, is listed under [Known limits](#known-limits) and in [docs/test-results.md](docs/test-results.md).

---

## Architecture

```mermaid
flowchart LR
    User([Safety coordinator]) -->|chat or attached email| Agent

    subgraph m365 ["Microsoft 365 Copilot"]
        Agent["Zava Safety agent<br/>declarative agent + business skills"]
        Widgets["Widgets (MCP Apps)<br/>report, triage, corrective actions cards"]
    end

    subgraph app ["Model-driven app"]
        MCP["App MCP server"]
        Tools["Custom tools<br/>AI prompt, Power Fx functions, Custom APIs"]
        Commands["Form commands<br/>Triage with Copilot, Confirm triage, Close"]
        MCP --> Tools
    end

    subgraph dv ["Dataverse"]
        Plugins["Plug-ins<br/>rules on every write"]
        Data[("Observations, corrective actions,<br/>sites, areas, risk matrix")]
        Flows["Power Automate flows<br/>Teams alert, reminders"]
        Plugins --> Data
        Data --> Flows
    end

    Agent -->|tool calls| MCP
    MCP -->|tool result| Widgets
    Widgets -->|Submit, Confirm, Mark done| MCP
    Tools --> Plugins
    Commands --> Plugins
    Commands -->|opens the Copilot pane| Agent
```

1. The coordinator asks in Copilot chat, attaches an email, or uses "Triage with Copilot" on a record in the app.
2. The agent picks a business skill (report, triage, follow up) and calls tools on the app MCP server.
3. Prepare tools read Dataverse: the AI prompt proposes severity and likelihood, Power Fx functions compute the risk level, due date, owner and similar cases. Nothing is written at this step.
4. A widget renders the tool result as a card in the conversation.
5. A button on the card (Submit, Confirm, Close as duplicate, Mark done) calls a write tool: a Power Fx function or a Custom API.
6. Plug-ins check the rules and write, or refuse. The app's commands go through the same Custom API and plug-ins.
7. Flows react to the new data: a Teams alert for high risk observations, daily action reminders.

---

## Repo layout

```
solution/ZavaSafety/src/   the unpacked Dataverse solution (unmanaged), the source of truth: tables, app, forms,
                           views, dashboards, roles, commands, web resources, Power Fx functions, the AI prompt,
                           Custom APIs, plug-in steps, the app MCP server with its tools and widgets, the three
                           business skills, flows and environment variables
plugins/Zava.Safety.Plugins/
                           plug-ins and Custom APIs in C# (Vela), unit tests, and the rules per table in docs/rules/
widgets/widget-src/        sources of the three widgets (MCP Apps, built into self-contained HTML)
widgets/mock-host/         a local host page and fixtures to check a built widget in a browser
scripts/                   Python on the Dataverse Web API (standard library only): security setup, sample data,
                           demo reset, and the small client they share (dvapi.py)
data/                      sample data: sites, areas, risk scales and matrix, observations, demo records
docs/                      walkthrough, test results, README images
assets/                    logo files and the Fluent UI System Icons licence
```

---

## Getting started

**Prerequisites**

- A Dataverse environment (Managed Environment) in a region with Microsoft 365 Copilot, and System Administrator in it
- A Microsoft 365 Copilot licence
- Power Platform CLI (`pac`), Azure CLI, Python 3, .NET SDK; Node.js only to rebuild the widgets

**1. Build the plug-in package**

The plug-in package is not in the repository. The build also copies it where the unpacked solution expects it.

```bash
cd plugins/Zava.Safety.Plugins
dotnet test -c Release        # optional, 269 unit tests
dotnet build -c Release       # builds the package and copies it into solution/
cd ../..
```

**2. Pack and import the solution**

```bash
pac solution pack --zipfile out/ZavaSafety.zip --folder solution/ZavaSafety/src --packagetype Unmanaged
pac solution import --path out/ZavaSafety.zip
```

Environment-specific values were replaced by placeholders. After the import, set them in the solution:

- environment variable `zava_AppRecordBaseUrl` (App record base URL): set its current value to your app URL, `https://<your environment>/main.aspx?appid=<your app id>`. The Copilot widgets and both flows build every record link from it (they add `&pagetype=entityrecord&etn=<table>&id=<id>`), so the links in the Teams alerts and reminders stay wrong until it is set.
- environment variable `zava_M365CopilotDefaultAgent_safety`: the agent id, at step 6
- the connection references `zava_dataverse` and `zava_teams`, then turn the two flows on

The MCP server URL in the solution holds `00000000-0000-0000-0000-000000000000` in place of the environment id; check the server in the app designer after the import.

**3. Run the scripts, in this order**

Every script reads the environment from `ZAVA_ENV_URL` (no default) and signs in with the Azure CLI.

```bash
export ZAVA_ENV_URL=https://yourorg.crm.dynamics.com
az login
python3 scripts/setup_security.py       # business units Zava Lyon and Zava Rotterdam, owner teams with their role
python3 scripts/load_sample_data.py     # sites, areas, risk scales and matrix, 40 observations and their actions
python3 scripts/reset_demo.py --apply   # demo records R1 to R8 used in the walkthrough (dry run without --apply)
```

Manual steps, not done by a script:

- Give the users their roles: Basic User, one of the Zava roles (Field Worker, Site Supervisor, HSE Coordinator, HSE Administrator), and the Skill Sharing Role for the skills. Put each user in the business unit of their site.
- The signed-in user becomes the HSE lead of Zava Lyon and the site manager of both sites. For Zava Rotterdam, set `ZAVA_ROTTERDAM_HSE_LEAD` (a user id or a user principal name) before `load_sample_data.py`; without it, the signed-in user is used.

**4. Open the app**

Open "Zava Safety" from the maker portal or `https://yourorg.crm.dynamics.com/main.aspx?appid=a247f30f-0fec-448b-9fc6-71af651c9e20`.

**5. Check the skills**

Open the app in the app designer on [make.preview.powerapps.com](https://make.preview.powerapps.com) and open the Skills pane. Check that the three skills are attached: Report a safety observation, Triage a safety observation and Follow up my corrective actions. If one is missing, add it and share it with its roles:

- Report a safety observation: Zava Field Worker, Zava Site Supervisor, Zava HSE Coordinator
- Triage a safety observation: Zava HSE Coordinator
- Follow up my corrective actions: Zava Field Worker, Zava Site Supervisor, Zava HSE Coordinator

**6. Publish the agent**

In the app designer: Integrations, Declarative Agent, Publish. Then put its id (`T_<guid>.declarativeAgentPowerApps`) in two places:

- the web resource `zava_/js/copilot.js`: `AGENT_ID` (used by "Triage with Copilot" on the form); publish the web resource
- the environment variable `zava_M365CopilotDefaultAgent_safety`

**Rebuilding after a change**

- Plug-ins: change the code in `plugins/Zava.Safety.Plugins`, run `dotnet test -c Release` and `dotnet build -c Release`, then pack and import the solution again (step 2). The rules for each table are in `plugins/Zava.Safety.Plugins/docs/rules/`.
- Widgets: in `widgets/widget-src`, run `npm ci` then `npm run build`. It writes `triage-widget.html`, `report-observation-widget.html` and `my-corrective-actions-widget.html` into `widgets/` (not committed). Check a widget in the mock host before using it:

  ```bash
  cd widgets && python3 -m http.server 8000
  # open http://localhost:8000/mock-host/mock-host.html?widget=../triage-widget.html&fixture=fixtures/triage.json
  ```

  Then, in the app designer, open the tool's widget (MCP resource) and replace its HTML with the built file.

**Notes on the import**

- The import was not tested on a second environment. Build and pack were checked from a clean copy of the repository.
- Several features used here were in preview when this was built (December 2026): the app MCP server, custom tools, skills, the declarative agent published from the app designer, and column visualizations for grids. They can change.

---

## Test results

44 tests, final status on 2026-12-24. Details and the full list: [docs/test-results.md](docs/test-results.md).

| Pass | Partial | Fail | Not run |
|---|---|---|---|
| 38 | 4 | 1 | 1 |

- Partial: T2 (the agent adds its own summary under the card), T8 (Copilot turns failed on a record holding an instruction; the server check passes), T9 and T14 (checked through the Web API only, no second signed-in user).
- Fail: SK-1. The agent does not follow the skill line "a good practice is not triaged" and prepares a triage card. Nothing is written: Confirm triage refuses a good practice.
- Not run: CT-5, a command hidden outside New (the command designer offers only Show; the script refuses instead).

The plug-in project has its own unit tests (269, run with `dotnet test`).

---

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
- The solution export writes each skill under its first unique name, while the role mappings and the app's skill links use the unique name of the active version. The import was not tested; check the skills after it (Getting started, step 5).

---

## Notes

The dataset is fictional. Zava is Microsoft's standard fictional company.

The icons in `assets/` (and their copies as web resources in the solution) use shapes from [Fluent UI System Icons](https://github.com/microsoft/fluentui-system-icons), MIT, Copyright (c) 2020 Microsoft Corporation ([assets/FLUENT-ICONS-LICENSE.txt](assets/FLUENT-ICONS-LICENSE.txt)).

---

## Further reading

- [Add Microsoft Copilot for app users in model-driven apps](https://learn.microsoft.com/power-apps/maker/model-driven-apps/add-microsoft-365-copilot)
- [Overview of the model-driven app designer](https://learn.microsoft.com/power-apps/maker/model-driven-apps/app-designer-overview)
- [Column visualizations for grids](https://learn.microsoft.com/power-apps/maker/data-platform/column-visualizations-grids)
- [Power Apps grid control](https://learn.microsoft.com/power-apps/maker/model-driven-apps/the-power-apps-grid-control)
- [Use modern themes in Power Apps](https://learn.microsoft.com/power-apps/maker/model-driven-apps/modern-theme-overrides)

---

## Author

Allan De Castro - [blog.allandecastro.com](https://blog.allandecastro.com)  
Microsoft MVP, Business Applications

## Licence

[MIT](LICENSE)

---

<div align="center">

Built as an example of a model-driven app in Microsoft 365 Copilot.<br/>
Made with ❤️ for the Power Platform community, by [Allan De Castro](https://github.com/allandecastro)

</div>
