// 一窄栏按人的习惯排：哪一组在前，哪几组不看。拖标题、标题上按 Alt 加上下键、标题旁的菜单，做的是同一件事；藏起来的在栏底找得回来。
// forms 的 useReorder 要一个专门的把手，各项高矮也相近；这里标题自己就是把手，按一下还要能收起，所以单独写。
import { Children, createContext, isValidElement, useCallback, useEffect, useLayoutEffect, useMemo, useRef, useState, type KeyboardEvent, type MouseEvent, type PointerEvent, type ReactNode, type RefObject } from "react";
import { announce } from "../../foundation/announce.ts";
import { useControlled, useLatest } from "../../foundation/hooks.ts";
import { enterLayer } from "../../foundation/layers.ts";
import { isComposing } from "../../foundation/utils.ts";
import { useContextWords } from "../core/words.tsx";
import "../parts/parts.css";
import { MenuButton } from "../../navigation/overlay/MenuButton.tsx";
import "./rail.css";

/** 人自己排的样子，都按组的编号记。 */
export interface RailArrangement {
  /** 先后。没提到的组跟在它原来的前一组后面，以后新添的组也不会不见。 */
  order: readonly string[];
  hidden: readonly string[];
}

const untouched: RailArrangement = { order: [], hidden: [] };

/** 所有组的先后。提到了、眼下却没有的也留着位置，换一页回来还在那里。 */
function arranged(ids: readonly string[], order: readonly string[]): string[] {
  const all = [...new Set(order)];
  ids.forEach((id, at) => { if (!all.includes(id)) all.splice(at ? all.indexOf(ids[at - 1]!) + 1 : 0, 0, id); });
  return all;
}

export interface RailSlotProps { id: string; children?: ReactNode }

/** 自己决定画不画的一组，在外面包一层写上编号，这一栏才知道它排在哪里。编号和里面的 `RailSection` 相同。 */
export const RailSlot = ({ children }: RailSlotProps) => <>{children}</>;

const idOf = (slot: ReactNode) => isValidElement<{ id?: string }>(slot) ? slot.props.id : undefined;

interface Seen { title: string; needed: boolean }

export interface Arranging {
  hidden: readonly string[];
  /** 眼下看得见的组，按先后。 */
  shown: readonly string[];
  /** 画出来的组报上名字，菜单和栏底才说得出它。 */
  know: (id: string, seen: Seen) => () => void;
  move: (id: string, to: number) => void;
  hide: (id: string) => void;
  show: (id: string) => void;
  /** 正拖着的那一组，和它会落在谁的哪一边。 */
  mark: (id: string) => "held" | "before" | "after" | undefined;
  /** 放在标题的按钮上。 */
  grip: (id: string) => {
    onKeyDown: (event: KeyboardEvent) => void;
    onPointerDown: (event: PointerEvent<HTMLElement>) => void;
    onPointerMove: (event: PointerEvent<HTMLElement>) => void;
    onPointerUp: () => void;
    onPointerCancel: () => void;
  };
  /** 这一下点击是拖完松手带出来的，不算按标题。 */
  dragged: (event: MouseEvent) => boolean;
}

export const ArrangingContext = createContext<Arranging | null>(null);

// 手抖几像素仍是点击。
const slack = 6;

export function useArranging(root: RefObject<HTMLElement | null>, children: ReactNode, value: RailArrangement | undefined, onChange: ((next: RailArrangement) => void) | undefined) {
  const { rail: words } = useContextWords();
  const [plan, set] = useControlled<RailArrangement>(value, untouched, onChange);
  const [seen, setSeen] = useState<ReadonlyMap<string, Seen>>(new Map());
  const [drag, setDrag] = useState<{ id: string; to: number }>();
  const pressed = useRef<{ id: string; y: number; to?: number }>(undefined), moved = useRef(false), focus = useRef<string | null>(undefined);

  const know = useCallback((id: string, one: Seen) => {
    setSeen(now => new Map(now).set(id, one));
    return () => setSeen(now => { const next = new Map(now); next.delete(id); return next; });
  }, []);
  // 换了位置的元素会丢焦点，藏起来的更留不住。null 是交给栏底的按钮。
  useLayoutEffect(() => {
    const id = focus.current;
    if (id === undefined) return;
    focus.current = undefined;
    root.current?.querySelector<HTMLElement>(id === null ? ".du-context-rail-foot button" : `[data-rail-section="${CSS.escape(id)}"] [data-rail-stop]`)?.focus();
  }, [plan, root]);
  const stop = useLatest(() => { pressed.current = undefined; setDrag(undefined); });
  const dragging = drag !== undefined;
  useEffect(() => dragging ? enterLayer({ holds: () => true, onEscape: stop }) : undefined, [dragging, stop]);

  // 拖的时候只有标出落点的那几组要重画，里面的内容还是原来那些。
  const slots = useMemo(() => Children.toArray(children), [children]), ids = slots.flatMap(slot => idOf(slot) ?? []), order = arranged(ids, plan.order);
  const away = (id: string) => plan.hidden.includes(id) && !seen.get(id)?.needed;
  const known = order.filter(id => seen.has(id)), shown = known.filter(id => !away(id)), gone = known.filter(away);
  const title = (id: string) => seen.get(id)?.title ?? id;

  const move = (id: string, to: number) => {
    const at = shown.indexOf(id), rest = shown.filter(other => other !== id), next = Math.max(0, Math.min(to, rest.length));
    if (at < 0 || next === at) return;
    const others = order.filter(other => other !== id), into = next < rest.length ? others.indexOf(rest[next]!) : others.indexOf(rest.at(-1)!) + 1;
    focus.current = id;
    set({ ...plan, order: [...others.slice(0, into), id, ...others.slice(into)] });
    announce(words.movedTo(title(id), next + 1, shown.length));
  };
  const hide = (id: string) => {
    const at = shown.indexOf(id);
    focus.current = shown[at + 1] ?? shown[at - 1] ?? null;
    set({ ...plan, hidden: [...plan.hidden.filter(other => other !== id), id] });
    announce(words.gone(title(id)));
  };
  const show = (id: string) => {
    focus.current = id;
    set({ ...plan, hidden: plan.hidden.filter(other => other !== id) });
    announce(words.back(title(id)));
  };
  const reset = () => {
    focus.current = ids.find(id => seen.has(id)) ?? null;
    set(untouched);
  };

  const headOf = (id: string | undefined) => root.current?.querySelector<HTMLElement>(`[data-rail-section="${CSS.escape(id ?? "")}"]`);
  const arranging: Arranging = {
    hidden: plan.hidden, shown, know, move, hide, show,
    mark: id => {
      if (!drag) return undefined;
      if (drag.id === id) return "held";
      const rest = shown.filter(other => other !== drag.id);
      return drag.to === shown.indexOf(drag.id) ? undefined : rest[drag.to] === id ? "before" : drag.to >= rest.length && rest.at(-1) === id ? "after" : undefined;
    },
    grip: id => ({
      onKeyDown: event => {
        if (isComposing(event) || !event.altKey || event.ctrlKey || event.metaKey || event.shiftKey || (event.key !== "ArrowUp" && event.key !== "ArrowDown")) return;
        event.preventDefault();
        move(id, shown.indexOf(id) + (event.key === "ArrowUp" ? -1 : 1));
      },
      onPointerDown: event => {
        moved.current = false;
        // 手指在标题上滑动是在滚这一栏，换位置用菜单。
        pressed.current = event.button === 0 && event.pointerType !== "touch" && shown.length > 1 ? { id, y: event.clientY } : undefined;
      },
      onPointerMove: event => {
        if (pressed.current?.id !== id) return;
        if (!(event.buttons & 1)) { stop(); return; }
        if (pressed.current.to === undefined) {
          if (Math.abs(event.clientY - pressed.current.y) < slack) return;
          event.currentTarget.setPointerCapture(event.pointerId);
          moved.current = true;
        }
        const rest = shown.filter(other => other !== id);
        const to = rest.filter(other => { const box = headOf(other)?.getBoundingClientRect(); return !!box && box.top + box.height / 2 < event.clientY; }).length;
        if (pressed.current.to === to) return;
        pressed.current.to = to;
        setDrag({ id, to });
        headOf(rest[to] ?? rest.at(-1))?.querySelector("[data-rail-stop]")?.scrollIntoView({ block: "nearest" });
      },
      onPointerUp: () => {
        const to = pressed.current?.to;
        stop();
        if (to !== undefined) move(id, to);
      },
      onPointerCancel: stop,
    }),
    dragged: event => moved.current && event.detail > 0,
  };

  // 没有编号的孩子跟着它前面那一组走。
  let last = "";
  const placed = slots.map(slot => ({ slot, at: order.indexOf(last = idOf(slot) ?? last) })).sort((a, b) => a.at - b.at).map(({ slot }) => slot);
  const told = gone.length > 0 ? words.hidden(gone.length) : order.filter(id => ids.includes(id)).some((id, at) => id !== ids[at]) ? words.ordered : undefined;
  const foot = told && (
    <div className="du-context-rail-foot">
      <MenuButton size="xs" variant="ghost" align="start" label={told} entries={[
        gone.length > 0 && { type: "label", label: words.show },
        ...gone.map(id => ({ id, label: title(id), icon: "eye" as const, onSelect: () => show(id) })),
        gone.length > 0 && { type: "separator" },
        { id: "", label: words.reset, icon: "undo", onSelect: reset },
      ]}>{told}</MenuButton>
    </div>
  );
  return { arranging, placed, foot };
}

/** 标题旁的菜单：拖不了、记不住快捷键时，每一样仍按得到。 */
export function RailMenu({ id, title, needed, by }: { id: string; title: string; needed: boolean; by: Arranging }) {
  const { rail: words } = useContextWords(), at = by.shown.indexOf(id);
  return (
    <span className="du-context-rail-menu">
      <MenuButton size="xs" label={words.arrange(title)} entries={[
        at > 0 && { id: "up", label: words.up, icon: "arrowUp", shortcut: "alt+up", onSelect: () => by.move(id, at - 1) },
        at >= 0 && at < by.shown.length - 1 && { id: "down", label: words.down, icon: "arrowDown", shortcut: "alt+down", onSelect: () => by.move(id, at + 1) },
        by.hidden.includes(id) ? { id: "show", label: words.show, icon: "eye", onSelect: () => by.show(id) }
          : { id: "hide", label: words.hide, icon: "eyeOff", disabledReason: needed ? words.needed : undefined, onSelect: () => by.hide(id) },
      ]} />
    </span>
  );
}
