import { cx } from "../foundation/utils.ts";
import type { RootProps } from "../foundation/utils.ts";
import { useWorkspaceWords } from "./words.ts";
import { beginDrag } from "../foundation/drag.ts";
import { Input } from "../foundation/input.tsx";
import { useEffect, useId, useLayoutEffect, useMemo, useRef, useState } from "react";
import type { CSSProperties, KeyboardEvent, PointerEvent as ReactPointerEvent, ReactNode, RefObject } from "react";
import { Icon } from "../foundation/icon.tsx";
import { Button, IconButton } from "../foundation/button.tsx";
import type { Awaitable, TimeInput } from "./types.ts";
import type { BoardColumn, BoardMove } from "./boardModel.ts";
import { findCard, moveCard } from "./boardModel.ts";
import { LockedMark, TaskCard } from "./TaskCard.tsx";
import type { TaskData } from "./TaskCard.tsx";
import { useAction, useAnnouncer, useControlled, useLatest, useShift } from "./internal/hooks.ts";
import type { Landing } from "./internal/hooks.ts";
import { clamp, hasModifier, isComposing, isThenable, messageOf, nextId } from "./internal/util.ts";
import { LiveRegion } from "./internal/Feedback.tsx";
import "./styles/base.css";
import type { MenuEntry, MenuEntryList } from "../navigation/overlay/Menu.tsx";
import { MenuButton } from "../navigation/overlay/MenuButton.tsx";
import { SkeletonRows } from "../foundation/loading.tsx";
import { Callout } from "../foundation/feedback.tsx";
import "./styles/board.css";

export interface BoardCardState {
  /** 正被拿起：键盘搬移中，或是跟着指针的那张。 */
  lifted: boolean;
  selected: boolean;
  /** 移动已提交、还没得到结果。 */
  busy: boolean;
  /** 不用拖动也能移动的菜单，放进卡面里；只读时为 null。 */
  menu: ReactNode;
}

export interface BoardProps<T extends { id: string }> extends Pick<RootProps<HTMLElement>, "className" | "ref"> {
  columns: readonly BoardColumn<T>[];
  renderCard: (card: T, state: BoardCardState) => ReactNode;
  /** 读屏和播报用的卡片名。 */
  getCardLabel: (card: T) => string;
  label?: string;
  /** 不给则看板只读。返回 Promise 时先行显示新位置，拒绝则退回并给出重试。 */
  onMove?: (move: BoardMove) => Awaitable<unknown>;
  /** 返回 true 放行；返回一句话则拦下，并把这句话显示在落点上。 */
  canMove?: (move: BoardMove) => true | string;
  onOpen?: (cardId: string) => void;
  current?: string;
  onAddCard?: (columnId: string, title: string) => Awaitable<unknown>;
  addLabel?: string;
  /** 收起的列。 */
  closed?: readonly string[];
  defaultClosed?: readonly string[];
  onClosedChange?: (ids: string[]) => void;
  columnMenu?: (column: BoardColumn<T>) => MenuEntryList;
  renderEmpty?: (column: BoardColumn<T>) => ReactNode;
  columnWidth?: number;
  /** 父级没有固定高度时，列最高多少，超过则列内滚动。 */
  maxColumnHeight?: number | string;
}

interface Drag extends BoardMove {
  mode: "pointer" | "keyboard";
  width: number;
  height: number;
  left: number;
  top: number;
  blocked: string | null;
}

interface PendingMove extends BoardMove {
  key: string;
}

interface Failure {
  text: string;
  move: BoardMove;
}

const NONE: readonly string[] = [];
const INTERACTIVE = 'button, a, input, textarea, select, summary, [contenteditable="true"], [popover], [data-du-no-drag]';
const OUTSIDE = 72;
const EDGE = 56;

function blocksDrag(target: EventTarget): boolean {
  if (!(target instanceof Element)) return false;
  const control = target.closest(INTERACTIVE);
  return control !== null && !control.hasAttribute("data-du-drag");
}

function cardElement(root: HTMLElement | null, id: string): HTMLElement | null {
  if (!root) return null;
  // 逐个比较 dataset，编号里有引号、冒号也不用转义
  for (const el of root.querySelectorAll<HTMLElement>("[data-board-card]")) if (el.dataset.boardCard === id) return el;
  return null;
}

/** 指针对应的列和位置。用 offset 量卡片，不受让位动画影响；离看板太远返回 null，表示放回原处。 */
function locate(root: HTMLElement, cardId: string, x: number, y: number, centre: number): { column: string; index: number } | null {
  const frame = root.getBoundingClientRect();
  if (x < frame.left - OUTSIDE || x > frame.right + OUTSIDE || y < frame.top - OUTSIDE || y > frame.bottom + OUTSIDE) return null;
  let nearest: HTMLElement | null = null;
  let gap = Infinity;
  for (const el of root.querySelectorAll<HTMLElement>("[data-board-column]")) {
    const box = el.getBoundingClientRect();
    const distance = x < box.left ? box.left - x : x > box.right ? x - box.right : 0;
    if (distance < gap) {
      gap = distance;
      nearest = el;
    }
  }
  if (!nearest) return null;
  const column = nearest.dataset.boardColumn ?? "";
  const list = nearest.querySelector<HTMLElement>("[data-board-list]");
  if (!list) return { column, index: Number(nearest.dataset.boardCount ?? 0) };
  const top = list.getBoundingClientRect().top - list.scrollTop;
  let index = 0;
  for (const el of list.querySelectorAll<HTMLElement>("[data-board-card]")) {
    if (el.dataset.boardCard === cardId) continue;
    if (centre < top + el.offsetTop + el.offsetHeight / 2) break;
    index += 1;
  }
  return { column, index };
}

function pull(position: number, start: number, end: number): number {
  if (position < start + EDGE) return -clamp((start + EDGE - position) / 4, 0, 16);
  if (position > end - EDGE) return clamp((position - end + EDGE) / 4, 0, 16);
  return 0;
}

/** 指针停在边缘时持续滚动，越靠边越快。 */
function scrollNearEdge(root: HTMLElement, column: string | null, x: number, y: number) {
  const frame = root.getBoundingClientRect();
  root.scrollLeft += pull(x, frame.left, frame.right);
  for (const el of root.querySelectorAll<HTMLElement>("[data-board-column]")) {
    if (el.dataset.boardColumn !== column) continue;
    const list = el.querySelector<HTMLElement>("[data-board-list]");
    if (!list) return;
    const box = list.getBoundingClientRect();
    list.scrollTop += pull(y, box.top, box.bottom);
  }
}

export function Board<T extends { id: string }>({
  columns, renderCard, getCardLabel, label: ownLabel, onMove, canMove, onOpen, current: selectedId, onAddCard, addLabel: ownAddLabel,
  closed, defaultClosed = NONE, onClosedChange, columnMenu, renderEmpty, columnWidth = 288, maxColumnHeight, className, ref,
}: BoardProps<T>) {
  const w = useWorkspaceWords();
  const label = ownLabel ?? w.board;
  const addLabel = ownAddLabel ?? w.addCard;
  const helpId = useId();
  const root = useRef<HTMLDivElement>(null);
  const overlay = useRef<HTMLDivElement>(null);
  const landing = useRef<Landing | null>(null);
  const wanted = useRef<string | null>(null);
  const gesture = useRef<() => void>(undefined);
  const [drag, setDrag] = useState<Drag | null>(null);
  const [moves, setMoves] = useState<readonly PendingMove[]>([]);
  const [failure, setFailure] = useState<Failure | null>(null);
  const [current, setCurrent] = useState<string | null>(null);
  const [message, announce] = useAnnouncer();
  const [folded, setFolded] = useControlled<readonly string[]>(closed, defaultClosed, (next) => onClosedChange?.([...next]));

  const settled = useMemo(() => moves.reduce<readonly BoardColumn<T>[]>((view, move) => moveCard(view, move), columns), [columns, moves]);
  const shown = useMemo(() => (drag?.mode === "keyboard" ? moveCard(settled, drag) : settled), [settled, drag]);
  const latest = useLatest({ settled, drag, onMove, canMove, getCardLabel });
  const movable = onMove !== undefined;

  useShift(root, landing);
  // 跨列移动会重建卡片元素，焦点要在新元素出现后补回去
  useLayoutEffect(() => {
    const id = wanted.current;
    if (id === null) return;
    wanted.current = null;
    cardElement(root.current, id)?.focus();
  });
  useEffect(() => () => gesture.current?.(), []);

  const visible = shown.filter((column) => !folded.includes(column.id));
  const roving = current !== null && visible.some((column) => column.cards.some((card) => card.id === current))
    ? current
    : visible.find((column) => column.cards.length > 0)?.cards[0]?.id ?? null;

  const titleOf = (columnId: string) => latest.current.settled.find((column) => column.id === columnId)?.title ?? "";
  const nameOf = (cardId: string) => {
    const found = findCard(latest.current.settled, cardId);
    return found ? latest.current.getCardLabel(found.card) : "";
  };
  const isPending = (cardId: string) => moves.some((move) => move.cardId === cardId);

  const whyNot = (move: BoardMove): string | null => {
    if (move.fromColumn === move.toColumn && move.fromIndex === move.toIndex) return null;
    const { settled: view, canMove: allow } = latest.current;
    const lock = view.find((column) => column.id === move.toColumn)?.locked ?? view.find((column) => column.id === move.fromColumn)?.locked;
    if (lock) return lock;
    const verdict = allow?.(move) ?? true;
    return verdict === true ? null : verdict;
  };

  const placeText = (move: BoardMove) => {
    const others = latest.current.settled.find((column) => column.id === move.toColumn)?.cards.filter((card) => card.id !== move.cardId).length ?? 0;
    return w.placeIn(titleOf(move.toColumn), Math.min(move.toIndex, others) + 1, others + 1);
  };

  const commit = (move: BoardMove) => {
    if (move.fromColumn === move.toColumn && move.fromIndex === move.toIndex) return;
    const name = nameOf(move.cardId);
    const fail = (reason: unknown) => {
      const text = w.notMoved(name, messageOf(reason, w.failed));
      if (document.activeElement === cardElement(root.current, move.cardId)) wanted.current = move.cardId;
      setFailure({ text, move });
    };
    setFailure(null);
    announce(w.movedTo(name, placeText(move)));
    let result: unknown;
    try {
      result = latest.current.onMove?.(move);
    } catch (reason) {
      fail(reason);
      return;
    }
    if (!isThenable(result)) return;
    const key = nextId("move");
    const settle = () => setMoves((list) => list.filter((item) => item.key !== key));
    setMoves((list) => [...list, { ...move, key }]);
    result.then(settle, (reason: unknown) => {
      fail(reason);
      settle();
    });
  };

  const grab = (event: ReactPointerEvent<HTMLElement>, card: T, column: BoardColumn<T>, index: number) => {
    if (!movable || drag || isPending(card.id)) return;
    if (column.locked || blocksDrag(event.target)) return;
    const board = root.current;
    if (!board) return;
    const box = event.currentTarget.getBoundingClientRect();
    const { clientX: startX, clientY: startY } = event;
    let x = startX;
    let y = startY;
    let target: Drag | null = null;
    let frame = 0;

    const tick = () => {
      if (!target) return;
      const left = box.left + x - startX;
      const top = box.top + y - startY;
      if (overlay.current) overlay.current.style.transform = `translate(${left}px, ${top}px)`;
      scrollNearEdge(board, target.toColumn, x, y);
      const spot = locate(board, card.id, x, y, top + box.height / 2) ?? { column: column.id, index };
      if (spot.column !== target.toColumn || spot.index !== target.toIndex) {
        target = { ...target, toColumn: spot.column, toIndex: spot.index };
        target.blocked = whyNot(target);
        setDrag(target);
      }
      frame = requestAnimationFrame(tick);
    };
    const lift = () => {
      target = {
        mode: "pointer", cardId: card.id, fromColumn: column.id, fromIndex: index, toColumn: column.id, toIndex: index,
        width: box.width, height: box.height, left: box.left + x - startX, top: box.top + y - startY, blocked: null,
      };
      setCurrent(card.id);
      setFailure(null);
      setDrag(target);
      frame = requestAnimationFrame(tick);
    };
    const finish = (drop: boolean) => {
      cancelAnimationFrame(frame);
      const end = target;
      target = null;
      if (!end) return;
      const shadow = overlay.current?.getBoundingClientRect();
      if (shadow) landing.current = { id: card.id, left: shadow.left, top: shadow.top };
      setDrag(null);
      if (!drop) announce(w.moveCancelled);
      else if (end.blocked) announce(w.notMovedWhy(end.blocked));
      else commit({ cardId: end.cardId, fromColumn: end.fromColumn, fromIndex: end.fromIndex, toColumn: end.toColumn, toIndex: end.toIndex });
    };
    gesture.current = beginDrag(event, { threshold: 5, touch: "hold", onStart: lift, onMove: (at) => { x = at.x; y = at.y; }, onEnd: finish });
  };

  const focusCard = (cardId: string | undefined) => {
    if (cardId === undefined) return;
    setCurrent(cardId);
    cardElement(root.current, cardId)?.focus();
  };

  const carry = (from: Drag, toColumn: string, toIndex: number) => {
    const next: Drag = { ...from, toColumn, toIndex };
    const reason = whyNot(next);
    if (reason) {
      announce(w.cannotPut(titleOf(toColumn), reason));
      return;
    }
    wanted.current = from.cardId;
    setDrag(next);
    announce(placeText(next));
  };

  const onCardKey = (event: KeyboardEvent<HTMLElement>, card: T, column: BoardColumn<T>, index: number) => {
    if (event.target !== event.currentTarget || isComposing(event) || hasModifier(event)) return;
    const across = visible.findIndex((item) => item.id === column.id);
    const lifted = drag?.mode === "keyboard" && drag.cardId === card.id ? drag : null;

    if (lifted) {
      const count = column.cards.length;
      if (event.key === "ArrowUp" && index > 0) carry(lifted, column.id, index - 1);
      else if (event.key === "ArrowDown" && index < count - 1) carry(lifted, column.id, index + 1);
      else if (event.key === "Home" && index > 0) carry(lifted, column.id, 0);
      else if (event.key === "End" && index < count - 1) carry(lifted, column.id, count - 1);
      else if (event.key === "ArrowLeft" || event.key === "ArrowRight") {
        const beside = visible[across + (event.key === "ArrowRight" ? 1 : -1)];
        if (beside) carry(lifted, beside.id, Math.min(index, beside.cards.length));
      } else if (event.key === " " || event.key === "Enter") {
        wanted.current = card.id;
        setDrag(null);
        commit({ cardId: card.id, fromColumn: lifted.fromColumn, fromIndex: lifted.fromIndex, toColumn: lifted.toColumn, toIndex: lifted.toIndex });
      } else if (event.key === "Escape") {
        wanted.current = card.id;
        setDrag(null);
        announce(w.putBack(getCardLabel(card)));
      } else if (event.key === "Tab") return;
      event.preventDefault();
      event.stopPropagation();
      return;
    }

    if (event.key === "ArrowUp") focusCard(column.cards[index - 1]?.id);
    else if (event.key === "ArrowDown") focusCard(column.cards[index + 1]?.id);
    else if (event.key === "Home") focusCard(column.cards[0]?.id);
    else if (event.key === "End") focusCard(column.cards[column.cards.length - 1]?.id);
    else if (event.key === "ArrowLeft" || event.key === "ArrowRight") {
      const step = event.key === "ArrowRight" ? 1 : -1;
      let at = across + step;
      while (visible[at] && visible[at]?.cards.length === 0) at += step;
      const beside = visible[at];
      if (beside) focusCard(beside.cards[Math.min(index, beside.cards.length - 1)]?.id);
    } else if (event.key === "Enter" && onOpen) onOpen(card.id);
    else if (event.key === " " && movable) {
      if (column.locked) announce(w.cannotMove(column.locked));
      else if (!isPending(card.id)) {
        setFailure(null);
        setDrag({
          mode: "keyboard", cardId: card.id, fromColumn: column.id, fromIndex: index, toColumn: column.id, toIndex: index,
          width: 0, height: 0, left: 0, top: 0, blocked: null,
        });
        announce(w.lifted(getCardLabel(card), column.title, index + 1, column.cards.length));
      }
    } else return;
    event.preventDefault();
  };

  // 搬移途中点到别处或按 Tab 离开，等于取消。跨列会重建元素，所以等一帧再判断焦点去向。
  const onCardBlur = (cardId: string) => {
    if (drag?.mode !== "keyboard" || drag.cardId !== cardId) return;
    requestAnimationFrame(() => {
      const now = latest.current.drag;
      if (now?.mode !== "keyboard" || now.cardId !== cardId || document.activeElement === cardElement(root.current, cardId)) return;
      setDrag(null);
      announce(w.moveCancelled);
    });
  };

  const moveMenu = (card: T, column: BoardColumn<T>, index: number): ReactNode => {
    if (!movable) return null;
    const base = { cardId: card.id, fromColumn: column.id, fromIndex: index };
    const go = (move: BoardMove) => {
      wanted.current = card.id;
      setCurrent(card.id);
      commit(move);
    };
    const entries: MenuEntry[] = settled.filter((item) => item.id !== column.id).map((item) => {
      const move = { ...base, toColumn: item.id, toIndex: item.cards.length };
      const reason = whyNot(move);
      return { id: `to-${item.id}`, label: w.moveTo(item.title), disabledReason: reason ?? undefined, onSelect: () => go(move) };
    });
    const last = column.cards.length - 1;
    const order: Array<[string, string, number]> = [["first", w.moveTop, 0], ["up", w.moveUp, index - 1], ["down", w.moveDown, index + 1], ["last", w.moveBottom, last]];
    order.forEach(([id, text, toIndex], position) => {
      const move = { ...base, toColumn: column.id, toIndex };
      const off = toIndex < 0 || toIndex > last || toIndex === index || whyNot(move) !== null;
      if (position === 0) entries.push({ type: "separator" });
      entries.push({ id, label: text, disabled: off, onSelect: () => go(move) });
    });
    return (
      <MenuButton icon="more" label={w.moveCard(getCardLabel(card))} hint={w.move} size="xs" entries={entries} disabled={isPending(card.id)} />
    );
  };

  const pointer = drag?.mode === "pointer" ? drag : null;
  const flying = pointer ? findCard(settled, pointer.cardId)?.card ?? null : null;
  const style = {
    "--du-workspace-column": `${columnWidth}px`,
    ...(maxColumnHeight !== undefined && { "--du-workspace-column-max": typeof maxColumnHeight === "number" ? `${maxColumnHeight}px` : maxColumnHeight }),
  } as CSSProperties;

  return (
    <section ref={ref} className={cx("du-workspace-root du-workspace-board", className)} aria-label={label} style={style} data-capped={maxColumnHeight !== undefined || undefined} data-dragging={pointer ? true : undefined}>
      {movable && <p id={helpId} hidden>{w.moveHelp}</p>}
      {failure && (
        <Callout size="sm" tone="danger" live
          onRetry={() => {
            const at = findCard(settled, failure.move.cardId);
            if (at) commit({ ...failure.move, fromColumn: at.column.id, fromIndex: at.index });
            else setFailure(null);
          }}
          onDismiss={() => setFailure(null)}
        >
          {failure.text}
        </Callout>
      )}
      <div ref={root} className="du-workspace-board-scroll">
        {shown.map((column) => {
          const count = column.cards.length;
          const over = column.limit !== undefined && count > column.limit;
          const aimed = pointer?.toColumn === column.id;
          const away = aimed && pointer?.fromColumn !== column.id;
          const tally = column.limit === undefined ? `${count}` : `${count}/${column.limit}`;
          const tallyText = over ? w.cardsOver(count, column.limit!) : w.cards(count);

          if (folded.includes(column.id)) {
            return (
              <section
                key={column.id}
                className="du-workspace-column"
                data-folded=""
                data-board-column={column.id}
                data-board-count={column.cards.filter((card) => card.id !== pointer?.cardId).length}
                data-aimed={away || undefined}
                data-blocked={(aimed && pointer?.blocked) || undefined}
              >
                <button type="button" className="du-workspace-column-unfold" aria-expanded="false" aria-label={w.unfoldColumn(column.title, tallyText)} onClick={() => setFolded(folded.filter((id) => id !== column.id))}>
                  <Icon name="chevronRight" size="sm" />
                  <span className="du-workspace-column-tally" data-over={over || undefined}>{tally}</span>
                  <span className="du-workspace-column-name">{column.title}</span>
                </button>
              </section>
            );
          }

          let slot = 0;
          let placed = false;
          const items: ReactNode[] = [];
          const gap = pointer && aimed && (
            <li key="du-gap" className="du-workspace-gap" data-blocked={pointer.blocked ? true : undefined} style={{ blockSize: pointer.height }} aria-hidden="true">
              {pointer.blocked}
            </li>
          );
          column.cards.forEach((card, index) => {
            const hidden = pointer?.cardId === card.id;
            if (gap && !hidden && !placed && slot === pointer?.toIndex) {
              items.push(gap);
              placed = true;
            }
            if (!hidden) slot += 1;
            const lifted = drag?.mode === "keyboard" && drag.cardId === card.id;
            const pending = isPending(card.id);
            items.push(
              <li
                key={card.id}
                className="du-workspace-board-card"
                data-board-card={card.id}
                data-shift={card.id}
                data-hidden={hidden || undefined}
                data-lifted={lifted || undefined}
                data-movable={(movable && !column.locked) || undefined}
                tabIndex={card.id === roving ? 0 : -1}
                aria-label={getCardLabel(card)}
                aria-roledescription={movable ? w.movableCard : undefined}
                aria-describedby={movable ? helpId : undefined}
                aria-current={card.id === selectedId || undefined}
                onFocus={(event) => event.target === event.currentTarget && setCurrent(card.id)}
                onBlur={(event) => event.target === event.currentTarget && onCardBlur(card.id)}
                onKeyDown={(event) => onCardKey(event, card, column, index)}
                onPointerDown={(event) => grab(event, card, column, index)}
              >
                {renderCard(card, { lifted, busy: pending, selected: card.id === selectedId, menu: moveMenu(card, column, index) })}
              </li>,
            );
          });
          if (gap && !placed) items.push(gap);
          const menu = columnMenu?.(column) ?? [];

          return (
            <section key={column.id} className="du-workspace-column" aria-label={`${column.title}，${tallyText}`} data-board-column={column.id} data-aimed={away || undefined} data-blocked={(aimed && pointer?.blocked) || undefined}>
              <header className="du-workspace-column-head">
                {column.hue && <span className="du-workspace-column-dot" data-hue={column.hue} aria-hidden="true" />}
                <h3 className="du-workspace-clip">{column.title}</h3>
                <span className="du-workspace-column-tally" data-over={over || undefined} title={tallyText}>{tally}</span>
                {column.locked && <LockedMark reason={column.locked} />}
                <span className="du-workspace-column-tools">
                  {menu.length > 0 && <MenuButton icon="more" label={w.columnMore(column.title)} size="xs" entries={menu} />}
                  <IconButton size="xs" icon="chevronFirst" label={w.foldColumn(column.title)} aria-expanded="true" onClick={() => setFolded([...folded, column.id])} />
                </span>
              </header>
              <ul className="du-workspace-column-list" data-board-list="">
                {column.loading ? <li className="du-workspace-column-note"><SkeletonRows rows={4} label={w.loadingColumn(column.title)} /></li> : items.length > 0 ? items : (
                  <li className="du-workspace-column-note">{renderEmpty?.(column) ?? column.hint ?? w.noCards}</li>
                )}
              </ul>
              {onAddCard && !column.locked && !column.loading && <AddCard label={addLabel} column={column.title} onAdd={(title) => onAddCard(column.id, title)} />}
            </section>
          );
        })}
      </div>
      {pointer && flying && (
        <Shadow ref={overlay} drag={pointer}>
          {renderCard(flying, { lifted: true, busy: false, selected: flying.id === selectedId, menu: null })}
        </Shadow>
      )}
      <LiveRegion message={message} />
    </section>
  );
}

/** 跟着指针走的那张卡。放进顶层，任何祖先的裁切都碰不到它；位置由动画帧直接写，不触发渲染。 */
function Shadow({ ref, drag, children }: { ref: RefObject<HTMLDivElement | null>; drag: Drag; children: ReactNode }) {
  useLayoutEffect(() => {
    const el = ref.current;
    if (el && !el.matches(":popover-open")) el.showPopover();
  }, [ref]);
  return (
    <div
      ref={ref}
      popover="manual"
      inert
      aria-hidden="true"
      className="du-workspace-root du-workspace-shadow"
      style={{ inlineSize: drag.width, transform: `translate(${drag.left}px, ${drag.top}px)` }}
    >
      <div className="du-workspace-shadow-tilt" data-blocked={drag.blocked ? true : undefined}>{children}</div>
    </div>
  );
}

/** 列底的连续添加：回车添加并留在原处，失败时保留已经写好的标题。 */
function AddCard({ label, column, onAdd }: { label: string; column: string; onAdd: (title: string) => Awaitable<unknown> }) {
  const w = useWorkspaceWords();
  const [open, setOpen] = useState(false);
  const [title, setTitle] = useState("");
  const input = useRef<HTMLInputElement>(null);
  const trigger = useRef<HTMLButtonElement>(null);
  const returning = useRef(false);
  const action = useAction();

  useEffect(() => {
    if (open) input.current?.focus();
    else if (returning.current) {
      returning.current = false;
      trigger.current?.focus();
    }
  }, [open]);

  const submit = async () => {
    const text = title.trim();
    if (!text) return;
    if (await action.run("add", () => onAdd(text))) setTitle("");
    input.current?.focus();
  };
  const close = () => {
    returning.current = true;
    action.clear();
    setOpen(false);
  };

  if (!open) {
    return (
      <button ref={trigger} type="button" className="du-workspace-column-add" aria-label={w.inColumn(column, label)} onClick={() => setOpen(true)}>
        <Icon name="plus" size="sm" />
        {title.trim() ? w.goOnWriting(title.trim()) : label}
      </button>
    );
  }
  return (
    <form
      className="du-workspace-column-compose"
      onSubmit={(event) => {
        event.preventDefault();
        void submit();
      }}
    >
      <Input
        ref={input}
        value={title}
        readOnly={action.pending !== null}
        aria-label={w.newCardTitle(column)}
        aria-invalid={action.error ? true : undefined}
        placeholder={w.newCardHint}
        onChange={setTitle}
        onKeyDown={(event) => {
          if (isComposing(event)) {
            if (event.key === "Enter") event.preventDefault();
          } else if (event.key === "Escape") {
            event.preventDefault();
            event.stopPropagation();
            close();
          }
        }}
      />
      {action.error && <p className="du-workspace-field-error" role="alert">{action.error}</p>}
      <div className="du-workspace-row">
        <Button size="sm" variant="solid" type="submit" busy={action.pending !== null} disabled={!title.trim()}>{w.add}</Button>
        <Button size="sm" variant="ghost" onClick={close}>{w.fold}</Button>
      </div>
    </form>
  );
}

export interface TaskBoardProps extends Omit<BoardProps<TaskData>, "renderCard" | "getCardLabel"> {
  density?: "compact" | "comfortable";
  now?: TimeInput;
  /** 只换右下角的指派控件时用它，不必重写整张卡面。 */
  renderAssignee?: (task: TaskData) => ReactNode;
}

/** 用 TaskCard 做卡面的看板。要别的卡面，直接用 Board。 */
export function TaskBoard({ density, now, renderAssignee, ...board }: TaskBoardProps) {
  return (
    <Board
      {...board}
      getCardLabel={(task) => task.title}
      renderCard={(task, state) => (
        <TaskCard
          task={task}
          density={density}
          now={now}
          selected={state.selected}
          busy={state.busy}
          lifted={state.lifted}
          onOpen={board.onOpen}
          actions={state.menu}
          assignee={renderAssignee?.(task)}
        />
      )}
    />
  );
}
