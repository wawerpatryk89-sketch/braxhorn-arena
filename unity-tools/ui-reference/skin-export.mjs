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
const GUEST = {player: {id: 'guest-skin', name: 'GRACZ', avatar: '/assets/avatar-male.jpg', language: 'pl', authenticated: false, isOwner: false, hasPassword: false}, authenticated: false};

async function routeLocal(ctx) {
  const mirror = path.join(LOCAL, 'mirror');
  const mediaMap = fs.existsSync(path.join(LOCAL, 'media-map.json')) ? JSON.parse(fs.readFileSync(path.join(LOCAL, 'media-map.json'), 'utf8')) : {};
  const meta = {};
  if (fs.existsSync(path.join(LOCAL, 'mirror-index.json'))) for (const [u, m] of Object.entries(JSON.parse(fs.readFileSync(path.join(LOCAL, 'mirror-index.json'), 'utf8')))) { const url = new URL(u); meta[decodeURIComponent(url.pathname)] = m; }
  const answer = (route, p, file, fallbackType) => {
    const m = meta[p] || {}; let body = fs.readFileSync(file);
    if (file.endsWith('index.html')) body = Buffer.from(STRIP(body.toString('utf8')));
    const headers = {}; if (m.encoding === 'gzip' && body[0] === 0x1f && body[1] === 0x8b) headers['content-encoding'] = 'gzip';
    return route.fulfill({status: 200, contentType: m.ct || fallbackType || 'application/octet-stream', headers, body});
  };
  await ctx.route('**/*', async route => {
    const url = new URL(route.request().url());
    if (url.origin !== BASE) return route.abort();
    const p = decodeURIComponent(url.pathname);
    if (mediaMap[p] && fs.existsSync(mediaMap[p])) return route.fulfill({status: 200, contentType: TYPES[path.extname(p)] || 'application/octet-stream', body: fs.readFileSync(mediaMap[p])});
    if (p.startsWith('/api/')) {
      if (p === '/api/account') return route.fulfill({status: 200, contentType: 'application/json', body: JSON.stringify(GUEST)});
      const f = path.join(mirror, '_api', p + (url.search ? '__' + url.search.slice(1).replace(/[^a-zA-Z0-9=&._-]/g, '_') : '') + '.json');
      if (fs.existsSync(f)) return answer(route, p, f, TYPES[path.extname(p)] || 'application/json');
      return route.fulfill({status: 200, contentType: 'application/json', body: '{}'});
    }
    const f = path.join(mirror, (p.endsWith('/') ? p + 'index.html' : p).replace(/[:"<>|*?\r\n]/g, '_'));
    if (!fs.existsSync(f) || !fs.statSync(f).isFile()) return route.fulfill({status: 404, body: ''});
    return answer(route, p, f, TYPES[path.extname(f)]);
  });
}

async function routeLive(ctx) {
  await ctx.route('**/api/account**', r => r.fulfill({status: 200, contentType: 'application/json', body: JSON.stringify(GUEST)}));
  await ctx.route(url => url.origin === BASE && (url.pathname === '/' || url.pathname === '/index.html'), async r => {
    const res = await r.fetch();
    r.fulfill({response: res, body: STRIP(await res.text())});
  });
}

// Walka oryginału potrzebuje filmów H.264 i WebGL: Google Chrome (Chromium z Playwright nie ma kodeka).
// Bez Chrome skórka powstaje bez ekranu walki, a Unity zostaje wtedy przy starym HUD.
const ARGS = ['--autoplay-policy=no-user-gesture-required', '--use-gl=angle', '--use-angle=swiftshader', '--enable-unsafe-swiftshader', '--ignore-gpu-blocklist'];
let chrome = true;
const browser = await chromium.launch({channel: 'chrome', args: ARGS}).catch(e => { chrome = false; console.log('brak Chrome:', e.message.split('\n')[0]); return chromium.launch({args: ARGS}); });
const FIGHTERS = ['BRAX', 'NYXA', 'VEXA', 'KROV', 'NINA', 'DANNY', 'BEAR', 'DEMON'];
const FIGHT_PLAYERS = (process.env.SKIN_FIGHTERS || (LOCAL ? '0' : '0,1,2,3,4,5,6,7')).split(',').map(Number);
const index = {source: BASE, version: 271, viewports: []};

for (const [W, H] of VIEWPORTS) {
  const name = `${W}x${H}`, dir = path.join(OUT, name);
  fs.mkdirSync(dir, {recursive: true});
  const manifest = {source: BASE, version: 271, viewport: [W, H], scale: DSF, removedModes: ['adventureMode'], screens: {}};
  const ctx = await browser.newContext({viewport: {width: W, height: H}, deviceScaleFactor: DSF, isMobile: true, hasTouch: true, locale: 'pl-PL'});
  if (LOCAL) await routeLocal(ctx); else await routeLive(ctx);
  // Strona oryginału nie może się przewinąć (kliknięcia automatu potrafią przesunąć widok o kilka pikseli).
  await ctx.addInitScript(() => { addEventListener('scroll', () => { if (scrollX || scrollY) scrollTo(0, 0); }, true); });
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
  // Przed każdym zrzutem i pomiarem: widok na 0,0 i kontener gry dokładnie w rogu.
  const settle = async () => {
    const off = await page.evaluate(() => { if (scrollX || scrollY) scrollTo(0, 0); const g = document.querySelector('#game'); const r = g ? g.getBoundingClientRect() : {left: 0, top: 0}; return [scrollX, scrollY, r.left, r.top]; });
    if (off.some(v => Math.abs(v) > 0.01)) { await page.evaluate(() => { scrollTo(0, 0); window.BRAX_VIEWPORT?.fit(); dispatchEvent(new Event('resize')); }); await wait(200); const again = await page.evaluate(() => { const g = document.querySelector('#game'); const r = g ? g.getBoundingClientRect() : {left: 0, top: 0}; return [scrollX, scrollY, r.left, r.top]; }); if (again.some(v => Math.abs(v) > 0.01)) throw new Error('widok przesunięty: ' + again.join(',')); }
  };
  let tagNo = 0;
  const css = async text => { const id = 'skin' + (++tagNo); await page.evaluate(([i, t]) => { const s = document.createElement('style'); s.id = i; s.textContent = t; document.head.appendChild(s); }, [id, text]); return id; };
  const uncss = id => page.evaluate(i => document.getElementById(i)?.remove(), id);
  const QUIET = '*,*::before,*::after{caret-color:transparent!important}';
  // Pełny stan ekranu (opcjonalnie z ukrytymi elementami, które Unity rysuje samo).
  async function full(file, hide = []) {
    await settle();
    const id = await css(QUIET + (hide.length ? hide.join(',') + '{visibility:hidden!important}' : ''));
    await wait(150);
    await page.screenshot({path: path.join(dir, file), type: 'jpeg', quality: JPEG});
    await uncss(id);
    return file;
  }
  // Nieprzezroczysta łata (fragment ekranu) - do zmiennych drobiazgów jak ikona dźwięku.
  async function patch(sel, file, pad = 6) {
    await settle();
    const r = await rect(sel); if (!r) throw new Error('brak ' + sel);
    const clip = {x: Math.max(0, r[0] - pad), y: Math.max(0, r[1] - pad)}; clip.width = Math.min(W, r[0] + r[2] + pad) - clip.x; clip.height = Math.min(H, r[1] + r[3] + pad) - clip.y;
    file = file.replace(/\.png$/, '.jpg');
    await page.screenshot({path: path.join(dir, file), type: 'jpeg', quality: JPEG, clip});
    return {file, rect: round([clip.x, clip.y, clip.width, clip.height])};
  }
  // Przezroczysty element (np. przycisk na filmie) - tylko tam, gdzie pod spodem jest wideo.
  async function element(sel, file, pad = 14) {
    await settle();
    const r = await rect(sel); if (!r) throw new Error('brak ' + sel);
    const id = await css(QUIET + `html,body{background:transparent!important;background-image:none!important}body *{visibility:hidden!important}${sel},${sel} *{visibility:visible!important}`);
    await wait(80);
    const clip = {x: Math.max(0, r[0] - pad), y: Math.max(0, r[1] - pad)}; clip.width = Math.min(W, r[0] + r[2] + pad) - clip.x; clip.height = Math.min(H, r[1] + r[3] + pad) - clip.y;
    await page.screenshot({path: path.join(dir, file), omitBackground: true, clip});
    await uncss(id);
    return {file, rect: round([clip.x, clip.y, clip.width, clip.height])};
  }
  // Wszystkie widoczne przyciski ekranu (obszary dotyku w jednostkach CSS).
  const buttons = async scope => { await settle(); return buttonsRaw(scope); };
  const buttonsRaw = scope => page.evaluate(([sc, w, h]) => {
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

  // SKIN_ONLY=fight: tylko etap walki (szybkie sprawdzenie przy pracy nad eksportem; pełna skórka zawsze bez tej zmiennej).
  const ONLY = process.env.SKIN_ONLY || '';
  if (!ONLY || ONLY === 'login') {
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
    for (const i of ['#accountNick', '#accountPassword']) {
      s.inputs[i.slice(1)] = {rect: await rect(i), style: await style(i), placeholder: await page.$eval(i, e => e.placeholder), placeholderStyle: await style(i, '::placeholder'), password: await page.$eval(i, e => e.type === 'password'), maxLength: await page.$eval(i, e => e.maxLength)};
      // pole bez podpowiedzi (gdy gracz coś wpisał) jako łata; podpowiedź zostaje w obrazie ekranu
      const id = await css(`${i}::placeholder{color:transparent!important}`);
      s.inputs[i.slice(1)].filled = await patch(i, `login-${i.slice(1)}-filled.jpg`, 0);
      await uncss(id);
    }
    s.error = {rect: await rect('#accountNote') || await rect('#accountError'), style: await style('#accountError')};
    s.soundOff = await soundPatch('login');
    s.hits = await buttons('body');
    // 2b. ZAŁÓŻ KONTO: okno rejestracji (nick, hasło, powtórzenie, awatar męski/żeński)
    try {
      await tap('#accountRegisterTab', 1500);
      if (await vis('#accountRegisterNick')) {
        const g = {states: {}, inputs: {}};
        g.message = await page.evaluate(() => { const e = [...document.querySelectorAll('#accountRegister [role=alert], #accountRegister [role=status], #accountRegister [id*=Error], #accountRegister [id*=Status], #accountRegister output')][0]; if (!e) return null; e.dataset.skinError = '1'; return {id: e.id, text: e.textContent}; });
        const hide = g.message ? ['#accountRegister [data-skin-error]'] : [];
        for (const [key, sel] of [['female', '#accountAvatarFemale'], ['male', '#accountAvatarMale']]) { await page.$eval(sel, e => e.click()); await wait(450); g.states[key] = await full(`register-${key}.jpg`, hide); }
        for (const i of ['#accountRegisterNick', '#accountRegisterPassword', '#accountRegisterRepeat']) {
          g.inputs[i.slice(1)] = {rect: await rect(i), style: await style(i), placeholder: await page.$eval(i, e => e.placeholder), placeholderStyle: await style(i, '::placeholder'), password: await page.$eval(i, e => e.type === 'password'), maxLength: await page.$eval(i, e => e.maxLength)};
          const id = await css(`${i}::placeholder{color:transparent!important}`);
          g.inputs[i.slice(1)].filled = await patch(i, `register-${i.slice(1)}-filled.jpg`, 0);
          await uncss(id);
        }
        if (g.message) {
          // komunikat mierzony na przykładowej treści (pusty element nie ma wysokości)
          await page.$eval('#accountRegister [data-skin-error]', e => { e.dataset.skinOld = e.textContent; e.textContent = 'Hasła muszą być takie same.'; e.hidden = false; }); await wait(200);
          g.error = {rect: await rect('#accountRegister [data-skin-error]'), style: await style('#accountRegister [data-skin-error]')};
          g.errorShifts = await rect('#accountRegisterForm button[type=submit], #accountRegisterSubmit');
          await page.$eval('#accountRegister [data-skin-error]', e => { e.textContent = e.dataset.skinOld; }); await wait(150);
        }
        g.submit = await rect('#accountRegisterForm button[type=submit], #accountRegisterSubmit');
        g.hits = await buttons('#accountRegister');
        s.register = g;
        await tap('#accountRegisterClose', 900);
      }
    } catch (e) { errors.push('rejestracja: ' + e.message.split('\n')[0]); }
    manifest.screens.login = s; save();
  }

  }
  if (!ONLY) {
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

  // 7. WYBÓR ZAWODNIKA (walka 1 vs 1): tło na rolę + karty jako łaty na każdym miejscu karuzeli.
  try {
    for (let i = 0; i < 20 && (await focused()) !== 'fightMode'; i++) await tap('#modeFollowing', 450);
    await tap('#modePlay', 2200); await tap('#setupNext', 3500); await settle();
    const R = (fn, arg) => page.evaluate(([f, a]) => { const r = window.BRAX_ROSTER; if (f === 'role') r.setRole(a); else if (f === 'choose') r.choose(a); return r.state(); }, [fn, arg]);
    const s = {names: ['BRAX', 'NYXA', 'VEXA', 'KROV', 'NINA', 'DANNY', 'BEAR', 'DEMON'], roles: {}, cards: {}, tabs: {}, counts: [], dots: []};
    const st0 = await R('state');
    s.defaults = {player: st0.player ?? 0, opponent: st0.opponent ?? 1};
    const hideAll = ['#rosterCarousel .rc-card', '.roster-role', '#rosterCount', '.carousel-dots', '.ui-player-chip span', '.ui-player-chip b'];
    for (const role of ['player', 'opponent']) {
      await R('role', role); await wait(700);
      const r = {background: await full(`roster-${role}.jpg`, hideAll), instruction: await page.$eval('#rosterInstruction', e => e.innerText.trim())};
      r.hits = await buttons('#selection');
      s.roles[role] = r;
      // miejsca kart: przesunięcie -2..2 względem karty na środku
      s.cards[role] = {};
      for (let f = 0; f < 8; f++) {
        for (const off of [-2, -1, 0, 1, 2]) {
          const current = ((f - off) % 8 + 8) % 8;
          await R('choose', current); await wait(420);
          const item = await patch(`#rosterCarousel .rc-card[data-index="${f}"]`, `roster-${role}-${f}-${off < 0 ? 'm' + -off : 'p' + off}.jpg`.replace('.jpg', '.png'), 8);
          (s.cards[role][off] = s.cards[role][off] || [])[f] = item;
          if (role === 'player' && off === 0) {
            s.counts[f] = await patch('#rosterCount', `roster-count-${f + 1}.png`, 4);
            s.dots[f] = await patch('.carousel-dots', `roster-dots-${f + 1}.png`, 4);
          }
        }
      }
      if (role === 'player') s.slots = {};
      for (const off of [-2, -1, 0, 1, 2]) s.slots[off] = await page.evaluate(o => { const c = [...document.querySelectorAll('#rosterCarousel .rc-card')].find(e => +e.style.getPropertyValue('--offset') === o); if (!c) return null; const b = c.getBoundingClientRect(); return [b.left, b.top, b.width, b.height]; }, off);
    }
    // zakładki "01 TY · X" / "02 RYWAL · Y" dla każdej pary
    for (const role of ['player', 'opponent']) {
      s.tabs[role] = [];
      for (let p = 0; p < 8; p++) {
        s.tabs[role][p] = [];
        for (let o = 0; o < 8; o++) {
          await R('role', 'player'); await R('choose', p); await R('role', 'opponent'); await R('choose', o); await R('role', role); await wait(120);
          s.tabs[role][p][o] = await patch('.roster-role', `roster-tabs-${role}-${p}-${o}.png`, 2);
        }
      }
    }
    // chip gracza bez nazwy (nazwę rysuje Unity czcionką oryginału)
    s.chip = {blank: await patch('.ui-player-chip', 'roster-chip.png', 2)};
    await css('.ui-player-chip span,.ui-player-chip b{visibility:hidden!important}').then(async id => { s.chip.blank = await patch('.ui-player-chip', 'roster-chip-blank.png', 2); await uncss(id); });
    s.chip.name = {rect: await rect('.ui-player-chip span'), style: await style('.ui-player-chip span')};
    s.chip.you = {rect: await rect('.ui-player-chip b'), style: await style('.ui-player-chip b')};
    s.soundRect = await rect('#rosterBoard .ui-sound');
    s.soundOff = await (async () => { const sel = '#rosterBoard .ui-sound'; await tap(sel, 500); const off = await patch(sel, 'roster-sound-off.png'); await tap(sel, 500); return off; })().catch(() => null);
    await R('role', 'player'); await R('choose', s.defaults.player); await R('role', 'opponent'); await R('choose', s.defaults.opponent); await R('role', 'player');
    manifest.screens.roster = s; save();
  } catch (e) { errors.push('zawodnicy: ' + e.message); }

  // 8. WYBÓR ARENY: w tle wideo areny (Unity), nad nim przezroczyste warstwy oryginału:
  // stałe elementy, nagłówek kategorii, nazwa areny, wiersze listy i pierścień przytrzymania WALCZ.
  try {
    await page.evaluate(() => { document.querySelector('#selection').classList.add('off'); document.querySelector('#arenaSelection').classList.remove('off'); });
    await wait(3000); await settle();
    const picker = (fn, arg) => page.evaluate(([f, a]) => window.BRAX_ARENA_PICKER[f](a), [fn, arg]);
    const hideDeep = list => list.map(h => `${h},${h} *{visibility:hidden!important}`).join('');
    const iso = (sel, hide = []) => QUIET + `html,body{background:transparent!important;background-image:none!important}body *{visibility:hidden!important}${sel},${sel} *{visibility:visible!important}` + hideDeep(hide);
    async function layerShot(file, cssText, clip) {
      await settle();
      const id = await css(cssText); await wait(120);
      await page.screenshot({path: path.join(dir, file), omitBackground: true, ...(clip ? {clip} : {})});
      await uncss(id);
      return {file, rect: clip ? round([clip.x, clip.y, clip.width, clip.height]) : [0, 0, W, H]};
    }
    const boxClip = async (sel, pad = 0) => { const r = await rect(sel); const x = Math.max(0, r[0] - pad), y = Math.max(0, r[1] - pad); return {x, y, width: Math.min(W, r[0] + r[2] + pad) - x, height: Math.min(H, r[1] + r[3] + pad) - y}; };
    // stripFade: #arenaStrip ma mask-image: linear-gradient(#000 calc(100% - 22px), transparent)
    const A = {holdMs: 500, swipePx: 45, stripFade: 22, categories: {}, hero: {}, rows: {}, hold: []};
    A.arenas = await page.evaluate(() => [...document.querySelectorAll('#arenaStrip .arena-thumb')].map(e => ({id: e.id.slice(6), name: e.querySelector('strong').textContent.trim()})));
    await picker('select', A.arenas[0].id); await wait(600);
    A.strip = await rect('#arenaStrip');
    A.stripContent = await page.$eval('#arenaStrip', e => e.scrollHeight);
    A.rowHeight = (await rect('#arenaRandom'))[3];
    A.chrome = await layerShot('arena-chrome.png', iso('#arenaSelection', ['#arenaBackground', '#arenaStrip', '#arenaCategories', '#arenaHero', '#arenaSelection .arena-fight-control']) + '#arenaSelection,#arenaSelection .menu-art{background:transparent!important;background-image:none!important}');
    A.hits = {back: await rect('#backFighter'), confirm: await rect('#arenaConfirm'), sound: await rect('#menuSound'), categories: {}};
    for (const cat of await page.evaluate(() => [...document.querySelectorAll('#arenaCategories [data-category]')].map(b => b.dataset.category))) {
      await page.$eval(`#arenaCategories [data-category="${cat}"]`, e => e.click()); await wait(500);
      A.hits.categories[cat] = await rect(`#arenaCategories [data-category="${cat}"]`);
      A.categories[cat] = {ids: await page.evaluate(() => [...document.querySelectorAll('#arenaStrip .arena-thumb')].filter(e => !e.hidden).map(e => e.id.slice(6))), header: await layerShot(`arena-cats-${cat}.png`, iso('#arenaCategories'), await boxClip('#arenaCategories', 4))};
    }
    await page.$eval('#arenaCategories [data-category="all"]', e => e.click()); await wait(500);
    const rowShot = async (sel, file) => { await page.$eval(sel, e => { const strip = document.querySelector('#arenaStrip'); strip.scrollTop = Math.max(0, e.offsetTop - (strip.clientHeight - e.offsetHeight) / 2); }); await wait(260); await settle(); return layerShot(file, iso(sel), await boxClip(sel, 0)); };
    A.rows.random = await rowShot('#arenaRandom', 'arena-row-random.png');
    for (let i = 0; i < A.arenas.length; i++) {
      const id = A.arenas[i].id, other = A.arenas[(i + 1) % A.arenas.length].id;
      await picker('select', other); await wait(380);
      const idle = await rowShot('#arena-' + id, `arena-row-${id}.png`);
      await picker('select', id); await wait(420);
      const on = await rowShot('#arena-' + id, `arena-row-${id}-on.png`);
      A.rows[id] = {idle, on};
      A.hero[id] = await layerShot(`arena-hero-${id}.png`, iso('#arenaHero'), await boxClip('#arenaHero', 6));
    }
    await picker('select', A.arenas[0].id); await page.$eval('#arenaStrip', e => { e.scrollTop = 0; }); await wait(400);
    const control = '#arenaSelection .arena-fight-control';
    for (let k = 0; k <= 10; k++) {
      await page.evaluate(v => { const c = document.querySelector('#arenaConfirm'); c.style.setProperty('--hold', String(v)); c.classList.toggle('is-holding', v > 0); }, k / 10);
      A.hold.push(await layerShot(`arena-hold-${k}.png`, iso(control), await boxClip(control, 12)));
    }
    await page.evaluate(() => { const c = document.querySelector('#arenaConfirm'); c.style.setProperty('--hold', '0'); c.classList.remove('is-holding'); });
    A.soundOn = await layerShot('arena-sound-on.png', iso('#menuSound'), await boxClip('#menuSound', 6));
    await tap('#menuSound', 500); A.soundOff = await layerShot('arena-sound-off.png', iso('#menuSound'), await boxClip('#menuSound', 6)); await tap('#menuSound', 500);
    A.reference = await full('arena-reference.jpg');
    manifest.screens.arena = A; save();
  } catch (e) { errors.push('arena: ' + e.message); }

  }
  // 9. WALKA: film zawodnika, ekran sterowania, HUD, przyciski dotykowe, pauza.
  // Prawdziwa walka w oryginale (dla każdego zawodnika gracza, bo sterowanie i poradnik się różnią).
  const isoCss = (sel, hide = []) => QUIET + `html,body{background:transparent!important;background-image:none!important}body *{visibility:hidden!important}${sel},${sel} *{visibility:visible!important}` + hide.map(h => `${h},${h} *{visibility:hidden!important}`).join('');
  async function cut(sel, file, {pad = 0, hide = [], extra = ''} = {}) {
    await settle();
    const r = await rect(sel); if (!r) throw new Error('brak ' + sel);
    const id = await css(isoCss(sel, hide) + extra); await wait(100);
    const x = Math.max(0, r[0] - pad), y = Math.max(0, r[1] - pad);
    const clip = {x, y, width: Math.min(W, r[0] + r[2] + pad) - x, height: Math.min(H, r[1] + r[3] + pad) - y};
    await page.screenshot({path: path.join(dir, file), omitBackground: true, clip});
    await uncss(id);
    return {file, rect: round([clip.x, clip.y, clip.width, clip.height]), box: r};
  }
  const textStyle = sel => page.evaluate(s => {
    const e = document.querySelector(s); if (!e) return null; const c = getComputedStyle(e), r = e.getBoundingClientRect();
    return {rect: [r.left, r.top, r.width, r.height].map(v => Math.round(v * 100) / 100), font: c.fontFamily.split(',')[0].replace(/["']/g, ''), size: parseFloat(c.fontSize), weight: +c.fontWeight || 400, italic: c.fontStyle === 'italic', color: c.color, letterSpacing: parseFloat(c.letterSpacing) || 0, shadow: c.textShadow, upper: c.textTransform === 'uppercase', lineHeight: parseFloat(c.lineHeight) || 0,
      background: c.backgroundColor, paddingLeft: parseFloat(c.paddingLeft) || 0, paddingRight: parseFloat(c.paddingRight) || 0, radius: parseFloat(c.borderRadius) || 0};
  }, sel);
  async function toFight(player) {
    await page.goto(BASE + '/', {waitUntil: 'load', timeout: 90000}); await wait(4500);
    await tap('#go', 3000); await tap('#accountGuest', 1800);
    if (await vis('#startFilmSkip')) await tap('#startFilmSkip', 1500);
    for (let i = 0; i < 40 && !(await vis('#modePlay')); i++) await wait(500);
    await wait(1000);
    for (let i = 0; i < 20 && (await focused()) !== 'fightMode'; i++) await tap('#modeFollowing', 450);
    await tap('#modePlay', 2200); await tap('#setupNext', 3500);
    await page.evaluate(i => { const r = window.BRAX_ROSTER; r.setRole('player'); r.choose(i); r.setRole('opponent'); r.choose(i === 1 ? 0 : 1); r.setRole('player'); }, player);
    await wait(600);
    await page.click('#rosterCarousel .rc-focused'); await wait(2200);
    await page.click('#rosterCarousel .rc-focused');
    for (let i = 0; i < 60 && !(await vis('#arenaConfirm')); i++) await wait(500);
    await wait(2200); await settle();
    const c = await rect('#arenaConfirm');
    await page.mouse.move(c[0] + c[2] / 2, c[1] + c[3] / 2); await page.mouse.down(); await wait(900); await page.mouse.up();
  }
  if (chrome && (!ONLY || ONLY === 'fight')) {
    const F = {players: {}, opponent: {}};
    for (const player of FIGHT_PLAYERS) {
      const name = FIGHTERS[player];
      // dwie próby na zawodnika: pojedyncze potknięcie sieci lub czasu nie może zostawić skórki bez jego przycisków
      for (let attempt = 0; attempt < 2 && !F.players[name]; attempt++) try {
        await toFight(player);
        for (let i = 0; i < 90 && !(await vis('#filmSkip')) && !(await vis('#helpContinue')) && !(await vis('#fightLoadError')); i++) await wait(500);
        if (await vis('#fightLoadError')) throw new Error('oryginał nie wczytał walki');
        const P = {guide: {}};
        if (await vis('#filmSkip')) {
          await wait(600);
          if (!F.film) F.film = {exit: await cut('#filmExit', 'fight-film-exit.png', {pad: 10}), skip: await cut('#filmSkip', 'fight-film-skip.png', {pad: 12})};
          // film mógł się właśnie skończyć sam - wtedy przycisku już nie ma i to nie jest błąd
          if (await vis('#filmSkip')) await tap('#filmSkip', 1200).catch(() => {});
        }
        for (let i = 0; i < 60 && !(await vis('#helpContinue')); i++) await wait(500);
        await wait(900);
        // przycisk powrotu, gdy sterowanie otwarto z pauzy („WRÓĆ DO PAUZY →”) - łata w miejscu przycisku startu
        if (!F.guideBack) {
          await settle();
          const r0 = await rect('#helpContinue');
          const old = await page.$eval('#helpContinue', e => { const t = e.textContent; e.textContent = 'WRÓĆ DO PAUZY →'; return t; });
          await wait(200);
          const r1 = await rect('#helpContinue'), pad = 14;
          const x = Math.max(0, Math.min(r0[0], r1[0]) - pad), y = Math.max(0, Math.min(r0[1], r1[1]) - pad);
          const clip = {x, y, width: Math.min(W, Math.max(r0[0] + r0[2], r1[0] + r1[2]) + pad) - x, height: Math.min(H, Math.max(r0[1] + r0[3], r1[1] + r1[3]) + pad) - y};
          await page.screenshot({path: path.join(dir, 'guide-back.jpg'), type: 'jpeg', quality: JPEG, clip});
          F.guideBack = {file: 'guide-back.jpg', rect: round([clip.x, clip.y, clip.width, clip.height]), hit: r1};
          await page.$eval('#helpContinue', (e, t) => { e.textContent = t; }, old); await wait(150);
        }
        // ekran sterowania: trzy zakładki jako pełne obrazy
        for (const [tab, key] of [['#helpTouchTab', 'touch'], ['#helpMovesTab', 'moves'], ['#helpKeyboardTab', 'keyboard']]) {
          if (!(await vis(tab))) continue;
          await page.$eval(tab, e => e.click()); await wait(700);
          P.guide[key] = await full(`guide-${name}-${key}.jpg`);
        }
        P.guideHits = await buttons('#fighterHelp');
        await page.$eval('#helpTouchTab', e => e.click()).catch(() => {}); await wait(400);
        await tap('#helpContinue', 4200);
        // Gra co klatkę nadpisuje stan przycisków i pasków. Na czas zdejmowania wyglądu pętla gry stoi
        // (wstrzymane requestAnimationFrame), potem rusza dalej od tego samego miejsca.
        const hold = () => page.evaluate(() => { if (window.__skinRaf) return; window.__skinRaf = window.requestAnimationFrame; window.__skinHeld = []; window.requestAnimationFrame = cb => { window.__skinHeld.push(cb); return 0; }; });
        const release = () => page.evaluate(() => { if (!window.__skinRaf) return; window.requestAnimationFrame = window.__skinRaf; window.__skinRaf = null; for (const cb of window.__skinHeld.splice(0)) requestAnimationFrame(cb); });
        await hold(); await wait(120);
        // przyciski dotykowe tego zawodnika: zwykły, wciśnięty, COMBO (ładuje się / gotowe)
        P.controls = [];
        const list = await page.evaluate(() => [...document.querySelectorAll('#controls button')].map((b, i) => { const r = b.getBoundingClientRect(), s = getComputedStyle(b); b.dataset.skin = 'b' + i; return {i, key: b.dataset.tap || b.dataset.hold || '', hold: !!b.dataset.hold, label: (b.innerText || b.getAttribute('aria-label') || '').trim(), shown: r.width > 3 && s.display !== 'none' && s.visibility !== 'hidden'}; }));
        for (const b of list.filter(b => b.shown)) {
          const sel = `#controls button[data-skin="b${b.i}"]`, base = `fight-${name}-${b.key || 'b' + b.i}`;
          const item = {key: b.key, hold: b.hold, label: b.label};
          if (b.key === 'special') {
            await page.$eval(sel, e => { e.disabled = true; e.classList.add('charging'); e.classList.remove('ready', 'active'); }); await wait(120);
            item.charging = await cut(sel, base + '-charging.png', {pad: 16});
            await page.$eval(sel, e => { e.disabled = false; e.classList.remove('charging'); e.classList.add('ready'); }); await wait(120);
            item.idle = await cut(sel, base + '-ready.png', {pad: 16});
            await page.$eval(sel, e => e.classList.add('active')); await wait(120);
            item.active = await cut(sel, base + '-active.png', {pad: 16});
            await page.$eval(sel, e => { e.classList.remove('active', 'ready'); e.classList.add('charging'); e.disabled = true; });
          } else {
            await page.$eval(sel, e => e.classList.remove('active')); await wait(100);
            item.idle = await cut(sel, base + '.png', {pad: 16});
            await page.$eval(sel, e => e.classList.add('active')); await wait(120);
            item.active = await cut(sel, base + '-active.png', {pad: 16});
            await page.$eval(sel, e => e.classList.remove('active'));
          }
          P.controls.push(item);
        }
        F.players[name] = P;
        if (F.hud) await release();
        if (!F.hud) {
          // HUD: stałe elementy jako warstwa, wartości na żywo rysuje Unity (teksty czcionką oryginału, paski z wycinków)
          const dynamic = ['#playerName', '#opponentName', '#playerPortrait img', '#opponentPortrait img', '#pHp', '#opponentHp', '#energy', '#clock', '#round', '#combo', '#comboCharge', '#state'];
          const hud = {};
          // gra co klatkę ustawia szerokość pasków w stylu elementu - pełny pasek wymusza reguła !important
          const fullBars = await css('#pHp,#opponentHp,#energy{width:100%!important;transition:none!important}');
          await wait(200);
          hud.chrome = await cut('#hud', 'fight-hud.png', {pad: 14, hide: dynamic});
          hud.playerHp = await cut('#pHp', 'fight-hp-player.png', {pad: 16});
          hud.opponentHp = await cut('#opponentHp', 'fight-hp-opponent.png', {pad: 16});
          hud.energy = await cut('#energy', 'fight-energy.png', {pad: 10});
          await uncss(fullBars);
          hud.text = {};
          for (const [key, sel] of [['playerName', '#playerName'], ['opponentName', '#opponentName'], ['round', '#round'], ['clock', '#clock'], ['score', '#combo'], ['combo', '#comboCharge']]) hud.text[key] = await textStyle(sel);
          hud.labels = {player: await rect('#hud .side:not(.right) .labels'), opponent: await rect('#hud .side.right .labels')};
          hud.mid = await rect('#hud .mid');
          hud.portraitBox = {player: await rect('#playerPortrait'), opponent: await rect('#opponentPortrait')};
          hud.portraits = {};
          for (const id of ['brax', 'nyxa', 'vexa', 'krov', 'nina', 'danny', 'bear', 'demon', 'boss', 'zombie']) {
            const ok = await page.evaluate(src => new Promise(done => { const img = document.querySelector('#playerPortrait img'); img.onload = () => done(true); img.onerror = () => done(false); img.src = src; setTimeout(() => done(img.complete && img.naturalWidth > 0), 4000); }), `/assets/portraits/${id}.webp`);
            if (ok) { await wait(80); hud.portraits[id.toUpperCase()] = await cut('#playerPortrait', `fight-portrait-${id}.png`, {pad: 2}); }
          }
          hud.menu = await cut('#fightMenu', 'fight-menu.png', {pad: 8});
          F.hud = hud;
          await release(); await wait(250);
          // pauza: karta na przyciemnionym tle + oba napisy przycisku dźwięku
          await page.$eval('#pause', e => e.click()); await wait(900);
          if (await vis('#pauseResume')) {
            const pause = {layer: await cut('#pausePanel', 'fight-pause.png'), hits: await buttons('#pausePanel')};
            pause.audioOn = await cut('#pauseAudio', 'fight-pause-audio-on.png', {pad: 2});
            await page.$eval('#pauseAudio', e => e.click()); await wait(350);
            pause.audioOff = await cut('#pauseAudio', 'fight-pause-audio-off.png', {pad: 2});
            await page.$eval('#pauseAudio', e => e.click()); await wait(250);
            F.pause = pause;
            // Walka stoi na pauzie - bezpieczny moment na komunikaty i ekran wyniku (nic się pod spodem nie zmienia).
            const slug = t => t.toLowerCase().replace(/[^a-z0-9]+/g, '-').replace(/^-|-$/g, '') || 'x';
            try {
              // pomiar i zrzut w stanie spoczynku animacji (skala 1, pełna widoczność); Unity odtwarza samą animację
              const still = await css('#callout{animation:none!important;opacity:1!important;transform:translate(-50%,-50%) scale(1)!important}');
              const calls = {};
              for (const t of ['3', '2', '1', 'FIGHT', 'PAUZA', 'REMIS', ...FIGHTERS, 'BOSS', 'ZOMBIE']) {
                await page.evaluate(t => { document.querySelector('#callout').firstElementChild.textContent = window.BRAX_FIGHTER_NAME?.(t) ?? t; }, t);
                await wait(60);
                calls[t] = await cut('#callout span', `fight-call-${slug(t)}.png`, {pad: 44});
              }
              F.callouts = calls;
              F.calloutBox = await rect('#callout');
              await uncss(still);
              await page.evaluate(() => { document.querySelector('#callout').classList.remove('show'); });
            } catch (e) { errors.push('komunikaty: ' + e.message.split('\n')[0]); }
            try {
              const R = {champions: {}, kickers: {}, scores: {}, rematch: {}};
              const setResult = (champion, outcome) => page.evaluate(([c, o]) => {
                const key = c.toLowerCase(), m = document.querySelector('#matchEnd'), art = document.querySelector('#resultArt');
                m.setAttribute('data-fighter', o === 'draw' ? '' : c); m.setAttribute('data-outcome', o);
                document.querySelector('#resultText').textContent = o === 'draw' ? 'REMIS' : (window.BRAX_FIGHTER_NAME?.(c) ?? c);
                art.classList.toggle('off', o === 'draw');
                if (o === 'draw') return true;
                const src = ['boss', 'zombie'].includes(key) ? `/assets/portraits/${key}.webp` : ['bear', 'demon'].includes(key) ? `/assets/${key}-card-pro.webp` : `/assets/result-portraits/${key}.webp`;
                art.style.visibility = 'visible';
                return new Promise(done => { art.onload = () => done(true); art.onerror = () => done(false); art.src = src; setTimeout(() => done(false), 8000); });
              }, [champion, outcome]);
              const before = await page.evaluate(() => { const m = document.querySelector('#matchEnd'), g = document.querySelector('#game'); const b = {off: m.classList.contains('off'), over: g.classList.contains('match-over'), rematch: document.querySelector('#rematch').innerHTML}; g.classList.add('match-over'); m.classList.remove('off'); document.querySelector('#resultKicker').textContent = 'WYGRYWASZ'; document.querySelector('#resultScore').textContent = '2 : 0'; document.querySelector('#resultNames').textContent = 'BRAX — NYXA'; return b; });
              const quiet = await css('#pausePanel,#callout,#resultArt{animation:none!important}#pausePanel,#callout{display:none!important}');
              const live = ['#resultKicker', '#resultScore', '#resultNames'];
              for (const c of [...FIGHTERS, 'BOSS', 'ZOMBIE']) {
                if (!(await setResult(c, 'win'))) { errors.push('wynik: brak portretu ' + c); continue; }
                await wait(250);
                R.champions[c] = await full(`result-${slug(c)}.jpg`, live);
              }
              await setResult('', 'draw'); await wait(200);
              R.draw = await full('result-remis.jpg', live);
              await setResult('BRAX', 'win'); await wait(200);
              for (const t of ['WYGRYWASZ', 'WYGRYWA PRZECIWNIK', 'WYRÓWNANA WALKA', 'ARCADE UKOŃCZONE', 'MISTRZ TURNIEJU']) {
                await page.evaluate(t => { document.querySelector('#resultKicker').textContent = t; }, t);
                R.kickers[t] = await cut('#resultKicker', `result-kicker-${slug(t.normalize('NFD').replace(/[\u0300-\u036f]/g, ''))}.png`, {pad: 4});
              }
              for (const t of ['0 : 0', '1 : 0', '0 : 1', '1 : 1', '2 : 0', '0 : 2', '2 : 1', '1 : 2']) {
                await page.evaluate(t => { document.querySelector('#resultScore').textContent = t; }, t);
                R.scores[t] = await cut('#resultScore', `result-score-${t.replace(/[^0-9]+/g, '-')}.png`, {pad: 6});
              }
              R.survivalKickers = [];
              for (let n = 0; n <= 30; n++) {
                await page.evaluate(t => { document.querySelector('#resultKicker').textContent = t; }, 'SURVIVAL · ZWYCIĘSTWA ' + n);
                R.survivalKickers[n] = await cut('#resultKicker', `result-kicker-survival-${n}.png`, {pad: 4});
              }
              R.names = await textStyle('#resultNames');
              for (const [key, t] of [['next', 'DALEJ →'], ['bracket', 'DRABINKA →'], ['summary', 'PODSUMOWANIE →'], ['survivalNext', 'NASTĘPNY RYWAL →'], ['survivalResult', 'WYNIK SURVIVAL →']]) {
                await page.evaluate(t => { document.querySelector('#rematch').textContent = t; }, t);
                R.rematch[key] = await cut('#rematch', `result-rematch-${key.toLowerCase()}.png`);
              }
              await page.evaluate(h => { document.querySelector('#rematch').innerHTML = h; }, before.rematch);
              R.hits = await buttons('#matchEnd');
              await uncss(quiet);
              await page.evaluate(b => { document.querySelector('#matchEnd').classList.toggle('off', b.off); document.querySelector('#game').classList.toggle('match-over', b.over); }, before);
              F.result = R;
            } catch (e) { errors.push('wynik: ' + e.message.split('\n')[0]); }
            try {
              // powtórka nokautu: napis i przycisk POMIŃ nad sceną powtórki
              const wasOff = await page.evaluate(() => { const k = document.querySelector('#koReplay'), off = k.classList.contains('off'); k.classList.remove('off'); document.querySelector('#koReplayLabel').textContent = 'DECYDUJĄCY CIOS'; return off; });
              await wait(200);
              F.replay = {label: await cut('#koReplayLabel', 'fight-replay-label.png', {pad: 8}), skip: await cut('#koReplaySkip', 'fight-replay-skip.png', {pad: 6})};
              await page.evaluate(off => { document.querySelector('#koReplay').classList.toggle('off', off); }, wasOff);
            } catch (e) { errors.push('powtórka: ' + e.message.split('\n')[0]); }
            try {
              // trening: przycisk „ĆWICZENIE” na dole ekranu (w zwykłej walce ukryty)
              const shown = await css('#trainingSettings{display:block!important}'); await wait(150);
              F.training = await cut('#trainingSettings', 'fight-training.png', {pad: 6});
              await uncss(shown);
            } catch (e) { errors.push('trening: ' + e.message.split('\n')[0]); }
            await page.$eval('#pauseResume', e => e.click()); await wait(500);
          }
          F.controlsBox = await rect('#controls');
        }
        manifest.screens.fight = F; save();
      } catch (e) { if (attempt) errors.push(`walka ${name}: ` + e.message.split('\n')[0]); else console.log('walka', name, 'ponowna próba:', e.message.split('\n')[0]); await page.evaluate(() => { if (window.__skinRaf) { window.requestAnimationFrame = window.__skinRaf; window.__skinRaf = null; for (const cb of window.__skinHeld.splice(0)) requestAnimationFrame(cb); } }).catch(() => {}); }
    }
  } else if (!chrome) errors.push('walka: brak Google Chrome, ekran walki pominięty');

  // 10. ARCADE i TURNIEJ: ekran zawodników z jedną zakładką oraz plansza kampanii
  // (ścieżka siedmiu rywali w arcade, drabinka w turnieju). Plansza zależy od losowania, więc Unity
  // składa ją z części zdjętych z oryginału: tło, wiersze zawodników, znaczniki, karty, pary „X VS Y”.
  if (!ONLY || ONLY === 'campaign') try {
    await page.goto(BASE + '/', {waitUntil: 'load', timeout: 90000}); await wait(4500);
    await tap('#go', 3000); await tap('#accountGuest', 1800);
    if (await vis('#startFilmSkip')) await tap('#startFilmSkip', 1500);
    for (let i = 0; i < 40 && !(await vis('#modePlay')); i++) await wait(500);
    await wait(1000);
    for (let i = 0; i < 20 && (await focused()) !== 'tournamentMode'; i++) await tap('#modeFollowing', 450);
    await tap('#modePlay', 2200); await tap('#setupNext', 3500); await settle();
    const C = {names: FIGHTERS, rosterTabs: []};
    for (let p = 0; p < 8; p++) {
      await page.evaluate(i => { const r = window.BRAX_ROSTER; r.setRole('player'); r.choose(i); }, p); await wait(380);
      C.rosterTabs[p] = await patch('.roster-role', `roster-tabs-auto-${p}.png`, 2);
    }
    await page.evaluate(() => window.BRAX_ROSTER.choose(0)); await wait(400);
    await page.click('#rosterCarousel .rc-focused');
    for (let i = 0; i < 40 && !(await vis('#campaignStart')); i++) await wait(500);
    if (!(await vis('#campaignStart'))) throw new Error('brak planszy turnieju');
    await wait(1500); await settle();
    const ALL = [...FIGHTERS, 'BOSS'];
    const loaded = () => page.evaluate(() => Promise.all([...document.querySelectorAll('#campaignScreen img')].map(i => i.complete ? 0 : new Promise(d => { i.onload = i.onerror = d; setTimeout(d, 4000); })))).then(() => wait(140));

    // ----- TURNIEJ -----
    const T = {rows: {}, pending: {}};
    const draw = (rounds, player, current) => page.evaluate(([rounds, player, current]) => {
      const run = {mode: 'tournament', player, rounds, finished: false};
      run.current = current ? rounds[current[0]][current[1]] : null;
      document.querySelector('#campaignBracket').innerHTML = window.BRAX_CHAMPIONSHIP.tournamentView(run);
      const box = document.querySelector('#campaignBracket svg g > g > rect[rx="8"]').parentNode, k = [...box.children];
      const row = document.createElementNS('http://www.w3.org/2000/svg', 'g'); row.id = 'skinRow'; box.insertBefore(row, k[2]); for (const e of k.slice(2, 5)) row.appendChild(e);
      k[5].id = 'skinMark'; k[0].id = 'skinBox';
    }, [rounds, player, current]);
    const quarter = (a, b, winner) => [[{a, b, winner: winner || null}, {a: 'VEXA', b: 'KROV', winner: null}, {a: 'NINA', b: 'DANNY', winner: null}, {a: 'BEAR', b: 'DEMON', winner: null}]];
    // wszystkie portrety drabinki w pamięci przeglądarki, zanim zaczną się zrzuty
    for (const pair of [['BRAX', 'NYXA'], ['BOSS', 'BRAX']]) { await draw(quarter(pair[0], pair[1]), '', null); await wait(400); }
    await page.evaluate(() => Promise.all([...new Set([...document.querySelectorAll('#campaignBracket image')].map(i => i.getAttribute('href')))].concat(['brax', 'nyxa', 'vexa', 'krov', 'nina', 'danny', 'bear', 'demon', 'boss'].map(n => `/assets/portraits/${n}.webp`)).map(src => new Promise(d => { const i = new Image(); i.onload = i.onerror = d; i.src = src; setTimeout(d, 6000); }))));
    await draw(quarter('BRAX', 'NYXA'), '', null); await wait(900);
    T.hrefs = await page.evaluate(() => [...document.querySelectorAll('#campaignBracket image')].length);
    // tło: pusta drabinka (ramki, linie, nagłówki), bez zawodników i bez tekstu stanu
    await page.evaluate(() => {
      for (const g of document.querySelectorAll('#campaignBracket svg g > g')) { const box = g.querySelector(':scope > rect[rx="8"]'); if (!box) continue; for (const e of [...g.children]) if (e !== box && !(e.tagName === 'path' && e.getAttribute('stroke') === '#7c917066')) e.remove(); }
      document.querySelector('#campaignStatus').textContent = 'RUNDA 1 · BRAX VS DANNY';
    });
    await wait(250);
    T.background = await full('campaign-tournament.jpg', ['#campaignStatus']);
    T.status = await textStyle('#campaignStatus');
    T.tree = await rect('#campaignBracket svg');
    T.hits = await buttons('#campaignScreen');
    // wiersz zawodnika w czterech stanach (zwykły, przegrany, gracz, gracz po przegranej) - w miejscu pierwszego wiersza
    for (const n of ALL) {
      const other = n === 'NYXA' ? 'BRAX' : 'NYXA', v = {};
      await draw(quarter(n, other), '', null); await wait(160); v.normal = await cut('#skinRow', `campaign-row-${n}.png`, {pad: 2});
      await draw(quarter(n, other, other), '', null); await wait(160); v.lost = await cut('#skinRow', `campaign-row-${n}-lost.png`, {pad: 2});
      if (n !== 'BOSS') {
        await draw(quarter(n, other), n, null); await wait(160); v.player = await cut('#skinRow', `campaign-row-${n}-you.png`, {pad: 2});
        await draw(quarter(n, other, other), n, null); await wait(160); v.playerLost = await cut('#skinRow', `campaign-row-${n}-you-lost.png`, {pad: 2});
      }
      T.rows[n] = v;
    }
    await draw(quarter('BRAX', 'NYXA'), 'BRAX', null); await wait(160); T.you = await cut('#skinMark', 'campaign-mark-you.png', {pad: 2});
    await draw(quarter('BRAX', 'NYXA', 'BRAX'), '', null); await wait(160); T.won = await cut('#skinMark', 'campaign-mark-won.png', {pad: 2});
    await draw(quarter('BRAX', 'NYXA'), '', [0, 0]); await page.evaluate(() => document.querySelector('#skinBox').setAttribute('fill', 'none')); await wait(160);
    T.active = await cut('#skinBox', 'campaign-active.png', {pad: 3});
    // „Zwycięzca QF n” / „Zwycięzca SF n” - puste miejsca dalszych rund
    await draw(quarter('BRAX', 'NYXA'), '', null);
    const pending = await page.evaluate(() => { const out = []; const groups = [...document.querySelectorAll('#campaignBracket svg g > g')].filter(g => g.querySelector(':scope > rect[rx="8"]')); groups.slice(4).forEach((g, bi) => { const k = [...g.children].filter(e => e.id !== 'skinRow'); for (let row = 0; row < 2; row++) { const part = k.slice(2 + row * 4, 5 + row * 4); if (part.length < 3 || part[0].tagName !== 'circle') continue; const w = document.createElementNS('http://www.w3.org/2000/svg', 'g'); w.id = `skinPending${bi}${row}`; g.insertBefore(w, part[0]); for (const e of part) w.appendChild(e); out.push([bi < 2 ? 1 : 2, bi < 2 ? bi : 0, row, w.id]); } }); return out; });
    await wait(160);
    for (const [r, i, k, id] of pending) T.pending[`${r}-${i}-${k}`] = await cut('#' + id, `campaign-pending-${r}-${i}-${k}.png`, {pad: 2});
    // przycisk startu po zakończeniu turnieju
    await page.evaluate(() => { document.querySelector('#campaignStart').textContent = 'ZAGRAJ OD NOWA'; }); await wait(500);
    T.again = await patch('#campaignStart', 'campaign-tournament-again.png', 12);
    await page.evaluate(() => { document.querySelector('#campaignStart').textContent = 'WALCZ →'; }); await wait(400);
    C.tournament = T; manifest.screens.campaign = C; save();

    // ----- ARCADE ----- (ta sama plansza w układzie ścieżki; budowana tak jak campaignBoard() w oryginale)
    const A = {cards: {}, numbers: {}, versus: {}};
    const board = state => page.evaluate(c => {
      const $ = s => document.querySelector(s), name = id => window.BRAX_FIGHTER_NAME?.(id) ?? id;
      const P = n => n ? '<img src="/assets/portraits/' + n.toLowerCase() + '.webp" alt="' + name(n) + '" draggable="false">' : '<div class="campaign-unknown">?</div>';
      const opponent = c.rival === undefined ? c.opponents[c.index] : c.rival;
      $('#campaignTitle').textContent = 'ARCADE';
      $('#campaignMatchup').innerHTML = '<span class="matchup-fighter"><i class="mini-portrait">' + P(c.player) + '</i><b>' + name(c.player) + '</b></span><em>VS</em><span class="matchup-fighter"><i class="mini-portrait">' + P(opponent) + '</i><b>' + name(opponent || 'KONIEC') + '</b></span>';
      $('#campaignStatus').textContent = 'WALKA 3 / 7 · BRAX VS KROV';
      $('#campaignScreen').classList.remove('tournament-layout'); const b = $('#campaignBracket'); b.textContent = ''; b.classList.add('arcade-path');
      for (const [i, n] of c.opponents.entries()) { const card = document.createElement('div'), done = i < c.index, current = i === c.index; card.className = 'campaign-fighter' + (done ? ' completed' : current ? ' current' : ''); card.innerHTML = '<div class="campaign-portrait">' + P(n) + '</div><b class="campaign-number">' + String(i + 1).padStart(2, '0') + '</b><div class="campaign-fighter-caption"><small>' + (done ? '✓ POKONANY' : current ? (c.eliminated ? '✕ PRZEGRANA' : 'NASTĘPNA WALKA') : 'PRZED TOBĄ') + '</small><strong>' + name(n) + '</strong></div>'; b.appendChild(card); }
      $('#campaignNote').textContent = 'Pokonaj siedmiu różnych przeciwników.'; $('#campaignStart').textContent = 'WALCZ →';
    }, state);
    const seven = first => [first, ...FIGHTERS.filter(n => n !== first)].slice(0, 7);
    await board({player: 'BRAX', opponents: seven('NYXA'), index: -1}); await wait(900); await loaded(); await settle();
    A.background = await full('campaign-arcade.jpg', ['.campaign-fighter', '#campaignStatus', '#campaignMatchup']);
    A.status = await textStyle('#campaignStatus');
    A.hits = await buttons('#campaignScreen');
    A.slots = await page.evaluate(() => [...document.querySelectorAll('#campaignBracket .campaign-fighter')].map(e => { const r = e.getBoundingClientRect(); return [r.left, r.top, r.width, r.height].map(v => Math.round(v * 100) / 100); }));
    const first = '#campaignBracket .campaign-fighter:nth-child(1)';
    for (const n of FIGHTERS) {
      const v = {};
      for (const [key, index, eliminated] of [['upcoming', -1, false], ['current', 0, false], ['lost', 0, true], ['done', 1, false]]) {
        await board({player: n === 'BRAX' ? 'NYXA' : 'BRAX', opponents: seven(n), index, eliminated}); await loaded();
        v[key] = await cut(first, `campaign-card-${n}-${key}.png`, {pad: 3, hide: [first + ' .campaign-number']});
      }
      A.cards[n] = v;
    }
    for (const [key, index] of [['upcoming', -1], ['done', 7]]) {
      await board({player: 'BRAX', opponents: seven('NYXA'), index}); await loaded(); A.numbers[key] = [];
      for (let i = 0; i < 7; i++) A.numbers[key][i] = await cut(`#campaignBracket .campaign-fighter:nth-child(${i + 1}) .campaign-number`, `campaign-number-${key}-${i + 1}.png`, {pad: 6});
    }
    A.numbers.current = [];
    for (let i = 0; i < 7; i++) { await board({player: 'BRAX', opponents: seven('NYXA'), index: i}); await loaded(); A.numbers.current[i] = await cut(`#campaignBracket .campaign-fighter:nth-child(${i + 1}) .campaign-number`, `campaign-number-current-${i + 1}.png`, {pad: 6}); }
    // nagłówek „X VS Y”: każda para, zwycięzca („X VS X”) i koniec po przegranej („X VS KONIEC”)
    for (const p of FIGHTERS) {
      A.versus[p] = {};
      for (const o of [...FIGHTERS.filter(n => n !== p), 'BOSS', p, '']) {
        await board({player: p, opponents: seven(p === 'NYXA' ? 'BRAX' : 'NYXA'), index: -1, rival: o || null}); await loaded();
        A.versus[p][o || 'END'] = await cut('#campaignMatchup', `campaign-vs-${p}-${o || 'end'}.png`, {pad: 3});
      }
    }
    await board({player: 'BRAX', opponents: seven('NYXA'), index: -1});
    await page.evaluate(() => { document.querySelector('#campaignStart').textContent = 'ZAGRAJ OD NOWA'; }); await wait(500);
    A.again = await patch('#campaignStart', 'campaign-arcade-again.png', 12);
    C.arcade = A; manifest.screens.campaign = C; save();

    // ----- SURVIVAL ----- (plansza między walkami, jak survivalBoard() w oryginale)
    const V = {numbers: [], hp: []};
    const survival = (score, hp, finished) => page.evaluate(([score, hp, finished]) => {
      const $ = s => document.querySelector(s);
      $('#campaignTitle').textContent = 'SURVIVAL'; $('#campaignScreen').classList.remove('tournament-layout'); $('#campaignBracket').classList.remove('arcade-path');
      $('#campaignStatus').textContent = 'ZWYCIĘSTWA: 3 · REKORD: 7';
      $('#campaignBracket').innerHTML = '<div class="survival-summary"><strong>' + score + '</strong><span>POKONANYCH RYWALI</span><p>' + (finished ? 'Seria zakończona. Spróbuj pobić swój rekord.' : 'ZDROWIE NA KOLEJNĄ WALKĘ: ' + hp + '/100') + '</p></div>';
      $('#campaignNote').textContent = 'Jedna runda na rywala. Po wygranej odzyskujesz 20 zdrowia. Przegrana kończy serię.';
      $('#campaignStart').textContent = finished ? 'NOWA SERIA' : 'KOLEJNA WALKA →';
    }, [score, hp, finished]);
    await survival(3, 80, false); await wait(700); await settle();
    V.background = await full('campaign-survival.jpg', ['#campaignStatus', '#campaignMatchup', '.survival-summary strong', '.survival-summary p']);
    V.status = await textStyle('#campaignStatus');
    V.hits = await buttons('#campaignScreen');
    for (let n = 0; n <= 30; n++) { await page.evaluate(n => { document.querySelector('.survival-summary strong').textContent = n; }, n); V.numbers[n] = await cut('.survival-summary strong', `campaign-survival-score-${n}.png`, {pad: 6}); }
    for (let n = 1; n <= 100; n++) { await page.evaluate(n => { document.querySelector('.survival-summary p').textContent = 'ZDROWIE NA KOLEJNĄ WALKĘ: ' + n + '/100'; }, n); V.hp[n] = await cut('.survival-summary p', `campaign-survival-hp-${n}.png`, {pad: 4}); }
    await survival(3, 80, true); await wait(500);
    V.over = await cut('.survival-summary p', 'campaign-survival-over.png', {pad: 4});
    V.again = await patch('#campaignStart', 'campaign-survival-again.png', 12);
    C.survival = V; manifest.screens.campaign = C; save();
  } catch (e) { errors.push('kampania: ' + e.message.split('\n')[0]); }

  // 11. WYZWANIA I REKORDY (trzy karty) oraz ustawienia SURVIVAL (poziom, rekordy).
  if (!ONLY || ONLY === 'hub') try {
    await page.goto(BASE + '/', {waitUntil: 'load', timeout: 90000}); await wait(4500);
    await tap('#go', 3000); await tap('#accountGuest', 1800);
    if (await vis('#startFilmSkip')) await tap('#startFilmSkip', 1500);
    for (let i = 0; i < 40 && !(await vis('#modePlay')); i++) await wait(500);
    await wait(1000);
    for (let i = 0; i < 20 && (await focused()) !== 'hubMode'; i++) await tap('#modeFollowing', 450);
    await tap('#modePlay', 3000); await settle();
    if (!(await vis('#survivalMode'))) throw new Error('brak ekranu wyzwań i rekordów');
    const chipOf = async scope => ({name: await textStyle(scope + ' .ui-player-chip span'), you: await textStyle(scope + ' .ui-player-chip b')});
    const H = {};
    H.background = await full('hub.jpg', ['#challengeHub .ui-player-chip span', '#challengeHub .ui-player-chip b']);
    H.chip = await chipOf('#challengeHub');
    H.hits = await buttons('#challengeHub');
    manifest.screens.hub = H; save();
    await tap('#survivalMode', 3000); await settle();
    if (!(await vis('#survivalStart'))) throw new Error('brak ekranu survival');
    const live = ['#survivalScreen .ui-player-chip span', '#survivalScreen .ui-player-chip b', '#survivalBest', '#survivalBestNote', '#uiOwnSurvival', '#uiOwnSurvivalNote'];
    const U = {states: {}};
    // teksty rekordów mierzone na stałej treści (Unity wpisuje własne wartości tą samą czcionką)
    await page.evaluate(() => { const set = (id, t) => { const e = document.getElementById(id); if (e) e.textContent = t; }; set('survivalBest', '—'); set('survivalBestNote', 'Brak połączenia. Spróbuj ponownie.'); set('uiOwnSurvival', '—'); set('uiOwnSurvivalNote', 'Brak połączenia.'); });
    for (const level of ['survival-easy', 'survival-normal', 'survival-hard']) {
      // po zmianie poziomu oryginał pobiera ranking i sam wpisuje teksty - czekamy, aż skończy, i dopiero ustawiamy stałą treść
      await page.$eval('#' + level, e => e.click()); await wait(2600);
      await page.evaluate(() => { const set = (id, t) => { const e = document.getElementById(id); if (e) e.textContent = t; }; set('survivalBest', '—'); set('survivalBestNote', 'Brak połączenia. Spróbuj ponownie.'); set('uiOwnSurvival', '—'); set('uiOwnSurvivalNote', 'Brak połączenia.'); });
      await wait(150);
      U.states[level] = await full(`survival-${level}.jpg`, live);
    }
    U.text = {best: await textStyle('#survivalBest'), bestNote: await textStyle('#survivalBestNote'), own: await textStyle('#uiOwnSurvival'), ownNote: await textStyle('#uiOwnSurvivalNote')};
    U.chip = await chipOf('#survivalScreen');
    U.hits = await buttons('#survivalScreen');
    await page.$eval('#survival-normal', e => e.click()); await wait(300);
    manifest.screens.survival = U; save();
  } catch (e) { errors.push('wyzwania i rekordy: ' + e.message.split('\n')[0]); }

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
