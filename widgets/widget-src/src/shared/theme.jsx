// Shared Zava Safety Fluent theme and small helpers for the three Copilot widgets (triage card, Report observation,
// My corrective actions). Each widget is bundled with this file into its own self-contained HTML (build.mjs).
import React from 'react';
import { createLightTheme, createDarkTheme, makeStyles, tokens, Badge } from '@fluentui/react-components';
import { Warning16Filled } from '@fluentui/react-icons';

// ---------- data helpers ----------
export function str(v) { return (v == null || String(v).trim() === '') ? null : String(v).trim(); }
export function int(v) { const n = parseInt(v, 10); return isFinite(n) ? n : null; }
export function bool(v) { return v === true || String(v ?? '').toLowerCase() === 'true'; }
// ---------- localization ----------
// Dates and numbers follow the host context (MCP Apps hostContext.locale and hostContext.timeZone), then the browser,
// then en-GB. UI text and data labels stay in English. applyLocale runs on every render (buildTheme), so a host context
// change re-formats the widget. window.__zavaHostContext keeps the last context for the host capability checks.
const FALLBACK_LOCALE = 'en-GB';
let LOC = { locale: FALLBACK_LOCALE, timeZone: undefined };
function validLocale(l) { try { return l && Intl.DateTimeFormat.supportedLocalesOf([l]).length ? l : null; } catch { return null; } }
function validZone(z) { try { if (!z) return null; new Intl.DateTimeFormat('en', { timeZone: z }); return z; } catch { return null; } }
export function applyLocale(ctx) {
  const browser = typeof navigator !== 'undefined' ? navigator.language : null;
  const browserZone = (() => { try { return Intl.DateTimeFormat().resolvedOptions().timeZone; } catch { return undefined; } })();
  LOC = {
    locale: validLocale(ctx?.locale) || validLocale(browser) || FALLBACK_LOCALE,
    timeZone: validZone(ctx?.timeZone) || browserZone || undefined,
  };
  if (typeof window !== 'undefined') window.__zavaHostContext = { ...(ctx || {}), _resolved: LOC };
  return LOC;
}
export function currentLocale() { return LOC; }
// A date-only value (due date, stored as UTC midnight) is shown as that calendar day, so it is read in UTC.
// With local = true (the day of an event date and time) the day is read in the user's time zone.
export function fmtDate(v, local = false) {
  const s = str(v); if (!s) return null;
  const d = new Date(s); if (isNaN(d.getTime())) return s;
  return new Intl.DateTimeFormat(LOC.locale, { day: 'numeric', month: 'short', year: 'numeric', timeZone: local ? LOC.timeZone : 'UTC' }).format(d);
}
// A date and time (event, completion) is shown in the user's time zone.
export function fmtDateTime(v) {
  const s = str(v); if (!s) return null;
  const d = new Date(s); if (isNaN(d.getTime())) return s;
  return new Intl.DateTimeFormat(LOC.locale, { day: 'numeric', month: 'short', year: 'numeric', hour: '2-digit', minute: '2-digit', timeZone: LOC.timeZone }).format(d);
}
// <input type="datetime-local"> values in the user's time zone: ISO (UTC) -> "YYYY-MM-DDTHH:mm" and back.
function zoneParts(ms, tz) {
  const o = {}; new Intl.DateTimeFormat('en-US', { timeZone: tz, hourCycle: 'h23', year: 'numeric', month: '2-digit', day: '2-digit', hour: '2-digit', minute: '2-digit', second: '2-digit' })
    .formatToParts(new Date(ms)).forEach(p => { o[p.type] = p.value; });
  return o;
}
function zoneOffset(ms, tz) { const o = zoneParts(ms, tz); return Date.UTC(+o.year, +o.month - 1, +o.day, +o.hour % 24, +o.minute, +o.second) - Math.floor(ms / 1000) * 1000; }
export function toZonedInput(iso) {
  const s = str(iso); if (!s) return '';
  const d = new Date(s); if (isNaN(d.getTime())) return '';
  const o = zoneParts(d.getTime(), LOC.timeZone);
  return o.year + '-' + o.month + '-' + o.day + 'T' + String(+o.hour % 24).padStart(2, '0') + ':' + o.minute;
}
export function fromZonedInput(local) {
  const m = /^(\d{4})-(\d{2})-(\d{2})T(\d{2}):(\d{2})/.exec(local || ''); if (!m) return null;
  const wall = Date.UTC(+m[1], +m[2] - 1, +m[3], +m[4], +m[5]);
  let t = wall - zoneOffset(wall, LOC.timeZone); t = wall - zoneOffset(t, LOC.timeZone);
  return new Date(t).toISOString();
}
export function fmtNum(v) {
  const n = Number(v); if (v == null || v === '' || !isFinite(n)) return v == null ? '' : String(v);
  return new Intl.NumberFormat(LOC.locale).format(n);
}
export function parseArray(v) {
  let arr = v;
  if (typeof v === 'string') { try { arr = JSON.parse(v); } catch { arr = []; } }
  return Array.isArray(arr) ? arr : [];
}
// The output of a Custom API or Power Fx tool: structuredContent, or the JSON text in content[0].
export function readOutput(result) {
  let sc = result?.structuredContent;
  if (!sc || Object.keys(sc).length === 0) {
    const t = (result?.content || []).find(c => c && c.type === 'text');
    if (t) { try { sc = JSON.parse(t.text); } catch { sc = null; } }
  }
  return sc && typeof sc === 'object' ? sc : null;
}
export function errorText(result, fallback) {
  const t = (result?.content || []).find(c => c && c.type === 'text');
  return refusalText(t ? t.text : fallback);
}

// The message a refused tool call shows: the server's own message (a Power Fx function wraps it in "... failed with
// error Error: <message>"); when only a generic message came back, the hint to check the required fields is added.
const GENERIC = /^(the server refused the request|the call failed|an unexpected error occurred|something went wrong|internal server error|unexpected error|error)\.?$/i;
export function refusalText(raw) {
  let text = String(raw || '').trim();
  const fx = text.match(/failed with error (?:Error: )?([\s\S]+)$/i);
  if (fx) text = fx[1].trim();
  if (!text || GENERIC.test(text)) return (text || 'The request was refused.').replace(/\.?$/, '.') + ' Check the required fields and try again.';
  return text;
}

// ---------- Zava brand ----------
// Brand ramp built from the Zava Safety colour #0E6B5C (assets/zava-theme.xml) at step 80, darker towards 10,
// lighter towards 160. Light and dark themes come from createLightTheme and createDarkTheme.
const ZAVA_BRAND = {
  10: '#041613', 20: '#05221D', 30: '#072E28', 40: '#083A32', 50: '#0A473D', 60: '#0B5347', 70: '#0D5F52', 80: '#0E6B5C',
  90: '#318174', 100: '#509388', 110: '#6DA59C', 120: '#89B6AF', 130: '#A4C7C1', 140: '#BFD8D4', 150: '#D9E8E5', 160: '#F3F8F7',
};
// Focus ring and links take the brand colour. In dark, the lighter brand steps keep the contrast (Fluent guidance).
const ZAVA_LIGHT = { ...createLightTheme(ZAVA_BRAND), colorStrokeFocus2: ZAVA_BRAND[80] };
const ZAVA_DARK = {
  ...createDarkTheme(ZAVA_BRAND),
  colorBrandForeground1: ZAVA_BRAND[110], colorBrandForeground2: ZAVA_BRAND[120],
  colorBrandForegroundLink: ZAVA_BRAND[110], colorBrandForegroundLinkHover: ZAVA_BRAND[120],
  colorStrokeFocus2: ZAVA_BRAND[110],
};

// MCP Apps host variables mapped onto the Fluent tokens they stand for. Only neutral surfaces, text, strokes,
// font family and radius. Host styles never override the brand tokens, the status colours or the risk tints.
const HOST_VAR_TO_TOKEN = {
  '--color-background-primary': 'colorNeutralBackground1',
  '--color-background-secondary': 'colorNeutralBackground2',
  '--color-background-tertiary': 'colorNeutralBackground3',
  '--color-text-primary': 'colorNeutralForeground1',
  '--color-text-secondary': 'colorNeutralForeground2',
  '--color-text-tertiary': 'colorNeutralForeground3',
  '--color-border-primary': 'colorNeutralStroke1',
  '--color-border-secondary': 'colorNeutralStroke2',
  '--font-sans': 'fontFamilyBase',
  '--border-radius-md': 'borderRadiusMedium',
  '--border-radius-lg': 'borderRadiusLarge',
};
function systemTheme() {
  return window.matchMedia && window.matchMedia('(prefers-color-scheme: dark)').matches ? 'dark' : 'light';
}
export function buildTheme(ctx) {
  applyLocale(ctx);
  const mode = ctx?.theme === 'dark' || ctx?.theme === 'light' ? ctx.theme : systemTheme();
  const base = mode === 'dark' ? ZAVA_DARK : ZAVA_LIGHT;
  const vars = ctx?.styles?.variables || {};
  const over = {};
  for (const [k, t] of Object.entries(HOST_VAR_TO_TOKEN)) { if (typeof vars[k] === 'string' && vars[k].trim()) over[t] = vars[k].trim(); }
  return { mode, theme: Object.keys(over).length ? { ...base, ...over } : base };
}

// ---------- shared styles (Fluent tokens only) ----------
export const useShared = makeStyles({
  page: { padding: tokens.spacingHorizontalXS, backgroundColor: 'transparent' },
  card: { width: '100%', maxWidth: '100%', boxSizing: 'border-box', padding: tokens.spacingHorizontalL, rowGap: tokens.spacingVerticalM },
  header: { display: 'flex', flexWrap: 'wrap', alignItems: 'flex-start', justifyContent: 'space-between', columnGap: tokens.spacingHorizontalM, rowGap: tokens.spacingVerticalXS },
  titleBlock: { display: 'flex', flexDirection: 'column', rowGap: tokens.spacingVerticalXS, minWidth: 0, flexGrow: 1, flexBasis: '200px' },
  headerSide: { display: 'flex', alignItems: 'center', flexWrap: 'wrap', gap: tokens.spacingHorizontalS },
  title: { overflowWrap: 'anywhere' },
  chips: { display: 'flex', flexWrap: 'wrap', gap: tokens.spacingHorizontalXS },
  chip: { fontWeight: tokens.fontWeightRegular },
  section: { display: 'flex', flexDirection: 'column', rowGap: tokens.spacingVerticalXS },
  secondary: { color: tokens.colorNeutralForeground2 },
  caption: { color: tokens.colorNeutralForeground3 },
  bars: { display: 'flex', flexDirection: 'column', rowGap: tokens.spacingVerticalS },
  list: { listStyleType: 'none', margin: 0, padding: 0, display: 'flex', flexDirection: 'column' },
  item: {
    display: 'flex', flexWrap: 'wrap', alignItems: 'center', justifyContent: 'space-between',
    columnGap: tokens.spacingHorizontalS, rowGap: tokens.spacingVerticalXXS,
    paddingTop: tokens.spacingVerticalS, paddingBottom: tokens.spacingVerticalS,
    borderBottom: `${tokens.strokeWidthThin} solid ${tokens.colorNeutralStroke2}`,
    ':last-child': { borderBottom: 'none' },
  },
  itemText: { display: 'flex', flexDirection: 'column', minWidth: 0, flexGrow: 1, flexBasis: '180px' },
  actions: { display: 'flex', flexWrap: 'wrap', alignItems: 'center', gap: tokens.spacingHorizontalS },
  riskBadge: { fontWeight: tokens.fontWeightSemibold },
  form: { display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(220px, 1fr))', columnGap: tokens.spacingHorizontalL, rowGap: tokens.spacingVerticalM },
  wide: { gridColumn: '1 / -1' },
});

// Risk level badges: Fluent v9 Badge status colours, no custom colour or border. High and Critical carry a
// warning icon so the level is not told by colour alone.
const RISK_BADGE = {
  low: { color: 'success', appearance: 'tint' },
  medium: { color: 'warning', appearance: 'tint' },
  high: { color: 'severe', appearance: 'tint', icon: true },
  critical: { color: 'danger', appearance: 'filled', icon: true },
};
const NO_RISK_BADGE = { color: 'informative', appearance: 'tint' };

export function RiskBadge({ level, size = 'medium', empty = 'Not assessed' }) {
  const s = useShared();
  const k = (str(level) || '').toLowerCase();
  const text = str(level) || empty;
  const b = RISK_BADGE[k] || NO_RISK_BADGE;
  return (
    <Badge appearance={b.appearance} color={b.color} shape="rounded" size={size} className={s.riskBadge}
      icon={b.icon ? <Warning16Filled aria-hidden="true" /> : undefined} aria-label={'Risk level: ' + text}>{text}</Badge>
  );
}
