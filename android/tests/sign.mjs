// Runs the code of android/tools/sign.html, the page that signs the app, without the page.
//
//   node android/tests/sign.mjs unsigned.apk key.jks password signed.apk
//
// The "Android app" workflow signs the app with a throwaway key this way and has Google's apksigner
// check the result. For a release, use the page: it takes the password without leaving a trace.

import { readFileSync, writeFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

const [apk, key, password, out] = process.argv.slice(2);
if (!out) throw new Error('usage: node android/tests/sign.mjs unsigned.apk key.jks password signed.apk');

const page = readFileSync(join(dirname(fileURLToPath(import.meta.url)), '..', 'tools', 'sign.html'), 'utf8');
const code = page.match(/<script id="signing">([\s\S]*?)<\/script>/)[1];
const { readKey, signApp } = new Function(`${code}\nreturn { readKey, signApp };`)();
const bytes = (file) => new Uint8Array(readFileSync(file));

// a wrong password must be told from a file that is no key
for (const [file, word, why] of [[bytes(key), password + 'x', 'password'], [bytes(apk), password, 'format']]) {
  const got = await readKey(file, word).then(() => 'nothing', (e) => e.why);
  if (got !== why) throw new Error(`expected "${why}", got "${got}"`);
}

const opened = await readKey(bytes(key), password);
const signed = await signApp(bytes(apk), opened);
// signing what is signed already gives the same app again
const again = await signApp(signed, opened);
if (Buffer.compare(signed, again)) throw new Error('signing twice does not give the same app');
writeFileSync(out, signed);
console.log(`signed with ${opened.fingerprint}`);
