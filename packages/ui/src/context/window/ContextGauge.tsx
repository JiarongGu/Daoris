/*
  模型旁边的一枚：名字、一小条、百分比。收起时只占一行字的地方，点开看这一次还能装多少、都装了什么。
  放在输入框下面和放在没有输入框的对话下面是同一枚。
*/
import { useId, useLayoutEffect, useRef, useState, type FocusEvent, type KeyboardEvent } from "react";
import { Button } from "../../foundation/Button.tsx";
import { cx, type RootProps } from "../../foundation/utils.ts";
import { useTask } from "../core/hooks.ts";
import { compactNumber } from "../core/text.ts";
import type { Awaitable } from "../core/types.ts";
import { useContextWords } from "../core/words.tsx";
import { Floating } from "../parts/Floating.tsx";
import { UsageHead, UsageLists, useUsageReading } from "./Breakdown.tsx";
import { fullnessOf, isRead, usedTokens, type ContextUsage } from "./types.ts";
import "../parts/parts.css";
import { Callout } from "../../foundation/Feedback.tsx";
import "./window.css";

/** 明细下面另起的一段，例如账号额度、压缩记录。只有字，不画条，免得和上面的占用看成一件事。 */
export interface ContextAside {
  id: string;
  title: string;
  lines: readonly { id: string; label: string; value?: string; note?: string; tone?: "warning" | "danger" }[];
}

/** 压缩进行到哪里，或者最后怎样。`text` 是一句话，`detail` 是没做成的原因，`before` 和 `after` 是前后各有多少词元，按估算写。 */
export interface ContextCompaction {
  state: "waiting" | "running" | "done" | "nothing" | "failed" | "stopped";
  text: string;
  description?: string;
  before?: number;
  after?: number;
}

export interface ContextGaugeProps extends RootProps<HTMLSpanElement> {
  /** 眼下知道的读数。没有就不给，小条画成虚线，不写成零。只知道上限时给空的 `shares` 和 `limit`，会写出上限。 */
  usage?: ContextUsage;
  /** 点开以后才取回的明细。没取到之前浮窗里先放 usage。 */
  detail?: ContextUsage;
  /** 读数属于谁，通常是模型的名字。 */
  name?: string;
  /** 明细取得怎样了。 */
  loading?: boolean;
  error?: string;
  onRetry?: () => void;
  asides?: readonly ContextAside[];
  open?: boolean;
  onOpenChange?: (open: boolean) => void;
  /** 真能压缩时才给，不给就没有这个按钮。做完只表示已经受理，进展由 `compaction` 说。抛出的错误写在按钮旁边。 */
  onCompact?: () => Awaitable;
  /** 压缩到了哪一步。等待和进行期间按钮留在原处但不能再按，收起的小条也会轻轻闪动。 */
  compaction?: ContextCompaction;
  /** 打开完整的上下文面板。 */
  onDetails?: () => void;
  /** 小条旁边写百分比，默认写。 */
  showText?: boolean;
}

export function ContextGauge({ usage, detail, name, loading, error, onRetry, asides = [], open: given, onOpenChange, onCompact, compaction, onDetails, showText = true, className, style, ref }: ContextGaugeProps) {
  const { contextWindow: w } = useContextWords();
  const [own, setOwn] = useState(false);
  const open = given ?? own;
  const set = (next: boolean) => { setOwn(next); onOpenChange?.(next); };
  const anchor = useRef<HTMLButtonElement>(null);
  // 收起时没有读数、点开才取到的，触发处也跟着写上。
  const told = usage && isRead(usage) ? usage : detail ?? usage;
  const reading = useUsageReading(told), read = reading !== undefined;
  const state = told && read ? fullnessOf(told) : "unread";
  const text = reading?.figure;
  const size = !read && told?.limit ? w.sized(compactNumber(told.limit)) : undefined;
  const part = Math.min(1, reading?.share ?? 0);

  // 收着时停一下看确数和来历。名字里已有的不重复。
  const hint = !told ? w.unread : [reading?.description ?? w.unread,
    read && told.measured && (told.measured === "estimate" && told.partial ? w.partial : w.measured[told.measured])].filter(Boolean).join(" · ");

  // Tab 走出浮窗就收起，焦点留在走到的地方。点浮窗里的空白时焦点落在浮窗自己身上，不算走出去。
  const leave = (event: FocusEvent<HTMLDivElement>) => {
    const to = event.relatedTarget;
    if (to instanceof Node && !event.currentTarget.contains(to) && !to.contains(event.currentTarget) && !anchor.current?.contains(to)) set(false);
  };
  return (
    <span style={style} ref={ref} className={cx("du-context", "du-context-gauge-slot", className)}>
      <button ref={anchor} type="button" className="du-context-gauge" data-state={state} data-busy={underway(compaction) || undefined} aria-haspopup="dialog" aria-expanded={open} title={open ? undefined : hint}
        aria-label={[name, text ? w.gauge(text) : `${w.title} ${w.unread}`, size, reading?.warning, underway(compaction) && compaction?.text].filter(Boolean).join(" · ")} onClick={() => set(!open)}>
        {name && <span className="du-context-gauge-name">{name}</span>}
        <span className="du-context-gauge-bar" aria-hidden="true">{part > 0 && <i style={{ width: `${part * 100}%` }} />}</span>
        {showText && (text ?? size) && <span className="du-context-num">{text ?? size}</span>}
      </button>
      {open && (
        <Floating anchor={anchor} align="end" side="top" label={name ? `${w.title} · ${name}` : w.title} onClose={() => set(false)} className="du-context-gauge-card">
          <Inside usage={detail ?? usage} {...{ name, loading, error, onRetry, asides, onCompact, compaction }} filled={!!detail} onLeave={leave} onDetails={onDetails && (() => { set(false); onDetails(); })} />
        </Floating>
      )}
    </span>
  );
}

const underway = (compaction?: ContextCompaction) => compaction?.state === "waiting" || compaction?.state === "running";

function Inside({ usage, name, loading, error, onRetry, asides, onCompact, compaction, onDetails, filled, onLeave }: Pick<ContextGaugeProps, "usage" | "name" | "loading" | "error" | "onRetry" | "onCompact" | "compaction" | "onDetails"> & {
  asides: readonly ContextAside[]; filled: boolean; onLeave: (event: FocusEvent<HTMLDivElement>) => void;
}) {
  const { contextWindow: w, common } = useContextWords();
  const [lit, setLit] = useState<string>();
  const task = useTask();
  const read = !!usage && isRead(usage);
  const state = usage && fullnessOf(usage);
  // 正在进行的事先说；没有的话，刚才没受理的原因比上一次的结果要紧。
  const busy = underway(compaction);
  // 受理以后宿主先收回 `onCompact`，稍后才说进行到哪里。这中间按钮留在原处。
  const offered = !!onCompact || busy || task.pending;
  const told: ContextCompaction | undefined = !busy && task.error ? { state: "failed", text: task.error } : compaction;
  const left = read && usage.compactAt ? usage.compactAt - usedTokens(usage) : 0;
  const until = left > 0 ? w.untilCompact(compactNumber(left)) : undefined;

  // 不能再按的原因就写在按钮上面。不用 `disabledReason`：它会给按钮多包一层，按钮重建，焦点就丢了。
  const reason = useId();
  const title = useRef<HTMLHeadingElement>(null);
  const body = useRef<HTMLDivElement>(null);
  // 正按着的按钮可能随状态撤走，例如重试成功、不再能压缩。焦点回到标题，不掉到页面上，接着还能用键盘。
  const held = useRef(false);
  useLayoutEffect(() => {
    if (held.current && (!document.activeElement || document.activeElement === document.body)) title.current?.focus({ preventScroll: true });
  });
  // 焦点在标题或底部时，方向键和翻页键照样滚动中间的明细。
  const scroll = (event: KeyboardEvent) => {
    const list = body.current;
    if (!list || event.ctrlKey || event.metaKey || event.altKey || list.contains(event.target as Node)) return;
    const page = list.clientHeight * 0.9;
    const by = { ArrowDown: 40, ArrowUp: -40, PageDown: page, PageUp: -page, Home: -list.scrollHeight, End: list.scrollHeight }[event.key];
    if (by === undefined || list.scrollHeight <= list.clientHeight) return;
    event.preventDefault();
    list.scrollTop += by;
  };
  return (
    <div className="du-context-gauge-inside" onKeyDown={scroll} onFocus={() => { held.current = true; }} onBlur={(event) => { held.current = false; onLeave(event); }}>
      <header className="du-context-gauge-head">
        <div className="du-context-row du-context-between">
          <h3 ref={title} tabIndex={-1} data-autofocus="">{w.title}</h3>
          {name && <span className="du-context-faint du-context-small du-context-clip">{name}</span>}
        </div>
        {usage ? <UsageHead usage={usage} lit={lit} onLit={setLit} /> : !loading && <p className="du-context-gauge-from">{w.unread}</p>}
      </header>
      <div ref={body} className="du-context-gauge-body">
        {error !== undefined && <Callout size="sm" tone="danger" live title={common.failed} actions={onRetry && <Button size="sm" icon="refresh" onClick={onRetry}>{common.retry}</Button>}>{error}</Callout>}
        {usage && <UsageLists usage={usage} onLit={setLit} />}
        {loading && !filled && <p className="du-context-gauge-from" role="status">{common.loading}</p>}
        {asides.map(({ id, title, lines }) => lines.length > 0 && (
          <section key={id} className="du-context-gauge-aside" aria-label={title}>
            <h4>{title}</h4>
            <ul className="du-context-gauge-notes">
              {lines.map((line) => <li key={line.id} data-tone={line.tone} data-untold={!line.value || undefined}><span>{line.label}</span>{line.value && <span className="du-context-num">{line.value}</span>}{line.note && <span className="du-context-faint">{line.note}</span>}</li>)}
            </ul>
          </section>
        ))}
      </div>
      {(until || offered || told || onDetails) && (
        <footer className="du-context-gauge-foot">
          <div id={reason} className="du-context-gauge-told" role="status" data-state={told?.state}>
            {told && <>{told.text}{told.before !== undefined && told.after !== undefined && told.after < told.before && <span className="du-context-faint du-context-num">{w.went(compactNumber(told.before), compactNumber(told.after))}</span>}
              {told.description && <span className="du-context-faint">{told.description}</span>}</>}
          </div>
          <span className="du-context-num">{until}</span>
          {offered && <Button size="sm" variant={state === "tight" || state === "full" ? "solid" : "outline"} busy={task.pending || compaction?.state === "running"}
            aria-disabled={busy || undefined} aria-describedby={busy ? reason : undefined} onClick={() => onCompact && void task.run(onCompact)}>{w.compact}</Button>}
          {onDetails && <Button size="sm" variant="ghost" end="arrowUpRight" onClick={onDetails}>{w.details}</Button>}
        </footer>
      )}
    </div>
  );
}
