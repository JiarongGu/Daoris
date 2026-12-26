import { useMergedRef } from "../../foundation/hooks.ts";
import { useEffect, useLayoutEffect, useRef, useState, type KeyboardEvent, type MouseEvent, type ReactNode, type RefObject } from "react";
import { Icon } from "../../foundation/icon.tsx";
import { prefersStill, type RootProps } from "../../foundation/utils.ts";
import { drawIcon, type IconLike } from "../core/icon";
import { composing, stride } from "../core/keys";
import { useLabels, useSize } from "../core/labels";
import { IconButton } from "../../foundation/button.tsx";
import { Spinner } from "../../foundation/spinner.tsx";
import { clamp, cx, useControlled, useEvent, type Size } from "../core/react";
import { Menu, type MenuEntryList } from "../overlay/Menu";
import { pageRange } from "./pages";
import "../core/tokens.css";
import "./paths.css";

export interface Crumb {
  id: string;
  label: string;
  icon?: IconLike;
  href?: string;
  onSelect?: (event: MouseEvent) => void;
  /** Its neighbours on the same level, offered beside it. */
  siblings?: MenuEntryList;
}
export interface BreadcrumbsProps extends RootProps<HTMLElement> { items: readonly Crumb[]; size?: Size; }

/** Where this is, from the outside in. When the way is too long for its room the middle of it folds into a menu; the last place is never hidden. */
export function Breadcrumbs({ items, size, className, style, ref }: BreadcrumbsProps) {
  const labels = useLabels(), own = useSize(size), root = useRef<HTMLElement>(null), widths = useRef(new Map<string, number>());
  const outer = useMergedRef(root, ref);
  const shape = items.map(item => item.id + item.label).join("\n") + own, [folded, setFolded] = useState({ shape, count: 0 });
  if (folded.shape !== shape) setFolded({ shape, count: 0 });
  useLayoutEffect(() => {
    const node = root.current!;
    const read = () => {
      for (const crumb of node.querySelectorAll<HTMLElement>("[data-crumb]")) widths.current.set(crumb.dataset.crumb!, crumb.offsetWidth);
      const wide = (item: Crumb) => widths.current.get(item.id + item.label) ?? 80, room = node.clientWidth;
      let used = items.reduce((sum, item) => sum + wide(item), 0), count = 0;
      // The first and the last stay. The last may be cut short, so half of it is enough.
      const last = items.at(-1);
      if (last) used -= Math.max(wide(last) - 160, 0);
      while (used + (count ? 44 : 0) > room && count < items.length - 2) used -= wide(items[++count]!);
      setFolded(before => before.shape === shape && before.count === count ? before : { shape, count });
    };
    read();
    const watch = new ResizeObserver(read);
    watch.observe(node);
    return () => watch.disconnect();
  }, [shape]);
  const hidden = items.slice(1, 1 + folded.count), gap = <Icon name="chevronRight" className="du-navigation-crumbs-gap" />;
  const draw = (item: Crumb, at: number, last: boolean) => <li key={item.id} className="du-navigation-crumbs-item" data-crumb={item.id + item.label} data-last={last ? "" : undefined}>
    {at > 0 && gap}
    {last || !item.href && !item.onSelect ? <span className="du-navigation-crumbs-place" aria-current={last ? "page" : undefined} title={item.label}>{drawIcon(item.icon)}<span>{item.label}</span></span>
      : item.href ? <a className="du-navigation-crumbs-place" href={item.href} onClick={item.onSelect} title={item.label}>{drawIcon(item.icon)}<span>{item.label}</span></a>
        : <button type="button" className="du-navigation-crumbs-place" onClick={item.onSelect} title={item.label}>{drawIcon(item.icon)}<span>{item.label}</span></button>}
    {item.siblings && <Menu size={own} label={item.label} entries={item.siblings} trigger={<button type="button" className="du-navigation-crumbs-more" aria-label={`${labels.more}：${item.label}`}><Icon name="chevronDown" /></button>} />}
  </li>;
  return <nav style={style} ref={outer} aria-label={labels.breadcrumbs} data-size={own} className={cx("du-navigation-scope du-navigation-crumbs", className)}><ol className="du-navigation-crumbs-list">
    {items.slice(0, 1).map(item => draw(item, 0, items.length === 1))}
    {hidden.length > 0 && <li className="du-navigation-crumbs-item">{gap}<Menu size={own} label={labels.hiddenPath}
      entries={hidden.map(item => ({ id: item.id, label: item.label, icon: item.icon || "folder", onSelect: () => {
        // The way in the menu is the same way: it goes where the crumb itself would have gone.
        if (item.href) location.assign(item.href); else item.onSelect?.(new Event("select") as unknown as MouseEvent);
      } }))}
      trigger={<button type="button" className="du-navigation-crumbs-place" aria-label={labels.hiddenPath}><Icon name="more" /></button>} /></li>}
    {items.slice(1 + hidden.length).map((item, at, rest) => draw(item, 1 + at, at === rest.length - 1))}
  </ol></nav>;
}

export interface PaginationProps extends RootProps<HTMLElement> {
  /** From 1. */
  page: number;
  pageSize: number;
  total: number;
  onPageChange: (page: number) => void;
  /** How many pages stand on each side of the one shown. */
  around?: number;
  /** A field to go straight to a page. It comes by itself once there are more than ten. */
  jump?: boolean;
  busy?: boolean;
  /** Only back, forward and where one is. */
  compact?: boolean;
  size?: Size;
}

export function Pagination({ page, pageSize, total, onPageChange, around = 1, jump, busy, compact, size, className, style, ref }: PaginationProps) {
  const labels = useLabels(), own = useSize(size), count = Math.max(Math.ceil(total / Math.max(pageSize, 1)), 1), at = clamp(page, 1, count), [text, setText] = useState("");
  const go = (next: number) => { const to = clamp(Math.round(next), 1, count); if (to !== at && !busy) onPageChange(to); };
  const from = total ? (at - 1) * pageSize + 1 : 0;
  return <nav style={style} ref={ref} aria-label={labels.pagination} data-size={own} aria-busy={busy || undefined} className={cx("du-navigation-scope du-navigation-pages", className)}>
    <span className="du-navigation-pages-total" aria-live="polite">{busy && <Spinner size="sm" />}{labels.total(from, Math.min(at * pageSize, total), total)}</span>
    <div className="du-navigation-pages-list">
      <IconButton size="sm" icon="chevronLeft" label={labels.previous} aria-disabled={at <= 1 || busy || undefined} onClick={() => go(at - 1)} />
      {compact ? <span className="du-navigation-pages-at">{at} / {count}</span> : pageRange(at, count, around).map((next, i) => next === null
        ? <span key={"gap" + i} className="du-navigation-pages-gap" aria-hidden="true"><Icon name="more" /></span>
        : <button key={next} type="button" className="du-navigation-pages-page" aria-label={labels.page(next)} aria-current={next === at ? "page" : undefined} onClick={() => go(next)}>{next}</button>)}
      <IconButton size="sm" icon="chevronRight" label={labels.next} aria-disabled={at >= count || busy || undefined} onClick={() => go(at + 1)} />
    </div>
    {(jump ?? (count > 10 && !compact)) && <label className="du-navigation-pages-jump">{labels.jump}
      <input className="du-navigation-pages-field" inputMode="numeric" value={text} placeholder={String(at)} disabled={busy} onChange={event => setText(event.target.value.replace(/\D/g, ""))}
        onKeyDown={event => { if (event.key === "Enter" && !composing(event) && text) { event.preventDefault(); go(Number(text)); setText(""); } }} onBlur={() => setText("")} />{labels.pageUnit}</label>}
  </nav>;
}

export interface StepItem { id: string; label: string; description?: ReactNode; state?: "done" | "current" | "failed" | "next"; busy?: boolean; optional?: string }
export interface StepsProps extends RootProps<HTMLOListElement> {
  label: string;
  items: readonly StepItem[];
  /** The step in hand. The ones before it are done, unless they say otherwise. */
  current: string;
  /** Lets a step be gone back to. The ones ahead stay shut unless `free`. */
  onSelect?: (id: string) => void;
  free?: boolean;
  orientation?: "horizontal" | "vertical";
  size?: Size;
}

/** How far along a thing is that has a set order. */
export function Steps({ label, items, current, onSelect, free, orientation = "horizontal", size, className, style, ref }: StepsProps) {
  const labels = useLabels(), own = useSize(size), now = items.findIndex(item => item.id === current);
  const told = { done: labels.stepDone, current: labels.stepCurrent, failed: labels.stepError, next: labels.stepNext };
  return <ol style={style} ref={ref} aria-label={label} data-orientation={orientation} data-size={own} className={cx("du-navigation-scope du-navigation-steps", className)}>
    {items.map((item, at) => {
      const state = item.state ?? (at < now ? "done" : at === now ? "current" : "next"), opens = !!onSelect && at !== now && (free || at < now);
      const body = <><span className="du-navigation-steps-mark">{item.busy ? <Spinner size="sm" /> : state === "done" ? <Icon name="check" /> : state === "failed" ? <Icon name="warning" /> : at + 1}</span>
        <span className="du-navigation-steps-words"><span className="du-navigation-steps-name">{item.label}{item.optional && <span className="du-navigation-steps-optional">{item.optional}</span>}</span>
          {item.description && <span className="du-navigation-steps-detail">{item.description}</span>}</span><span className="du-foundation-hidden">{told[state]}</span></>;
      return <li key={item.id} className="du-navigation-steps-item" data-state={state} aria-current={at === now ? "step" : undefined}>
        {opens ? <button type="button" className="du-navigation-steps-step" onClick={() => onSelect(item.id)}>{body}</button> : <span className="du-navigation-steps-step">{body}</span>}
      </li>;
    })}
  </ol>;
}

export interface OutlineItem { id: string; label: string; depth?: number }
export interface OutlineProps extends RootProps<HTMLElement> {
  items: readonly OutlineItem[];
  /** What scrolls. Each item's `id` is the id of an element in it. */
  scroll?: RefObject<HTMLElement | null>;
  value?: string | null;
  onChange?: (id: string) => void;
  /** `ticks` keeps to a few short lines at the edge and shows the words when it is looked at: for a long conversation. */
  variant?: "list" | "ticks";
  label?: string;
  /** Room left above a place that has been gone to: the height of a bar that covers the top. */
  inset?: number;
  size?: Size;
}

/** The parts of a long page. It follows the reading, and a press goes there. */
export function Outline({ items, scroll, value: held, onChange: onValueChange, variant = "list", label, inset = 12, size, className, style, ref }: OutlineProps) {
  const labels = useLabels(), own = useSize(size), root = useRef<HTMLElement>(null), [value, setValue] = useControlled<string | null>(held, items[0]?.id ?? null, next => { if (next) onValueChange?.(next); });
  const outer = useMergedRef(root, ref);
  const going = useRef(0), ids = items.map(item => item.id).join("\n");
  const find = (id: string) => (scroll?.current ?? document).querySelector<HTMLElement>("#" + CSS.escape(id));
  const read = useEvent(() => {
    // On the way to a chosen place the ones passed are not where one is.
    if (Date.now() < going.current) return;
    const box = scroll?.current, top = (box?.getBoundingClientRect().top ?? 0) + inset + 24;
    const end = box ? box.scrollTop + box.clientHeight >= box.scrollHeight - 2 && box.scrollHeight > box.clientHeight : innerHeight + scrollY >= document.documentElement.scrollHeight - 2;
    let at: string | null = items[0]?.id ?? null;
    for (const item of items) { const node = find(item.id); if (node && (node.getBoundingClientRect().top <= top || end && node.getBoundingClientRect().top < (box?.getBoundingClientRect().bottom ?? innerHeight))) at = item.id; }
    setValue(at);
  });
  useEffect(() => {
    const box: HTMLElement | Window = scroll?.current ?? window;
    let frame = 0;
    const later = () => { frame ||= requestAnimationFrame(() => { frame = 0; read(); }); }, settled = () => { going.current = 0; };
    later();
    box.addEventListener("scroll", later, { passive: true });
    box.addEventListener("scrollend", settled);
    window.addEventListener("resize", later);
    return () => { cancelAnimationFrame(frame); box.removeEventListener("scroll", later); box.removeEventListener("scrollend", settled); window.removeEventListener("resize", later); };
  }, [scroll, ids, read]);
  useLayoutEffect(() => {
    const list = root.current, on = list?.querySelector<HTMLElement>('[aria-current="true"]');
    if (!list || !on || list.scrollHeight <= list.clientHeight) return;
    if (on.offsetTop < list.scrollTop + 20) list.scrollTop = on.offsetTop - 20;
    else if (on.offsetTop + on.offsetHeight > list.scrollTop + list.clientHeight - 20) list.scrollTop = on.offsetTop + on.offsetHeight - list.clientHeight + 20;
  }, [value]);
  const go = (id: string) => {
    const node = find(id), box = scroll?.current;
    setValue(id);
    if (!node) return;
    const calm = prefersStill();
    going.current = Date.now() + (calm ? 50 : 900);
    const top = node.getBoundingClientRect().top - (box?.getBoundingClientRect().top ?? 0) - inset;
    (box ?? window).scrollBy({ top, behavior: calm ? "auto" : "smooth" });
    // The keyboard goes on from the place itself.
    if (!node.hasAttribute("tabindex")) node.tabIndex = -1;
    node.focus({ preventScroll: true });
  };
  const press = (event: KeyboardEvent<HTMLElement>) => {
    if (composing(event)) return;
    const all = [...event.currentTarget.querySelectorAll<HTMLElement>("button")], next = stride(event.key, all.indexOf(event.target as HTMLElement), all.length, { loop: false });
    if (next === null) return;
    event.preventDefault();
    all[next]?.focus();
  };
  return <nav style={style} ref={outer} aria-label={label ?? labels.outline} data-variant={variant} data-size={own} className={cx("du-navigation-scope du-navigation-outline du-navigation-scroll", className)} onKeyDown={press}><ul className="du-navigation-outline-list">
    {items.map(item => <li key={item.id}><button type="button" className="du-navigation-outline-item" data-depth={item.depth ?? 0} aria-current={item.id === value ? "true" : undefined}
      tabIndex={item.id === (value ?? items[0]?.id) ? 0 : -1} title={item.label} onClick={() => go(item.id)}><span className="du-navigation-outline-words">{item.label}</span></button></li>)}
  </ul></nav>;
}
