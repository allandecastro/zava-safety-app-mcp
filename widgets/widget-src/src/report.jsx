// Zava Safety "Report observation" card: MCP App widget for the tool "Prepare observation report".
// Tool result channels, option 1: Prepare observation report returns only the draft matched to Dataverse
// (title, description, site, area, type, equipment, when) with MissingFields and Ready. The form options (sites with
// their areas, types, equipment, app link) come from the widget-only tool "Get report form options". Submit calls
// "Report observation" (writes, as the signed-in user). "Hide my name from the report" sets zava_anonymous: the
// observation goes to the site team, so the reporter no longer sees it. It hides the name; it is not anonymity.
import React from 'react';
import { createRoot } from 'react-dom/client';
import { App } from '@modelcontextprotocol/ext-apps';
import {
  FluentProvider, Card, Button, Spinner, Text, Input, Textarea, Dropdown, Option, Field, Checkbox,
  MessageBar, MessageBarBody, MessageBarTitle,
} from '@fluentui/react-components';
import { str, bool, parseArray, buildTheme, useShared, toZonedInput, fromZonedInput } from './shared/theme.jsx';
import { callTool, tellModel, recordUrl, OpenInApp, DisplayModeButton, setDisplayMode } from './shared/host.jsx';
import { TOOLS } from './shared/tools.js';

const REQUIRED = [
  ['title', 'Title'], ['description', 'Description'], ['siteId', 'Site'], ['type', 'Type'], ['when', 'When'],
];

// The When field is shown and read in the user's time zone (host context, then browser): see shared/theme.jsx.
const toLocalInput = toZonedInput;
const toIso = fromZonedInput;
function values(v) { return parseArray(v).map(x => (x && typeof x === 'object' ? str(x.Value) : str(x))).filter(Boolean); }

function readDraft(out) {
  if (!out) return null;
  return {
    title: str(out.Title) || '',
    description: str(out.Description) || '',
    siteId: str(out.SiteId) || '',
    siteName: str(out.SiteName) || '',
    areaId: str(out.AreaId) || '',
    type: str(out.ObservationType) || '',
    equipment: str(out.Equipment) || '',
    when: toLocalInput(out.EventDateTime),
    hideName: false,
    missingAtStart: String(out.MissingFields ?? '').split(',').map(x => x.trim()).filter(Boolean),
    ready: bool(out.Ready),
  };
}
function missing(f) { return REQUIRED.filter(([k]) => !str(f[k])).map(([, label]) => label); }

function ReportCard({ state, on }) {
  const s = useShared();
  const f = state.form;
  const o = state.options;
  const miss = missing(f);
  const site = o ? o.sites.find(x => x.id === f.siteId) : null;
  const areas = site ? site.areas : [];
  const done = state.outcome && state.outcome.kind === 'ok';
  const lock = state.busy || done;
  const set = (k, v) => on.change({ [k]: v });
  return (
    <Card className={s.card} appearance="filled" aria-label="Report a safety observation">
      <div className={s.header}>
        <div className={s.titleBlock}>
          <Text size={200} className={s.caption}>Report a safety observation</Text>
          <Text as="h2" size={500} weight="semibold" className={s.title} style={{ margin: 0 }}>{f.title || 'New observation'}</Text>
        </div>
        <div className={s.headerSide}><DisplayModeButton ctx={state.ctx} onChange={on.displayMode} /></div>
      </div>

      {!done && miss.length > 0 && (
        <MessageBar intent="warning" layout="multiline">
          <MessageBarBody><MessageBarTitle>{miss.join(', ') + ' missing:'}</MessageBarTitle>complete the report below before you submit it.</MessageBarBody>
        </MessageBar>
      )}
      {!o && !state.optionsError && <Spinner size="tiny" label="Loading the sites and areas..." labelPosition="after" />}
      {state.optionsError && (
        <MessageBar intent="error"><MessageBarBody>{'The form options could not be loaded: ' + state.optionsError}</MessageBarBody></MessageBar>
      )}

      <div className={s.form}>
        <Field label="Title" required className={s.wide}>
          <Input value={f.title} disabled={lock} onChange={(_, d) => set('title', d.value)} maxLength={200} />
        </Field>
        <Field label="What happened" required className={s.wide}>
          <Textarea value={f.description} disabled={lock} resize="vertical" rows={3} onChange={(_, d) => set('description', d.value)} />
        </Field>
        <Field label="Site" required>
          <Dropdown placeholder="Choose the site" disabled={lock || !o} value={site ? site.name : (f.siteName || '')}
            selectedOptions={f.siteId ? [f.siteId] : []}
            onOptionSelect={(_, d) => on.change({ siteId: d.optionValue || '', areaId: '' })}>
            {(o ? o.sites : []).map(x => <Option key={x.id} value={x.id}>{x.name}</Option>)}
          </Dropdown>
        </Field>
        <Field label="Area" hint={site && areas.length === 0 ? 'No active area on this site.' : undefined}>
          <Dropdown placeholder={site ? 'Choose the area (optional)' : 'Choose the site first'} disabled={lock || !site}
            value={(areas.find(a => a.id === f.areaId) || {}).name || ''} selectedOptions={f.areaId ? [f.areaId] : []}
            onOptionSelect={(_, d) => set('areaId', d.optionValue || '')}>
            {areas.map(a => <Option key={a.id} value={a.id}>{a.name}</Option>)}
          </Dropdown>
        </Field>
        <Field label="Type" required>
          <Dropdown placeholder="Choose the type" disabled={lock || !o} value={f.type} selectedOptions={f.type ? [f.type] : []}
            onOptionSelect={(_, d) => set('type', d.optionValue || '')}>
            {(o ? o.types : []).map(t => <Option key={t} value={t}>{t}</Option>)}
          </Dropdown>
        </Field>
        <Field label="Equipment">
          <Dropdown placeholder="Choose the equipment (optional)" disabled={lock || !o} value={f.equipment} selectedOptions={f.equipment ? [f.equipment] : []}
            onOptionSelect={(_, d) => set('equipment', d.optionValue || '')}>
            {(o ? o.equipment : []).map(t => <Option key={t} value={t}>{t}</Option>)}
          </Dropdown>
        </Field>
        <Field label="When" required>
          <Input type="datetime-local" value={f.when} disabled={lock} onChange={(_, d) => set('when', d.value)} />
        </Field>
        <Field className={s.wide}
          hint={f.hideName ? 'You will not see this report in your list, keep the reference if you need it.' : 'Your name is shown on the report.'}>
          <Checkbox label="Hide my name from the report" checked={f.hideName} disabled={lock} onChange={(_, d) => set('hideName', !!d.checked)} />
        </Field>
      </div>

      <div aria-live="polite" aria-atomic="true" className={s.bars}>
        {state.outcome && state.outcome.kind === 'ok' && (
          <MessageBar intent="success" layout="multiline">
            <MessageBarBody>
              <MessageBarTitle>Observation reported.</MessageBarTitle>
              {'Reference: ' + state.outcome.reference + '.'}
              {state.outcome.nameHidden ? ' Your name is hidden from the report. You will not see this report in your list, keep the reference if you need it.' : ''}
            </MessageBarBody>
          </MessageBar>
        )}
        {state.outcome && state.outcome.kind === 'err' && (
          <MessageBar intent="error" layout="multiline"><MessageBarBody><MessageBarTitle>Not reported:</MessageBarTitle>{state.outcome.text}</MessageBarBody></MessageBar>
        )}
      </div>

      <div className={s.actions}>
        {!done && <Button appearance="primary" disabled={lock || miss.length > 0 || !o} onClick={on.submit}>Submit the report</Button>}
        {state.busy && <Spinner size="tiny" label="Sending the report..." />}
        {done && !state.outcome.nameHidden && (
          <OpenInApp app={on.app} url={recordUrl(o && o.baseUrl, 'zava_observation', state.outcome.id)} table="zava_observation" id={state.outcome.id} label="Open the observation in the app" />
        )}
      </div>
    </Card>
  );
}

function Widget({ state, on }) {
  const s = useShared();
  const { theme, mode } = buildTheme(state.ctx);
  let body;
  if (state.error) {
    body = (
      <MessageBar intent="error" layout="multiline">
        <MessageBarBody><MessageBarTitle>{state.error}</MessageBarTitle>Something went wrong. Please ask again in the conversation.</MessageBarBody>
      </MessageBar>
    );
  } else if (!state.form) {
    body = <Spinner size="small" label="Preparing the report..." labelPosition="after" />;
  } else {
    body = <ReportCard state={state} on={on} />;
  }
  return <FluentProvider theme={theme} className={s.page} data-theme={mode}>{body}</FluentProvider>;
}

// ---------- state and MCP Apps wiring ----------
const root = createRoot(document.getElementById('widget-root'));
const state = { ctx: null, form: null, options: null, optionsError: null, error: null, busy: false, outcome: null };
const app = new App({ name: 'zava-report-observation', version: '1.0.0' });
function render() { root.render(<Widget state={{ ...state }} on={on} />); }

async function loadOptions() {
  const r = await callTool(app, TOOLS.reportFormOptions, {});
  if (!r.ok) { state.optionsError = r.text; render(); return; }
  state.options = {
    sites: parseArray(r.out.SitesJson).filter(x => x && str(x.id)).map(x => ({
      id: str(x.id), name: str(x.name) || 'Site',
      areas: parseArray(x.areas).filter(a => a && str(a.id)).map(a => ({ id: str(a.id), name: str(a.name) || 'Area' })),
    })),
    types: values(r.out.TypesJson),
    equipment: values(r.out.EquipmentJson),
    baseUrl: str(r.out.AppRecordBaseUrl),
  };
  state.optionsError = null; render();
}

function change(patch) { state.form = { ...state.form, ...patch }; state.outcome = state.outcome && state.outcome.kind === 'ok' ? state.outcome : null; render(); }

async function submit() {
  const f = state.form;
  if (state.busy || !f || missing(f).length) return;
  state.busy = true; state.outcome = null; render();
  const args = {
    Title: f.title.trim(), Description: f.description.trim(), SiteId: f.siteId, AreaId: f.areaId || '',
    ObservationType: f.type, Equipment: f.equipment || '', EventDateTime: toIso(f.when), HideName: !!f.hideName,
  };
  const r = await callTool(app, TOOLS.reportObservation, args);
  if (!r.ok) {
    state.outcome = { kind: 'err', text: r.text };
  } else {
    const reference = str(r.out.Reference) || args.Title;
    state.outcome = { kind: 'ok', id: str(r.out.ObservationId), reference, nameHidden: bool(r.out.NameHidden) };
    await tellModel(app, 'Observation reported: ' + reference + (state.outcome.nameHidden ? ', name hidden' : '') + '. The card shows the result.');
  }
  state.busy = false; render();
}

async function displayMode(mode) {
  const applied = await setDisplayMode(app, mode);
  if (applied) { state.ctx = { ...(state.ctx || {}), displayMode: applied }; render(); }
}

const on = { app, change, submit, displayMode };

app.ontoolinput = () => {};
app.ontoolresult = (result) => {
  if (result?.isError) {
    const t = (result.content || []).find(c => c && c.type === 'text');
    state.error = t ? t.text : 'The report could not be prepared.';
  } else {
    let out = result?.structuredContent;
    if (!out || Object.keys(out).length === 0) {
      const t = (result?.content || []).find(c => c && c.type === 'text');
      if (t) { try { out = JSON.parse(t.text); } catch { out = null; } }
    }
    state.form = readDraft(out);
    state.error = state.form ? null : 'No report draft received.';
  }
  render();
  if (state.form && !state.options) loadOptions();
};
app.onhostcontextchanged = (ctx) => { state.ctx = { ...(state.ctx || {}), ...ctx }; render(); };
app.onteardown = () => ({});

render();
await app.connect();
state.ctx = app.getHostContext() || null;
render();
