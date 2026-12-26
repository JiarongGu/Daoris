import { Chip } from "../foundation/Chip.tsx";
import { useLayoutEffect, useMemo, useRef, useState, type ReactNode } from "react";
import { TabList, TabPanel, Tabs } from "../navigation/nav/Tabs.tsx";
import { Popover } from "../navigation/overlay/Popover.tsx";
import type { Side } from "../navigation/core/position.ts";
import { announce } from "../foundation/announce.ts";
import { toneIcon } from "../foundation/Feedback.tsx";
import { useRoving } from "../foundation/hooks.ts";
import { Icon, renderIcon } from "../foundation/Icon.tsx";
import { StatusDot } from "../foundation/Status.tsx";
import { cx, length, type RootProps } from "../foundation/utils.ts";
import { DisplayBoundary } from "./Boundary.tsx";
import { displaysIn } from "./core.ts";
import { useGiven, useHost } from "./Host.tsx";
import { DisplayPanel, type DisplayExtras, type DisplayPanelProps } from "./Panel.tsx";
import type { Display, DisplayOpenChange, DisplayOpenReason } from "./types.ts";
import "./displays.css";

/* ---------- 焦点所在的显示被撤回时 ---------- */

const here = (displays: readonly Display[], id: string) => displays.some((display) => display.id === id && display.state !== "withdrawn");

/** 人正停在里面的显示不见了：说一声，并把焦点交给旁边那个，不让键盘掉回页面开头。 */
function useNeighbour(displays: readonly Display[], selector: string) {
  const { words } = useHost();
  const root = useRef<HTMLDivElement>(null);
  const inside = useRef<string>(undefined);
  const before = useRef(displays);
  useLayoutEffect(() => {
    const was = before.current;
    before.current = displays;
    const lost = was.find((display) => display.id === inside.current);
    if (!lost || here(displays, lost.id)) return;
    inside.current = undefined;
    // 撤回时已经说过的，之后被移除不再说一遍。
    if (lost.state !== "withdrawn") announce(words.withdrawn(lost.title));
    const active = document.activeElement;
    if (active && active !== document.body && !active.matches('.du-displays-panel[data-state="withdrawn"]')) return;
    const stops = [...root.current?.querySelectorAll<HTMLElement>(selector) ?? []];
    const at = was.slice(0, was.indexOf(lost)).filter((display) => here(displays, display.id)).length;
    stops[Math.min(at, stops.length - 1)]?.focus({ preventScroll: true });
  }, [displays, selector, words]);
  // 浮层里的焦点也会沿着组件树传上来。元素被移走时 React 不发 blur，所以这里还记得。
  const watch = (id: string) => ({ onFocus: () => { inside.current = id; }, onBlur: () => { inside.current = undefined; } });
  return { root, watch };
}

/* ---------- 开着哪些 ---------- */

export type DisplayOpening = "first" | "all" | "none" | readonly string[];

/** 第一次见到时按规则决定开不开，之后只听人的。换了次序、更新、撤回又回来，都不会替人开合。换到没去过的地方，“开第一个”重新算一次。 */
function useOpened({ displays, open, defaultOpen, single, onOpenChange }: Pick<DisplayListProps, "displays" | "open" | "defaultOpen" | "single" | "onOpenChange">) {
  const { place = "" } = useGiven();
  const [known, setKnown] = useState<ReadonlyMap<string, boolean>>(new Map());
  const [been, setBeen] = useState<readonly string[]>([]);
  const fresh = displays.filter((display) => display.state !== "withdrawn" && !known.has(display.id));
  if (open === undefined && fresh.length > 0) {
    const next = new Map(known);
    let taken = displays.some((display) => known.get(display.id));
    const first = !been.includes(place) && !taken;
    fresh.forEach((display, at) => {
      const wanted = defaultOpen === "all" || (defaultOpen === "first" && first && at === 0) || (Array.isArray(defaultOpen) && defaultOpen.includes(display.id));
      next.set(display.id, wanted && !(single && taken));
      taken ||= wanted;
    });
    setKnown(next);
    if (!been.includes(place)) setBeen([...been, place]);
  }
  const isOpen = (id: string) => open ? open.includes(id) : known.get(id) ?? false;
  const set = (id: string, on: boolean, reason: DisplayOpenReason) => {
    if (open === undefined) setKnown(new Map([...known].map(([other, was]) => [other, other === id ? on : was && !(single && on && displays.some((display) => display.id === other))])));
    onOpenChange?.(displays.filter((display) => display.id === id ? on : isOpen(display.id) && !(single && on)).map((display) => display.id), { id, open: on, reason });
  };
  return { isOpen, set };
}

/* ---------- 一列、一片 ---------- */

export interface DisplayListProps {
  displays: readonly Display[];
  /** 读屏听到的名字。 */
  label?: string;
  /** 开着哪些。给了就由外面管。 */
  open?: readonly string[];
  /** 第一次出现时开哪些，默认只开第一个。 */
  defaultOpen?: DisplayOpening;
  onOpenChange?: (open: string[], change: DisplayOpenChange) => void;
  /** 开一个就合上其他的。 */
  single?: boolean;
  /** list 一行接一行；grid 是一张张卡片，够宽就并排。 */
  layout?: "list" | "grid";
  /** grid 时每张至少多宽。 */
  minWidth?: number | string;
  level?: DisplayPanelProps["level"];
  /** 往每个面板里加自己的东西。 */
  extras?: (display: Display) => DisplayExtras | undefined;
  /** 一个都没有时放什么。默认不占地方。 */
  empty?: ReactNode;
  className?: string;
}

/** 一次放多个显示。上下方向键在标题之间走，回车开合，Esc 从内容里收起。 */
export function DisplayList({ displays, label, open, defaultOpen = "first", onOpenChange, single, layout = "list", minWidth = 280, level, extras, empty, className }: DisplayListProps) {
  const { words } = useHost();
  const { root, watch } = useNeighbour(displays, "[data-du-display-head]");
  const { isOpen, set } = useOpened({ displays, open, defaultOpen, single, onOpenChange });
  const move = useRoving({ selector: "[data-du-display-head]", orientation: "vertical" });
  if (displays.length === 0) return empty ?? null;
  return (
    <div ref={root} role="group" aria-label={label ?? words.panels} data-layout={layout} className={cx("du-displays-list", className)} onKeyDown={move}
      style={layout === "grid" ? { gridTemplateColumns: `repeat(auto-fit, minmax(min(100%, ${length(minWidth)}), 1fr))` } : undefined}>
      {displays.map((display) => (
        <div key={display.id} className="du-displays-item" {...watch(display.id)}>
          <DisplayPanel {...extras?.(display)} display={display} variant={layout === "grid" ? "card" : "line"} level={level}
            open={isOpen(display.id)} onOpenChange={(on, reason) => set(display.id, on, reason)} />
        </div>
      ))}
    </div>
  );
}

/* ---------- 一次看一个 ---------- */

export interface DisplayTabsProps {
  displays: readonly Display[];
  label?: string;
  value?: string | null;
  defaultValue?: string;
  onChange?: (id: string) => void;
  extras?: DisplayListProps["extras"];
  empty?: ReactNode;
  className?: string;
}

/** 地方小时一次看一个。看过的留在页面里，切回来还是离开时的样子。 */
export function DisplayTabs({ displays, label, value, defaultValue, onChange: onValueChange, extras, empty, className }: DisplayTabsProps) {
  const { words } = useHost();
  const { root, watch } = useNeighbour(displays, '[role="tab"][aria-selected="true"]');
  const [own, setOwn] = useState(defaultValue);
  const wanted = value === undefined ? own : value;
  const current = displays.find((display) => display.id === wanted) ?? displays[0];
  // 看着的那个撤回后落到别的上面，就记住它。之后有新的插到前面，也不会再跳一次。
  if (value === undefined && current && current.id !== own) setOwn(current.id);
  if (!current) return empty ?? null;
  return (
    <div ref={root} className={cx("du-displays-tabs", className)}>
      <Tabs value={current.id} onChange={(id) => { setOwn(id); onValueChange?.(id); }}>
        <TabList variant="soft" label={label ?? words.panels} items={displays.map(({ id, title, icon, tone, trouble, state }) => {
          const ill = trouble !== undefined || state === "stopped";
          return {
            id, label: title, icon,
            badge: ill || tone === "danger" || tone === "warning" ? <Icon name={ill ? "warning" : toneIcon[tone ?? "warning"]} size="sm" label={ill ? words.trouble : undefined} className="du-displays-warn" /> : undefined,
          };
        })} />
        {displays.map((display) => (
          <TabPanel key={display.id} id={display.id} keep>
            <div {...watch(display.id)}><DisplayPanel {...extras?.(display)} display={display} variant="bare" /></div>
          </TabPanel>
        ))}
      </Tabs>
    </div>
  );
}

/* ---------- 一行小牌子 ---------- */

export interface DisplayStripProps extends Pick<RootProps, "className" | "style"> {
  displays: readonly Display[];
  label?: string;
  /** 点开的是哪一个。 */
  open?: string | null;
  onOpenChange?: (id: string | null) => void;
  side?: Side;
  extras?: DisplayListProps["extras"];
}

function Summary({ display }: { display: Display }) {
  const { words } = useHost();
  const { title, summary, icon, tone, trouble, state } = display;
  const ill = trouble !== undefined || state === "stopped";
  return (
    <>
      {ill ? <Icon name="warning" size="sm" label={words.trouble} className="du-displays-warn" />
        : tone && tone !== "neutral" && tone !== "accent" ? <span className={cx("du-displays-tone", `du-foundation-status-${tone}`)}><Icon name={toneIcon[tone]} size="sm" /></span>
          : state === "live" ? <StatusDot tone="accent" size="sm" label={words.states.live} /> : renderIcon(icon, "sm")}
      <span className="du-displays-chip-title">{title}</span>
      {summary && <span className="du-displays-chip-summary">{summary}</span>}
    </>
  );
}

/** 只露一行，放在输入框上方或状态栏里。点开看全部，关上就回到这一行。 */
export function DisplayStrip({ displays, label, open: given, onOpenChange, side = "top", extras, className, style }: DisplayStripProps) {
  const { words } = useHost();
  const shown = displays.filter((display) => display.state !== "withdrawn");
  const { root, watch } = useNeighbour(shown, ".du-displays-chip");
  const [own, setOwn] = useState<string | null>(null);
  const open = given === undefined ? own : given;
  const move = useRoving({ selector: ".du-displays-chip" });
  const set = (id: string | null) => { setOwn(id); onOpenChange?.(id); };
  if (shown.length === 0) return null;
  return (
    <div style={style} ref={root} role="group" aria-label={label ?? words.panels} className={cx("du-displays-strip", className)} onKeyDown={move}>
      {shown.map((display) => (
        <span key={display.id} className="du-displays-chip-place" {...watch(display.id)}>
          <DisplayBoundary inline title={words.panelThrew(display.id)} resetOn={[display]}>
            <Popover open={open === display.id} onOpenChange={(on) => set(on ? display.id : null)} side={side} title={display.title} closable className="du-displays-pop"
              trigger={<Chip className="du-displays-chip"><Summary display={display} /></Chip>}>
              <div className="du-displays-pop-body"><DisplayPanel {...extras?.(display)} display={display} variant="bare" /></div>
            </Popover>
          </DisplayBoundary>
        </span>
      ))}
    </div>
  );
}

/* ---------- 界面上留给显示的位置 ---------- */

export interface DisplaySlotProps extends Omit<DisplayListProps, "displays"> {
  /** 位置的名字，由界面自己起，例如“侧栏”“输入框上方”。 */
  name: string;
  /** 自己决定怎么排，例如交给 DisplayStrip 或 DisplayTabs。 */
  children?: (displays: readonly Display[]) => ReactNode;
}

/** 在界面上留一个位置。来源说自己要放在哪，这里只取属于这个位置和眼前这个地方的，没有就不占地方。 */
export function DisplaySlot({ name, children, ...list }: DisplaySlotProps) {
  const { displays, place } = useGiven();
  const shown = useMemo(() => displaysIn(displays, name, place), [displays, name, place]);
  return children ? <>{children(shown)}</> : <DisplayList {...list} displays={shown} />;
}
