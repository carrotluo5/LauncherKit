import assert from 'node:assert/strict';
import test from 'node:test';
import { centerCrop, createFrost } from '../src/utils/frost.ts';
import {
  formatBytes,
  formatChannelName,
  formatDuration,
  formatShortHash,
  formatSpeed,
  formatUnixMsDate,
  formatUnixSeconds,
  getChannelShortTag,
  sumPlaytimeHours,
} from '../src/utils/format.ts';
import { createBridgeClient, RpcError } from '../src/bridge/client.ts';
import type { WebView2BridgeTransport } from '../src/bridge/client.ts';
import {
  closeActionToPatch,
  formatPlaytimeSummary,
  postLaunchActionToPatch,
  resolvePostLaunchAction,
  trayVisibilityToPatch,
} from '../src/utils/settingsLogic.ts';
import { scheduleStartupUpdateCheck } from '../src/utils/updateCheck.ts';
import { bindModalEscape } from '../src/utils/modalEscape.ts';
import { clampStageDragGhost, DUAL_ISLAND_GEOMETRY } from '../src/utils/islandGeometry.ts';

test('centerCrop matches centered cover scaling across aspect ratios', () => {
  for (const [w, h] of [[1920, 1080], [1080, 1920], [1152, 716], [468, 265]]) {
    const crop = centerCrop(w, h, 1152, 716);
    assert.ok(Math.abs(crop.width / crop.height - 1152 / 716) < 1e-9);
    assert.equal(crop.x + crop.width / 2, w / 2);
    assert.equal(crop.y + crop.height / 2, h / 2);
    assert.ok(Math.abs(crop.x) < 1e-9 || Math.abs(crop.y) < 1e-9);
    assert.ok(crop.x >= -1e-9 && crop.y >= -1e-9);
  }
});

test('createFrost clamps 8-texel border, reuses texture on repaint, and holds previous cover during switch', () => {
  const draws: Array<{ source: unknown; args: number[] }> = [];
  let cropX: number | undefined;
  let left = 116;
  const stageBox = { left: 116, top: 12, width: 1152, height: 716 };
  const panel = {
    clientWidth: 60,
    clientHeight: 216,
    width: 0,
    height: 0,
    getBoundingClientRect: () => ({ ...stageBox, left, width: 60, height: 216 }),
    getContext: () => ({
      clearRect() {
        cropX = undefined;
      },
      drawImage(_source: unknown, x: number) {
        cropX = x;
      },
    }),
  };
  const images = [{ getAttribute: () => 'cover-one', complete: true, naturalWidth: 1280, naturalHeight: 720 }];
  const stage = Object.assign(new EventTarget(), {
    getBoundingClientRect: () => stageBox,
    querySelectorAll: () => images,
    querySelector: () => null,
  }) as unknown as HTMLDivElement;
  const canvases: Array<{ width: number; height: number }> = [];
  const doc = Object.assign(new EventTarget(), {
    hidden: false,
    createElement: () => {
      const canvas = {
        width: 0,
        height: 0,
        getContext: () => ({
          filter: '',
          clearRect() {},
          drawImage(source: unknown, ...args: number[]) {
            draws.push({ source, args });
          },
        }),
      };
      canvases.push(canvas);
      return canvas;
    },
  });
  class Observer {
    callback: () => void;
    constructor(callback: () => void) {
      this.callback = callback;
    }
    observe() {
      this.callback();
    }
    disconnect() {}
  }

  const origDocument = globalThis.document;
  const origResizeObserver = globalThis.ResizeObserver;
  Object.assign(globalThis, { document: doc, ResizeObserver: Observer });
  try {
    const frost = createFrost();
    const unregister = frost.register(panel as unknown as HTMLCanvasElement);
    const disconnect = frost.connect(stage, 'cover-one');
    assert.equal(canvases.length, 2);
    const expectedW = Math.ceil(1152 / 6);
    const expectedH = Math.ceil(716 / 6);
    for (const canvas of canvases) {
      assert.equal(canvas.width, expectedW + 16);
      assert.equal(canvas.height, expectedH + 16);
    }
    // 1 source draw + 4 border clamp draws + 1 blurred output draw = 6.
    assert.equal(draws.length, 6);
    assert.equal(draws[0].source, images[0]);
    assert.deepEqual(draws[1].args, [8, 8, 1, expectedH, 0, 8, 8, expectedH]);
    assert.deepEqual(draws[2].args, [8 + expectedW - 1, 8, 1, expectedH, 8 + expectedW, 8, 8, expectedH]);
    assert.deepEqual(draws[3].args, [0, 8, expectedW + 16, 1, 0, 0, expectedW + 16, 8]);
    assert.deepEqual(draws[4].args, [0, 8 + expectedH - 1, expectedW + 16, 1, 0, 8 + expectedH, expectedW + 16, 8]);
    assert.equal(cropX, 8);

    left += 90;
    frost.repaint();
    assert.equal(cropX, 23);
    assert.equal(draws.length, 6, 'repaint must reuse blurred texture without resampling');

    disconnect?.();
    images.push({ ...images[0], getAttribute: () => 'cover-two', complete: false });
    const stop = frost.connect(stage, 'cover-two');
    assert.equal(cropX, 23, 'previous texture remains until new cover completes');
    images[1].complete = true;
    stage.dispatchEvent(new Event('load'));
    assert.equal(draws.length, 12);
    assert.equal(draws[6].source, images[1]);

    stop?.();
    frost.clear();
    assert.equal(cropX, undefined);
    stage.dispatchEvent(new Event('load'));
    doc.dispatchEvent(new Event('visibilitychange'));
    assert.equal(draws.length, 12, 'no sampling after disconnect');
    unregister();
  } finally {
    Object.assign(globalThis, { document: origDocument, ResizeObserver: origResizeObserver });
  }
});

test('createFrost registers and removes capture listeners with options object (Node 22 safe)', () => {
  const added: Array<{ type: string; opts: unknown }> = [];
  const removed: Array<{ type: string; opts: unknown }> = [];
  const stage = {
    querySelector: () => null,
    querySelectorAll: () => [],
    getBoundingClientRect: () => ({ left: 0, top: 0, width: 1152, height: 716 }),
    addEventListener: (type: string, _fn: unknown, opts: unknown) => added.push({ type, opts }),
    removeEventListener: (type: string, _fn: unknown, opts: unknown) => removed.push({ type, opts }),
  };

  const origResizeObserver = globalThis.ResizeObserver;
  const origDocument = globalThis.document;
  globalThis.ResizeObserver = class {
    observe() {}
    disconnect() {}
  } as unknown as typeof ResizeObserver;
  globalThis.document = {
    hidden: false,
    addEventListener() {},
    removeEventListener() {},
    createElement: () => ({ width: 0, height: 0, getContext: () => ({ clearRect() {}, drawImage() {} }) }),
  } as unknown as Document;

  try {
    const frost = createFrost();
    const detach = frost.connect(stage as unknown as HTMLDivElement, 'https://example.invalid/hero.png');
    assert.ok(added.some((e) => e.type === 'load' && (e.opts as { capture?: boolean })?.capture === true));
    assert.ok(added.some((e) => e.type === 'error' && (e.opts as { capture?: boolean })?.capture === true));
    detach?.();
    assert.ok(removed.some((e) => e.type === 'load' && (e.opts as { capture?: boolean })?.capture === true));
    assert.ok(removed.some((e) => e.type === 'error' && (e.opts as { capture?: boolean })?.capture === true));
  } finally {
    globalThis.ResizeObserver = origResizeObserver;
    globalThis.document = origDocument;
  }
});

test('format helpers cover bytes, speed, channel tags/names, durations, timestamps, and hashes', () => {
  assert.equal(formatBytes(0), '0 B');
  assert.equal(formatBytes(-5), '0 B');
  assert.equal(formatBytes(Number.NaN), '0 B');
  assert.equal(formatBytes(512), '512 B');
  assert.equal(formatBytes(1024), '1.0 KB');
  assert.equal(formatBytes(5 * 1024 * 1024), '5.0 MB');
  assert.equal(formatBytes(2 * 1024 ** 4), '2.0 TB');
  assert.equal(formatBytes(1536, { precision: 'adaptive' }), '1.50 KB');
  assert.equal(formatBytes(120 * 1024, { precision: 'adaptive' }), '120 KB');

  assert.equal(formatSpeed(0), '0 MB/s');
  assert.equal(formatSpeed(Number.NaN), '0 MB/s');
  assert.equal(formatSpeed(10 * 1024 * 1024), '10.0 MB/s');

  assert.equal(getChannelShortTag('Official'), '官');
  assert.equal(getChannelShortTag('Bilibili'), 'B');
  assert.equal(getChannelShortTag('Global'), '国际');
  assert.equal(getChannelShortTag('GooglePlay'), 'GP');
  assert.equal(getChannelShortTag('Steam'), 'Steam');
  assert.equal(getChannelShortTag('Custom'), 'Cus');

  assert.equal(formatChannelName('mobile'), '官服手机');
  assert.equal(formatChannelName('BILIBILI'), 'B站账号');
  assert.equal(formatChannelName('email'), '邮箱账号');
  assert.equal(formatChannelName('google'), 'Google');
  assert.equal(formatChannelName('apple'), 'Apple');
  assert.equal(formatChannelName(''), '未知渠道');
  assert.equal(formatChannelName('partner'), 'partner');

  assert.equal(formatDuration(0), '0 分钟');
  assert.equal(formatDuration(-1), '0 分钟');
  assert.equal(formatDuration(Number.NaN), '0 分钟');
  assert.equal(formatDuration(10), '1 分钟');
  assert.equal(formatDuration(1800), '30 分钟');
  assert.equal(formatDuration(5400), '1.5 小时');

  assert.equal(formatUnixSeconds(0), '未知');
  assert.match(formatUnixSeconds(1_700_000_000), /^\d{2}-\d{2} \d{2}:\d{2}$/);
  assert.equal(formatUnixMsDate(0), '未知');
  assert.match(formatUnixMsDate(1_700_000_000_000), /^\d{4}-\d{2}-\d{2}$/);

  assert.equal(formatShortHash(''), '');
  assert.equal(formatShortHash('FD7BA1CED5DA1234'), 'FD7BA1CE');

  assert.equal(sumPlaytimeHours(0), '0.0');
  assert.equal(sumPlaytimeHours(-60), '0.0');
  assert.equal(sumPlaytimeHours(5400), '1.5');
});

function createMockTransport() {
  let listener: ((event: MessageEvent) => void) | undefined;
  let removed = 0;
  const sent: Array<{ id: string; method: string; params: Record<string, unknown> }> = [];
  const transport: WebView2BridgeTransport = {
    postMessage(message: unknown) {
      sent.push(message as { id: string; method: string; params: Record<string, unknown> });
    },
    addEventListener(_type, fn) {
      listener = fn;
    },
    removeEventListener() {
      listener = undefined;
      removed++;
    },
  };
  return {
    transport,
    sent,
    get removed() {
      return removed;
    },
    emit(data: unknown) {
      listener?.({ data } as MessageEvent);
    },
  };
}

test('createBridgeClient handles success (object & JSON string), malformed messages, and structured RpcError', async () => {
  const mock = createMockTransport();
  const client = createBridgeClient({ getTransport: () => mock.transport });
  assert.equal(client.isWebView2(), true);

  const okObj = client.rpc<{ value: number }>('app.ping', { a: 1 });
  mock.emit({ id: mock.sent[0].id, ok: true, data: { value: 42 } });
  assert.deepEqual(await okObj, { value: 42 });

  const okJson = client.rpc<string>('app.version');
  mock.emit('not-json');
  mock.emit(null);
  mock.emit(JSON.stringify({ id: mock.sent[1].id, ok: true, data: '0.1.0' }));
  assert.equal(await okJson, '0.1.0');

  const failing = client.rpc('app.fail');
  mock.emit({
    id: mock.sent[2].id,
    ok: false,
    error: 'missing resource',
    errorCode: 'MISSING_RESOURCE',
    errorData: { key: 'bundle-1' },
  });
  await assert.rejects(failing, (err: unknown) => {
    assert.ok(err instanceof RpcError);
    assert.equal(err.message, 'missing resource');
    assert.equal(err.code, 'MISSING_RESOURCE');
    assert.deepEqual(err.data, { key: 'bundle-1' });
    return true;
  });

  client.dispose();
  assert.equal(mock.removed, 1);
});

test('createBridgeClient resolves timeouts cleanly and ignores late replies without cancelling host work', async (t) => {
  t.mock.timers.enable({ apis: ['setTimeout'] });
  const mock = createMockTransport();
  const client = createBridgeClient({
    getTransport: () => mock.transport,
    defaultTimeoutMs: 1_000,
    getTimeoutMs: (method) => (method === 'jobs.long' ? 10_000 : undefined),
  });

  const fast = assert.rejects(client.rpc('app.fast'), (err: unknown) => {
    assert.ok(err instanceof RpcError);
    assert.equal(err.code, 'RPC_TIMEOUT');
    return true;
  });
  let longRejected = false;
  const slow = assert.rejects(client.rpc('jobs.long'), { code: 'RPC_TIMEOUT' }).then(() => {
    longRejected = true;
  });

  t.mock.timers.tick(1_000);
  await fast;
  assert.equal(longRejected, false);
  assert.equal(mock.sent.length, 2, 'timeout must not send cancel/replay message');

  // Late reply for timed-out call must be silently ignored.
  mock.emit({ id: mock.sent[0].id, ok: true, data: 'late-result' });

  t.mock.timers.tick(9_000);
  await slow;
  assert.equal(longRejected, true);

  const followUp = client.rpc<string>('app.after');
  mock.emit({ id: mock.sent[2].id, ok: true, data: 'ok' });
  assert.equal(await followUp, 'ok');
  client.dispose();
});

test('createBridgeClient dispatches events to onEvent and subscribe and isolates listener errors', () => {
  const mock = createMockTransport();
  const client = createBridgeClient({ getTransport: () => mock.transport });
  const named: unknown[] = [];
  const all: Array<{ event: string; payload: unknown }> = [];

  const offNamed = client.onEvent('status.changed', (payload) => named.push(payload));
  const offThrowing = client.onEvent('status.changed', () => {
    throw new Error('listener boom');
  });
  const offAll = client.subscribe((msg) => all.push(msg));

  mock.emit({ event: 'status.changed', payload: { state: 'ready' } });
  assert.deepEqual(named, [{ state: 'ready' }]);
  assert.deepEqual(all, [{ event: 'status.changed', payload: { state: 'ready' } }]);

  offNamed();
  offThrowing();
  offAll();
  mock.emit({ event: 'status.changed', payload: { state: 'running' } });
  assert.equal(named.length, 1);
  assert.equal(all.length, 1);
  client.dispose();
});

test('createBridgeClient uses dynamic preview adapter outside WebView2 and retries failed loader', async () => {
  let attempts = 0;
  const client = createBridgeClient({
    getTransport: () => undefined,
    loadPreview: async () => {
      attempts++;
      if (attempts === 1) throw new Error('loader failed');
      return async (method, params) => ({ preview: true, method, params });
    },
  });
  assert.equal(client.isWebView2(), false);
  await assert.rejects(client.rpc('app.info'), /loader failed/);
  const result = await client.rpc('app.info', { verbose: true });
  assert.deepEqual(result, { preview: true, method: 'app.info', params: { verbose: true } });
  // Cached after first success.
  await client.rpc('app.ping');
  assert.equal(attempts, 2);
});

test('settingsLogic resolves mutual-exclusion and tray dependency patches cleanly', () => {
  assert.equal(resolvePostLaunchAction(false, false), 'keep');
  assert.equal(resolvePostLaunchAction(true, false), 'tray');
  assert.equal(resolvePostLaunchAction(false, true), 'close');
  assert.equal(resolvePostLaunchAction(true, true), 'close');

  assert.deepEqual(postLaunchActionToPatch('keep'), { hideToTrayOnLaunch: false, closeAfterLaunch: false });
  assert.deepEqual(postLaunchActionToPatch('tray'), { hideToTrayOnLaunch: true, closeAfterLaunch: false, showTrayIcon: true });
  assert.deepEqual(postLaunchActionToPatch('close'), { hideToTrayOnLaunch: false, closeAfterLaunch: true });

  assert.deepEqual(closeActionToPatch('exit'), { minimizeToTray: false });
  assert.deepEqual(closeActionToPatch('tray'), { minimizeToTray: true, showTrayIcon: true });

  assert.deepEqual(trayVisibilityToPatch(true), { showTrayIcon: true });
  assert.deepEqual(trayVisibilityToPatch(false), { showTrayIcon: false, minimizeToTray: false, hideToTrayOnLaunch: false });
});

test('formatPlaytimeSummary formats weekly and total hours and sanitizes invalid values', () => {
  assert.equal(formatPlaytimeSummary(3.34, 114.42), '周时长：3.3 小时  总时长：114.4 小时');
  assert.equal(formatPlaytimeSummary(0, 0), '周时长：0.0 小时  总时长：0.0 小时');
  assert.equal(formatPlaytimeSummary(-1, Number.NaN), '周时长：0.0 小时  总时长：0.0 小时');
});

test('scheduleStartupUpdateCheck respects enabled, delay, errors, empty version, and cancellation', async (t) => {
  t.mock.timers.enable({ apis: ['setTimeout'] });
  const flush = () => new Promise<void>((resolve) => setImmediate(resolve));

  let checked = 0;
  const available: Array<{ available: boolean; latestVersion: string | null }> = [];

  const noopCancel = scheduleStartupUpdateCheck({
    enabled: false,
    delayMs: 500,
    check: async () => {
      checked++;
      return { available: true, latestVersion: '1.0.0' };
    },
    onAvailable: (info) => available.push(info),
  });
  t.mock.timers.tick(5000);
  await flush();
  assert.equal(checked, 0);
  noopCancel();

  scheduleStartupUpdateCheck({
    enabled: true,
    delayMs: 1500,
    check: async () => {
      checked++;
      return { available: true, latestVersion: '0.2.1' };
    },
    onAvailable: (info) => available.push(info),
  });
  t.mock.timers.tick(1499);
  assert.equal(checked, 0);
  t.mock.timers.tick(1);
  await flush();
  assert.equal(checked, 1);
  assert.deepEqual(available, [{ available: true, latestVersion: '0.2.1' }]);

  scheduleStartupUpdateCheck({
    enabled: true,
    delayMs: 100,
    check: async () => ({ available: false, latestVersion: '0.2.1' }),
    onAvailable: (info) => available.push(info),
  });
  scheduleStartupUpdateCheck({
    enabled: true,
    delayMs: 100,
    check: async () => ({ available: true, latestVersion: null }),
    onAvailable: (info) => available.push(info),
  });
  scheduleStartupUpdateCheck({
    enabled: true,
    delayMs: 100,
    check: async () => {
      throw new Error('offline');
    },
    onAvailable: (info) => available.push(info),
  });
  t.mock.timers.tick(100);
  await flush();
  assert.equal(available.length, 1);

  const cancelBefore = scheduleStartupUpdateCheck({
    enabled: true,
    delayMs: 500,
    check: async () => {
      checked++;
      return { available: true, latestVersion: '9.9.9' };
    },
    onAvailable: (info) => available.push(info),
  });
  cancelBefore();
  t.mock.timers.tick(1000);
  await flush();
  assert.equal(checked, 1);

  let resolveInFlight!: (info: { available: boolean; latestVersion: string | null }) => void;
  const cancelInFlight = scheduleStartupUpdateCheck({
    enabled: true,
    delayMs: 100,
    check: () =>
      new Promise((resolve) => {
        resolveInFlight = resolve;
      }),
    onAvailable: (info) => available.push(info),
  });
  t.mock.timers.tick(100);
  cancelInFlight();
  resolveInFlight({ available: true, latestVersion: '2.0.0' });
  await flush();
  assert.equal(available.length, 1);
});

test('bindModalEscape closes on Escape unless composing, prevented, or detached', () => {
  const target = new EventTarget();
  let closed = 0;
  const detach = bindModalEscape(target as unknown as Window, () => { closed++; });

  const key = (init: { key: string; isComposing?: boolean; defaultPrevented?: boolean }) => {
    const event = Object.assign(new Event('keydown', { cancelable: true }), {
      key: init.key,
      isComposing: Boolean(init.isComposing),
    });
    if (init.defaultPrevented) event.preventDefault();
    target.dispatchEvent(event);
    return event;
  };

  assert.equal(key({ key: 'Enter' }).defaultPrevented, false);
  assert.equal(key({ key: 'Escape', isComposing: true }).defaultPrevented, false);
  key({ key: 'Escape', defaultPrevented: true });
  assert.equal(closed, 0);

  const closing = key({ key: 'Escape' });
  assert.equal(closing.defaultPrevented, true);
  assert.equal(closed, 1);

  detach();
  assert.equal(key({ key: 'Escape' }).defaultPrevented, false);
  assert.equal(closed, 1);
});

test('clampStageDragGhost matches native and preview island bounds', () => {
  assert.equal(DUAL_ISLAND_GEOMETRY.stageIsland.x, 116);
  assert.deepEqual(clampStageDragGhost(0, 0, { nativeHost: true }), { x: 146, y: 42 });
  assert.deepEqual(clampStageDragGhost(2000, 2000, { nativeHost: true }), { x: 1238, y: 698 });
  assert.deepEqual(clampStageDragGhost(2000, 2000, { nativeHost: true, removing: true }), { x: 1238, y: 674 });
  assert.deepEqual(clampStageDragGhost(0, 0, { nativeHost: false }), { x: 158, y: 54 });
  assert.deepEqual(clampStageDragGhost(2000, 2000, { nativeHost: false }), { x: 1250, y: 710 });
  assert.deepEqual(clampStageDragGhost(2000, 2000, { nativeHost: false, removing: true }), { x: 1250, y: 686 });
});
