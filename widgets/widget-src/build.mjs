// Builds the Zava Safety widgets, each into one self-contained HTML file in ../ (React, Fluent UI v9 and the MCP
// Apps SDK bundled inline, no CDN, no external font or script). Usage: npm install, then npm run build
// (all widgets) or node build.mjs triage|report|actions.
import { build } from 'esbuild';
import { writeFileSync, statSync, existsSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
import path from 'node:path';

const here = path.dirname(fileURLToPath(import.meta.url));
const WIDGETS = {
  triage: { entry: 'triage.jsx', out: 'triage-widget.html', title: 'Zava Safety triage card' },
  report: { entry: 'report.jsx', out: 'report-observation-widget.html', title: 'Zava Safety report observation' },
  actions: { entry: 'actions.jsx', out: 'my-corrective-actions-widget.html', title: 'Zava Safety my corrective actions' },
};
const wanted = process.argv.slice(2).length ? process.argv.slice(2) : Object.keys(WIDGETS);

for (const key of wanted) {
  const w = WIDGETS[key];
  if (!w) throw new Error('Unknown widget ' + key);
  if (!existsSync(path.join(here, 'src', w.entry))) { console.log(`${w.out}: skipped, src/${w.entry} not written yet`); continue; }
  const out = path.resolve(here, '..', w.out);
  const before = existsSync(out) ? statSync(out).size : 0;
  const result = await build({
    entryPoints: [path.join(here, 'src', w.entry)],
    bundle: true,
    minify: true,
    format: 'esm',
    target: 'es2022',
    platform: 'browser',
    jsx: 'automatic',
    legalComments: 'eof',
    charset: 'utf8',
    define: { 'process.env.NODE_ENV': '"production"' },
    write: false,
    logLevel: 'warning',
  });

  // Keep the bundle from closing the script element early.
  const js = result.outputFiles[0].text.replace(/<\/script/gi, '<\\/script');

  let html = `<!DOCTYPE html>
<html lang="en">
<head>
<meta charset="UTF-8">
<meta name="viewport" content="width=device-width, initial-scale=1.0">
<title>${w.title}</title>
<style>html,body{margin:0;padding:0;background:transparent;overflow-x:hidden}#widget-root{width:100%}</style>
</head>
<body>
<div id="widget-root"></div>
<script type="module">
${js}
</script>
</body>
</html>
`;

  // Real external references only (a script src, a stylesheet link, an @import of a URL or file, a font URL).
  // Bare strings such as "@import" inside the CSS-in-JS engine are not references.
  const m = html.match(/<script[^>]+\bsrc=|<link[^>]+\bhref=|@import\s+(url\(|["'])|url\(\s*["']?https?:|https?:\/\/[^"'\s)]*\.(js|mjs|css|woff2?|ttf)\b/i);
  if (m) {
    console.log('match:', JSON.stringify(html.slice(Math.max(0, m.index - 80), m.index + 120)));
    throw new Error(`${w.out} references an external script, stylesheet or font.`);
  }
  if (html.includes('TODO_')) console.log(`${w.out}: WARNING, a tool name is still a TODO placeholder (src/shared/tools.js)`);
  // The MCP Apps SDK carries a doc string naming one host's content domain as an example; replace it with a neutral
  // example domain so the built widget names no host.
  html = html.replace(/\{hash\}\.[a-z]+mcpcontent\.com/g, '{hash}.mcpcontent.example.com');
  writeFileSync(out, html);
  console.log(`${w.out}: ${before} bytes before, ${statSync(out).size} bytes after`);
}
