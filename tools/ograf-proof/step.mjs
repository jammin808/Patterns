// Steps the graphic beside this file through given frames in a browser and keeps each picture, with Node's own modules only.
//   node step.mjs --out <folder> [--frames 0,6,12] [--rate 50] [--letters outlines|live] <browser> [its arguments]
//   node step.mjs --self-check
// The browser's version is the first thing said. Exit 0 made, 1 failed, 2 the command is wrong or names no browser.
import { spawn } from 'node:child_process';
import { createHash } from 'node:crypto';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const here = path.dirname(fileURLToPath(import.meta.url));
const assets = path.join(here, '..', '..', 'src', 'Patterns.Rendering', 'Assets');
const [width, height] = [1920, 1080];
const bound = 120_000;

const read = (file) => JSON.parse(fs.readFileSync(path.join(here, file), 'utf8'));
const manifest = read('clean.ograf.json');
const design = read(manifest.v_patterns_data);
const schedule = [
  { timestamp: 0, action: { type: 'playAction', params: {} } },
  { timestamp: design.InMs + design.HoldMs, action: { type: 'stopAction', params: {} } },
];

/** The same frames in another order: every second one from the last to the first, then the others. */
const shuffled = (frames) => [...frames.filter((_, i) => i % 2 === 1).reverse(), ...frames.filter((_, i) => i % 2 === 0)];

function options(args) {
  const o = { frames: '0,1,6,12,20,29,60,300,430,440,451,452', rate: '50', letters: 'outlines', out: '' };
  let i = 0;
  for (; i < args.length && args[i].startsWith('--'); i += 2) {
    const name = args[i].slice(2);
    if (!(name in o) || i + 1 >= args.length) return null;
    o[name] = args[i + 1];
  }
  o.browser = args.slice(i);
  o.frames = o.frames.split(',').map(Number);
  o.rate = Number(o.rate);
  const known = o.frames.every((n) => Number.isInteger(n) && n >= 0) && o.rate > 0 && ['outlines', 'live'].includes(o.letters);
  return o.out && o.browser.length > 0 && known ? o : null;
}

/** One browser, spoken to over two pipes; it listens on no port. */
class Browser {
  constructor([command, ...args]) {
    this.profile = fs.mkdtempSync(path.join(os.tmpdir(), 'ograf-proof-'));
    this.asked = new Map();
    this.id = 0;
    this.said = '';
    const flags = ['--headless', '--remote-debugging-pipe', `--user-data-dir=${this.profile}`, '--no-first-run',
      '--font-render-hinting=none', '--disable-lcd-text', '--force-color-profile=srgb', '--force-device-scale-factor=1', 'about:blank'];
    this.child = spawn(command, [...args, ...flags], { stdio: ['ignore', 'ignore', 'pipe', 'pipe', 'pipe'] });
    this.ended = new Promise((done) => {
      this.child.on('error', (e) => { this.said += e.message; done(); });
      this.child.on('exit', done);
    });
    this.ended.then(() => { for (const { no } of this.asked.values()) no(new Error(`the browser ended: ${this.said.slice(-800)}`)); });
    this.child.stderr.on('data', (d) => { this.said += d; });
    this.child.stdio[3].on('error', () => {}); // the browser has gone: `ended` says so to whoever waits
    let heard = Buffer.alloc(0);
    this.child.stdio[4].on('data', (d) => {
      heard = Buffer.concat([heard, d]);
      for (let end = heard.indexOf(0); end >= 0; end = heard.indexOf(0)) {
        this.hear(JSON.parse(heard.subarray(0, end).toString('utf8')));
        heard = heard.subarray(end + 1);
      }
    });
    this.watch = setTimeout(() => this.child.kill('SIGKILL'), bound);
  }

  hear({ id, error, result }) {
    const waiting = this.asked.get(id);
    this.asked.delete(id);
    if (error) waiting?.no(new Error(error.message));
    else waiting?.ok(result);
  }

  ask(method, params = {}) {
    return new Promise((ok, no) => {
      this.asked.set(++this.id, { ok, no });
      this.child.stdio[3].write(JSON.stringify({ id: this.id, method, params, sessionId: this.page }) + '\0');
    });
  }

  async run(expression) {
    const { result, exceptionDetails } = await this.ask('Runtime.evaluate', { expression, awaitPromise: true, returnByValue: true });
    if (exceptionDetails) throw new Error(exceptionDetails.exception?.description ?? exceptionDetails.text);
    return result.value;
  }

  async close() {
    clearTimeout(this.watch);
    this.child.kill();
    const late = setTimeout(() => this.child.kill('SIGKILL'), 5000);
    await this.ended;
    clearTimeout(late);
    fs.rmSync(this.profile, { recursive: true, force: true, maxRetries: 5, retryDelay: 200 });
  }
}

async function open(browser, o) {
  const { product } = await browser.ask('Browser.getVersion');
  console.log(product);
  const { targetInfos } = await browser.ask('Target.getTargets');
  const { sessionId } = await browser.ask('Target.attachToTarget', { targetId: targetInfos.find((t) => t.type === 'page').targetId, flatten: true });
  browser.page = sessionId;
  await browser.ask('Emulation.setDeviceMetricsOverride', { width, height, deviceScaleFactor: 1, mobile: false });
  await browser.ask('Emulation.setDefaultBackgroundColorOverride', { color: { r: 0, g: 0, b: 0, a: 0 } });
  const base64 = (file) => fs.readFileSync(file).toString('base64');
  const face = (weight, file) => `@font-face{font-family:Proof;font-weight:${weight};src:url(data:font/ttf;base64,${base64(path.join(assets, file))})}`;
  const style = o.letters === 'live' ? face(400, 'Inter-Regular.ttf') + face(600, 'Inter-SemiBold.ttf') : '';
  const data = { width, height, letters: o.letters, fontFamily: 'Proof', design };
  await browser.run(`(async () => {
    document.body.style.margin = '0';
    const style = document.createElement('style');
    style.textContent = ${JSON.stringify(style)};
    document.head.append(style);
    const { default: Graphic } = await import('data:text/javascript;base64,${base64(path.join(here, manifest.main))}');
    customElements.define('ograf-proof', Graphic);
    window.graphic = document.createElement('ograf-proof');
    document.body.append(window.graphic);
    await window.graphic.load({ renderType: 'non-realtime', renderCharacteristics: {}, data: ${JSON.stringify(data)} });
    await window.graphic.setActionsSchedule({ schedule: ${JSON.stringify(schedule)} });
  })()`);
}

async function picture(browser, frame, rate) {
  await browser.run(`window.graphic.goToTime({ timestamp: ${(frame * 1000) / rate} })`);
  const { data } = await browser.ask('Page.captureScreenshot', { format: 'png', clip: { x: 0, y: 0, width, height, scale: 1 } });
  return Buffer.from(data, 'base64');
}

async function step(o) {
  fs.mkdirSync(o.out, { recursive: true });
  const browser = new Browser(o.browser);
  try {
    await open(browser, o);
    const pictures = new Map();
    for (const frame of o.frames) pictures.set(frame, await picture(browser, frame, o.rate));
    for (const [frame, bytes] of pictures) fs.writeFileSync(path.join(o.out, `p0001_${width}x${height}_${String(frame).padStart(5, '0')}.png`), bytes);
    const other = [];
    for (const frame of shuffled(o.frames)) if (!pictures.get(frame).equals(await picture(browser, frame, o.rate))) other.push(frame);
    console.log(`${pictures.size} pictures`);
    console.log(other.length === 0 ? 'order: every picture is the same in another order' : `order: another picture in another order for ${other.join(', ')}`);
    return other.length === 0 ? 0 : 1;
  } finally {
    await browser.close();
  }
}

/** The graphic without a browser: what it calls on a canvas is written down in place of being drawn. */
async function selfCheck() {
  const wrong = [];
  const check = (right, words) => { if (!right) wrong.push(words); };
  let calls = [];
  let shown = '';
  const drawn = () => createHash('sha256').update(JSON.stringify(calls)).digest('hex');
  const state = {};
  const context = new Proxy(state, {
    get: (_, name) => (...args) => { if (name === 'clearRect') calls = []; calls.push([name, args.map((a) => a?.path ?? a)]); },
    set: (_, name, value) => { calls.push([name, value]); return true; },
  });
  globalThis.HTMLElement = class { append() {} replaceChildren() {} };
  globalThis.Path2D = class { constructor(outline) { this.path = outline; } };
  globalThis.document = { createElement: () => ({ style: {}, getContext: () => context }) };
  globalThis.requestAnimationFrame = (then) => { setTimeout(() => { shown = drawn(); then(); }, 0); };

  for (const field of ['$schema', 'id', 'name', 'main', 'supportsRealTime', 'supportsNonRealTime']) check(field in manifest, `the manifest has no ${field}`);
  const { default: Graphic } = await import(new URL(manifest.main, import.meta.url));
  check(Graphic.prototype instanceof HTMLElement, 'the graphic is no element');
  for (const method of ['load', 'dispose', 'playAction', 'stopAction', 'updateAction', 'customAction', 'setActionsSchedule', 'goToTime']) {
    check(typeof Graphic.prototype[method] === 'function', `the graphic has no ${method}`);
  }
  const graphic = new Graphic();
  await graphic.load({ renderType: 'non-realtime', data: { width, height, letters: 'outlines', design } });
  await graphic.setActionsSchedule({ schedule });
  const frames = [0, 1, 6, 12, 20, 29, 60, 300, 430, 440, 451, 452];
  const pictures = new Map();
  for (const frame of [...frames, ...shuffled(frames)]) {
    await graphic.goToTime({ timestamp: frame * 20 });
    check(shown === drawn(), `frame ${frame} is not on the page when goToTime resolves`);
    if (!pictures.has(frame)) pictures.set(frame, shown);
    check(pictures.get(frame) === shown, `frame ${frame} is another picture in another order`);
  }
  check(new Set(pictures.values()).size >= frames.length - 2, 'different instants give the same picture');
  await graphic.goToTime({ timestamp: design.InMs + design.HoldMs + design.OutMs });
  check(calls.length === 1, 'something is drawn once the title is gone');
  for (const words of wrong) console.log(words);
  console.log(wrong.length === 0 ? 'OK the graphic keeps its interface and its order' : `ERR ${wrong.length} wrong`);
  return wrong.length === 0 ? 0 : 1;
}

const args = process.argv.slice(2);
if (args.length === 1 && args[0] === '--self-check') process.exitCode = await selfCheck();
else {
  const o = options(args);
  if (o === null) {
    console.log('ERR node step.mjs --out <folder> [--frames 0,6,12] [--rate 50] [--letters outlines|live] <browser> [its arguments]');
    process.exitCode = 2;
  } else {
    try {
      process.exitCode = await step(o);
    } catch (e) {
      console.log(`ERR ${e.message}`);
      process.exitCode = 1;
    }
  }
}
