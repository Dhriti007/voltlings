// Installs the app fresh and starts it, again and again, to see whether it ever goes away by itself.
//   node android/tests/first-start.mjs voltlings.apk results 12
import { execFileSync } from 'node:child_process';
import { mkdirSync, writeFileSync, appendFileSync } from 'node:fs';

const [apk, out, times] = process.argv.slice(2);
const APP = 'io.github.dhriti007.voltlings';
mkdirSync(out, { recursive: true });
writeFileSync(`${out}/first-start.txt`, '');
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));
const adb = (...a) => { try { return execFileSync('adb', a, { encoding: 'utf8', maxBuffer: 1 << 28, timeout: 120_000 }); } catch (e) { return String(e.stdout || '') + String(e.stderr || ''); } };
const sh = (c) => adb('shell', c).trim();
const log = (s) => { console.log(s); appendFileSync(`${out}/first-start.txt`, s + '\n'); };

adb('root'); adb('wait-for-device'); await sleep(3000);
sh('svc power stayon true; input keyevent KEYCODE_WAKEUP; wm dismiss-keyguard');
let gone = 0;
for (let i = 1; i <= Number(times); i++) {
  adb('uninstall', APP);
  sh('logcat -b all -c');
  adb('install', '-r', apk);
  sh(`am start -W -n ${APP}/.MainActivity`);
  const first = sh(`pidof ${APP}`);
  let last = first, when = null;
  for (let t = 0; t < 40; t++) {
    await sleep(500);
    last = sh(`pidof ${APP}`);
    if (last !== first) { when = (t + 1) / 2; break; }
  }
  const front = sh('dumpsys activity activities | grep -m1 topResumedActivity');
  if (when !== null || !front.includes(APP)) {
    gone++;
    log(`\n#${i}: process ${first} -> ${last || 'none'} after ${when} s; in front: ${front}`);
    log(sh(`logcat -b events -d -v time | grep -a -E "am_kill|am_proc_died|am_anr|am_crash|am_finish|wm_finish|wm_destroy|am_low" | tail -25`));
    log(sh(`logcat -b all -d -v time | grep -a -i -E "voltlings|lowmemorykiller|lmkd|Killing|anr in|has died" | grep -a -v "ziparchive\\|nativeloader" | tail -60`));
  } else log(`#${i}: fine, ${first}, free ${sh("grep MemAvailable /proc/meminfo").replace(/\s+/g, ' ')}`);
}
log(`\n${gone} of ${times} went away`);
