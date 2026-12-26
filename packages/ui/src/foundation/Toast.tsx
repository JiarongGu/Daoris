import { useLatest } from "./hooks.ts";
import {
  createContext, use, useCallback, useEffect, useRef, useState, useSyncExternalStore,
  type AnimationEvent, type ReactNode,
} from "react";
import { announce } from "./announce.ts";
import { Button, IconButton } from "./Button.tsx";
import { toneIcon } from "./Feedback.tsx";
import { renderIcon, type IconSource } from "./Icon.tsx";
import { Spinner } from "./Spinner.tsx";
import { cx, type Tone, type RootProps } from "./utils.ts";
import { useWords } from "./words.tsx";
import "./toast.css";

export interface ToastOptions {
  title: string;
  description?: ReactNode;
  tone?: Tone;
  icon?: IconSource | undefined;
  /** 正在进行：转圈，并且不会自己消失。 */
  busy?: boolean;
  /** 一件可以做的事，例如“撤销”。做完通知就收起。 */
  action?: { label: string; onPress: () => void } | undefined;
  /** 停留多久，毫秒；0 表示一直留着。默认 5 秒，带操作或失败的 9 秒。 */
  duration?: number | undefined;
  /** 用同一个 id 再发一次就是更新，不会叠出第二条。 */
  id?: string;
  onClose?: (() => void) | undefined;
}

interface ToastEntry extends ToastOptions { id: string; version: number; leaving: boolean }

export interface ToastController {
  show: (options: ToastOptions | string) => string;
  update: (id: string, change: Partial<Omit<ToastOptions, "id">>) => void;
  dismiss: (id: string) => void;
  clear: () => void;
  /** 跟着一个 Promise 走：进行中、完成、失败用同一条通知。原来的结果照样返回。 */
  track: <T>(work: Promise<T>, say: {
    loading: string;
    done: string | ((value: T) => ToastOptions | string);
    failed: string | ((reason: unknown) => ToastOptions | string);
  }) => Promise<T>;
}

interface ToastStore extends ToastController {
  subscribe: (notify: () => void) => () => void;
  read: () => readonly ToastEntry[];
  drop: (id: string) => void;
}

const asOptions = (options: ToastOptions | string): ToastOptions => (typeof options === "string" ? { title: options } : options);

/** 不在组件里也能发通知：在外面建好，传给 ToastProvider 的 controller。 */
export function createToaster(): ToastController {
  let list: readonly ToastEntry[] = [];
  let count = 0;
  const listeners = new Set<() => void>();
  const write = (next: readonly ToastEntry[]) => { list = next; listeners.forEach((notify) => notify()); };
  const store: ToastStore = {
    subscribe(notify) { listeners.add(notify); return () => { listeners.delete(notify); }; },
    read: () => list,
    show(options) {
      const full = asOptions(options);
      const id = full.id ?? `du-toast-${++count}`;
      const old = list.find((entry) => entry.id === id);
      const entry: ToastEntry = { ...full, id, version: (old?.version ?? 0) + 1, leaving: false };
      write(old ? list.map((other) => (other.id === id ? entry : other)) : [...list, entry]);
      announce([full.title, typeof full.description === "string" ? full.description : ""].filter(Boolean).join("。"), full.tone === "danger" ? "assertive" : "polite");
      return id;
    },
    update(id, change) {
      const old = list.find((entry) => entry.id === id && !entry.leaving);
      if (!old) return;
      write(list.map((entry) => (entry === old ? { ...entry, ...change, version: entry.version + 1 } : entry)));
      if (change.title) announce(change.title, change.tone === "danger" ? "assertive" : "polite");
    },
    dismiss(id) { write(list.map((entry) => (entry.id === id ? { ...entry, leaving: true } : entry))); },
    clear() { write(list.map((entry) => ({ ...entry, leaving: true }))); },
    drop(id) {
      const gone = list.find((entry) => entry.id === id);
      if (!gone) return;
      write(list.filter((entry) => entry.id !== id));
      gone.onClose?.();
    },
    async track(work, say) {
      const id = store.show({ title: say.loading, busy: true });
      const settle = (tone: Tone, options: ToastOptions | string) => store.show({ tone, ...asOptions(options), id });
      try {
        const value = await work;
        settle("success", typeof say.done === "function" ? say.done(value) : say.done);
        return value;
      } catch (reason) {
        settle("danger", typeof say.failed === "function" ? say.failed(reason) : say.failed);
        throw reason;
      }
    },
  };
  return store;
}

const ToastContext = createContext<ToastController | undefined>(undefined);

export function useToast(): ToastController {
  const controller = use(ToastContext);
  if (!controller) throw new Error("useToast needs a ToastProvider around it");
  return controller;
}

export interface ToastProviderProps {
  controller?: ToastController;
  position?: "bottom-right" | "bottom-center" | "top-right" | "top-center";
  /** 同时最多露出几条，多的排队。 */
  max?: number;
  children: ReactNode;
}

export function ToastProvider({ controller, position = "bottom-right", max = 3, children }: ToastProviderProps) {
  const [own] = useState(createToaster);
  const store = (controller ?? own) as ToastStore;
  return (
    <ToastContext value={store}>
      {children}
      <ToastViewport store={store} position={position} max={max} />
    </ToastContext>
  );
}

function ToastViewport({ store, position, max }: { store: ToastStore; position: string; max: number }) {
  const words = useWords();
  const list = useSyncExternalStore(store.subscribe, store.read, store.read);
  const region = useRef<HTMLElement>(null);
  const [held, setHeld] = useState(false);
  const shown = list.slice(0, max);
  const any = shown.length > 0;

  // 放进浏览器的顶层，压在对话框上面，也不受外层裁切。
  useEffect(() => {
    const node = region.current;
    if (!node?.showPopover) return;
    if (any && !node.matches(":popover-open")) node.showPopover();
    if (!any && node.matches(":popover-open")) node.hidePopover();
    if (!any) setHeld(false);
  }, [any]);

  // 窗口不在眼前时不计时，回来还看得到。
  const [away, setAway] = useState(false);
  useEffect(() => {
    const follow = () => setAway(document.hidden);
    document.addEventListener("visibilitychange", follow);
    return () => document.removeEventListener("visibilitychange", follow);
  }, []);

  return (
    <section ref={region} popover="manual" aria-label={words.notices} tabIndex={-1} className={cx("du-foundation-toasts", `du-foundation-toasts-${position}`)}
      onPointerEnter={() => setHeld(true)} onPointerLeave={() => setHeld(false)}
      onFocus={() => setHeld(true)} onBlur={(event) => { if (!event.currentTarget.contains(event.relatedTarget)) setHeld(false); }}>
      {shown.map((entry) => <ToastCard key={entry.id} entry={entry} store={store} paused={held || away} />)}
      {list.length > max && <span className="du-foundation-toasts-rest">+{list.length - max}</span>}
    </section>
  );
}

function ToastCard({ entry, store, paused }: { entry: ToastEntry; store: ToastStore; paused: boolean }) {
  const words = useWords();
  const { id, title, description, tone = "neutral", icon, busy, action, version, leaving } = entry;
  const duration = busy ? 0 : entry.duration ?? (action || tone === "danger" ? 9000 : 5000);
  const left = useRef(duration);
  const dismiss = useCallback(() => store.dismiss(id), [store, id]);

  useEffect(() => { left.current = duration; }, [duration, version]);
  useEffect(() => {
    if (duration <= 0 || paused || leaving) return;
    const since = performance.now();
    const timer = setTimeout(dismiss, left.current);
    return () => { clearTimeout(timer); left.current = Math.max(1200, left.current - (performance.now() - since)); };
  }, [duration, paused, leaving, version, dismiss]);
  // 收起动画没有发生（减少动态、页面不可见）时也要真的移走。
  useEffect(() => {
    if (!leaving) return;
    const timer = setTimeout(() => store.drop(id), 260);
    return () => clearTimeout(timer);
  }, [leaving, store, id]);

  const onAnimationEnd = (event: AnimationEvent) => { if (leaving && event.target === event.currentTarget) store.drop(id); };
  return (
    <div className={cx("du-foundation-toast", `du-foundation-status-${tone}`)} data-leaving={leaving || undefined} onAnimationEnd={onAnimationEnd}
      onKeyDown={(event) => { if (event.key === "Escape") { event.stopPropagation(); dismiss(); } }}>
      <span className="du-foundation-toast-icon">{busy ? <Spinner size="lg" /> : renderIcon(icon ?? toneIcon[tone], "lg")}</span>
      <div className="du-foundation-toast-words">
        <div className="du-foundation-toast-title">{title}</div>
        {description && <div className="du-foundation-toast-description">{description}</div>}
      </div>
      {action && <Button size="sm" variant="soft" onClick={() => { action.onPress(); dismiss(); }}>{action.label}</Button>}
      <IconButton icon="close" size="xs" label={words.close} hint={false} onClick={dismiss} />
    </div>
  );
}

export interface UndoNoticeProps extends RootProps {
  children: ReactNode;
  onUndo?: (() => void) | undefined;
  /** 自己到点、按关闭或按 Escape。撤销之后由外面收起。 */
  onClose: () => void;
  /** 停多久，毫秒。指针或焦点在上面时不走，0 表示一直留着。 */
  duration?: number;
}

/** 刚做完一件事，就在原处说一句，给一次撤销的机会。样子和通知一样。换一条时给它新的 key，计时从头来。 */
export function UndoNotice({ children, onUndo, onClose, duration = 7000, className, style, ref }: UndoNoticeProps) {
  const words = useWords(), [held, setHeld] = useState(false), left = useRef(duration), close = useLatest(onClose);
  useEffect(() => {
    if (duration <= 0 || held) return;
    const since = performance.now(), timer = setTimeout(() => close(), left.current);
    return () => { clearTimeout(timer); left.current = Math.max(1200, left.current - (performance.now() - since)); };
  }, [duration, held, close]);
  return (
    <div style={style} ref={ref} role="status" className={cx("du-foundation-toast du-foundation-toast-here", className)} onPointerEnter={() => setHeld(true)} onPointerLeave={() => setHeld(false)} onFocus={() => setHeld(true)} onBlur={() => setHeld(false)}
      onKeyDown={(event) => { if (event.key === "Escape") { event.stopPropagation(); close(); } }}>
      <div className="du-foundation-toast-words">{children}</div>
      {onUndo && <Button size="sm" variant="soft" onClick={onUndo}>{words.undo}</Button>}
      <IconButton icon="close" size="xs" label={words.close} hint={false} onClick={close} />
    </div>
  );
}
