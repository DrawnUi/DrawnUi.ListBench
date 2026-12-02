// Opens one page in the phone's Chrome over the DevTools protocol (adb forward tcp:9333 localabstract:chrome_devtools_remote),
// in a tab of its own, prints the page's "LISTBENCH" console lines until "LISTBENCH autorun done" (or the timeout),
// then closes that tab. Node 22+, no packages.
//   node chrome.mjs <url> <timeoutSeconds> <framesFile>
// The frames Chrome presented (its own "PipelineReporter" trace: begin of each frame and the time the display showed
// it, both on the phone's monotonic clock, as SurfaceFlinger's) go to framesFile, one block per renderer process, in
// the rows of `dumpsys SurfaceFlinger --latency` (begin, presented, presented). Phone Chrome hands its frames to the
// display through SurfaceControl, whose layers SurfaceFlinger's --latency does not report.
import { writeFileSync } from 'node:fs';

const [url, timeout = '300', framesFile] = process.argv.slice(2);
const version = await (await fetch('http://localhost:9333/json/version')).json();
const ws = new WebSocket(version.webSocketDebuggerUrl);
let id = 0, targetId = null, sessionId = null, traceDone, closing = false;
const waiting = new Map();
const events = [];
const traced = new Promise((r) => (traceDone = r));
const send = (method, params = {}, session) =>
  new Promise((resolve) => {
    waiting.set(++id, resolve);
    ws.send(JSON.stringify({ id, method, params, ...(session ? { sessionId: session } : {}) }));
  });

function writeFrames() {
  // async begin/end pairs per renderer process and id; presented frames only
  const open = new Map(), byPid = new Map();
  for (const e of events) {
    if (e.name !== 'PipelineReporter') continue;
    const key = `${e.pid}/${e.id2?.local ?? e.id2?.global ?? e.id}`;
    if (e.ph === 'b') {
      (open.get(key) ?? open.set(key, []).get(key)).push(e);
    } else if (e.ph === 'e') {
      const b = open.get(key)?.pop();
      const state = b?.args?.frame_reporter?.state ?? '';
      if (!b || !state.startsWith('STATE_PRESENTED')) continue;
      (byPid.get(e.pid) ?? byPid.set(e.pid, []).get(e.pid)).push([b.ts * 1000, e.ts * 1000]);
    }
  }
  let out = '';
  for (const [pid, frames] of byPid) {
    out += `### chrome renderer ${pid}\n`;
    // a displayed frame can close two reporters (the page's main-thread frame and the compositor's): keep the
    // earliest begin, the frame the page's own callback ran in
    const first = new Map();
    for (const [begin, shown] of frames) first.set(shown, Math.min(begin, first.get(shown) ?? Infinity));
    for (const [shown, begin] of [...first].sort((a, b) => a[0] - b[0])) out += `${begin}\t${shown}\t${shown}\n`;
  }
  writeFileSync(framesFile, out);
}

const close = async (code) => {
  if (closing) return;
  closing = true;
  await send('Tracing.end');
  await Promise.race([traced, new Promise((r) => setTimeout(r, 20000))]);
  if (framesFile) writeFrames();
  if (targetId) await Promise.race([send('Target.closeTarget', { targetId }), new Promise((r) => setTimeout(r, 2000))]);
  try { ws.close(); } catch {}
  process.exit(code);
};
setTimeout(() => { console.log('LISTBENCH chrome timeout'); close(1); }, Number(timeout) * 1000);
ws.onmessage = (e) => {
  const m = JSON.parse(e.data);
  if (m.id && waiting.has(m.id)) {
    waiting.get(m.id)(m.result ?? m);
    waiting.delete(m.id);
    return;
  }
  if (m.method === 'Tracing.dataCollected') return void events.push(...m.params.value);
  if (m.method === 'Tracing.tracingComplete') return void traceDone();
  if (m.method !== 'Runtime.consoleAPICalled' || m.sessionId !== sessionId) return;
  const text = m.params.args.map((a) => a.value ?? a.description ?? '').join(' ');
  for (const line of text.split('\n')) {
    if (!line.includes('LISTBENCH')) continue;
    console.log(line.slice(line.indexOf('LISTBENCH')));
    if (line.includes('LISTBENCH autorun done')) setTimeout(() => close(0), 500);
  }
};
ws.onopen = async () => {
  // a blank tab first: the console is watched and the trace runs before the page starts
  ({ targetId } = await send('Target.createTarget', { url: 'about:blank' }));
  ({ sessionId } = await send('Target.attachToTarget', { targetId, flatten: true }));
  await send('Runtime.enable', {}, sessionId);
  await send('Tracing.start', { traceConfig: { includedCategories: ['benchmark'] }, transferMode: 'ReportEvents' });
  await send('Page.navigate', { url }, sessionId);
};
