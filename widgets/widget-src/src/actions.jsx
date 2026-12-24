// Zava Safety "My corrective actions" card: MCP App widget for the tool "Get my corrective actions".
// Tool result channels, option 1: Get my corrective actions returns only OpenCount, OverdueCount and NextDueDate.
// The list (title, observation, site, due date, overdue, risk, description) and the app link come from the
// widget-only tool "Get my corrective action details". "Mark done" asks for a completion note and calls
// "Complete corrective action" (Custom API, runs as the signed-in user; it refuses an action that is not Open or a
// missing note). After a success the list and the counts are reloaded from that widget-only tool, so the card
// shows what Dataverse says; a row is only shown as done when the Custom API returned success.
import React from 'react';
import { createRoot } from 'react-dom/client';
import { App } from '@modelcontextprotocol/ext-apps';
import {
  FluentProvider, Card, Badge, Button, Spinner, Text, Textarea, Field,
  MessageBar, MessageBarBody, MessageBarTitle, makeStyles, tokens,
} from '@fluentui/react-components';
import { str, int, bool, fmtDate, fmtDateTime, fmtNum, parseArray, buildTheme, useShared, RiskBadge } from './shared/theme.jsx';
import { callTool, tellModel, recordUrl, OpenInApp, DisplayModeButton, setDisplayMode } from './shared/host.jsx';
import { TOOLS } from './shared/tools.js';

const useStyles = makeStyles({
  counts: { display: 'flex', flexWrap: 'wrap', columnGap: tokens.spacingHorizontalXXL, rowGap: tokens.spacingVerticalS, margin: 0 },
  count: { display: 'flex', flexDirection: 'column', margin: 0 },
  row: { display: 'flex', flexDirection: 'column', rowGap: tokens.spacingVerticalXS, paddingTop: tokens.spacingVerticalM, paddingBottom: tokens.spacingVerticalM,
    borderBottom: `${tokens.strokeWidthThin} solid ${tokens.colorNeutralStroke2}`, ':last-child': { borderBottom: 'none' } },
  rowHead: { display: 'flex', flexWrap: 'wrap', alignItems: 'center', justifyContent: 'space-between', columnGap: tokens.spacingHorizontalS, rowGap: tokens.spacingVerticalXXS },
  badges: { display: 'flex', flexWrap: 'wrap', alignItems: 'center', gap: tokens.spacingHorizontalXS },
  note: { maxWidth: '560px' },
});
function useS() { return { ...useShared(), ...useStyles() }; }

function readSummary(out) {
  if (!out) return null;
  // Message is set (and the counts are 0) when the user cannot read corrective actions, e.g. a Field Worker.
  return { open: int(out.OpenCount) ?? 0, overdue: int(out.OverdueCount) ?? 0, nextDue: str(out.NextDueDate), message: str(out.Message) };
}
function readActions(out) {
  return {
    items: parseArray(out.ActionsJson).filter(a => a && str(a.id)).map(a => ({
      id: str(a.id), title: str(a.title) || 'Corrective action', description: str(a.description),
      observationId: str(a.observationId), observationTitle: str(a.observationTitle), site: str(a.siteName),
      dueDate: str(a.dueDate), overdue: bool(a.overdue), risk: str(a.riskLevel),
    })),
    baseUrl: str(out.AppRecordBaseUrl),
    // Counts as Dataverse computes them (same rule as Get my corrective actions, over all open actions).
    summary: out.OpenCount != null ? readSummary(out) : null,
  };
}

function Count({ label, value }) {
  const s = useS();
  return (
    <div className={s.count}>
      <Text as="dt" size={200} className={s.caption}>{label}</Text>
      <Text as="dd" size={400} weight="semibold" style={{ margin: 0 }}>{value}</Text>
    </div>
  );
}

function ActionRow({ a, state, on, baseUrl }) {
  const s = useS();
  const row = state.rows[a.id] || {};
  return (
    <li className={s.row}>
      <div className={s.rowHead}>
        <Text size={400} weight="semibold">{a.title}</Text>
        <div className={s.badges}>
          {a.overdue && <Badge appearance="filled" color="danger" shape="rounded">Overdue</Badge>}
          {a.risk && <RiskBadge level={a.risk} size="small" />}
        </div>
      </div>
      <Text size={200} className={s.caption}>
        {[a.dueDate ? 'Due ' + fmtDate(a.dueDate) : 'No due date', a.site, a.observationTitle ? 'From: ' + a.observationTitle : null].filter(Boolean).join(' | ')}
      </Text>
      {a.description && <Text size={300} className={s.secondary}>{a.description}</Text>}
      <div className={s.actions}>
        <OpenInApp app={on.app} url={recordUrl(baseUrl, 'zava_correctiveaction', a.id)} table="zava_correctiveaction" id={a.id} />
        {a.observationId && <OpenInApp app={on.app} url={recordUrl(baseUrl, 'zava_observation', a.observationId)} table="zava_observation" id={a.observationId} label="Open the observation" />}
      </div>
      {!row.editing && (
        <div className={s.actions}>
          <Button size="small" appearance="secondary" disabled={state.busy} onClick={() => on.edit(a.id, true)}>Mark done</Button>
        </div>
      )}
      {row.editing && (
        <div className={s.section}>
          <Field label="Completion note" required className={s.note} hint="What was done. It is saved on the corrective action.">
            <Textarea value={row.note || ''} rows={2} resize="vertical" maxLength={2000} disabled={state.busy}
              onChange={(_, d) => on.note(a.id, d.value)} />
          </Field>
          <div className={s.actions}>
            <Button size="small" appearance="primary" disabled={state.busy || !str(row.note)} onClick={() => on.complete(a)}>Confirm done</Button>
            <Button size="small" appearance="subtle" disabled={state.busy} onClick={() => on.edit(a.id, false)}>Cancel</Button>
            {state.busy === a.id && <Spinner size="tiny" label="Saving..." />}
          </div>
        </div>
      )}
      <div aria-live="polite" aria-atomic="true">
        {row.error && <MessageBar intent="error" layout="multiline"><MessageBarBody><MessageBarTitle>Not saved:</MessageBarTitle>{row.error}</MessageBarBody></MessageBar>}
      </div>
    </li>
  );
}

function ActionsCard({ state, on }) {
  const s = useS();
  const sum = state.summary;
  const list = state.list;
  // Counts from the last list reload when it gave them (it reloads after each Mark done), else from the tool result.
  const counts = (list && list.summary) || sum;
  return (
    <Card className={s.card} appearance="filled" aria-label="My corrective actions">
      <div className={s.header}>
        <div className={s.titleBlock}>
          <Text size={200} className={s.caption}>Zava Safety</Text>
          <Text as="h2" size={500} weight="semibold" className={s.title} style={{ margin: 0 }}>My corrective actions</Text>
        </div>
        <div className={s.headerSide}><DisplayModeButton ctx={state.ctx} onChange={on.displayMode} /></div>
      </div>
      <dl className={s.counts}>
        <Count label="Open" value={fmtNum(counts.open)} />
        <Count label="Overdue" value={fmtNum(counts.overdue)} />
        <Count label="Next due" value={counts.nextDue ? fmtDate(counts.nextDue) : 'None'} />
      </dl>
      {state.listError && <MessageBar intent="warning"><MessageBarBody>{'The list could not be loaded: ' + state.listError}</MessageBarBody></MessageBar>}
      {!list && !state.listError && counts.open > 0 && <Spinner size="tiny" label="Loading your corrective actions..." labelPosition="after" />}
      {counts.open === 0 && <Text size={300} className={s.secondary}>{counts.message || 'You have no open corrective action.'}</Text>}
      {state.completed.length > 0 && (
        <div aria-live="polite" aria-atomic="true" className={s.bars}>
          {state.completed.map(c => (
            <MessageBar key={c.id} intent="success" layout="multiline">
              <MessageBarBody><MessageBarTitle>Marked done:</MessageBarTitle>{c.title + '. Completed on ' + fmtDateTime(c.completedOn) + '. It is no longer in your open actions.'}
                {c.observationClosed && <Text as="p" size={300} weight="semibold" style={{ display: 'block', margin: '4px 0 0' }}>{'Observation closed' + (c.observationTitle ? ': ' + c.observationTitle : '') + '. It was its last open action.'}</Text>}
              </MessageBarBody>
            </MessageBar>
          ))}
        </div>
      )}
      {list && list.items.length > 0 && (
        <ul className={s.list}>
          {list.items.map(a => <ActionRow key={a.id} a={a} state={state} on={on} baseUrl={list.baseUrl} />)}
        </ul>
      )}
    </Card>
  );
}

function Widget({ state, on }) {
  const s = useS();
  const { theme, mode } = buildTheme(state.ctx);
  let body;
  if (state.error) {
    body = (
      <MessageBar intent="error" layout="multiline">
        <MessageBarBody><MessageBarTitle>{state.error}</MessageBarTitle>Something went wrong. Please ask again in the conversation.</MessageBarBody>
      </MessageBar>
    );
  } else if (!state.summary) {
    body = <Spinner size="small" label="Loading your corrective actions..." labelPosition="after" />;
  } else {
    body = <ActionsCard state={state} on={on} />;
  }
  return <FluentProvider theme={theme} className={s.page} data-theme={mode}>{body}</FluentProvider>;
}

// ---------- state and MCP Apps wiring ----------
const root = createRoot(document.getElementById('widget-root'));

const state = { ctx: null, summary: null, list: null, listError: null, error: null, busy: false, rows: {}, completed: [] };
const app = new App({ name: 'zava-my-corrective-actions', version: '1.0.0' });
function render() { root.render(<Widget state={{ ...state, rows: { ...state.rows }, completed: [...state.completed] }} on={on} />); }
function setRow(id, patch) { state.rows[id] = { ...(state.rows[id] || {}), ...patch }; render(); }

async function loadList() {
  const r = await callTool(app, TOOLS.myActionDetails, {});
  if (r.ok) { state.list = readActions(r.out); state.listError = null; } else { state.listError = r.text; }
  render();
}

async function complete(a) {
  const row = state.rows[a.id] || {};
  const note = str(row.note);
  if (state.busy || !note) return;
  state.busy = a.id; setRow(a.id, { error: null });
  const r = await callTool(app, TOOLS.completeAction, { CorrectiveActionId: a.id, CompletionNote: note });
  if (r.ok) {
    // Only a success from the Custom API counts as done. The list and the counts are then reloaded from Dataverse
    // (the action is no longer Open, so it leaves the list).
    // ObservationClosed (rule OBS-005, added 2026-12-24): true when this was the last open action of the observation,
    // which the server closed in the same transaction. Missing on an older Custom API: read as false.
    const closed = bool(r.out.ObservationClosed);
    state.completed = [...state.completed, { id: a.id, title: a.title, completedOn: str(r.out.CompletedOn) || new Date().toISOString(), observationClosed: closed, observationTitle: str(a.observationTitle) }];
    delete state.rows[a.id];
    state.busy = false;
    await loadList();
    await tellModel(app, 'Corrective action marked done: ' + a.title + '.' + (closed ? ' Its observation is now Closed (last open action).' : '') + ' The card shows the result.');
  } else {
    setRow(a.id, { error: r.text });
  }
  state.busy = false; render();
}

async function displayMode(mode) {
  const applied = await setDisplayMode(app, mode);
  if (applied) { state.ctx = { ...(state.ctx || {}), displayMode: applied }; render(); }
}

const on = {
  app, complete, displayMode,
  edit: (id, editing) => setRow(id, { editing, error: null }),
  note: (id, note) => setRow(id, { note }),
};

app.ontoolinput = () => {};
app.ontoolresult = (result) => {
  if (result?.isError) {
    const t = (result.content || []).find(c => c && c.type === 'text');
    state.error = t ? t.text : 'Your corrective actions could not be loaded.';
  } else {
    let out = result?.structuredContent;
    if (!out || Object.keys(out).length === 0) {
      const t = (result?.content || []).find(c => c && c.type === 'text');
      if (t) { try { out = JSON.parse(t.text); } catch { out = null; } }
    }
    state.summary = readSummary(out);
    state.error = state.summary ? null : 'No data received.';
  }
  render();
  if (state.summary && state.summary.open > 0 && !state.list) loadList();
};
app.onhostcontextchanged = (ctx) => { state.ctx = { ...(state.ctx || {}), ...ctx }; render(); };
app.onteardown = () => ({});

render();
await app.connect();
state.ctx = app.getHostContext() || null;
render();
