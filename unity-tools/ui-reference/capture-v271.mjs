// Wzorzec interfejsu: zrzuty ekranów i kopia wyglądu ORYGINALNEJ gry (v271)
// z adresu właściciela. Nic w grze nie jest zmieniane - tylko oglądamy.
// Wynik: out/shots/*.png + *.json (widoczne przyciski), out/mirror/ (HTML/CSS/JS/czcionki/grafiki UI).
import {chromium} from 'playwright';
import fs from 'node:fs';
import path from 'node:path';

const BASE = process.env.SITE || 'https://braxhorn-p0-preview.wawerpatryk89.chatgpt.site';
const OUT = path.resolve(process.argv[2] || 'out');
const SHOTS = path.join(OUT, 'shots'), MIRROR = path.join(OUT, 'mirror');
fs.mkdirSync(SHOTS, {recursive: true}); fs.mkdirSync(MIRROR, {recursive: true});
const W = 915, H = 412;
const saved = new Map();
const log = [];
const MEDIA = /\.(mp4|webm|mp3|wav|ogg)(\?|$)/i;

function mirrorPath(u) {
  const url = new URL(u);
  let p = decodeURIComponent(url.pathname);
  if (p.endsWith('/')) p += 'index.html';
  if (url.pathname.startsWith('/api/')) p = '/_api' + p + (url.search ? '__' + url.search.slice(1).replace(/[^a-zA-Z0-9=&._-]/g, '_') : '') + '.json';
  return path.join(MIRROR, p.replace(/[:"<>|*?\r\n]/g, '_'));
}

async function onResponse(res) {
  try {
    const u = res.url();
    if (!u.startsWith(BASE) || res.status() >= 300 || MEDIA.test(u) || u.includes('/cdn-cgi/')) return;
    const ct = res.headers()['content-type'] || '';
    if (/video|audio/.test(ct)) return;
    const body = await res.body();
    if (body.length > 90e6) return;
    const f = mirrorPath(u);
    fs.mkdirSync(path.dirname(f), {recursive: true});
    fs.writeFileSync(f, body);
    saved.set(u, {status: res.status(), ct, bytes: body.length, file: path.relative(MIRROR, f), encoding: res.headers()['content-encoding'] || ''});
  } catch (e) { /* odpowiedź bez treści */ }
}

async function newPage(browser) {
  const ctx = await browser.newContext({viewport: {width: W, height: H}, deviceScaleFactor: 2, isMobile: true, hasTouch: true, locale: 'pl-PL'});
  const page = await ctx.newPage();
  page.on('response', onResponse);
  page.on('pageerror', e => log.push('pageerror ' + e.message));
  return {ctx, page};
}

const visible = page => page.evaluate(([w, h]) => {
  const sel = 'button, [role=button], [role=tab], input, select, a[href], h1, h2, h3, [data-mode], [data-fighter], [data-arena]';
  return [...document.querySelectorAll(sel)].filter(e => {
    const r = e.getBoundingClientRect(), s = getComputedStyle(e);
    return r.width > 3 && r.height > 3 && s.visibility !== 'hidden' && s.display !== 'none' && +s.opacity > 0.05 && r.bottom > 0 && r.top < h && r.right > 0 && r.left < w;
  }).map(e => {
    const r = e.getBoundingClientRect(), s = getComputedStyle(e);
    return {tag: e.tagName.toLowerCase(), id: e.id, cls: e.className && String(e.className), text: (e.innerText || e.value || e.getAttribute('aria-label') || '').trim().replace(/\s+/g, ' ').slice(0, 60),
      x: Math.round(r.left), y: Math.round(r.top), w: Math.round(r.width), h: Math.round(r.height),
      font: s.fontFamily.split(',')[0] + ' ' + s.fontSize + ' ' + s.fontWeight, color: s.color, bg: s.backgroundColor, radius: s.borderRadius, border: s.borderTopWidth + ' ' + s.borderTopColor};
  });
}, [W, H]);

let n = 0;
async function shot(page, name) {
  const base = String(++n).padStart(2, '0') + '-' + name;
  await page.screenshot({path: path.join(SHOTS, base + '.png')});
  fs.writeFileSync(path.join(SHOTS, base + '.json'), JSON.stringify(await visible(page), null, 1));
  fs.writeFileSync(path.join(SHOTS, base + '.html'), await page.content());
  console.log('SHOT', base);
}
const isVisible = (page, sel) => page.evaluate(s => { const e = document.querySelector(s); if (!e) return false; const r = e.getBoundingClientRect(), st = getComputedStyle(e); return r.width > 3 && r.height > 3 && st.visibility !== 'hidden' && st.display !== 'none'; }, sel).catch(() => false);
const jsClick = (page, sel) => page.evaluate(s => { const e = document.querySelector(s); if (e) e.click(); return !!e; }, sel).catch(() => false);
async function tap(page, sel, wait = 2500) {
  let ok = false;
  if (await isVisible(page, sel)) { try { await page.click(sel, {timeout: 4000}); ok = true; } catch { ok = await jsClick(page, sel); } }
  log.push(`tap ${sel} ${ok ? 'OK' : 'BRAK'}`);
  await page.waitForTimeout(wait);
  return ok;
}

async function enterMenu(page, shots) {
  await page.goto(BASE + '/', {waitUntil: 'load', timeout: 90000});
  await page.waitForTimeout(5000);
  if (shots) await shot(page, 'tytul');
  if (await isVisible(page, '#go')) await tap(page, '#go', 3500);
  if (shots) await shot(page, 'start-logowanie');
  if (await isVisible(page, '#accountRegisterTab') && shots) { await tap(page, '#accountRegisterTab', 1500); await shot(page, 'start-zaloz-konto'); await tap(page, '#accountLoginTab', 1000); }
  if (await isVisible(page, '#accountGuest')) await tap(page, '#accountGuest', 5000);
  if (shots) await shot(page, 'film-startowy');
  if (await isVisible(page, '#startFilmSkip')) await tap(page, '#startFilmSkip', 3500);
  for (let i = 0; i < 30 && !(await isVisible(page, '#modePlay')); i++) await page.waitForTimeout(500);
  await page.waitForTimeout(1000);
}

// Walka potrzebuje filmów H.264 i WebGL: Google Chrome z runnera (Chromium z Playwright nie ma kodeka).
const ARGS = ['--autoplay-policy=no-user-gesture-required', '--use-gl=angle', '--use-angle=swiftshader', '--enable-unsafe-swiftshader', '--ignore-gpu-blocklist'];
const browser = await chromium.launch({channel: 'chrome', args: ARGS}).catch(e => { console.log('brak Chrome, Chromium:', e.message.split('\n')[0]); return chromium.launch({args: ARGS}); });

// 1. Start, logowanie, film, wybór trybu - każdy tryb na środku karuzeli
if (!process.env.FIGHT_ONLY) {
  const {ctx, page} = await newPage(browser);
  await enterMenu(page, true);
  await shot(page, 'wybor-trybu');
  const modes = await page.evaluate(() => [...document.querySelectorAll('#matchSetup button[id$="Mode"]')].map(e => e.id));
  log.push('tryby: ' + modes.join(','));
  fs.writeFileSync(path.join(OUT, 'modes.json'), JSON.stringify(modes));
  for (const id of modes) { await jsClick(page, '#' + id); await page.waitForTimeout(1800); await shot(page, 'tryb-' + id); }
  await tap(page, '#menuSound', 1200); await shot(page, 'dzwiek-przelaczony'); await tap(page, '#menuSound', 800);
  if (await tap(page, '#setupBack', 2500)) await shot(page, 'profil-gracza');
  await ctx.close();
}

// 2. Każdy tryb: co się otwiera po GRAJ
const modes = process.env.FIGHT_ONLY ? [] : JSON.parse(fs.readFileSync(path.join(OUT, 'modes.json'), 'utf8'));
for (const id of modes) {
  const {ctx, page} = await newPage(browser);
  try {
    await enterMenu(page, false);
    await jsClick(page, '#' + id); await page.waitForTimeout(1500);
    await tap(page, '#modePlay', 3500); await shot(page, 'po-graj-' + id);
  } catch (e) { log.push(`tryb ${id}: ${e.message}`); }
  await ctx.close();
}

// 3. Pełna ścieżka walki: trudność -> Ty -> rywal -> arena (przytrzymaj WALCZ) -> walka -> pauza
{
  const {ctx, page} = await newPage(browser);
  const dump = async name => {
    const tree = await page.evaluate(() => {
      const out = [];
      const walk = (e, d) => {
        if (d > 6) return; const b = e.getBoundingClientRect(), s = getComputedStyle(e);
        if (s.display === 'none' || s.visibility === 'hidden' || b.width < 1 || b.height < 1) return;
        out.push({d, tag: e.tagName.toLowerCase(), id: e.id, cls: typeof e.className === 'string' ? e.className : '', text: e.children.length ? '' : (e.innerText || '').trim().slice(0, 40), rect: [b.left, b.top, b.width, b.height].map(v => Math.round(v * 10) / 10),
          font: s.fontFamily.split(',')[0] + ' ' + s.fontSize + ' ' + s.fontWeight + (s.fontStyle === 'italic' ? ' italic' : ''), color: s.color, bg: s.backgroundColor, bgi: s.backgroundImage.slice(0, 160), border: s.borderTopWidth + ' ' + s.borderTopColor, radius: s.borderRadius, opacity: s.opacity, transform: s.transform === 'none' ? '' : s.transform, clip: s.clipPath === 'none' ? '' : s.clipPath.slice(0, 120)});
        for (const c of e.children) walk(c, d + 1);
      };
      for (const sel of ['#hud', '#controls', '#pause', '#pausePanel', '#fighterHelp', '#featurePanel', '#fightLoadError', '#victoryCinema', '#filmLayer', '#fighterFilm']) { const e = document.querySelector(sel); if (e) walk(e, 0); }
      return out;
    });
    fs.writeFileSync(path.join(SHOTS, name + '.tree.json'), JSON.stringify(tree));
  };
  try {
    await enterMenu(page, false);
    for (let i = 0; i < 30 && !(await isVisible(page, '#modePlay')); i++) await page.waitForTimeout(500);
    await page.waitForTimeout(1200);
    await tap(page, '#modePlay', 2500); await shot(page, 'walka-trudnosc');
    await tap(page, '#setupNext', 4000); await shot(page, 'walka-zawodnicy-ty');
    await tap(page, '#rosterCarousel .rc-focused', 2500); await shot(page, 'walka-zawodnicy-rywal');
    await tap(page, '#rosterCarousel .rc-focused', 1500); await shot(page, 'walka-po-wyborze-rywala');
    for (let i = 0; i < 40 && !(await isVisible(page, '#arenaConfirm')); i++) await page.waitForTimeout(500);
    await page.waitForTimeout(2500); await shot(page, 'walka-arena');
    const box = await page.evaluate(() => { const r = document.querySelector('#arenaConfirm').getBoundingClientRect(); return [r.left + r.width / 2, r.top + r.height / 2]; });
    await page.mouse.move(box[0], box[1]); await page.mouse.down(); await page.waitForTimeout(350); await shot(page, 'walka-arena-przytrzymanie'); await page.waitForTimeout(600); await page.mouse.up();
    log.push('walcz przytrzymane');
    // film zawodnika -> ekran sterowania (zakładki) -> ROZPOCZNIJ WALKĘ -> walka
    const byText = re => page.evaluateHandle(src => [...document.querySelectorAll('button')].find(b => { const r = b.getBoundingClientRect(), st = getComputedStyle(b); return r.width > 3 && st.visibility !== 'hidden' && st.display !== 'none' && new RegExp(src, 'i').test((b.innerText || '').trim()); }) || null, re.source);
    const clickText = async (re, ms = 1500) => { const h = await byText(re); const el = h.asElement(); if (!el) return false; await el.click({timeout: 4000}).catch(() => el.evaluate(e => e.click())); await page.waitForTimeout(ms); return true; };
    await page.waitForTimeout(2500); await shot(page, 'walka-film-zawodnika'); await dump('walka-film-zawodnika');
    let started = false;
    for (let i = 0; i < 40 && !started; i++) {
      await page.waitForTimeout(1500);
      if ((await byText(/ROZPOCZNIJ WALK/)).asElement()) {
        await shot(page, 'walka-sterowanie-dotyk'); await dump('walka-sterowanie-dotyk');
        fs.writeFileSync(path.join(SHOTS, 'walka-sterowanie.html'), await page.content());
        if (await clickText(/^CIOSY$/)) { await shot(page, 'walka-sterowanie-ciosy'); await dump('walka-sterowanie-ciosy'); }
        if (await clickText(/^KLAWIATURA$/)) { await shot(page, 'walka-sterowanie-klawiatura'); }
        await clickText(/^DOTYK$/);
        started = await clickText(/ROZPOCZNIJ WALK/, 800); log.push('rozpocznij walke ' + started);
      }
    }
    for (let i = 0; i < 24; i++) { await page.waitForTimeout(i < 6 ? 700 : 2500); const name = 'walka-k' + String(i + 1).padStart(2, '0'); await shot(page, name); if (i % 2 === 0) await dump(name); }
    fs.writeFileSync(path.join(SHOTS, 'walka.html'), await page.content());
    await dump('walka-koniec');
    if (await tap(page, '#pause', 2000)) { await shot(page, 'walka-pauza'); await dump('walka-pauza'); await tap(page, '#pauseResume', 1500); }
    await page.waitForTimeout(3000); await shot(page, 'walka-po-pauzie');
  } catch (e) { log.push('walka: ' + e.message); }
  await ctx.close();
}
await browser.close();

// 4. Dociągnij brakujące pliki wyglądu wskazane w HTML/CSS/JS (bez filmów i dźwięków)
const queue = [...saved.keys()];
const seen = new Set(queue);
for (let i = 0; i < queue.length && i < 4000; i++) {
  const u = queue[i];
  if (!/\.(html|css|js|mjs|json)(\?|$)|\/$/.test(new URL(u).pathname) && !/text|javascript|css|json/.test(saved.get(u)?.ct || '')) continue;
  let text = ''; try { text = fs.readFileSync(mirrorPath(u), 'utf8'); } catch { continue; }
  for (const m of text.matchAll(/["'`(]((?:\/assets\/)[^"'`)\s?#]+)/g)) {
    const abs = BASE + m[1];
    if (seen.has(abs) || MEDIA.test(abs) || m[1].includes('${')) continue;
    seen.add(abs);
    try {
      const r = await fetch(abs);
      if (!r.ok) { log.push('brak ' + m[1] + ' ' + r.status); continue; }
      const buf = Buffer.from(await r.arrayBuffer());
      if (buf.length > 25e6) continue;
      const f = mirrorPath(abs); fs.mkdirSync(path.dirname(f), {recursive: true}); fs.writeFileSync(f, buf);
      saved.set(abs, {status: r.status, ct: r.headers.get('content-type') || '', bytes: buf.length}); queue.push(abs);
    } catch (e) { log.push('blad ' + m[1] + ' ' + e.message); }
  }
}
fs.writeFileSync(path.join(OUT, 'mirror-index.json'), JSON.stringify(Object.fromEntries(saved), null, 1));
fs.writeFileSync(path.join(OUT, 'log.txt'), log.join('\n'));
console.log('zrzutow', n, 'plikow', saved.size);
