import type { RootProps } from "../../foundation/utils.ts";
import { useCallback, useEffect, useId, useImperativeHandle, useRef, useState, type Ref } from "react";
import { cx, useLatest, useReducedMotion } from "../core/foundation.ts";
import type { Area, ContentTarget, Rect } from "../types.ts";
import { useArtifactWords } from "../words.tsx";
import "./frame.css";

export type ConsoleLevel = "log" | "info" | "warn" | "error";

/** 点中的元素有哪些可看的。 */
export interface ElementFacts {
  tag: string;
  id: string;
  classes: string[];
  width: number;
  height: number;
  role: string;
  styles: Record<string, string>;
  /** 从外到内的层级，最后一个是它自己。 */
  path: { label: string; locator: string }[];
}

export type PreviewMessage =
  | { type: "ready"; title: string }
  | { type: "console"; level: ConsoleLevel; text: string }
  | { type: "error"; message: string; source?: string; stack?: string }
  /** 策略拦下了一次对外请求。 */
  | { type: "blocked"; address: string; rule: string }
  /** 页面里点了一个链接。预览不会自己走掉，去不去由应用决定。 */
  | { type: "link"; address: string }
  | { type: "select"; target?: ContentTarget; rect?: Rect }
  | { type: "pick"; target: ContentTarget; rect: Rect; facts: ElementFacts }
  | { type: "escape" }
  | { type: "areas"; areas: Record<string, Area | undefined> }
  | { type: "height"; height: number };

export interface PreviewHandle {
  /** 滚到某个元素并闪一下。 */
  reveal: (locator: string) => void;
  /** 取消页面里的文字选区。 */
  deselect: () => void;
  /** 把焦点交给页面。 */
  focus: () => void;
}

export interface PreviewFrameProps extends Pick<RootProps, "className" | "style"> {
  /** 要显示的页面源代码。改动即重新载入。内容安全策略、点选和报错用的脚本，由宿主先写进去。 */
  html?: string | undefined;
  /** 或者一个地址，例如本机的预览服务。 */
  src?: string | undefined;
  title: string;
  /** 沙箱许可，默认只许脚本。绝不要给不可信的内容加 allow-same-origin。 */
  sandbox?: string | undefined;
  /** 与页面里那段脚本约好的暗号。对不上的消息一律不听。 */
  token?: string | undefined;
  /** 点选元素：移动时描边，点下去报告，页面自己不响应。 */
  picking?: boolean | undefined;
  /** 要跟踪位置的元素：批注 id 对选择器。滚动、改大小、内容变化时都会报来新位置。 */
  marks?: Readonly<Record<string, string>> | undefined;
  /** 直接写到页面根上的 CSS 变量，微调时不用重新载入。 */
  vars?: Readonly<Record<string, string>> | undefined;
  /** 换一个数就重新载入。 */
  reloads?: number | undefined;
  /** 页面自己说的话：开始了、报错了、点了哪里。不是人对组件做的事，所以只有这一个口。 */
  onMessage?: ((message: PreviewMessage) => void) | undefined;
  /**
   * 页面用 window.hostApp.call(name, input) 要一件事：存数据、问模型、调连接器。
   * 返回值（或 Promise 的结果）会交回页面，抛错就让页面那边失败。许不许可在这里判断，页面传来的内容一律当作不可信。
   */
  onCall?: ((name: string, input: unknown) => unknown) | undefined;
  ref?: Ref<PreviewHandle> | undefined;
}

const text = (value: unknown): string => (typeof value === "string" ? value : "");
const count = (value: unknown): number => (typeof value === "number" && Number.isFinite(value) ? value : 0);
const record = (value: unknown): Record<string, unknown> => (typeof value === "object" && value !== null ? value as Record<string, unknown> : {});
const readRect = (value: unknown): Rect => { const from = record(value); return { left: count(from.left), top: count(from.top), width: count(from.width), height: count(from.height) }; };

function readFacts(value: unknown): ElementFacts {
  const from = record(value);
  return {
    tag: text(from.tag), id: text(from.id), role: text(from.role), width: count(from.width), height: count(from.height),
    classes: Array.isArray(from.classes) ? from.classes.map(text) : [],
    styles: Object.fromEntries(Object.entries(record(from.styles)).map(([key, item]) => [key, text(item)])),
    path: Array.isArray(from.path) ? from.path.map((item) => ({ label: text(record(item).label), locator: text(record(item).locator) })) : [],
  };
}

let picks = 0;

/** 隔离的网页预览。页面在自己的沙箱里跑，碰不到外面；外面靠消息知道它出了什么错、用户点了哪里。 */
export function PreviewFrame({ html, src, title, sandbox = "allow-scripts", token, picking = false, marks, vars, reloads = 0, onMessage, onCall, ref, className, style }: PreviewFrameProps) {
  const frame = useRef<HTMLIFrameElement>(null);
  const own = useId();
  const word = token ?? own;
  const [ready, setReady] = useState(0);
  const emit = useLatest(onMessage);
  const answer = useLatest(onCall);
  const calm = useReducedMotion();
  const t = useArtifactWords();
  const line = useLatest(t.stage.line);
  const refused = useLatest(() => t.stage.noCall);
  const callable = onCall !== undefined;
  const inside = useCallback((): Window | null | undefined => frame.current?.contentWindow, []);

  // 换了页面：画好之前先不露面，免得闪一下白；上一页批注的位置也不再算数。
  const source = `${reloads}/${html ?? src ?? ""}`;
  const [shown, setShown] = useState<string>();
  const show = useLatest(() => setShown(source));
  const heard = useLatest(() => ready > 0);
  useEffect(() => { if (heard()) emit({ type: "areas", areas: {} }); }, [source, emit, heard]);

  const post = (message: Record<string, unknown>) => inside()?.postMessage({ ...message, daoris: word }, "*");
  const send = useLatest(post);

  useImperativeHandle(ref, () => ({
    reveal: (locator) => send({ type: "reveal", locator, calm }),
    deselect: () => send({ type: "deselect" }),
    focus: () => frame.current?.focus(),
  }), [send, calm]);

  useEffect(() => {
    const listen = (event: MessageEvent) => {
      const node = frame.current;
      const data = record(event.data);
      if (!node || !event.source || data.daoris !== word) return;
      if (event.source !== inside()) return;
      // 预览可能被缩放过，页面里的坐标要按比例换到外面来。
      const outer = node.getBoundingClientRect();
      const scale = node.offsetWidth > 0 ? outer.width / node.offsetWidth : 1;
      const toView = (rect: Rect): Rect => ({ left: outer.left + rect.left * scale, top: outer.top + rect.top * scale, width: rect.width * scale, height: rect.height * scale });
      const toArea = (rect: Rect): Area => ({ x: rect.left / (node.clientWidth || 1), y: rect.top / (node.clientHeight || 1), width: rect.width / (node.clientWidth || 1), height: rect.height / (node.clientHeight || 1) });
      switch (data.type) {
        case "ready": setReady((old) => old + 1); show(); emit({ type: "ready", title: text(data.title) }); break;
        case "console": emit({ type: "console", level: (["log", "info", "warn", "error"] as const).find((level) => level === data.level) ?? "log", text: text(data.text) }); break;
        case "error": emit({ type: "error", message: text(data.message), ...(count(data.line) ? { source: line(count(data.line)) ?? "" } : {}), ...(data.stack ? { stack: text(data.stack) } : {}) }); break;
        case "blocked": emit({ type: "blocked", address: text(data.address), rule: text(data.rule) }); break;
        case "link": emit({ type: "link", address: text(data.address) }); break;
        case "escape": emit({ type: "escape" }); break;
        case "call": {
          const id = count(data.id);
          const reply = (outcome: { value?: unknown; error?: string }) => { if (frame.current === node) send({ type: "answer", id, ...outcome }); };
          if (!callable) { reply({ error: refused() }); break; }
          // 结果传不过去（例如里面有函数）也算没办成，页面不会一直等着。
          void Promise.resolve().then(() => answer(text(data.name), data.input)).then((value) => reply({ value }))
            .catch((problem: unknown) => reply({ error: (problem instanceof Error ? problem.message : String(problem)) || refused() }));
          break;
        }
        case "height": emit({ type: "height", height: count(data.height) }); break;
        case "select": {
          const selected = text(data.text);
          const rect = readRect(data.rect);
          emit(selected
            ? { type: "select", rect: toView(rect), target: { id: `select-${picks += 1}`, kind: "text", label: text(data.label) || selected.slice(0, 16), text: selected, locator: text(data.locator), area: toArea(rect) } }
            : { type: "select" });
          break;
        }
        case "pick": {
          const rect = readRect(data.rect);
          emit({ type: "pick", rect: toView(rect), facts: readFacts(data.facts), target: { id: `pick-${picks += 1}`, kind: "element", label: text(data.label), text: text(data.text), locator: text(data.locator), area: toArea(rect) } });
          break;
        }
        case "rects": emit({ type: "areas", areas: Object.fromEntries(Object.entries(record(data.rects)).map(([id, rect]) => [id, rect ? toArea(readRect(rect)) : undefined])) }); break;
        default:
      }
    };
    window.addEventListener("message", listen);
    return () => window.removeEventListener("message", listen);
  }, [word, emit, line, answer, refused, send, show, callable, inside]);

  // 页面每次准备好，都把现在的状态再交代一遍。
  const markKey = JSON.stringify(marks ?? {});
  const varKey = JSON.stringify(vars ?? {});
  useEffect(() => {
    if (!ready) return;
    const accent = frame.current ? getComputedStyle(frame.current).getPropertyValue("--du-artifacts-outline").trim() : "";
    send({ type: "pick", on: picking, ...(/^#[\da-f]{3,8}$/iu.test(accent) ? { accent } : {}) });
  }, [ready, picking, send]);
  useEffect(() => { if (ready) send({ type: "track", marks: JSON.parse(markKey) as unknown }); }, [ready, markKey, send]);
  useEffect(() => { if (ready) send({ type: "vars", values: JSON.parse(varKey) as unknown }); }, [ready, varKey, send]);

  return (
    <iframe style={style} key={reloads} ref={frame} title={title} sandbox={sandbox} referrerPolicy="no-referrer" data-shown={shown === source || undefined} onLoad={() => show()} className={cx("du-artifacts-preview", className)}
      {...(html === undefined ? { src } : { srcDoc: html })} />
  );
}
