// Installs the app on the connected phone (in CI a virtual one), uses it the way a person
// would, checks what it does and takes pictures along the way.
//
//   node android/tests/phone.mjs voltlings.apk results
//   node android/tests/phone.mjs voltlings.apk results "all-items careful"
//
// The words make the app behave as it does on other makers' phones (see HeroService.dump):
// "all-items" asks the status bar for every item, as on Xiaomi, and "careful" waits longer
// around animations, as on every phone that is not Google's own.
//
// Needs adb, ImageMagick, and a phone that allows "adb root": Google's virtual phones
// without the Play Store do, and they also let us talk to the app's web page.

import { execFileSync, spawnSync } from 'node:child_process';
import { mkdirSync, writeFileSync, appendFileSync } from 'node:fs';
import { createServer } from 'node:http';
import { join } from 'node:path';

const [apk, out, words = ''] = process.argv.slice(2);
const allItems = /\ball-items\b/.test(words), careful = /\bcareful\b/.test(words);
const APP = 'io.github.dhriti007.voltlings';
const SERVICE = `${APP}/${APP}.HeroService`;
mkdirSync(out, { recursive: true });

const sleep = (ms) => new Promise((r) => setTimeout(r, ms));
const adb = (...args) => execFileSync('adb', args, { encoding: 'utf8', maxBuffer: 1 << 28, timeout: 120_000 });
const sh = (command) => {
  try {
    return adb('shell', command).trim();
  } catch (e) {
    return `(failed: ${command}) ${e.stdout || ''}${e.stderr || ''}`.trim();
  }
};

let failures = 0;
const keep = (name, text) => writeFileSync(join(out, name), text);
const log = (line) => {
  console.log(line);
  appendFileSync(join(out, 'checks.txt'), line + '\n');
};
const check = (name, ok, got = '') => {
  if (!ok) failures++;
  log(`${ok ? 'PASS' : 'FAIL'}  ${name}${ok ? '' : '\n        got: ' + (typeof got === 'string' ? got : JSON.stringify(got)).replace(/\n/g, '\n        ')}`);
  // what the screen looked like when it went wrong, and what Android says about its bars and windows
  if (!ok) {
    try { shot(`failed-${failures}`); } catch { /* the phone may be the thing that is wrong */ }
    keep(`failed-${failures}.txt`, sh('dumpsys window | grep -i -E "InsetsSource|ITYPE_STATUS_BAR|statusBars|ControlTarget|Transient|mCurrentFocus|mFocusedApp|requestedVisib|Voltlings|StatusBar" | head -120'));
  }
};
writeFileSync(join(out, 'checks.txt'), '');

// ---------- the phone ----------

const battery = (level, charging = false) =>
  sh(`dumpsys battery set level ${level}; ` + (charging ? 'dumpsys battery set ac 1; dumpsys battery set status 2' : 'dumpsys battery set ac 0; dumpsys battery set usb 0; dumpsys battery set wireless 0; dumpsys battery set status 3'));

/** What the service says about itself (HeroService.details). */
function details() {
  const text = sh(`dumpsys activity service ${APP}/.HeroService`);
  const box = (m) => m && m.slice(1, 5).map(Number);
  return {
    text,
    state: text.match(/state: (\w+)/)?.[1] || 'none',
    looks: Number(text.match(/looks: (\d+)/)?.[1] || 0),
    how: text.match(/icon: (.*?) \[/)?.[1] || null,
    icon: box(text.match(/icon: .*?\[(-?\d+),(-?\d+)\]\[(-?\d+),(-?\d+)\]/)),
    window: box(text.match(/ is (-?\d+),(-?\d+), (\d+)x(\d+)/)),
    // the battery icon that an open panel shows in its own rows, once the hero is on it
    panelIcon: box(text.match(/panel icon: by [^[\n]*\[(-?\d+),(-?\d+)\]\[(-?\d+),(-?\d+)\] gaps -?\d+ -?\d+$/m)),
    panelOpen: /panel open: true/.test(text),
    showing: / showing$/m.test(text),
    asked: text.match(/asked (-?\d+),(-?\d+)/)?.slice(1).map(Number),
  };
}

async function until(state, ms = 6000) {
  return untilThat((d) => d.state === state, ms);
}

async function untilThat(is, ms = 6000) {
  const end = Date.now() + ms;
  let d;
  do {
    d = details();
    if (is(d)) return d;
    await sleep(250);
  } while (Date.now() < end);
  return d;
}

const PNG = Buffer.from([0x89, 0x50, 0x4e, 0x47]);
let display = ''; // newer phones want to know which screen is meant
function capture(file) {
  let said = '';
  for (let i = 0; i < 6; i++) {
    let all;
    try {
      all = execFileSync('adb', ['exec-out', `screencap ${display} -p 2>&1`], { maxBuffer: 1 << 28 });
    } catch (e) {
      all = Buffer.from(String(e));
    }
    const start = all.indexOf(PNG); // some say a few words first
    if (start >= 0) return writeFileSync(file, all.subarray(start));
    said = all.toString('latin1').slice(0, 600);
    const id = sh('dumpsys SurfaceFlinger --display-id').match(/Display (\d+)/)?.[1];
    display = !display && id ? `-d ${id}` : '';
    execFileSync('sleep', ['2']);
  }
  throw new Error(`no picture of the screen: ${said}\n${sh('dumpsys SurfaceFlinger --display-id')}`);
}
const magick = (...args) => execFileSync('convert', args, { stdio: ['ignore', 'pipe', 'pipe'] });

/** How many pixels of two pictures are clearly not the same. */
const differ = (a, b) => Number(String(spawnSync('compare', ['-metric', 'AE', '-fuzz', '12%', a, b, 'null:']).stderr).trim().split(/[\s(]/)[0]) || 0;

let barHeight = 80;
/** The whole screen at half size, and the right end of the status bar at full size (`tall`: further down than the bar). */
function shot(name, { bar = true, full = true, tall = 0 } = {}) {
  capture('/tmp/screen.png');
  if (full) magick('/tmp/screen.png', '-resize', '50%', '-quality', '82', join(out, `${name}.jpg`));
  if (bar) magick('/tmp/screen.png', '-gravity', 'NorthEast', '-crop', `480x${Math.round(Math.max(barHeight * 1.25, tall))}+0+0`, '+repage', join(out, `${name}-bar.png`));
}

/** How many pixels of the last picture of the screen have the colour of the hero's outline, in a box [x, y, wide, high]. */
function ink([x, y, w, h]) {
  const count = spawnSync('convert', ['/tmp/screen.png', '-crop', `${w}x${h}+${x}+${Math.max(0, y)}`, '+repage', '-alpha', 'off', '-fuzz', '3%', '-fill', 'white', '+opaque', '#1F1B2E', '-fill', 'black', '-opaque', '#1F1B2E', '-colorspace', 'Gray', '-format', '%[fx:round((1-mean)*w*h)]', 'info:']);
  return Number(String(count.stdout).trim()) || 0;
}

/** Does the hero's window lie over this icon? An icon's box can be as tall as its whole row: then the icon is in its middle. */
function covers(window, icon) {
  if (!window || !icon) return false;
  const middle = (icon[1] + icon[3]) / 2, half = Math.min((icon[3] - icon[1]) / 2, 0.045 * dpi);
  return window[0] <= icon[0] && window[0] + window[2] >= icon[2] && window[1] <= middle - half && window[1] + window[3] >= middle + half;
}

/** Several status bars under each other, with their names. */
function sheet(name, parts) {
  magick(...parts.flatMap(([label, file]) => ['(', file, '-scale', '200%', '-gravity', 'West', '-background', '#777', '-splice', '260x0', '-pointsize', '26', '-fill', 'white', '-annotate', '+10+0', label, ')']), '-background', '#777', '-append', join(out, `${name}.png`));
}

// ---------- other apps' screens ----------

/** The app that is in front. */
const front = () => sh('dumpsys activity activities | grep -m1 -i -E "topResumedActivity|mResumedActivity|ResumedActivity"');

/**
 * A finger on the glass. The `input tap` of Android 11 does not say that it is a finger, and the file list
 * of Android's picker listens to nothing else, so there the emulator touches its screen itself.
 */
function finger(x, y) {
  if (Number(sh('getprop ro.build.version.sdk')) > 30) return void sh(`input tap ${x} ${y}`);
  for (const down of ['1', '0']) {
    adb('emu', 'event', 'mouse', String(x), String(y), '0', down);
    execFileSync('sleep', ['0.1']);
  }
}

/** Taps on the first thing on the screen whose words or description match. Returns those words, or null. */
let screenXml = '';
function tapNow(words) {
  for (const [node] of screenXml.matchAll(/<node [^>]*>/g)) {
    const said = [node.match(/ text="([^"]*)"/)?.[1], node.match(/ content-desc="([^"]*)"/)?.[1]].find((t) => t && words.test(t));
    const at = said && node.match(/bounds="\[(\d+),(\d+)\]\[(\d+),(\d+)\]"/)?.slice(1).map(Number);
    if (!at) continue;
    finger(Math.round((at[0] + at[2]) / 2), Math.round((at[1] + at[3]) / 2));
    return said;
  }
  return null;
}

/** The same, with some patience, and in any app. */
async function tapOn(words, tries = 5) {
  for (let i = 0; i < tries; i++) {
    sh('uiautomator dump /sdcard/screen.xml');
    screenXml = sh('cat /sdcard/screen.xml');
    // Google's virtual phones lack a part that their System UI wants at a nearly empty battery.
    // It then "keeps stopping", and says so on top of everything.
    if (/keeps stopping|has stopped|isn.t responding/i.test(screenXml)) tapNow(/^(close app|wait|ok)$/i);
    else {
      const said = tapNow(words);
      if (said) return said;
    }
    await sleep(1500);
  }
  return null;
}

// ---------- the page inside the app ----------

async function openPage() {
  for (let i = 0; i < 20; i++) {
    try {
      const pid = sh(`pidof ${APP}`).split(' ')[0];
      adb('forward', 'tcp:9333', `localabstract:webview_devtools_remote_${pid}`);
      const tabs = await (await fetch('http://127.0.0.1:9333/json')).json();
      const socket = new WebSocket(tabs.find((t) => t.type === 'page').webSocketDebuggerUrl);
      await new Promise((ok, no) => ((socket.onopen = ok), (socket.onerror = no)));
      let id = 0;
      const waiting = new Map();
      socket.onmessage = (m) => {
        const answer = JSON.parse(m.data);
        waiting.get(answer.id)?.(answer.result);
        waiting.delete(answer.id);
      };
      const run = (expression) =>
        new Promise((ok) => {
          waiting.set(++id, (r) => ok(r?.exceptionDetails ? `(error) ${r.exceptionDetails.exception?.description || r.exceptionDetails.text}` : r?.result?.value));
          socket.send(JSON.stringify({ id, method: 'Runtime.evaluate', params: { expression, returnByValue: true, awaitPromise: true, userGesture: true } }));
          setTimeout(() => ok('(no answer)'), 8000);
        });
      const page = {
        run,
        text: (sel) => run(`document.querySelector(${JSON.stringify(sel)}).innerText`),
        click: (sel) => run(`document.querySelector(${JSON.stringify(sel)}).click()`),
        close: () => socket.close(),
      };
      if (await page.run('!!window.VoltlingsAndroid && !!document.querySelector("#heroName").textContent')) return page;
      socket.close();
    } catch {
      // not up yet
    }
    await sleep(700);
  }
  return null;
}

const openApp = async () => {
  sh(`am start -W -n ${APP}/.MainActivity`);
  await sleep(1200);
};
const home = async () => {
  sh('input keyevent KEYCODE_HOME');
  await sleep(900);
};

// ---------- the test ----------

const root = sh('true') === '' && (() => { try { return adb('root'); } catch (e) { return String(e.stdout || e); } })();
adb('wait-for-device');
const model = `Android ${sh('getprop ro.build.version.release')} (API ${sh('getprop ro.build.version.sdk')}), ${sh('getprop ro.product.model')}, ${sh('wm size')}, ${sh('wm density')}`;
const sdk = Number(sh('getprop ro.build.version.sdk'));
const dpi = Number(sh('wm density').match(/(\d+)\s*$/)?.[1]) || 420;
/** How far down the top rows of an open panel reach (as in Finder.reach), and a bar more: for the pictures. */
const panelRows = () => Math.round(Math.max(barHeight * 2.6, barHeight + (64 * dpi) / 160) + barHeight);
log(`# ${model}\n# adb root: ${String(root).trim()}, WebView ${sh('dumpsys webviewupdate').match(/Current WebView package.*: \((.*)\)/)?.[1] || 'unknown'}\n`);

sh('settings put global stay_on_while_plugged_in 0; settings put system screen_off_timeout 1800000; settings put secure immersive_mode_confirmations confirmed; svc power stayon true');
sh('input keyevent KEYCODE_WAKEUP; wm dismiss-keyguard');
battery(64);
sh('logcat -c; logcat -b crash -c');
await home();
shot('00-before', { full: false });

// A new virtual phone restarts Google Play services once, a minute or two after its first start, and
// Android then closes every app that shows a web page. Wait until that is over.
for (let since = Date.now(), last = '', end = Date.now() + 240_000; Date.now() < end && Date.now() - since < 60_000; await sleep(3000)) {
  const now = sh('pidof com.google.android.gms.persistent');
  if (now !== last) since = Date.now();
  last = now;
}

// a picture among the phone's files, to be picked later on: a blue star on white
magick('-size', '360x360', 'xc:white', '-fill', '#1971c2', '-draw', 'polygon 180,30 222,135 335,140 246,210 277,320 180,257 83,320 114,210 25,140 138,135', '/tmp/blue-star.png');
sh('mkdir -p /sdcard/Download');
adb('push', '/tmp/blue-star.png', '/sdcard/Download/blue-star.png');
sh('content call --uri content://media --method scan_volume --arg external_primary');

adb('install', '-r', apk);
check('it installs', sh(`pm list packages ${APP}`).includes(APP), sh(`pm list packages ${APP}`));
check('it asks for no permission at all', !/requested permissions:/.test(sh(`dumpsys package ${APP}`)), sh(`dumpsys package ${APP} | grep -A6 'requested permissions'`));

// ---- 1. the first start ----
await openApp();
let page = await openPage();
await sleep(1000);
shot('01-first-start');
check('the page is there', !!page);
if (page) {
  check('it asks to put the hero on the icon', (await page.text('#spotTitle')) === 'Put Citro on your battery icon', await page.text('#spotTitle'));
  check("it has the phone's own reading", (await page.text('#headline')) === 'Citro is cruising.', await page.text('#headline'));
  await page.click('[data-ask=allow]');
  await sleep(2500);
  check('the button opens the Accessibility settings', /accessibility/i.test(sh('dumpsys activity activities | grep -m3 -i -E "topResumedActivity|mResumedActivity|ResumedActivity"')), sh('dumpsys activity activities | grep -i ResumedActivity'));
  shot('02-settings');
}
sh(`am start -a android.settings.ACCESSIBILITY_DETAILS_SETTINGS --es android.intent.extra.COMPONENT_NAME ${SERVICE}`);
await sleep(2500);
shot('03-service-page');
await home();

// ---- 2. switched on ----
sh(`appops set ${APP} ACCESS_RESTRICTED_SETTINGS allow`);
sh(`settings put secure enabled_accessibility_services ${SERVICE}; settings put secure accessibility_enabled 1`);
let d = await until('on', 15000);
if (words.trim()) {
  // from here on, as on another maker's phone
  log(`\nas on another maker's phone: ${words}\n`);
  sh(`dumpsys activity service ${APP}/.HeroService ${words}`);
  await sleep(1500);
  d = await until('on', 8000);
}
await sleep(1500);
d = details();
log('\n' + d.text + '\n');
check('the details name the version of the app', /, Voltlings \d+\.\d+\.\d+ \(\d+\)\n/.test(d.text), d.text.split('\n')[0]);
if (allItems) check('all items of the bar are asked for', /icon: .*, all items asked/.test(d.text), d.text);
else check('only the items for screen readers are asked for', !/all items asked/.test(d.text), d.text);
if (careful) check('it keeps more distance', /state: .*, careful/.test(d.text), d.text);
barHeight = Number(d.text.match(/, bar (\d+)/)?.[1] || barHeight);
check('the hero is on the icon', d.state === 'on' && d.showing, d.text);
check('the icon was found by its name', d.how === 'by name', d.how);
check('the window is where it should be', d.asked && d.window && d.asked[0] === d.window[0] && d.asked[1] === d.window[1], [d.asked, d.window]);
check('the window covers the whole icon', d.icon && d.window && d.window[0] <= d.icon[0] && d.window[0] + d.window[2] >= d.icon[2] && d.window[1] <= Math.max(d.icon[1], 0) && d.window[1] + d.window[3] >= Math.min(d.icon[3], barHeight), [d.icon, d.window]);
shot('04-home');

// ---- 3. every mood, on the home screen ----
const moods = [];
for (const [level, charging] of [[100, false], [92, false], [64, false], [35, false], [16, false], [5, false]]) {
  battery(level, charging);
  const start = Date.now();
  while (!details().text.includes(`battery: ${level}`) && Date.now() - start < 20_000) await sleep(200);
  check(`${level}%: the hero knows it`, details().text.includes(`battery: ${level}`), details().text);
  await sleep(700);
  shot(`mood-${level}`, { full: false });
  moods.push([`${level}%`, join(out, `mood-${level}-bar.png`)]);
}
sheet('05-moods', moods);

// ---- 4. plugging in ----
battery(45, false);
await sleep(1500);
battery(45, true);
const plug = [];
const t0 = Date.now();
let seen = '';
const early = [];
if (careful) {
  await sleep(900);
  early.push(`${((Date.now() - t0) / 1000).toFixed(1)} s ${details().state}`);
}
for (let i = 0; i < 10; i++) {
  shot(`plug-${i}`, { full: false });
  const now = details();
  const seconds = (Date.now() - t0) / 1000, at = seconds.toFixed(1);
  plug.push([`${at} s, ${now.state}`, join(out, `plug-${i}-bar.png`)]);
  seen += `\n===== ${at} s\n${now.text}\n`;
  if (seconds > 0.8 && seconds < 3.6) early.push(`${at} s ${now.state}`);
}
if (careful) check('plugging in: it stays away until an animation is surely over', early.length > 0 && early.every((e) => e.endsWith('aside')), early);
keep('plug.txt', seen);
check("the phone's own charging animation is left alone", seen.split('=====').filter((t) => /state: on/.test(t) && /(system_icons|battery) [^\n]* hidden/.test(t)).length <= 1, seen);
await sleep(6000);
shot('plug-9', { full: false });
plug.push(['later', join(out, 'plug-9-bar.png')]);
sheet('06-plugging-in', plug);
d = details();
check('charging: the hero is back on the icon', d.state === 'on' && /, charging/.test(d.text), d.text);
battery(64);
await sleep(1500);

// ---- 5. the choices in the app ----
await openApp();
page?.close();
page = await openPage();
if (page) {
  await sleep(800);
  check('the page says it is on', (await page.text('#spotTitle')) === 'Citro is on your battery icon', await page.text('#spotTitle'));
  shot('07-app-on');

  await page.click('#spotShown');
  d = await until('hidden');
  check('the switch takes the hero away', d.state === 'hidden' && !d.showing, d.text);
  shot('own-icon', { full: false });
  await page.click('#spotShown');
  d = await until('on');
  check('and brings it back', d.state === 'on' && d.showing, d.text);

  // Every battery shape must show as itself, whatever room this phone's icon leaves.
  const looks = [["the phone's own", join(out, 'own-icon-bar.png')]];
  const shown = [], inPanel = [], onPanel = [];
  for (const [hero, style, palette] of [['citro', 'sidekick', 'auto'], ['citro', 'peek', 'auto'], ['citro', 'halo', 'auto'], ['citro', 'health', 'auto'], ['mocha', 'sidekick', 'grape'], ['mocha', 'peek', 'hero'], ['mocha', 'halo', 'auto'], ['mocha', 'health', 'pink']]) {
    const pack = await page.run(`import('../extension/lib/cast.js').then((m) => m.heroById('${hero}').pack)`);
    await page.click(`input[name=pack][value="${pack}"]`);
    await page.click(`input[name=hero][value="${hero}"]`);
    await page.click(`input[name=style][value="${style}"]`);
    await page.click(`input[name=palette][value="${palette}"]`);
    await sleep(900);
    d = details();
    shown.push(`${style}: ${d.text.match(/look: .*/)?.[0]}, ${d.state}`);
    if (!new RegExp(`look: ${style} for ${style},`).test(d.text)) shown.push('WRONG');
    shot(`look-${hero}-${style}`, { full: false });
    looks.push([`${hero} ${style}`, join(out, `look-${hero}-${style}-bar.png`)]);
    // ... and in the open notification panel, on the battery icon that the panel shows itself
    if (hero === 'citro' || style === 'health') {
      sh('cmd statusbar expand-notifications');
      await untilThat((x) => x.state === 'on' && !!x.panelIcon, 5000);
      await sleep(500);
      d = details(); // (asked again: its window needs a moment to get to its new place)
      shot(`panel-${hero}-${style}`, { full: false, tall: panelRows() });
      inPanel.push([`${hero} ${style}`, join(out, `panel-${hero}-${style}-bar.png`)]);
      onPanel.push(`${style}: ${d.state}, ${d.text.match(/panel icon: .*/)?.[0]}, ink ${d.window ? ink(d.window) : 0}`);
      if (!(d.state === 'on' && d.showing && covers(d.window, d.panelIcon) && ink(d.window) > 40)) onPanel.push('WRONG');
      sh('cmd statusbar collapse');
      await untilThat((x) => !x.panelOpen && x.state === 'on', 5000);
    }
  }
  sheet('08-looks', looks);
  sheet('08-looks-in-the-panel', inPanel);
  check('every battery shape shows as itself', !shown.includes('WRONG'), shown.join('\n'));
  check("and each one is drawn on the notification panel's own battery icon", !onPanel.includes('WRONG'), onPanel.join('\n'));
  // ... and not only by name: the four pictures on the icon are four different pictures
  const four = ['sidekick', 'peek', 'halo', 'health'].map((style) => join(out, `look-citro-${style}-bar.png`));
  const apart = four.flatMap((a, i) => four.slice(i + 1).map((b) => differ(a, b)));
  check('and the four shapes look different on the icon', apart.every((n) => n > 250), `pixels that differ, pair by pair: ${apart.join(' ')}`);
  check('the page does not say that a shape has no room', !/no room/i.test(await page.text('#spotText')), await page.text('#spotText'));
  await page.click('input[name=style][value=halo]');
  await page.click('input[name=palette][value=auto]');
  await sleep(700);
  check('the page follows the choice', (await page.text('#spotTitle')) === 'Mocha is on your battery icon', await page.text('#spotTitle'));

  // a picture of the person's own: an orange dot on white paper, dropped on the page
  await page.run(`(async () => {
    const canvas = Object.assign(document.createElement('canvas'), { width: 240, height: 240 });
    const c = canvas.getContext('2d');
    c.fillStyle = '#ffffff';
    c.fillRect(0, 0, 240, 240);
    c.fillStyle = '#e8590c';
    c.beginPath();
    c.arc(120, 120, 90, 0, 7);
    c.fill();
    const blob = await new Promise((done) => canvas.toBlob(done, 'image/png'));
    const dropped = new DataTransfer();
    dropped.items.add(new File([blob], 'orange dot.png', { type: 'image/png' }));
    document.dispatchEvent(new DragEvent('drop', { dataTransfer: dropped, bubbles: true, cancelable: true }));
  })()`);
  for (let i = 0; i < 40 && (await page.text('#heroName')) !== 'Orange dot'; i++) await sleep(500);
  await sleep(1200);
  const kept = await page.run('Object.keys(JSON.parse(VoltlingsAndroid.pictures())).join(" ")');
  check('a picture becomes a hero', (await page.text('#heroName')) === 'Orange dot' && (await page.text('#spotTitle')) === 'Orange dot is on your battery icon', `${await page.text('#heroName')} / ${await page.text('#mineNote')}`);
  check('the phone keeps a copy of it', /^pic-[a-z0-9]+$/.test(kept), kept);
  d = details();
  check('and it is the hero on the battery icon', d.state === 'on' && new RegExp(`^ *hero: ${kept}$`, 'm').test(d.text), d.text);
  const own = [];
  // (Not nearly empty again: Google's virtual phones with Android 13 and 15 lose their status bar for a while then.)
  for (const [level, charging] of [[92, false], [64, false], [35, false]]) {
    battery(level, charging);
    const start = Date.now();
    while (!details().text.includes(`battery: ${level}`) && Date.now() - start < 20_000) await sleep(200);
    await sleep(700);
    shot(`look-picture-${level}`, { full: false });
    own.push([`a picture, ${level}%`, join(out, `look-picture-${level}-bar.png`)]);
  }
  sheet('08-own-picture', own);
  battery(64);
  // the app ends, and the hero is drawn again without the page
  sh(`kill -9 $(pidof ${APP})`);
  await sleep(1500);
  d = await until('on', 20_000);
  check('ended by the system: the picture is back on the icon by itself', d.state === 'on' && d.showing && new RegExp(`^ *hero: ${kept}$`, 'm').test(d.text), d.text);
  if (words.trim()) {
    // the new service has to be told again to behave as on another maker's phone
    sh(`dumpsys activity service ${APP}/.HeroService ${words}`);
    await sleep(1500);
    await until('on', 8000);
  }
  await openApp();
  page.close();
  page = await openPage();
  check('the page is there again', !!page);
  check('and it still has the picture', (await page.text('#heroName')) === 'Orange dot', await page.text('#heroName'));

  // another one, picked in the phone's own picker: "+" on the page, then a tap on the picture
  await page.click('#roster [data-add]');
  await sleep(4500);
  shot('08-picker', { bar: false });
  const PICTURE = /blue-star|^photo taken|^image taken/i, back = () => /voltlings/i.test(front());
  let inPicker = await tapOn(PICTURE, 3);
  for (let i = 0; i < 3; i++) {
    await sleep(2200);
    if (back()) break;
    shot(`08-picker-${i + 1}`, { bar: false });
    // some pickers want the choice confirmed
    if (await tapOn(/^(add|done|select|open)( \(\d+\))?$/i, 1)) continue;
    // the recent pictures may not have it yet, or not react: go to the folder it is in
    if (!(await tapOn(/^show roots$/i, 1))) continue;
    await sleep(1500);
    await tapOn(/^downloads?$/i, 2);
    await sleep(2500);
    inPicker = (await tapOn(PICTURE, 2)) || inPicker;
  }
  if (inPicker && back()) {
    for (let i = 0; i < 30 && (await page.text('#heroName')) === 'Orange dot'; i++) await sleep(500);
    await sleep(1200);
    const all = await page.run('Object.keys(JSON.parse(VoltlingsAndroid.pictures())).length');
    check("a picture from the phone's own picker becomes a hero", /^(Blue star|My picture)$/.test(await page.text('#heroName')) && all === 2, `${await page.text('#heroName')} / ${await page.text('#mineNote')} / ${all} pictures / picked: ${inPicker}`);
    shot('08-picked');
  } else {
    log(`NOTE  this phone's picker ${inPicker ? 'did not let go of' : 'does not show'} the test's picture (08-picker*.jpg, picker.xml)`);
    shot('08-picker-last', { bar: false });
    keep('picker.xml', screenXml);
    for (let i = 0; i < 3 && !/voltlings/i.test(front()); i++) {
      sh('input keyevent KEYCODE_BACK');
      await sleep(1200);
    }
  }
  // reading the screen stops accessibility services for a moment: wait for ours
  d = await until('on', 15_000);
  if (words.trim()) {
    sh(`dumpsys activity service ${APP}/.HeroService ${words}`);
    await sleep(1500);
    await until('on', 8000);
  }
  // back to a drawn hero for the rest
  await page.click('input[name=pack][value="everyday"]');
  await page.click('input[name=hero][value="mocha"]');
  await sleep(900);
  check('back to a drawn hero', (await page.text('#spotTitle')) === 'Mocha is on your battery icon' && /^ *hero: mocha$/m.test(details().text), details().text);

  // fine-tuning
  const before = details();
  await page.run("for (let i = 0; i < 4; i++) document.querySelector('[aria-label=Left]').click(); document.querySelector('[aria-label=Bigger]').click()");
  await sleep(900);
  const after = details();
  check('fine-tuning moves the hero', / size 105, nudged -2/.test(after.text) && after.window[0] < before.window[0], after.text);
  await page.click('#tuneReset');

  // full screen
  await page.click('#stand');
  d = await until('aside');
  await sleep(1200);
  shot('09-full-screen');
  log(`\nin full screen: ${details().text}\n`);
  check('full screen: the hero steps aside', details().state === 'aside' && !details().showing, details().text);
  sh('input keyevent KEYCODE_BACK');
  d = await until('on');
  check('back: it returns', d.state === 'on' && d.showing, d.text);
  check('back closed only the full screen', (await page.run('document.body.classList.contains("stand")')) === false, await page.run('document.body.className'));

  // lying on its side
  sh('settings put system accelerometer_rotation 0; settings put system user_rotation 1');
  await sleep(3000);
  shot('10-on-its-side');
  d = details();
  log(`\non its side: ${d.text}\n`);
  check('on its side: on the icon, or no status bar', d.state === 'on' ? d.showing : d.state === 'aside', d.text);
  sh('settings put system user_rotation 0');
  await sleep(2500);
  await until('on');
  await sleep(1000);
  d = details();
  check('upright again: on the icon', d.state === 'on' && d.asked[0] === d.window[0], d.text);

  // big letters
  sh('settings put system font_scale 1.3');
  await sleep(2500);
  await openApp();
  await sleep(1500);
  shot('11-big-letters');
  sh('settings put system font_scale 1.0');
  await sleep(2000);
  page.close();
}

// ---- 6. other places ----
sh('am start -a android.settings.SETTINGS');
await sleep(2500);
shot('12-light-background');
check('over a light app: on the icon', details().state === 'on', details().text);
await home();

// The notification panel. Its top rows show a battery icon of their own, in another place than
// the status bar's on many phones. The hero goes onto that one, and is never drawn where no icon is.
const closed = details();
sh('cmd statusbar expand-notifications');
let slid = '';
const astray = [];
for (let i = 0; i < 10; i++) {
  const now = details();
  slid += `\n===== ${i}\n${now.text}\n`;
  if (now.showing && now.panelOpen && !now.panelIcon) astray.push(i);
}
await sleep(1500);
d = details();
shot('13-notifications', { tall: panelRows() });
log(`\nnotifications open: ${d.text}\n`);
check("notifications open: the hero is on the panel's own battery icon", d.state === 'on' && d.showing && covers(d.window, d.panelIcon), d.text);
check('and it is drawn there', ink(d.window || [0, 0, 1, 1]) > 40, `${ink(d.window || [0, 0, 1, 1])} pixels of its outline in ${d.window}`);
const looksThen = d.looks;
await sleep(3000);
log(`        with the panel open: ${details().looks - looksThen} looks in 3 seconds, ${details().text.match(/\d+ ms each/)?.[0]}`);
sh('cmd statusbar expand-settings');
for (let i = 10; i < 18; i++) {
  const now = details();
  slid += `\n===== ${i}\n${now.text}\n`;
  if (now.showing && now.panelOpen && !now.panelIcon) astray.push(i);
}
await sleep(1500);
d = details();
shot('14-quick-settings', { tall: panelRows() });
log(`\nquick settings open: ${d.text}\n`);
// Android 11 has no battery icon in its open quick settings, only the name of the network.
if (sdk >= 31) {
  check('quick settings open: on the battery icon they show', d.state === 'on' && d.showing && covers(d.window, d.panelIcon), d.text);
  check('and it is drawn there', ink(d.window || [0, 0, 1, 1]) > 40, `${ink(d.window || [0, 0, 1, 1])} pixels of its outline in ${d.window}`);
} else {
  check('quick settings open: no battery icon in them, so the hero is away', d.state === 'aside' && !d.showing, d.text);
}
sh('cmd statusbar collapse');
for (let i = 18; i < 24; i++) {
  const now = details();
  slid += `\n===== ${i}\n${now.text}\n`;
  if (now.showing && now.panelOpen && !now.panelIcon) astray.push(i);
}
keep('panel.txt', slid);
check('while the panel slides, the hero is never drawn where no icon stands', astray.length === 0, `looks ${astray.join(' ')} of panel.txt`);
d = await untilThat((x) => !x.panelOpen && x.state === 'on' && x.window[0] === x.asked[0] && x.window[1] === x.asked[1], 5000);
check("closed again: it is back on the status bar's icon", d.state === 'on' && d.showing && !d.panelOpen && d.window[0] === closed.window[0] && d.window[1] === closed.window[1] && d.window[2] === closed.window[2], d.text);

sh('input keyevent KEYCODE_SLEEP');
await sleep(2500);
check('screen off: the hero is away', details().state === 'aside', details().text);
sh('input keyevent KEYCODE_WAKEUP');
await sleep(2500);
sh('wm dismiss-keyguard');
await home();
d = await until('on');
check('screen on again: it is on the icon', d.state === 'on' && d.showing, d.text);

// a lock screen with a PIN
sh('locksettings set-pin 1379');
sh('input keyevent KEYCODE_SLEEP');
await sleep(2500);
sh('input keyevent KEYCODE_WAKEUP');
await sleep(3000);
shot('15-lock-screen');
log(`\nlock screen: ${details().text}\n`);
check('lock screen: on the icon', details().state === 'on' && details().showing, details().text);
sh('input keyevent KEYCODE_MENU');
await sleep(2000);
shot('15-pin');
sh('input text 1379');
sh('input keyevent KEYCODE_ENTER');
await sleep(2500);
sh('locksettings clear --old 1379');
await home();
d = await until('on');
check('unlocked: it is on the icon', d.state === 'on' && d.showing, d.text);

// the phone's own percentage beside the icon
const narrow = details();
sh('settings put system status_bar_show_battery_percent 1');
await sleep(2500);
const wide = details();
shot('16-with-percent', { full: false });
log(`\nwith a percentage beside the icon: ${wide.text}\n`);
check('percentage on: the hero covers icon and number', wide.window[0] <= wide.icon[0] && wide.window[0] + wide.window[2] >= wide.icon[2] && (wide.icon[2] - wide.icon[0] > narrow.icon[2] - narrow.icon[0] || narrow.icon[2] - narrow.icon[0] > 50), [narrow.icon, wide.icon, wide.window]);
sh('settings put system status_bar_show_battery_percent 0');
await sleep(2500);
check('percentage off: it follows back', details().icon[0] === narrow.icon[0] && details().icon[2] === narrow.icon[2], [narrow.icon, details().icon]);

// ---- the camera: Android's green dot must stay in view ----
for (const p of ['CAMERA', 'RECORD_AUDIO', 'ACCESS_FINE_LOCATION', 'ACCESS_COARSE_LOCATION', 'READ_MEDIA_IMAGES', 'READ_MEDIA_VIDEO', 'POST_NOTIFICATIONS']) sh(`pm grant com.android.camera2 android.permission.${p}`);
const [wide1, tall1] = sh('wm size').match(/(\d+)x(\d+)/).slice(1).map(Number);
sh('am start -a android.media.action.STILL_IMAGE_CAMERA');
for (let i = 0; i < 20 && !/camera/i.test(sh('dumpsys activity activities | grep -m3 -i -E "topResumedActivity|mResumedActivity|ResumedActivity"')); i++) await sleep(700);
await sleep(4000);
seen = '';
let sign = [];
// Its first question has a "Next" button: lower on a tall screen. A slow phone gets another try.
for (let round = 0; round < 3; round++) {
  for (const at of tall1 < 2350 ? [0.89] : [0.93, 0.955]) sh(`input tap ${wide1 / 2} ${Math.round(tall1 * at)}`);
  let text = '';
  sign = [];
  for (let i = 0; i < 12; i++) {
    shot(`sign-${i}`, { full: false });
    const now = details();
    sign.push([`${/camera in use/.test(now.text) ? 'cam' : 'no'}, ${now.state}`, join(out, `sign-${i}-bar.png`)]);
    text += `\n===== ${i}\n${now.text}\n`;
  }
  seen += text;
  if (sdk < 31 || /camera in use/.test(text)) break;
}
sheet('16-sign-in-camera', sign);
keep('sign.txt', seen);
// One moment in between is fine, the hero needs a moment to notice.
const onTop = (text, is) => text.split('=====').filter((t) => /state: on/.test(t) && is.test(t)).length;
check('the green sign is never covered', onTop(seen, /privacy_chip [^\n]*\](?! hidden)/) <= 1, seen);
shot('16-camera');
log(`\nin the camera: ${details().text}\n`);
if (sdk >= 31) check('it knows that the camera is in use', /camera in use/.test(details().text), details().text);
await home();
await sleep(1000);

// The same in an app with the status bar in view: a web page in Chrome that uses camera and microphone.
const server = createServer((_, answer) => {
  answer.setHeader('content-type', 'text/html');
  answer.end('<body style="background:#dde"><h1 id=h>...</h1><video autoplay muted playsinline width=300></video><script>navigator.mediaDevices.getUserMedia({video:true,audio:true}).then((s)=>{document.querySelector("video").srcObject=s;h.textContent="in use"},(e)=>h.textContent=e)</script>');
}).listen(8099);
adb('reverse', 'tcp:8099', 'tcp:8099');
for (const p of ['CAMERA', 'RECORD_AUDIO', 'POST_NOTIFICATIONS']) sh(`pm grant com.android.chrome android.permission.${p}`);
sh(`echo "_ --disable-fre --no-first-run --no-default-browser-check --use-fake-ui-for-media-stream" > /data/local/tmp/chrome-command-line; chmod 644 /data/local/tmp/chrome-command-line; am set-debug-app --persistent com.android.chrome; am force-stop com.android.chrome`);
sh('am start -n com.android.chrome/com.google.android.apps.chrome.Main -a android.intent.action.VIEW -d http://localhost:8099/');
const dot = [];
let used = false;
seen = '';
for (let i = 0; i < 26; i++) {
  await sleep(250);
  const now = details();
  const inUse = [/camera in use/.test(now.text) && 'cam', /microphone in use/.test(now.text) && 'mic'].filter(Boolean).join('+');
  used ||= Boolean(inUse);
  if (!used && i < 16) continue; // Chrome is still starting
  shot(`dot-${i}`, { full: dot.length === 2 || i === 25 });
  dot.push([`${inUse || 'not in use'}, ${now.state}`, join(out, `dot-${i}-bar.png`)]);
  seen += `\n===== ${i}\n${now.text}\n`;
}
keep('dot.txt', seen);
check('the green sign in a web page is never covered', onTop(seen, /privacy_chip [^\n]*\](?! hidden)/) <= 1, seen);
sheet('16-green-dot', dot);
if (sdk >= 31) check('camera and microphone in a web page: it knows', used, details().text);
sh('am clear-debug-app; am force-stop com.android.chrome; rm /data/local/tmp/chrome-command-line');
server.close();
await home();
await sleep(6000);
check('no longer in use: the hero has all its room again', !/in use/.test(details().text) && details().state === 'on', details().text);

// another display size
const density = dpi;
sh(`wm density ${Math.round(density * 1.15)}`);
await sleep(4000);
d = await until('on');
shot('17-bigger-display');
check('bigger display size: on the icon', d.state === 'on' && d.icon && d.window[0] <= d.icon[0] && d.window[0] + d.window[2] >= d.icon[2], d.text);
sh('wm density reset');
await sleep(3000);

// ---- a phone that does not show its battery icon (a hidden setting of Android) ----
const own = details().icon;
sh('settings put secure icon_blacklist battery');
await sleep(2500);
await openApp();
page = await openPage();
d = await until('lost', 16_000);
if (!/battery/.test(d.text.split('in the bar:')[1]?.replace(/battery: .*/s, '') || '')) {
  await sleep(800);
  shot('19-no-icon');
  check('no icon to be found: the hero takes its old place', d.state === 'lost' && d.showing && d.window[0] <= own[0] && d.window[0] + d.window[2] >= own[2], d.text);
  check('and the page asks to check the place', /^Move .* onto your battery icon$/.test(await page.text('#spotTitle')), await page.text('#spotTitle'));
  await home();
  await sleep(1500);
  check('it stays there on the home screen', details().state === 'lost' && details().showing, details().text);
  await openApp();
  await page.click('#stand');
  await sleep(2500);
  check('but not in full screen', details().state === 'aside' && !details().showing, details().text);
  sh('input keyevent KEYCODE_BACK');
} else log('        (this phone keeps its icon, so there was nothing to try)');
sh('settings delete secure icon_blacklist');
await sleep(2000);
await home();
d = await until('on', 8000);
check('the icon is back: the hero is on it again', d.state === 'on' && d.how === 'by name', d.text);
page?.close();

// ---- 7. at rest ----
await until('on');
await sleep(3000);
const first = details().looks;
await sleep(20_000);
const second = details();
check('nothing went wrong on the way', !/trouble/.test(second.text), second.text);
if (!allItems) check('it never asked for more than the items for screen readers', !/all items asked/.test(second.text), second.text);
check('at rest it does nothing', second.looks - first <= 3, `${second.looks - first} looks in 20 seconds`);
log(`        ${second.text.match(/looks.*/)?.[0]}; memory ${sh(`dumpsys meminfo ${APP} | grep -m1 TOTAL`)}`);

// ---- 8. after the system ends the app, and after a restart ----
sh(`kill -9 $(pidof ${APP})`);
await sleep(1500);
d = await until('on', 20_000);
check('ended by the system: it comes back by itself', d.state === 'on' && d.showing, d.text);

const crashes = sh(`logcat -d -b crash`);
check('no crashes', !crashes.includes(APP), crashes.slice(0, 3000));
writeFileSync(join(out, 'log.txt'), sh(`logcat -d | grep -i -E "voltlings|AndroidRuntime" | tail -150`));

adb('reboot');
adb('wait-for-device');
for (let i = 0; i < 120 && sh('getprop sys.boot_completed') !== '1'; i++) await sleep(1500);
await sleep(8000);
try { adb('root'); adb('wait-for-device'); } catch { /* still works without */ }
battery(64);
sh('input keyevent KEYCODE_WAKEUP; wm dismiss-keyguard');
await home();
d = await until('on', 40_000);
shot('18-after-restart');
check('after a restart of the phone: on the icon, without opening the app', d.state === 'on' && d.showing, d.text);
if (allItems) check('and it still asks for all items', /all items asked/.test(d.text) && d.how === 'by name', d.text);
await sleep(10_000);
log(`        memory without the app's page: ${sh(`dumpsys meminfo ${APP} | grep -m1 TOTAL`)}`);

log(`\n${failures ? failures + ' failed' : 'all passed'}`);
process.exit(failures ? 1 : 0);
