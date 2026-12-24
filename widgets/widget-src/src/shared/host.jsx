// Shared MCP Apps host helpers for the Zava Safety widgets: server tool calls, model context, display mode
// (Expand to the side pane and back), "Open in app" links and chat messages.
// Every host call is recorded in window.__zavaHost ({call, at, status, detail}) so a test can read from the widget
// frame what the host accepted or refused.
import React from 'react';
import { Button, Link, tokens } from '@fluentui/react-components';
import { readOutput, errorText, refusalText, str } from './theme.jsx';

function record(call, status, detail) {
  const log = (window.__zavaHost = window.__zavaHost || []);
  log.push({ call, at: new Date().toISOString(), status, detail });
}

export function capabilities(app) {
  try { return (app.getHostCapabilities && app.getHostCapabilities()) || {}; } catch { return {}; }
}

// Calls a tool of the app MCP server. Returns { ok, out, text }: out is the tool output object when ok,
// text the error message otherwise.
export async function callTool(app, name, args) {
  try {
    const result = await app.callServerTool({ name, arguments: args });
    if (result?.isError) {
      const text = errorText(result, 'The server refused the request.');
      record('callServerTool ' + name, 'tool error', text);
      return { ok: false, text };
    }
    const out = readOutput(result);
    record('callServerTool ' + name, out ? 'ok' : 'no output', out ? Object.keys(out).join(',') : '');
    return out ? { ok: true, out } : { ok: false, text: 'No data received.' };
  } catch (e) {
    const text = refusalText((e && e.message) || 'The call failed.');
    record('callServerTool ' + name, 'exception', text);
    return { ok: false, text };
  }
}

// One line for the model, when the host supports updateModelContext.
export async function tellModel(app, text) {
  if (!capabilities(app).updateModelContext) { record('updateModelContext', 'skipped: not supported by the host', text); return; }
  try {
    await app.updateModelContext({ content: [{ type: 'text', text }] });
    record('updateModelContext', 'sent', text);
  } catch (e) {
    record('updateModelContext', 'error', (e && e.message) || 'unknown');
  }
}

// Sends a chat message as the user (ui/message). Returns true when the host accepted it.
export async function sendChat(app, text) {
  if (!capabilities(app).message) { record('sendMessage', 'skipped: not supported by the host', text); return false; }
  try {
    const r = await app.sendMessage({ role: 'user', content: [{ type: 'text', text }] });
    record('sendMessage', r?.isError ? 'refused' : 'sent', text);
    return !r?.isError;
  } catch (e) {
    record('sendMessage', 'error', (e && e.message) || 'unknown');
    return false;
  }
}

// Model-driven app record URL from the base URL (environment variable zava_AppRecordBaseUrl).
export function recordUrl(baseUrl, table, id) {
  const b = str(baseUrl); const i = str(id);
  if (!b || !i) return null;
  return b + (b.includes('?') ? '&' : '?') + 'pagetype=entityrecord&etn=' + encodeURIComponent(table) + '&id=' + encodeURIComponent(i);
}

export async function openLink(app, url) {
  if (!url) return;
  if (!capabilities(app).openLinks) { record('openLink', 'skipped: not supported by the host', url); return; }
  try {
    const r = await app.openLink({ url });
    record('openLink', r?.isError ? 'refused' : 'opened', url);
  } catch (e) {
    record('openLink', 'error', (e && e.message) || 'unknown');
  }
}

// Custom actions to the model-driven app (Learn: "Customize Microsoft 365 Copilot chat", MCP apps): posted only
// when an ancestor frame is a Dynamics 365 origin, that is when the card runs in the app's Copilot panel. Posted to
// window.top (the app page, where the Zava web resource listens) and window.parent.parent (as in the Learn sample).
// Outside the app nothing is posted and the card keeps openLink.
export function inPowerApps() {
  try {
    const a = window.location.ancestorOrigins;
    return !!a && Array.from(a).some(o => /^https:\/\/[a-z0-9-]+\.crm\d*\.dynamics\.com$/i.test(o));
  } catch { return false; }
}

export function postHostAction(action, actionData) {
  if (!inPowerApps()) { record('hostAction ' + action, 'skipped: not in a model-driven app', ''); return false; }
  const msg = { eventName: 'powerapps.copilot.chat.action', action, actionData };
  const targets = [];
  try { if (window.top && window.top !== window) targets.push(window.top); } catch { /* cross-origin top can still receive */ }
  try { if (window.parent && window.parent.parent && window.parent.parent !== window.parent && window.parent.parent !== window.top) targets.push(window.parent.parent); } catch { /* ignore */ }
  let n = 0;
  for (const t of targets) { try { t.postMessage(msg, '*'); n++; } catch { /* try the next one */ } }
  record('hostAction ' + action, n ? 'posted to ' + n + ' window(s)' : 'no target', JSON.stringify(actionData));
  return n > 0;
}

// In the app: a Zava observation opens in a side pane (Zava.OpenObservation), another Zava record through the
// built-in MS.PA.CopilotChat.OpenRecord (the app opens Zava tables in a side pane too). Elsewhere: openLink.
function openRecord(app, url, table, id) {
  if (table && id && inPowerApps()) {
    const ok = table === 'zava_observation'
      ? postHostAction('Zava.OpenObservation', { observationId: id })
      : postHostAction('MS.PA.CopilotChat.OpenRecord', { entity: table, recordId: id });
    if (ok) return;
  }
  openLink(app, url);
}

export function OpenInApp({ app, url, label = 'Open in app', table, id }) {
  const inApp = !!(table && id) && inPowerApps();
  if (!inApp && (!url || !capabilities(app).openLinks)) return null;
  return (
    <Link as="button" inline={false} onClick={() => openRecord(app, url, table, id)} style={{ fontSize: tokens.fontSizeBase200 }}>
      {label}
    </Link>
  );
}

// Display mode: the host lists the modes it offers in the host context (Microsoft 365 Copilot: inline and
// fullscreen, fullscreen being a side pane). Returns the mode the host applied, or null.
export async function setDisplayMode(app, mode) {
  try {
    const r = await app.requestDisplayMode({ mode });
    record('requestDisplayMode ' + mode, 'host applied ' + (r?.mode ?? 'nothing'), '');
    return r?.mode ?? null;
  } catch (e) {
    record('requestDisplayMode ' + mode, 'error', (e && e.message) || 'unknown');
    return null;
  }
}

// "Expand" in inline mode, "Back to inline" in fullscreen. Hidden when the host does not offer fullscreen.
export function DisplayModeButton({ ctx, onChange }) {
  const modes = Array.isArray(ctx?.availableDisplayModes) ? ctx.availableDisplayModes : [];
  const current = ctx?.displayMode || 'inline';
  if (current === 'fullscreen') {
    return <Button size="small" appearance="subtle" onClick={() => onChange('inline')}>Back to inline</Button>;
  }
  if (!modes.includes('fullscreen')) return null;
  return <Button size="small" appearance="subtle" onClick={() => onChange('fullscreen')}>Expand</Button>;
}
