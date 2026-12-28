export class RpcError extends Error {
  readonly code?: string;
  readonly data?: unknown;

  constructor(message: string, code?: string, data?: unknown) {
    super(message);
    this.name = 'RpcError';
    this.code = code;
    this.data = data;
  }
}

export interface RpcEventMessage<T = unknown> {
  event: string;
  payload: T;
}

export interface WebView2BridgeTransport {
  postMessage: (message: unknown) => void;
  addEventListener: (type: 'message', listener: (event: MessageEvent) => void) => void;
  removeEventListener?: (type: 'message', listener: (event: MessageEvent) => void) => void;
}

export type PreviewBridgeAdapter = (
  method: string,
  params?: Record<string, unknown>,
) => unknown | Promise<unknown>;

export interface BridgeClientOptions {
  /** Default timeout in milliseconds when no override or resolver value applies. Defaults to 30_000. */
  defaultTimeoutMs?: number;
  /** Optional per-method timeout resolver. */
  getTimeoutMs?: (method: string) => number | undefined;
  /** Optional dynamic loader used outside WebView2 (browser preview mode). */
  loadPreview?: () => Promise<PreviewBridgeAdapter>;
  /** Optional transport resolver for tests or custom hosts. Defaults to `window.chrome?.webview`. */
  getTransport?: () => WebView2BridgeTransport | undefined;
  /** Fallback error text when host returns `ok: false` without an error string. */
  fallbackErrorMessage?: string;
  /** Formats the error message on timeout. */
  formatTimeoutMessage?: (method: string) => string;
  /** Error code assigned to timeout rejections. Defaults to 'RPC_TIMEOUT'. */
  timeoutCode?: string;
}

export interface BridgeClient {
  isWebView2: () => boolean;
  rpc: <T = unknown>(
    method: string,
    params?: Record<string, unknown>,
    timeoutMs?: number,
  ) => Promise<T>;
  /** Subscribe to a single named bridge event and receive its payload. */
  onEvent: <T = unknown>(eventName: string, handler: (payload: T) => void) => () => void;
  /** Subscribe to all bridge events and receive `{ event, payload }`. */
  subscribe: (handler: (message: RpcEventMessage) => void) => () => void;
  /** Detach the transport listener and reject any in-flight calls. */
  dispose: () => void;
}

interface PendingCall {
  timer: ReturnType<typeof setTimeout>;
  resolve: (data: unknown) => void;
  reject: (error: Error) => void;
}

type EventPayloadListener = (payload: unknown) => void;
type EventMessageListener = (message: RpcEventMessage) => void;

function defaultGetTransport(): WebView2BridgeTransport | undefined {
  if (typeof window === 'undefined') return undefined;
  return (window as unknown as { chrome?: { webview?: WebView2BridgeTransport } }).chrome?.webview;
}

export function createBridgeClient(options: BridgeClientOptions = {}): BridgeClient {
  const {
    defaultTimeoutMs = 30_000,
    getTimeoutMs,
    loadPreview,
    getTransport = defaultGetTransport,
    fallbackErrorMessage = 'RPC 调用失败',
    formatTimeoutMessage = (method) => `等待启动器响应超时（${method}），请检查操作状态。`,
    timeoutCode = 'RPC_TIMEOUT',
  } = options;

  const pending = new Map<string, PendingCall>();
  const eventListeners = new Map<string, Set<EventPayloadListener>>();
  const subscribers = new Set<EventMessageListener>();
  let rpcSeq = 0;
  let attachedTransport: WebView2BridgeTransport | undefined;
  let previewPromise: Promise<PreviewBridgeAdapter> | undefined;

  const handleMessage = (event: MessageEvent): void => {
    let msg: Record<string, unknown>;
    try {
      msg = typeof event.data === 'string'
        ? (JSON.parse(event.data) as Record<string, unknown>)
        : (event.data as Record<string, unknown>);
    } catch {
      return;
    }

    if (!msg || typeof msg !== 'object') return;

    if (typeof msg.id === 'string' && msg.id.length > 0) {
      const entry = pending.get(msg.id);
      if (!entry) return;
      clearTimeout(entry.timer);
      pending.delete(msg.id);
      if (msg.ok) {
        entry.resolve(msg.data);
      } else {
        entry.reject(
          new RpcError(
            typeof msg.error === 'string' ? msg.error : fallbackErrorMessage,
            typeof msg.errorCode === 'string' ? msg.errorCode : undefined,
            msg.errorData,
          ),
        );
      }
      return;
    }

    if (typeof msg.event === 'string' && msg.event.length > 0) {
      const set = eventListeners.get(msg.event);
      if (set) {
        for (const listener of set) {
          try {
            listener(msg.payload);
          } catch {
            // Isolate listener failures.
          }
        }
      }
      if (subscribers.size > 0) {
        const envelope: RpcEventMessage = { event: msg.event, payload: msg.payload };
        for (const listener of subscribers) {
          try {
            listener(envelope);
          } catch {
            // Isolate listener failures.
          }
        }
      }
    }
  };

  const ensureInitialized = (): WebView2BridgeTransport | undefined => {
    const transport = getTransport();
    if (!transport) return undefined;
    if (attachedTransport === transport) return transport;
    if (attachedTransport) {
      attachedTransport.removeEventListener?.('message', handleMessage);
    }
    attachedTransport = transport;
    transport.addEventListener('message', handleMessage);
    return transport;
  };

  const resolvePreview = async (): Promise<PreviewBridgeAdapter> => {
    if (!loadPreview) {
      throw new RpcError('WebView2 bridge is unavailable and no preview adapter was configured.', 'BRIDGE_UNAVAILABLE');
    }
    if (!previewPromise) {
      previewPromise = loadPreview().catch((error: unknown) => {
        previewPromise = undefined;
        throw error;
      });
    }
    return previewPromise;
  };

  const isWebView2 = (): boolean => Boolean(getTransport());

  const onEvent = <T = unknown>(eventName: string, handler: (payload: T) => void): (() => void) => {
    ensureInitialized();
    let set = eventListeners.get(eventName);
    if (!set) {
      set = new Set();
      eventListeners.set(eventName, set);
    }
    const wrapped = handler as EventPayloadListener;
    set.add(wrapped);
    return () => {
      set?.delete(wrapped);
      if (set && set.size === 0) {
        eventListeners.delete(eventName);
      }
    };
  };

  const subscribe = (handler: EventMessageListener): (() => void) => {
    ensureInitialized();
    subscribers.add(handler);
    return () => {
      subscribers.delete(handler);
    };
  };

  // A timeout bounds the UI wait only. Never replay or cancel host work automatically.
  const rpc = async <T = unknown>(
    method: string,
    params?: Record<string, unknown>,
    timeoutMsOverride?: number,
  ): Promise<T> => {
    const transport = ensureInitialized();
    if (!transport) {
      const adapter = await resolvePreview();
      return (await adapter(method, params)) as T;
    }

    const timeoutMs = timeoutMsOverride ?? getTimeoutMs?.(method) ?? defaultTimeoutMs;
    const id = `rpc_${++rpcSeq}_${Date.now()}`;

    return new Promise<T>((resolve, reject) => {
      const timer = setTimeout(() => {
        pending.delete(id);
        reject(new RpcError(formatTimeoutMessage(method), timeoutCode));
      }, timeoutMs);
      pending.set(id, {
        resolve: (data) => resolve(data as T),
        reject,
        timer,
      });
      try {
        transport.postMessage({ id, method, params: params ?? {} });
      } catch (error) {
        clearTimeout(timer);
        pending.delete(id);
        reject(error);
      }
    });
  };

  const dispose = (): void => {
    if (attachedTransport) {
      attachedTransport.removeEventListener?.('message', handleMessage);
      attachedTransport = undefined;
    }
    for (const entry of pending.values()) {
      clearTimeout(entry.timer);
      entry.reject(new RpcError('Bridge client disposed.', 'BRIDGE_DISPOSED'));
    }
    pending.clear();
    eventListeners.clear();
    subscribers.clear();
    previewPromise = undefined;
  };

  return { isWebView2, rpc, onEvent, subscribe, dispose };
}
