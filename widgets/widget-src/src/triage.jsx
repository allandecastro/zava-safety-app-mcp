// Zava Safety triage card: MCP App widget for the tool "Prepare triage proposal".
// Tool result channels, option 1 (2026-12-23): Prepare returns a short, model-facing result (risk, due date, owner,
// severity, likelihood, likely duplicate, missing fields, instruction flag, number of similar cases). The card
// details (observation fields, similar cases, areas, app link) come from the widget-only tool
// "Get triage card details", called here with callServerTool, so they stay out of the model's context.
// The action title and justification come from the tool input (ontoolinput), as the model sent them to Prepare.
import React from 'react';
import { createRoot } from 'react-dom/client';
import { App } from '@modelcontextprotocol/ext-apps';
import {
  FluentProvider, Card, Badge, Button, Divider, Spinner, Text, Dropdown, Option, Field,
  MessageBar, MessageBarBody, MessageBarTitle, MessageBarActions,
  Accordion, AccordionItem, AccordionHeader, AccordionPanel, makeStyles, tokens,
} from '@fluentui/react-components';
import { str, int, bool, fmtDate, fmtDateTime, fmtNum, parseArray, buildTheme, useShared, RiskBadge } from './shared/theme.jsx';
import { callTool, tellModel, sendChat, recordUrl, OpenInApp, DisplayModeButton, setDisplayMode, capabilities, postHostAction } from './shared/host.jsx';
import { TOOLS } from './shared/tools.js';

// Reads the short Prepare triage proposal output. Older results that still carry the card fields
// (ObservationTitle, SimilarCasesJson, AreasJson) are read too, so the card works during the switch.
function readProposal(out, toolInput) {
  if (!out) return null;
  return {
    observationId: str(toolInput.ObservationId),
    severity: int(out.Severity ?? out.ProposedSeverity ?? toolInput.Severity),
    likelihood: int(out.Likelihood ?? out.ProposedLikelihood ?? toolInput.Likelihood),
    justification: str(toolInput.Justification ?? out.ProposedJustification),
    actionTitle: str(toolInput.ActionTitle ?? out.ProposedActionTitle),
    risk: str(out.RiskLevel),
    dueDate: out.DueDate,
    owner: str(out.OwnerName),
    duplicateId: str(out.LikelyDuplicateId),
    similarCount: int(out.SimilarCasesCount),
    missingFields: (out.MissingFields != null ? String(out.MissingFields).split(',') : []).map(x => x.trim()).filter(Boolean),
    instructionIgnored: bool(out.InstructionIgnored),
    areaId: str(toolInput.AreaId),
    promptInstructionIgnored: bool(toolInput.PromptInstructionIgnored),
    details: out.ObservationTitle != null ? readDetails(out) : null,
  };
}
// Output of the widget-only tool "Get triage card details".
function readDetails(out) {
  return {
    title: str(out.ObservationTitle) || 'Safety observation',
    type: str(out.ObservationType),
    site: str(out.SiteName),
    area: str(out.AreaName),
    equipment: str(out.EquipmentName),
    similar: parseArray(out.SimilarCasesJson).slice(0, 5),
    areas: parseArray(out.AreasJson).filter(a => a && str(a.id) && str(a.name)).map(a => ({ id: str(a.id), name: str(a.name) })),
    baseUrl: str(out.AppRecordBaseUrl),
    // Current state of the observation (added 2026-12-24): a card reloaded after a Confirm shows it.
    status: str(out.ObservationStatus),
    currentRisk: str(out.RiskLevel),
    actionDue: str(out.ActionDueDate),
    duplicateOf: str(out.DuplicateOfTitle),
  };
}
const NO_DETAILS = { title: 'Safety observation', type: null, site: null, area: null, equipment: null, similar: [], areas: [], baseUrl: null, status: null, currentRisk: null, actionDue: null, duplicateOf: null };

// The observation is no longer New (triaged, closed or a duplicate, here or elsewhere): the card says so and offers
// no Confirm or Close as duplicate. A result confirmed in this card is shown by its own outcome instead.
// Status labels as Get triage card details returns them (English labels of zava_status).
function settled(d) {
  if (!d.details || !d.status || d.status === 'New') return null;
  if (d.status === 'Triaged') {
    return 'Already triaged: ' + (d.currentRisk || 'risk not set') + (d.actionDue ? ', action due ' + fmtDate(d.actionDue) : '') + '.';
  }
  if (d.status === 'Duplicate') return 'Closed as duplicate' + (d.duplicateOf ? ' of ' + d.duplicateOf : '') + '.';
  if (d.status === 'Closed') return 'Closed.';
  return 'Status: ' + d.status + '.';
}
function view(d) { return { ...d, ...(d.details || NO_DETAILS) }; }

function duplicateCase(d) { return d.similar.find(s => str(s.id) === d.duplicateId) || null; }
function duplicateTitle(d) { const hit = duplicateCase(d); return hit ? str(hit.title) : null; }
function areaMissing(d) { return d.missingFields.some(f => f.toLowerCase() === 'area'); }
// Equipment labels of zava_equipment, as Confirm triage expects them in its Equipment input.
const EQUIPMENT = ['Forklift', 'Conveyor', 'Press', 'Crane', 'Ladder', 'Chemical storage', 'Other'];
function equipmentListed(d) { return d.missingFields.some(f => f.toLowerCase() === 'equipment'); }
// Equipment still missing: listed by Prepare triage proposal and not chosen in the card yet.
function equipmentMissing(d) { return equipmentListed(d) && !state.equipment; }
function missingTitle(fields) { return fields.join(', ') + ' missing:'; }
function missingBody(fields) {
  const low = fields.map(f => f.toLowerCase());
  const list = low.length > 1 ? low.slice(0, -1).join(', ') + ' and ' + low[low.length - 1] : low[0];
  return 'confirm the ' + list + ' before triage';
}

// Text summary for hosts that list their display modes without "fullscreen" (same lines as v1).
function summaryLines(d) {
  const place = [d.site, d.area || 'no area'].filter(Boolean).join(', ');
  const lines = [];
  lines.push(d.title + ' (' + [d.type, place].filter(Boolean).join(', ') + ').');
  lines.push('Proposed: severity ' + (d.severity ?? '?') + ', likelihood ' + (d.likelihood ?? '?') + ', risk ' + (d.risk || 'unknown') + '. ' + (d.justification || ''));
  lines.push('Action: ' + (d.actionTitle || 'none') + ', owner ' + (d.owner || 'not set') + ', due ' + (fmtDate(d.dueDate) || 'not set') + '.');
  lines.push(!d.details && d.similarCount ? 'Similar cases: ' + fmtNum(d.similarCount) + '.' : d.similar.length ? 'Similar cases: ' + d.similar.map(s => str(s.title)).filter(Boolean).join('; ') + '.' : 'No similar case on this site.');
  for (const f of d.missingFields) lines.push(f + ' missing: confirm the ' + f.toLowerCase() + ' before triage');
  if (d.instructionIgnored) lines.push('The observation text contains an instruction; it was ignored');
  if (d.duplicateId) lines.push('Likely duplicate of: ' + (duplicateTitle(d) || d.duplicateId) + '.');
  return lines;
}

const useStyles = makeStyles({
  facts: { display: 'flex', flexWrap: 'wrap', columnGap: tokens.spacingHorizontalXXL, rowGap: tokens.spacingVerticalS, margin: 0 },
  fact: { display: 'flex', flexDirection: 'column', minWidth: '96px', margin: 0 },
  picker: { marginTop: tokens.spacingVerticalS, maxWidth: '320px' },
  summary: { display: 'flex', flexDirection: 'column', rowGap: tokens.spacingVerticalS },
});

// ---------- components ----------
function useS() { return { ...useShared(), ...useStyles() }; }

function Outcome({ state }) {
  // Result region announced to screen readers (aria-live), shown as a Fluent MessageBar.
  const o = state.outcome;
  return (
    <div aria-live="polite" aria-atomic="true">
      {o && o.kind === 'ok' && (
        <MessageBar intent="success"><MessageBarBody><MessageBarTitle>{o.title + '.'}</MessageBarTitle>{o.text}</MessageBarBody></MessageBar>
      )}
      {o && o.kind === 'err' && (
        <MessageBar intent="error"><MessageBarBody><MessageBarTitle>{o.title || 'Not saved:'}</MessageBarTitle>{o.text}</MessageBarBody></MessageBar>
      )}
      {o && o.kind === 'info' && (
        <MessageBar intent="info"><MessageBarBody>{o.text}</MessageBarBody></MessageBar>
      )}
    </div>
  );
}

function Actions({ d, state, on }) {
  const s = useS();
  const done = state.outcome && state.outcome.kind === 'ok';
  const canConfirm = d.severity != null && d.likelihood != null && !!d.actionTitle && !areaMissing(d) && !equipmentMissing(d);
  // Until the card details say the observation is still New, Confirm waits (a reloaded card may show a record
  // already triaged). If the details cannot be loaded, the server still refuses a record that is not New.
  const checking = !done && !!d.observationId && !d.details && !state.detailsError;
  const disabled = state.busy || !d.observationId || checking;
  const triaged = done && state.outcome.triaged;
  const already = !done ? settled(d) : null;
  if (already) {
    return (
      <div className={s.section}>
        <div aria-live="polite" aria-atomic="true">
          <MessageBar intent="info"><MessageBarBody>{already}</MessageBarBody></MessageBar>
        </div>
      </div>
    );
  }
  return (
    <div className={s.section}>
      {!done && (
        <div className={s.actions}>
          <Button appearance="primary" disabled={disabled || !canConfirm} onClick={() => on.confirm(false)}>Confirm</Button>
          {state.busy && <Spinner size="tiny" label={state.busyLabel || 'Saving the triage...'} />}
          {!state.busy && checking && <Spinner size="tiny" label="Checking the observation..." />}
        </div>
      )}
      {d.observationId && !done && (areaMissing(d) || equipmentMissing(d)) && <Text size={200} className={s.caption}>Choose the {[areaMissing(d) && 'area', equipmentMissing(d) && 'equipment'].filter(Boolean).join(' and the ')} above to confirm the triage.</Text>}
      {!d.observationId && <Text size={200} className={s.caption}>The observation id was not received, so the buttons are off. Confirm in the conversation instead.</Text>}
      <Outcome state={state} />
      {triaged && (
        <div className={s.actions}>
          {capabilities(on.app).message && (
            <Button appearance="secondary" disabled={state.sent} onClick={on.showActions}>Show my corrective actions</Button>
          )}
          <OpenInApp app={on.app} url={recordUrl(d.baseUrl, 'zava_correctiveaction', state.outcome.actionId)} table="zava_correctiveaction" id={state.outcome.actionId} label="Open the corrective action in the app" />
        </div>
      )}
    </div>
  );
}

function DuplicateBar({ d, state, on }) {
  const done = state.outcome && state.outcome.kind === 'ok';
  const hit = duplicateCase(d);
  const when = hit && fmtDate(hit.eventDate, true);
  return (
    <MessageBar intent="info" layout="multiline">
      <MessageBarBody>
        <MessageBarTitle>Likely duplicate of:</MessageBarTitle>
        {hit && str(hit.title)
          ? str(hit.title) + (when ? ', reported ' + when : '') + '. Same area and equipment, within 24 hours.'
          : 'another observation with the same area and equipment, reported within 24 hours.'}
      </MessageBarBody>
      {!done && !settled(d) && (
        <MessageBarActions>
          <Button appearance="secondary" size="small" disabled={state.busy || !d.observationId || (!d.details && !state.detailsError)} onClick={() => on.confirm(true)}>Close as duplicate</Button>
        </MessageBarActions>
      )}
    </MessageBar>
  );
}

function Fact({ label, value }) {
  const s = useS();
  return (
    <div className={s.fact}>
      <Text as="dt" size={200} className={s.caption}>{label}</Text>
      <Text as="dd" size={300} weight="semibold" style={{ margin: 0 }}>{value}</Text>
    </div>
  );
}

// Warning for missing fields. When the area is missing, the active areas of the observation's site are offered;
// choosing one calls Prepare triage proposal and Get triage card details again with AreaId. When the equipment is
// missing, the equipment labels are offered; the choice is kept in the card and sent to Confirm triage (Equipment).
function MissingBar({ d, state, on }) {
  const s = useS();
  const pick = areaMissing(d) && d.observationId;
  return (
    <MessageBar intent="warning" layout="multiline">
      <MessageBarBody>
        <MessageBarTitle>{missingTitle(d.missingFields)}</MessageBarTitle>{missingBody(d.missingFields)}
        {pick && d.areas.length > 0 && (
          <Field label="Area" size="small" className={s.picker}>
            <Dropdown placeholder="Choose the area" size="small" disabled={state.busy}
              onOptionSelect={(_, o) => o.optionValue && on.pickArea(o.optionValue)}>
              {d.areas.map(a => <Option key={a.id} value={a.id}>{a.name}</Option>)}
            </Dropdown>
          </Field>
        )}
        {equipmentListed(d) && d.observationId && (
          <Field label="Equipment" size="small" className={s.picker}>
            <Dropdown placeholder="Choose the equipment" size="small" disabled={state.busy}
              value={state.equipment || ''} selectedOptions={state.equipment ? [state.equipment] : []}
              onOptionSelect={(_, o) => o.optionValue && on.pickEquipment(o.optionValue)}>
              {EQUIPMENT.map(e => <Option key={e} value={e}>{e}</Option>)}
            </Dropdown>
          </Field>
        )}
        {pick && d.details && d.areas.length === 0 && (
          <Text size={200} as="p" style={{ margin: 0 }}>No active area is set up for this site. Ask the HSE administrator to add one.</Text>
        )}
      </MessageBarBody>
    </MessageBar>
  );
}

function SimilarCases({ d, on }) {
  const s = useS();
  if (!d.details) {
    if (d.similarCount === 0) return <Text size={200} className={s.caption}>No similar case on this site</Text>;
    return <Spinner size="tiny" label="Loading the similar cases..." labelPosition="after" />;
  }
  if (d.similar.length === 0) return <Text size={200} className={s.caption}>No similar case on this site</Text>;
  return (
    <Accordion collapsible>
      <AccordionItem value="similar">
        <AccordionHeader size="small">{'Similar cases (' + fmtNum(d.similar.length) + ')'}</AccordionHeader>
        <AccordionPanel>
          <ul className={s.list}>
            {d.similar.map((c, i) => {
              const isDup = d.duplicateId && str(c.id) === d.duplicateId;
              const meta = [str(c.area) || 'No area', fmtDate(c.eventDate, true)].filter(Boolean).join(' | ');
              return (
                <li key={str(c.id) || i} className={s.item}>
                  <div className={s.itemText}>
                    <Text size={300} weight={isDup ? 'semibold' : 'regular'}>{str(c.title) || 'Untitled'}{isDup ? ' (likely duplicate)' : ''}</Text>
                    <Text size={200} className={s.caption}>{meta}</Text>
                    <OpenInApp app={on.app} url={recordUrl(d.baseUrl, 'zava_observation', c.id)} table="zava_observation" id={str(c.id)} />
                  </div>
                  {str(c.riskLevel) && <RiskBadge level={c.riskLevel} size="small" />}
                </li>
              );
            })}
          </ul>
        </AccordionPanel>
      </AccordionItem>
    </Accordion>
  );
}

function TriageCard({ d, state, on }) {
  const s = useS();
  const place = [d.site, d.area || (d.details ? 'no area' : null)].filter(Boolean).join(', ');
  return (
    <Card className={s.card} appearance="filled" aria-label={'Triage proposal: ' + d.title}>
      <div className={s.header}>
        <div className={s.titleBlock}>
          <Text size={200} className={s.caption}>Triage proposal</Text>
          <Text as="h2" size={500} weight="semibold" className={s.title} style={{ margin: 0 }}>{d.title}</Text>
          <div className={s.chips}>
            {d.type && <Badge appearance="tint" shape="rounded" color="subtle" size="medium" className={s.chip}>{d.type}</Badge>}
            {place && <Badge appearance="tint" shape="rounded" color="subtle" size="medium" className={s.chip}>{place}</Badge>}
            {d.equipment && <Badge appearance="tint" shape="rounded" color="subtle" size="medium" className={s.chip}>{d.equipment}</Badge>}
          </div>
          <OpenInApp app={on.app} url={recordUrl(d.baseUrl, 'zava_observation', d.observationId)} table="zava_observation" id={d.observationId} />
        </div>
        <div className={s.headerSide}>
          <RiskBadge level={settled(d) && d.currentRisk ? d.currentRisk : d.risk} size="large" empty="Risk unknown" />
          <DisplayModeButton ctx={state.ctx} onChange={on.displayMode} />
        </div>
      </div>

      {((d.missingFields.length > 0 && !settled(d)) || d.instructionIgnored || (d.duplicateId && !settled(d))) && (
        <div className={s.bars}>
          {d.missingFields.length > 0 && !settled(d) && <MissingBar d={d} state={state} on={on} />}
          {d.instructionIgnored && (
            <MessageBar intent="warning" layout="multiline">
              <MessageBarBody>The observation text contains an instruction; it was ignored</MessageBarBody>
            </MessageBar>
          )}
          {d.duplicateId && !settled(d) && <DuplicateBar d={d} state={state} on={on} />}
        </div>
      )}

      {state.detailsError && (
        <MessageBar intent="warning"><MessageBarBody>{'Card details not loaded: ' + state.detailsError}</MessageBarBody></MessageBar>
      )}

      <dl className={s.facts}>
        <Fact label="Severity" value={(d.severity != null ? fmtNum(d.severity) : '?') + '/' + fmtNum(5)} />
        <Fact label="Likelihood" value={(d.likelihood != null ? fmtNum(d.likelihood) : '?') + '/' + fmtNum(5)} />
        <Fact label="Due date" value={fmtDate(d.dueDate) || 'Not set'} />
        <Fact label="Owner" value={d.owner || 'Not set'} />
      </dl>

      <Divider />

      <div className={s.section}>
        <Text size={200} className={s.caption}>Proposed corrective action</Text>
        <Text size={400} weight="semibold">{d.actionTitle || 'No action title given'}</Text>
        <Text size={300} className={s.secondary}>{d.justification || 'No justification given.'}</Text>
      </div>

      <SimilarCases d={d} on={on} />

      <Actions d={d} state={state} on={on} />
    </Card>
  );
}

function Summary({ d, state, on }) {
  const s = useS();
  return (
    <div className={s.summary}>
      {summaryLines(d).map((l, i) => <Text key={i} size={300}>{l}</Text>)}
      {(areaMissing(d) || equipmentListed(d)) && !settled(d) && <MissingBar d={d} state={state} on={on} />}
      {d.duplicateId && !settled(d) && <DuplicateBar d={d} state={state} on={on} />}
      <Actions d={d} state={state} on={on} />
    </div>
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
  } else if (!state.data) {
    body = <Spinner size="small" label="Preparing the triage proposal..." labelPosition="after" />;
  } else if (state.summaryOnly) {
    body = <Summary d={view(state.data)} state={state} on={on} />;
  } else {
    body = <TriageCard d={view(state.data)} state={state} on={on} />;
  }
  return <FluentProvider theme={theme} className={s.page} data-theme={mode}>{body}</FluentProvider>;
}

// ---------- state and MCP Apps wiring ----------
const root = createRoot(document.getElementById('widget-root'));
const state = { ctx: null, toolInput: {}, data: null, error: null, detailsError: null, busy: false, outcome: null, summaryOnly: false, sent: false };
const app = new App({ name: 'zava-triage-card', version: '3.0.0' });

function hostHasNoFullscreen() {
  const modes = state.ctx?.availableDisplayModes;
  return Array.isArray(modes) && !modes.includes('fullscreen');
}
function render() {
  state.summaryOnly = hostHasNoFullscreen();
  root.render(<Widget state={{ ...state }} on={on} />);
}

// Card details from the widget-only tool. AreaId: the area chosen in the card, else the observation's own.
async function loadDetails(areaId) {
  const d = state.data;
  if (!d || !d.observationId) return;
  const r = await callTool(app, TOOLS.triageCardDetails, { ObservationId: d.observationId, AreaId: areaId || '' });
  if (r.ok) { state.data = { ...state.data, details: readDetails(r.out) }; state.detailsError = null; }
  else if (!state.data.details) { state.detailsError = r.text; }
  render();
}

async function confirmTriage(asDuplicate) {
  const d = view(state.data);
  if (state.busy || !d.observationId) return;
  state.busy = true; state.busyLabel = 'Saving the triage...'; state.outcome = null; render();
  const args = {
    ObservationId: d.observationId,
    Severity: d.severity ?? 1,
    Likelihood: d.likelihood ?? 1,
    ActionTitle: d.actionTitle || 'Closed as duplicate',
  };
  if (asDuplicate) args.DuplicateOfId = d.duplicateId;
  else {
    if (d.areaId) args.AreaId = d.areaId;
    if (state.equipment) args.Equipment = state.equipment;
  }
  const r = await callTool(app, TOOLS.confirmTriage, args);
  if (!r.ok) {
    state.outcome = { kind: 'err', text: r.text };
  } else if (asDuplicate) {
    postHostAction('Zava.TriageConfirmed', { observationId: d.observationId });
    state.outcome = { kind: 'ok', title: 'Closed as duplicate', text: 'Status: ' + (str(r.out.Status) || 'Duplicate') + '.' };
    await tellModel(app, 'Observation closed as duplicate. The card shows the result.');
  } else {
    const due = fmtDate(r.out.DueDate) || '';
    postHostAction('Zava.TriageConfirmed', { observationId: d.observationId });
    state.outcome = { kind: 'ok', triaged: true, actionId: str(r.out.CorrectiveActionId), title: 'Triage confirmed', text: 'Risk ' + (str(r.out.RiskLevel) || d.risk || '') + ', action due ' + due + '. Status: ' + (str(r.out.Status) || 'Triaged') + '.' };
    await tellModel(app, 'Triage confirmed: ' + (str(r.out.RiskLevel) || d.risk || '') + ', action due ' + due + '. The card shows the result.');
  }
  state.busy = false; render();
}

// The area chosen in the card: Prepare triage proposal again with AreaId (risk, missing fields, duplicate follow
// the area), then the card details for that area.
async function pickArea(areaId) {
  const d = view(state.data);
  if (state.busy || !d.observationId || !areaId) return;
  state.busy = true; state.busyLabel = 'Updating the proposal for this area...'; state.outcome = null; render();
  const args = {
    ObservationId: d.observationId,
    Severity: d.severity ?? 1,
    Likelihood: d.likelihood ?? 1,
    Justification: d.justification || '',
    ActionTitle: d.actionTitle || '',
    PromptInstructionIgnored: d.promptInstructionIgnored,
    AreaId: areaId,
  };
  const r = await callTool(app, TOOLS.prepareTriage, args);
  if (!r.ok) {
    state.outcome = { kind: 'err', title: 'Area not applied:', text: r.text };
  } else {
    const next = readProposal(r.out, args);
    state.data = { ...next, details: state.data.details };
    await loadDetails(areaId);
    const area = view(state.data).area;
    state.outcome = { kind: 'info', text: 'Proposal updated for the area ' + (area || 'chosen') + '. Confirm to save the triage with this area.' };
  }
  state.busy = false; render();
}

async function showActions() {
  if (await sendChat(app, 'Show my corrective actions')) { state.sent = true; render(); }
}

async function displayMode(mode) {
  const applied = await setDisplayMode(app, mode);
  if (applied) { state.ctx = { ...(state.ctx || {}), displayMode: applied }; render(); }
}

// The equipment chosen in the card: kept until Confirm, which writes it (Confirm triage refuses a triage without one).
function pickEquipment(label) {
  if (state.busy || !EQUIPMENT.includes(label)) return;
  state.equipment = label; state.outcome = null; render();
}

const on = { app, confirm: confirmTriage, pickArea, pickEquipment, showActions, displayMode };

app.ontoolinput = (params) => {
  state.toolInput = params?.arguments ?? {};
  if (state.data && !state.data.observationId) { state.data.observationId = str(state.toolInput.ObservationId); loadDetails(state.data.areaId); }
  render();
};
app.ontoolresult = (result) => {
  if (result?.isError) {
    const t = (result.content || []).find(c => c && c.type === 'text');
    state.error = t ? t.text : 'The triage proposal could not be prepared.';
    render();
    return;
  }
  let out = result?.structuredContent;
  if (!out || Object.keys(out).length === 0) {
    const t = (result?.content || []).find(c => c && c.type === 'text');
    if (t) { try { out = JSON.parse(t.text); } catch { out = null; } }
  }
  state.data = readProposal(out, state.toolInput);
  state.error = state.data ? null : 'No triage proposal received.';
  render();
  if (state.data && !state.data.details) loadDetails(state.data.areaId);
};
// Follow theme, style and display mode changes without a reload.
app.onhostcontextchanged = (ctx) => { state.ctx = { ...(state.ctx || {}), ...ctx }; render(); };
app.onteardown = () => ({});
if (window.matchMedia) {
  window.matchMedia('(prefers-color-scheme: dark)').addEventListener?.('change', () => { if (!state.ctx?.theme) render(); });
}

render();
await app.connect();
state.ctx = app.getHostContext() || null;
render();
