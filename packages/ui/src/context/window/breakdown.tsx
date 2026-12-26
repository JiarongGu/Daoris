/*
  窗口用了多少、都装了什么。模型旁的浮窗和侧栏用同一份，两处说的数字总是一样。
  三种数各占一段，互不相加：算进已用的分项，备好了、用到才加载的，会话内容的逐条估算。
*/
import { useEffect, useId, useLayoutEffect, useRef, useState, type ReactNode, type RefObject } from "react";
import { Icon } from "../../foundation/icon.tsx";
import { cx } from "../../foundation/utils.ts";
import { compactNumber, percent } from "../core/text.ts";
import type { RootProps } from "../core/types.ts";
import { useContextWords, type ContextWords } from "../core/words.tsx";
import { fullnessOf, isRead, sharesOf, usedTokens, type ContextShare, type ContextUsage } from "./types.ts";
import { restOf, tintOf, UsageBar } from "./usage.tsx";
import "../parts/parts.css";
import "./window.css";

type Say = ContextWords["contextWindow"];
interface Lit { lit?: string; onLit?: (id: string | undefined) => void }

/** 刚展开的一段进到看得见的地方，它自己那一行始终留着。只滚装它的那一格，不碰外面。浮窗要先按新的高度摆好，所以等两帧。 */
function useReveal<T extends HTMLElement>(open: boolean): RefObject<T | null> {
  const item = useRef<T>(null);
  useEffect(() => {
    if (!open) return;
    let frame = requestAnimationFrame(() => {
      frame = requestAnimationFrame(() => {
        const body = item.current?.closest(".du-context-gauge-body");
        if (!body) return;
        const own = item.current!.getBoundingClientRect(), view = body.getBoundingClientRect();
        body.scrollTop += Math.max(0, Math.min(own.bottom - view.bottom, own.top - view.top));
      });
    });
    return () => cancelAnimationFrame(frame);
  }, [open]);
  return item;
}

/** 已用多少。知道上限就写百分比，否则写词元数。 */
export const figure = (usage: ContextUsage, about: (text: string) => string) => {
  const used = usedTokens(usage);
  const text = usage.limit ? percent(used, usage.limit) : compactNumber(used);
  return usage.measured === "estimate" ? about(text) : text;
};

/** 快满和放不下时要说的话。会不会自动压缩不知道，就只说快满了。 */
export const warningOf = (usage: ContextUsage, w: Say) => {
  const state = fullnessOf(usage);
  return state === "full" ? w.full : state !== "tight" ? undefined : usage.compactAt ? w.tight : w.near;
};

export interface UsageReading {
  /** “62%”，估算的写“约 62%”，不知道上限时写词元数。 */
  figure: string;
  /** 用了多少、一共多少。 */
  description: string;
  /** 占窗口的几成。不知道上限就没有。 */
  share?: number;
  tone: "neutral" | "warning" | "danger";
  /** 快满和放不下时要说的话。 */
  warning?: string;
}

/** 一份占用收成一行时怎么写、算不算快满。模型旁的小条和概览里的一行都从这里取。没有读数时没有。 */
export function useUsageReading(usage: ContextUsage | undefined): UsageReading | undefined {
  const { contextWindow: w } = useContextWords();
  if (!usage || !isRead(usage)) return undefined;
  const state = fullnessOf(usage), used = usedTokens(usage);
  return {
    figure: figure(usage, w.about), description: usage.limit ? `${compactNumber(used)} / ${compactNumber(usage.limit)}` : w.noLimit, share: usage.limit ? used / usage.limit : undefined,
    tone: state === "full" ? "danger" : state === "tight" ? "warning" : "neutral", warning: warningOf(usage, w),
  };
}

/** 总数、来历和一整条。只知道上限时写上限，条子画成虚线，不冒充零。 */
export function UsageHead({ usage, lit, onLit }: { usage: ContextUsage } & Lit) {
  const { contextWindow: w } = useContextWords();
  const { limit, split = "estimate" } = usage;
  const read = isRead(usage);
  const used = usedTokens(usage);
  const warning = warningOf(usage, w);
  const from = [read && usage.measured && (usage.measured === "estimate" && usage.partial ? w.partial : w.measured[usage.measured]), read && split === "provider" && usage.total === undefined && w.summed,
    usage.measured !== "estimate" && usage.total !== undefined && usage.shares.length > 0 && (split === "provider" ? w.reported : w.split),
    !limit && w.noLimit, limit && usage.compactAt && w.compactsAt(percent(usage.compactAt, limit))].filter(Boolean).join(" · ");
  return (
    <>
      <div className="du-context-gauge-total">
        <strong className="du-context-num">{read ? w.used(figure(usage, w.about)) : w.unread}</strong>
        {limit && <span className="du-context-num" title={read ? `${used.toLocaleString()} / ${limit.toLocaleString()}` : limit.toLocaleString()}>{read ? `${compactNumber(used)} / ${compactNumber(limit)}` : w.sized(compactNumber(limit))}</span>}
      </div>
      {read ? <UsageBar usage={usage} lit={lit} onLit={onLit} /> : <div className="du-context-usage-unread" aria-hidden="true" />}
      {from && <p className="du-context-gauge-from">{from}</p>}
      {warning && <p className="du-context-gauge-state" data-state={fullnessOf(usage)}>{warning}</p>}
    </>
  );
}

/** 各段明细。只有第一段写占比，因为只有它们在窗口里、又出自同一次计数。 */
export function UsageLists({ usage, onLit }: { usage: ContextUsage } & Pick<Lit, "onLit">) {
  const { contextWindow: w } = useContextWords();
  const { limit, deferred = [], contents = [], uncounted = [] } = usage;
  const unlit = () => onLit?.(undefined);
  const read = isRead(usage);
  const reserved = limit ? usage.reserved ?? 0 : 0;
  const free = limit ? Math.max(0, limit - reserved - usedTokens(usage)) : 0;
  const share = (tokens: number) => (limit ? percent(tokens, limit, 1) : "");
  const [rest, restHint] = restOf(usage, w);
  const shares = usage.shares.length ? sharesOf(usage, rest) : [];
  return (
    <>
      {read && (limit || shares.length > 0) && (
        <ul className="du-context-gauge-list" onPointerLeave={unlit} onBlur={unlit}>
          {shares.map((each, at) => each.tokens > 0 && (
            <Line key={each.id} mark={<i className="du-context-dot" style={tintOf(each, at)} />} label={each.label} hint={each.description} note={usage.shares.includes(each) ? undefined : restHint} count={each.count}
              tokens={each.tokens} share={share(each.tokens)} onLit={() => onLit?.(each.id)} inside={each.parts?.length ? <Parts parts={each.parts} /> : undefined} />
          ))}
          {limit && reserved > 0 && <Line mark={<i className="du-context-dot du-context-dot-kept" />} label={w.reserved} tokens={reserved} share={share(reserved)} quiet onLit={unlit} />}
          {limit && <Line mark={<i className="du-context-dot du-context-dot-free" />} label={w.free} tokens={free} share={share(free)} quiet onLit={unlit} />}
        </ul>
      )}
      {deferred.length > 0 && (
        <section className="du-context-gauge-aside" aria-label={w.deferred}>
          <h4>{w.deferred}</h4>
          <p className="du-context-gauge-hint">{w.deferredHint}</p>
          <ul className="du-context-gauge-list">
            {deferred.map((each) => <Line key={each.id} mark={<i className="du-context-dot du-context-dot-later" />} label={each.label} hint={each.description} count={each.count} tokens={each.tokens} quiet
              inside={each.parts?.length ? <Parts parts={each.parts} /> : undefined} />)}
          </ul>
        </section>
      )}
      {contents.length > 0 && <Contents shares={contents} />}
      {uncounted.length > 0 && (
        <section className="du-context-gauge-aside" aria-label={w.uncounted}>
          <h4>{w.uncounted}</h4>
          <ul className="du-context-gauge-list">
            {uncounted.map(({ id, label, items }) => <Line key={id} mark={<i className="du-context-dot du-context-dot-free" />} label={label} count={items.length}
              inside={items.length ? items.map((item) => <li key={item.id}><span className="du-context-clip" title={item.label}>{item.label}</span>{item.description && <span className="du-context-faint">{item.description}</span>}</li>) : undefined} />)}
          </ul>
        </section>
      )}
    </>
  );
}

/** 会话内容的估算。收着时只有合计，展开看每一类，再展开看是哪几条。 */
function Contents({ shares }: { shares: readonly ContextShare[] }) {
  const { contextWindow: w } = useContextWords();
  const [open, setOpen] = useState(false);
  const list = useId();
  const item = useReveal<HTMLElement>(open);
  const sum = shares.reduce((total, each) => total + each.tokens, 0);
  return (
    <section ref={item} className="du-context-gauge-aside" aria-label={w.contents}>
      <button type="button" className="du-context-gauge-row du-context-gauge-fold" aria-expanded={open} aria-controls={list} onClick={() => setOpen(!open)}>
        <span>{w.contents}</span><span className="du-context-num" title={sum.toLocaleString()}>{w.about(compactNumber(sum))}</span><Icon name="chevronRight" size="sm" />
      </button>
      <p className="du-context-gauge-hint">{w.contentsHint}</p>
      <ul id={list} className="du-context-gauge-list" hidden={!open}>
        {shares.map((each) => each.tokens > 0 && <Line key={each.id} mark={<i />} label={each.label} hint={each.description} count={each.count} tokens={each.tokens} quiet
          inside={each.parts?.length ? <Parts parts={each.parts} /> : undefined} />)}
      </ul>
    </section>
  );
}

/** 不给 `tokens` 就是没有计数，写一道横线。不给 `share` 就是不算在窗口里，那一格空着。 */
function Line({ mark, label, hint, note, count, tokens, share, quiet, inside, onLit }: {
  mark: ReactNode; label: string; hint?: string; note?: string; count?: number; tokens?: number; share?: string; quiet?: boolean; inside?: ReactNode; onLit?: () => void;
}) {
  const { contextWindow: w } = useContextWords();
  const [open, setOpen] = useState(false);
  const list = useId();
  const item = useReveal<HTMLLIElement>(open);
  const row = <>
    {mark}
    <span className="du-context-gauge-label"><span className="du-context-gauge-words" title={hint ? `${label}\n${hint}` : label}>{label}</span>{count !== undefined && count > 1 && <span className="du-context-count">{count}</span>}</span>
    <span className="du-context-num" title={tokens?.toLocaleString()}>{tokens === undefined ? <>{"—"}<span className="du-foundation-hidden">{w.uncountedMark}</span></> : compactNumber(tokens)}</span>
    <span className="du-context-num du-context-faint">{share}</span>
  </>;
  return (
    <li ref={item} onPointerEnter={onLit}>
      {inside ? <button type="button" className="du-context-gauge-row" data-quiet={quiet || undefined} aria-expanded={open} aria-controls={list} onFocus={onLit} onClick={() => setOpen(!open)}>{row}<Icon name="chevronRight" size="sm" /></button>
        : <div className="du-context-gauge-row" data-quiet={quiet || undefined}>{row}</div>}
      {note && <p className="du-context-gauge-hint" data-under="">{note}</p>}
      {inside && <ul id={list} className="du-context-gauge-parts" hidden={!open}>{inside}</ul>}
    </li>
  );
}

const FIRST = 6;
const MORE = 20;
/** 原文可能有几十万字，这里只放开头。 */
const LONG = 4000;

/** 先列最大的几项，其余合成一行，加起来还是这一类的数。按那一行就再多列一些，焦点接在新出来的第一项上。 */
function Parts({ parts }: { parts: NonNullable<ContextShare["parts"]> }) {
  const { contextWindow: w } = useContextWords();
  const [shown, setShown] = useState(FIRST);
  const fresh = useRef<HTMLLIElement>(null);
  useLayoutEffect(() => {
    if (shown > FIRST) (fresh.current?.querySelector("button") ?? fresh.current)?.focus({ preventScroll: true });
  }, [shown]);
  const sorted = [...parts].sort((a, b) => b.tokens - a.tokens);
  const count = sorted.length > shown + 1 ? shown : sorted.length;
  const left = sorted.slice(count);
  const from = shown > FIRST ? shown - MORE : undefined;
  return <>
    {sorted.slice(0, count).map((part, at) => <Piece key={part.id} part={part} item={at === from ? fresh : undefined} />)}
    {left.length > 0 && <li>
      <button type="button" className="du-context-gauge-part" data-more="" onClick={() => setShown(shown + MORE)}>
        <span>{w.more(left.length)}</span><span className="du-context-num">{compactNumber(left.reduce((sum, part) => sum + part.tokens, 0))}</span><Icon name="chevronDown" size="xs" />
      </button>
    </li>}
  </>;
}

/** 一项来历：第一行字和大小。有原文的，按下去就在原地看。 */
function Piece({ part, item: fresh }: { part: NonNullable<ContextShare["parts"]>[number]; item: RefObject<HTMLLIElement | null> | undefined }) {
  const { contextWindow: w } = useContextWords();
  const [open, setOpen] = useState(false);
  const words = useId();
  const own = useReveal<HTMLLIElement>(open);
  const { label, description, text, tokens } = part;
  const row = <><span className="du-context-clip" title={[label, description].filter(Boolean).join("\n")}>{label}</span><span className="du-context-num" title={tokens.toLocaleString()}>{description && <span className="du-context-faint">{description} </span>}{compactNumber(tokens)}</span></>;
  const hold = (node: HTMLLIElement | null) => { own.current = node; if (fresh) fresh.current = node; };
  if (!text) return <li ref={hold} tabIndex={fresh ? -1 : undefined}>{row}</li>;
  return (
    <li ref={hold}>
      <button type="button" className="du-context-gauge-part" aria-expanded={open} aria-controls={open ? words : undefined} onClick={() => setOpen(!open)}>{row}<Icon name="chevronRight" size="xs" /></button>
      {open && <div id={words} className="du-context-gauge-text" role="group" aria-label={label} tabIndex={0}>{text.slice(0, LONG)}{text.length > LONG && <>… <span className="du-context-faint">{w.clipped}</span></>}</div>}
    </li>
  );
}

export interface ContextBreakdownProps extends RootProps { usage: ContextUsage }

/** 不带浮窗的同一份明细，放在侧栏或页面里。 */
export function ContextBreakdown({ usage, className, id }: ContextBreakdownProps) {
  const [lit, setLit] = useState<string>();
  return (
    <div id={id} className={cx("du-context", "du-context-breakdown", className)}>
      <UsageHead usage={usage} lit={lit} onLit={setLit} />
      <UsageLists usage={usage} onLit={setLit} />
    </div>
  );
}
