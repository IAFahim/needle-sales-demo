import chromium from '@sparticuz/chromium';
import puppeteer from 'puppeteer-core';
import fs from 'fs'; import path from 'path';
const [,, file, out] = process.argv;
const here = path.dirname(new URL(import.meta.url).pathname);
const html = fs.readFileSync(file, 'utf8');
const m = html.match(/<pre class='mermaid'>([\s\S]*?)<\/pre>/);
const page_html = `<!doctype html><html><head><meta charset="utf-8"></head><body style="background:#333"><pre class="mermaid">${m[1]}</pre>
<script type="module">import mermaid from 'http://local/mermaid.esm.min.mjs'; mermaid.initialize({startOnLoad:false, state:{useMaxWidth:false}}); await mermaid.run(); document.title='done';</script></body></html>`;
const browser = await puppeteer.launch({ args: [...chromium.args, '--no-proxy-server'], executablePath: await chromium.executablePath(), headless: true, protocolTimeout: 120000, defaultViewport: { width: 16000, height: 4000 } });
const page = await browser.newPage();
await page.setRequestInterception(true);
page.on('request', req => {
  const u = req.url();
  if (u === 'http://local/page.html') return req.respond({ status: 200, contentType: 'text/html', body: page_html });
  if (u.startsWith('http://local/')) return req.respond({ status: 200, contentType: 'text/javascript', body: fs.readFileSync(path.join(here, 'node_modules/mermaid/dist', u.slice('http://local/'.length))) });
  return req.respond({ status: 404, body: '' });
});
page.on('pageerror', e => console.log('pageerror', e.message));
await page.goto('http://local/page.html');
await page.waitForFunction(() => document.title === 'done', { timeout: 90000 });
const el = await page.$('pre.mermaid svg');
const box = await el.boundingBox(); console.log(JSON.stringify(box));
const N = Math.ceil((box.width + 40) / 7000); const W = Math.ceil((box.width + 40) / N) + 200; const H = Math.ceil(box.height) + 40;
await page.evaluate((N, W, H, bw) => {
  const svg = document.querySelector('pre.mermaid svg'); const holder = document.createElement('div'); holder.id = 'strips';
  for (let i = 0; i < N; i++) { const d = document.createElement('div'); d.style.cssText = `width:${W}px;height:${H}px;overflow:hidden;position:relative;border-bottom:${i<N-1?'6px solid #888':'0'}`;
    const c = svg.cloneNode(true); c.style.cssText = `position:absolute;left:${-Math.max(0, Math.min(i*(W-200), bw+40-W))}px;top:0`; d.appendChild(c); holder.appendChild(d); }
  document.body.innerHTML = ''; document.body.style.margin = '0'; document.body.appendChild(holder);
}, N, W, H, box.width);
await page.setViewport({ width: W, height: N * (H + 6), deviceScaleFactor: 1 });
await (await page.$('#strips')).screenshot({ path: out });
await browser.close();
