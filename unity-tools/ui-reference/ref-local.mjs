// Oryginał v271 uruchomiony lokalnie z kopii (capture-v271.mjs), bez sieci.
// Użycie: node ref-local.mjs <ref-dir> <out-dir> '<kroki JSON>'
//   kroki: ["tap","#id"] ["js","kod"] ["wait",ms] ["shot","nazwa"] ["swipe",x1,y1,x2,y2]
// <ref-dir>/mirror = kopia strony; opcjonalnie <ref-dir>/media-map.json {url: plik} dla filmów/dźwięków.
import {chromium} from 'playwright';
import fs from 'node:fs';
import path from 'node:path';

const [refDir, outDir, stepsJson] = process.argv.slice(2);
const MIRROR = path.join(refDir, 'mirror');
const BASE = 'https://braxhorn-p0-preview.wawerpatryk89.chatgpt.site';
const mediaMap = fs.existsSync(path.join(refDir, 'media-map.json')) ? JSON.parse(fs.readFileSync(path.join(refDir, 'media-map.json'), 'utf8')) : {};
fs.mkdirSync(outDir, {recursive: true});
const TYPES = {'.html': 'text/html', '.js': 'text/javascript', '.mjs': 'text/javascript', '.css': 'text/css', '.json': 'application/json', '.webp': 'image/webp', '.png': 'image/png', '.jpg': 'image/jpeg', '.jpeg': 'image/jpeg', '.svg': 'image/svg+xml', '.ttf': 'font/ttf', '.woff2': 'font/woff2', '.woff': 'font/woff', '.mp4': 'video/mp4', '.mp3': 'audio/mpeg', '.wav': 'audio/wav', '.webmanifest': 'application/manifest+json', '.gz': 'application/gzip'};
const GUEST = {player: {id: 'guest-local', name: 'GRACZ', avatar: '/assets/avatar-male.jpg', language: 'pl', authenticated: false, isOwner: false, hasPassword: false}, authenticated: false};
const missing = new Set();
// Typy i kodowanie odpowiedzi takie jak na stronie właściciela (mirror-index.json z capture-v271.mjs).
const meta = {};
if (fs.existsSync(path.join(refDir, 'mirror-index.json'))) for (const [u, m] of Object.entries(JSON.parse(fs.readFileSync(path.join(refDir, 'mirror-index.json'), 'utf8')))) { const url = new URL(u); meta[decodeURIComponent(url.pathname) + url.search] = m; meta[decodeURIComponent(url.pathname)] = meta[decodeURIComponent(url.pathname)] || m; }
const answer = (route, p, search, file, fallbackType) => {
  const m = meta[p + search] || meta[p] || {}; let body = fs.readFileSync(file);
  if (file.endsWith('index.html') && process.env.NO_ADVENTURE !== '0') body = Buffer.from(body.toString('utf8').replace(/<button id="adventureMode"[\s\S]*?<\/button>/, ''));
  const headers = {}; if (m.encoding === 'gzip' && body[0] === 0x1f && body[1] === 0x8b) headers['content-encoding'] = 'gzip';
  return route.fulfill({status: 200, contentType: m.ct || fallbackType || 'application/octet-stream', headers, body});
};

// CHROME=1: Google Chrome (H.264 + WebGL) - potrzebny do prawdziwej walki oryginału.
const ARGS = ['--autoplay-policy=no-user-gesture-required', '--use-gl=angle', '--use-angle=swiftshader', '--enable-unsafe-swiftshader', '--ignore-gpu-blocklist'];
const browser = await chromium.launch(process.env.CHROME ? {channel: 'chrome', args: ARGS} : {args: ['--autoplay-policy=no-user-gesture-required']});
const ctx = await browser.newContext({viewport: {width: 915, height: 412}, deviceScaleFactor: +(process.env.DSF || 1), isMobile: true, hasTouch: true, locale: 'pl-PL'});
await ctx.route('**/*', async route => {
  const url = new URL(route.request().url());
  if (url.origin !== BASE) return route.abort();
  const p = decodeURIComponent(url.pathname);
  if (mediaMap[p] && fs.existsSync(mediaMap[p])) return route.fulfill({status: 200, contentType: TYPES[path.extname(p)] || 'application/octet-stream', body: fs.readFileSync(mediaMap[p])});
  if (p.startsWith('/api/')) {
    if (p === '/api/account') return route.fulfill({status: 200, contentType: 'application/json', body: JSON.stringify(GUEST)});
    const f = path.join(MIRROR, '_api', p + (url.search ? '__' + url.search.slice(1).replace(/[^a-zA-Z0-9=&._-]/g, '_') : '') + '.json');
    if (fs.existsSync(f)) return answer(route, p, url.search, f, TYPES[path.extname(p)] || 'application/json');
    missing.add(p);
    return route.fulfill({status: 200, contentType: 'application/json', body: '{}'});
  }
  let f = path.join(MIRROR, (p.endsWith('/') ? p + 'index.html' : p).replace(/[:"<>|*?\r\n]/g, '_'));
  if (fs.existsSync(f) && fs.statSync(f).isFile()) return answer(route, p, url.search, f, TYPES[path.extname(f)]);
  missing.add(p);
  return route.fulfill({status: 404, body: ''});
});
const page = await ctx.newPage();
const errors = [];
page.on('pageerror', e => errors.push(e.message));
await page.goto(BASE + '/', {waitUntil: 'load'});
await page.waitForTimeout(2500);
for (const [op, a, b, c, d] of JSON.parse(stepsJson)) {
  try {
    if (op === 'tap') await page.click(a, {timeout: 4000}).catch(() => page.evaluate(s => document.querySelector(s)?.click(), a));
    else if (op === 'js') console.log('JS', JSON.stringify(await page.evaluate(a)));
    else if (op === 'wait') await page.waitForTimeout(a);
    else if (op === 'hold') { const r = await page.evaluate(sel => { const b = document.querySelector(sel).getBoundingClientRect(); return [b.left + b.width / 2, b.top + b.height / 2]; }, a); await page.mouse.move(r[0], r[1]); await page.mouse.down(); await page.waitForTimeout(b || 800); await page.mouse.up(); }
    else if (op === 'swipe') { await page.mouse.move(a, b); await page.mouse.down(); await page.mouse.move(c, d, {steps: 12}); await page.mouse.up(); }
    else if (op === 'shot') {
      await page.screenshot({path: path.join(outDir, a + '.png')});
      const vis = await page.evaluate(() => [...document.querySelectorAll('button,[role=button],[role=tab],input,h1,h2,h3')].filter(e => { const r = e.getBoundingClientRect(), s = getComputedStyle(e); return r.width > 3 && r.height > 3 && s.visibility !== 'hidden' && s.display !== 'none' && r.bottom > 0 && r.top < innerHeight && r.right > 0 && r.left < innerWidth; }).map(e => { const r = e.getBoundingClientRect(); return `${e.tagName.toLowerCase()}#${e.id} "${(e.innerText || e.getAttribute('aria-label') || '').trim().replace(/\s+/g, ' ').slice(0, 40)}" ${Math.round(r.left)},${Math.round(r.top)} ${Math.round(r.width)}x${Math.round(r.height)}`; }));
      fs.writeFileSync(path.join(outDir, a + '.txt'), vis.join('\n'));
      console.log('SHOT', a, '\n  ' + vis.join('\n  '));
    }
  } catch (e) { console.log('STEP', op, a, 'ERR', e.message.split('\n')[0]); }
}
if (missing.size) console.log('MISSING', [...missing].slice(0, 30).join(' '));
if (errors.length) console.log('PAGEERR', errors.slice(0, 5).join(' | '));
await browser.close();
