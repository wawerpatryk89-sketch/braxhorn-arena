// Skórka interfejsu 1:1 z ORYGINALNEJ gry v271 dla Unity.
// Oryginał (kopia lokalna albo strona właściciela) jest otwierany w przeglądarce, z jedną zmianą
// zleconą przez właściciela: bez karty trybu przygodowego. Każdy stan ekranu zapisujemy jako pełny
// obraz złożony przez przeglądarkę (piksel w piksel jak oryginał, bez różnic mieszania kolorów),
// małe zmienne fragmenty jako nieprzezroczyste łaty, a do tego obszary dotyku i pola tekstowe.
//
// Użycie: node skin-export.mjs <ref-dir|-> <out-dir>
//   <ref-dir> = katalog z mirror/ (capture-v271.mjs), praca bez sieci
//   -         = strona właściciela (CI)
// Wynik: <out-dir>/index.json + <out-dir>/<W>x<H>/manifest.json + obrazy.
import {chromium} from 'playwright';
import fs from 'node:fs';
import path from 'node:path';

const [refArg, outArg] = process.argv.slice(2);
const OUT = path.resolve(outArg || 'skin');
const BASE = 'https://braxhorn-p0-preview.wawerpatryk89.chatgpt.site';
const LOCAL = refArg && refArg !== '-' ? path.resolve(refArg) : null;
const DSF = +(process.env.SKIN_DSF || 3);
const VIEWPORTS = (process.env.SKIN_VIEWPORTS || '915x412').split(',').map(v => v.split('x').map(Number));
const JPEG = +(process.env.SKIN_JPEG || 92);
const STRIP = html => html.replace(/<button id="adventureMode"[\s\S]*?<\/button>/, ''); // bez trybu przygodowego

const TYPES = {'.html': 'text/html', '.js': 'text/javascript', '.css': 'text/css', '.json': 'application/json', '.webp': 'image/webp', '.png': 'image/png', '.jpg': 'image/jpeg', '.jpeg': 'image/jpeg', '.svg': 'image/svg+xml', '.ttf': 'font/ttf', '.woff2': 'font/woff2', '.mp4': 'video/mp4', '.mp3': 'audio/mpeg', '.webmanifest': 'application/manifest+json'};
const GUEST = {player: {id: 'guest-skin', name: 'GRACZ', avatar: 'male', language: 'pl', authenticated: false, isOwner: false, hasPassword: false}, authenticated: false};

async function routeLocal(ctx) {
  const mirror = path.join(LOCAL, 'mirror');
  const mediaMap = fs.existsSync(path.join(LOCAL, 'media-map.json')) ? JSON.parse(fs.readFileSync(path.join(LOCAL, 'media-map.json'), 'utf8')) : {};
  await ctx.route('**/*', async route => {
    const url = new URL(route.request().url());
    if (url.origin !== BASE) return route.abort();
    const p = decodeURIComponent(url.pathname);
    if (mediaMap[p] && fs.existsSync(mediaMap[p])) return route.fulfill({status: 200, contentType: TYPES[path.extname(p)] || 'application/octet-stream', body: fs.readFileSync(mediaMap[p])});
    if (p.startsWith('/api/')) {
      if (p === '/api/account') return route.fulfill({status: 200, contentType: 'application/json', body: JSON.stringify(GUEST)});
      const f = path.join(mirror, '_api', p + (url.search ? '__' + url.search.slice(1).replace(/[^a-zA-Z0-9=&._-]/g, '_') : '') + '.json');
      if (fs.existsSync(f)) return route.fulfill({status: 200, contentType: TYPES[path.extname(p)] || 'application/json', body: fs.readFileSync(f)});
      return route.fulfill({status: 200, contentType: 'application/json', body: '{}'});
    }
    const f = path.join(mirror, (p.endsWith('/') ? p + 'index.html' : p).replace(/[:"<>|*?\r\n]/g, '_'));
    if (!fs.existsSync(f) || !fs.statSync(f).isFile()) return route.fulfill({status: 404, body: ''});
    let body = fs.readFileSync(f);
    if (f.endsWith('index.html')) body = STRIP(body.toString('utf8'));
    return route.fulfill({status: 200, contentType: TYPES[path.extname(f)] || 'application/octet-stream', body});
  });
}

async function routeLive(ctx) {
  await ctx.route('**/api/account**', r => r.fulfill({status: 200, contentType: 'application/json', body: JSON.stringify(GUEST)}));
  await ctx.route(url => url.origin === BASE && (url.pathname === '/' || url.pathname === '/index.html'), async r => {
    const res = await r.fetch();
    r.fulfill({response: res, body: STRIP(await res.text())});
  });
}

const browser = await chromium.launch({args: ['--autoplay-policy=no-user-gesture-required']});
const index = {source: BASE, version: 271, viewports: []};

for (const [W, H] of VIEWPORTS) {
  const name = `${W}x${H}`, dir = path.join(OUT, name);
  fs.mkdirSync(dir, {recursive: true});
  const manifest = {source: BASE, version: 271, viewport: [W, H], scale: DSF, removedModes: ['adventureMode'], screens: {}};
  const ctx = await browser.newContext({viewport: {width: W, height: H}, deviceScaleFactor: DSF, isMobile: true, hasTouch: true, locale: 'pl-PL'});
  if (LOCAL) await routeLocal(ctx); else await routeLive(ctx);
  const page = await ctx.newPage();
  const errors = [];
  page.on('pageerror', e => errors.push(e.message));
  const wait = ms => page.waitForTimeout(ms);
  const vis = sel => page.evaluate(s => { const e = document.querySelector(s); if (!e) return false; const r = e.getBoundingClientRect(), st = getComputedStyle(e); return r.width > 2 && r.height > 2 && st.visibility !== 'hidden' && st.display !== 'none' && +st.opacity > 0.02; }, sel).catch(() => false);
  const tap = async (sel, ms = 2500) => { if (!(await vis(sel))) throw new Error('brak ' + sel); await page.click(sel, {timeout: 5000}).catch(() => page.evaluate(s => document.querySelector(s).click(), sel)); await wait(ms); };
  const round = r => r.map(v => Math.round(v * 100) / 100);
  const rect = sel => page.evaluate(s => { const e = document.querySelector(s); if (!e) return null; const r = e.getBoundingClientRect(); return [r.left, r.top, r.width, r.height]; }, sel).then(r => r && round(r));
  const style = (sel, pseudo) => page.evaluate(([s, ps]) => {
    const e = document.querySelector(s); if (!e) return null; const c = getComputedStyle(e, ps || null);
    return {font: c.fontFamily, size: parseFloat(c.fontSize), weight: +c.fontWeight || 400, italic: c.fontStyle === 'italic', color: c.color, letterSpacing: c.letterSpacing, align: c.textAlign, paddingLeft: parseFloat(c.paddingLeft), paddingRight: parseFloat(c.paddingRight)};
  }, [sel, pseudo]);
  let tagNo = 0;
  const css = async text => { const id = 'skin' + (++tagNo); await page.evaluate(([i, t]) => { const s = document.createElement('style'); s.id = i; s.textContent = t; document.head.appendChild(s); }, [id, text]); return id; };
  const uncss = id => page.evaluate(i => document.getElementById(i)?.remove(), id);
  const QUIET = '*,*::before,*::after{caret-color:transparent!important}';
  // Pełny stan ekranu (opcjonalnie z ukrytymi elementami, które Unity rysuje samo).
  async function full(file, hide = []) {
    const id = await css(QUIET + (hide.length ? hide.join(',') + '{visibility:hidden!important}' : ''));
    await wait(150);
    await page.screenshot({path: path.join(dir, file), type: 'jpeg', quality: JPEG});
    await uncss(id);
    return file;
  }
  // Nieprzezroczysta łata (fragment ekranu) - do zmiennych drobiazgów jak ikona dźwięku.
  async function patch(sel, file, pad = 6) {
    const r = await rect(sel); if (!r) throw new Error('brak ' + sel);
    const clip = {x: Math.max(0, r[0] - pad), y: Math.max(0, r[1] - pad)}; clip.width = Math.min(W, r[0] + r[2] + pad) - clip.x; clip.height = Math.min(H, r[1] + r[3] + pad) - clip.y;
    await page.screenshot({path: path.join(dir, file), type: 'png', clip});
    return {file, rect: round([clip.x, clip.y, clip.width, clip.height])};
  }
  // Przezroczysty element (np. przycisk na filmie) - tylko tam, gdzie pod spodem jest wideo.
  async function element(sel, file, pad = 14) {
    const r = await rect(sel); if (!r) throw new Error('brak ' + sel);
    const id = await css(QUIET + `html,body{background:transparent!important;background-image:none!important}body *{visibility:hidden!important}${sel},${sel} *{visibility:visible!important}`);
    await wait(80);
    const clip = {x: Math.max(0, r[0] - pad), y: Math.max(0, r[1] - pad)}; clip.width = Math.min(W, r[0] + r[2] + pad) - clip.x; clip.height = Math.min(H, r[1] + r[3] + pad) - clip.y;
    await page.screenshot({path: path.join(dir, file), omitBackground: true, clip});
    await uncss(id);
    return {file, rect: round([clip.x, clip.y, clip.width, clip.height])};
  }
  // Wszystkie widoczne przyciski ekranu (obszary dotyku w jednostkach CSS).
  const buttons = scope => page.evaluate(([sc, w, h]) => {
    const out = {}; let n = 0;
    for (const e of document.querySelectorAll(sc + ' button, ' + sc + ' [role=button], ' + sc + ' [role=tab]')) {
      const r = e.getBoundingClientRect(), s = getComputedStyle(e);
      if (r.width < 3 || r.height < 3 || s.visibility === 'hidden' || s.display === 'none' || +s.opacity < 0.05 || r.right < 0 || r.left > w || r.bottom < 0 || r.top > h) continue;
      let p = e, hidden = false; while (p && p !== document.body) { const ps = getComputedStyle(p); if (ps.display === 'none' || ps.visibility === 'hidden' || +ps.opacity < 0.05) { hidden = true; break; } p = p.parentElement; }
      if (hidden) continue;
      const key = e.id || (e.closest('[data-language-switch]') ? 'lang-' + (e.getAttribute('data-language') || e.getAttribute('aria-label') || n++) : 'btn' + n++);
      out[key] = {rect: [r.left, r.top, r.width, r.height].map(v => Math.round(v * 100) / 100), label: (e.getAttribute('aria-label') || e.innerText || '').trim().replace(/\s+/g, ' ').slice(0, 60)};
    }
    return out;
  }, [scope, W, H]);
  const save = () => fs.writeFileSync(path.join(dir, 'manifest.json'), JSON.stringify(manifest, null, 1));
  const focused = () => page.evaluate(() => document.querySelector('#matchSetup .mode-card-row > button.mode-focused')?.id);
  async function soundPatch(prefix) {
    await tap('#menuSound', 500); const off = await patch('#menuSound', prefix + '-sound-off.png'); await tap('#menuSound', 500);
    return off;
  }

  await page.goto(BASE + '/', {waitUntil: 'load', timeout: 90000});
  await wait(4500);

  // 1. EKRAN TYTUŁOWY
  manifest.screens.title = {background: await full('title.jpg'), soundOff: await soundPatch('title'), hits: await buttons('body')};
  save();

  // 2. LOGOWANIE
  await tap('#go', 3500);
  {
    const s = {};
    s.background = await full('login.jpg', ['#accountError', '#accountNick::placeholder', '#accountPassword::placeholder']);
    s.backgroundWithPlaceholders = await full('login-empty.jpg', ['#accountError']);
    s.inputs = {};
    for (const i of ['#accountNick', '#accountPassword']) s.inputs[i.slice(1)] = {rect: await rect(i), style: await style(i), placeholder: await page.$eval(i, e => e.placeholder), placeholderStyle: await style(i, '::placeholder'), password: await page.$eval(i, e => e.type === 'password'), maxLength: await page.$eval(i, e => e.maxLength)};
    s.error = {rect: await rect('#accountNote') || await rect('#accountError'), style: await style('#accountError')};
    s.soundOff = await soundPatch('login');
    s.hits = await buttons('body');
    manifest.screens.login = s; save();
  }

  // 3. FILM STARTOWY i 4. PRAWA AUTORSKIE
  await tap('#accountGuest', 1800);
  {
    const s = {video: 'start', fadeMs: 240, noticeMs: 4000};
    if (await vis('#startFilmSkip')) { s.skip = await element('#startFilmSkip', 'film-skip.png'); s.hits = await buttons('#startFilm'); }
    manifest.screens.film = s;
    await tap('#startFilmSkip', 1500);
    manifest.screens.copyright = {background: await full('copyright.jpg')};
    save();
  }
  for (let i = 0; i < 40 && !(await vis('#modePlay')); i++) await wait(500);
  await wait(1200);

  // 5. WYBÓR TRYBU - każdy stan karuzeli jako pełny obraz
  {
    const s = {order: [], states: [], transitionMs: 320, swipePx: 35};
    for (let i = 0; i < 20; i++) { const id = await focused(); if (s.order.includes(id)) break; s.order.push(id); await tap('#modeFollowing', 500); }
    while ((await focused()) !== s.order[0]) await tap('#modeFollowing', 400);
    await wait(900);
    for (let i = 0; i < s.order.length; i++) {
      s.states.push(await full(`modes-${i + 1}.jpg`));
      if (i === 0) {
        s.slots = {center: await rect('#' + s.order[0]), right: await rect('#' + s.order[1]), left: await rect('#' + s.order[s.order.length - 1])};
        s.soundOff = await soundPatch('modes');
        s.hits = await buttons('#matchSetup');
        s.hits.menuSound = (await buttons('body')).menuSound;
      }
      await tap('#modeFollowing', 900);
    }
    s.settings = await page.evaluate(() => ['fightMode', 'arcadeMode', 'tournamentMode', 'mode-training']);
    manifest.screens.modes = s; save();
  }

  // 6. USTAWIENIA TRYBÓW (walka, arcade, turniej, trening) - każdy wybór jako pełny obraz
  for (const mode of manifest.screens.modes.settings) {
    for (let i = 0; i < 20 && (await focused()) !== mode; i++) await tap('#modeFollowing', 450);
    await wait(700);
    await tap('#modePlay', 2500);
    if (!(await vis('#modeSettings'))) { errors.push('brak ustawień ' + mode); continue; }
    const s = {title: await page.$eval('#modeSettingsTitle', e => e.innerText.trim()).catch(() => ''), states: {}, hits: await buttons('#modeSettings')};
    const choices = Object.keys(s.hits).filter(k => /^mode-(easy|normal|hard)$|^training-/.test(k));
    const current = await page.evaluate(() => document.querySelector('#modeSettings .selected, #modeSettings [aria-pressed=true], #modeSettings [aria-checked=true]')?.id || '');
    for (const c of choices) { await page.click('#' + c).catch(() => {}); await wait(500); s.states[c] = await full(`settings-${mode}-${c}.jpg`); }
    if (current) { await page.click('#' + current).catch(() => {}); await wait(300); }
    s.default = current || 'mode-normal';
    if (!choices.length) s.states.only = await full(`settings-${mode}.jpg`);
    s.soundOff = await soundPatch('settings-' + mode);
    s.hits.menuSound = (await buttons('body')).menuSound;
    manifest.screens['settings:' + mode] = s; save();
    await tap('#closeModeSettings', 1500);
  }

  manifest.errors = errors.slice(0, 20);
  save();
  index.viewports.push(name);
  console.log('SKORKA', name, Object.keys(manifest.screens).join(','), 'plikow', fs.readdirSync(dir).length, 'bledy', errors.length);
  await ctx.close();
}
// Czcionki oryginału (Inter, Teko - licencja OFL) dla tekstu wpisywanego na żywo.
fs.mkdirSync(path.join(OUT, 'fonts'), {recursive: true});
for (let i = 0; i <= 6; i++) {
  const rel = `/assets/fonts/ui-${i}.ttf`;
  try {
    const body = LOCAL ? fs.readFileSync(path.join(LOCAL, 'mirror', rel)) : Buffer.from(await (await fetch(BASE + rel)).arrayBuffer());
    if (body.length > 1000) fs.writeFileSync(path.join(OUT, 'fonts', `ui-${i}.ttf`), body);
  } catch (e) { console.log('czcionka', rel, e.message); }
}
fs.writeFileSync(path.join(OUT, 'index.json'), JSON.stringify(index, null, 1));
await browser.close();
