import { useEffect, useId, useLayoutEffect, useMemo, useRef, useState } from "react";
import type { MouseEvent, ReactNode } from "react";
import { Empty } from "../foundation/empty.tsx";
import { Icon } from "../foundation/icon.tsx";
import { Button, IconButton } from "../foundation/button.tsx";
import type { Awaitable, Person, TimeInput } from "./types.ts";
import type { Annotation, CommentDraft, ResolvedRange, TextAnchor, TextBlock } from "./discussionModel.ts";
import type { CommentComposerProps, DiscussionThreadProps } from "./Discussion.tsx";
import { layoutNotes, resolveAnchor, segmentText } from "./discussionModel.ts";
import { CommentComposer, DiscussionThread } from "./Discussion.tsx";
import { useAnnouncer, useControlled, useWidth } from "./internal/hooks.ts";
import { Floating } from "./internal/Floating.tsx";
import { LiveRegion } from "./internal/Feedback.tsx";
import "./styles/base.css";
import { SkeletonRows } from "../foundation/loading.tsx";
import "./styles/discussion.css";

export interface AnnotatedTextProps extends Pick<DiscussionThreadProps, "onReply" | "onResolvedChange" | "onEdit" | "onDelete" | "onRetry"> {
  blocks: readonly TextBlock[];
  annotations: readonly Annotation[];
  label?: string;
  currentUser?: Person;
  people?: readonly Person[];
  activeId?: string | null;
  defaultActiveId?: string | null;
  onActiveChange?: (id: string | null) => void;
  /** 不给则不能新增批注。返回新批注的 id 时会自动选中它。 */
  onCreate?: (anchor: TextAnchor, draft: CommentDraft) => Awaitable<string | void>;
  defaultShowResolved?: boolean;
  submitKey?: CommentComposerProps["submitKey"];
  /** 容器至少多宽才把批注排在旁边，再窄就排到正文下面。 */
  sideFrom?: number;
  loading?: boolean;
  now?: TimeInput;
}

const DRAFT = "du-draft";
const GAP = 12;

/** 段内选区换算成字符下标。选区跨段时只取起头那一段。 */
function readSelection(root: HTMLElement, blocks: readonly TextBlock[]): { anchor: TextAnchor; range: Range } | null {
  const selection = window.getSelection();
  if (!selection || selection.rangeCount === 0 || selection.isCollapsed) return null;
  const range = selection.getRangeAt(0);
  const origin = range.startContainer instanceof Element ? range.startContainer : range.startContainer.parentElement;
  const el = origin?.closest<HTMLElement>("[data-text-block]");
  if (!el || !root.contains(el)) return null;
  const block = blocks.find((item) => item.id === el.dataset.textBlock);
  if (!block) return null;
  const lead = document.createRange();
  lead.selectNodeContents(el);
  lead.setEnd(range.startContainer, range.startOffset);
  let start = lead.toString().length;
  let end = block.text.length;
  if (el.contains(range.endContainer)) end = start + range.toString().length;
  while (start < end && /\s/.test(block.text[start] ?? "")) start += 1;
  while (end > start && /\s/.test(block.text[end - 1] ?? "")) end -= 1;
  if (end <= start) return null;
  return { anchor: { blockId: block.id, start, end, quote: block.text.slice(start, end) }, range: range.cloneRange() };
}

function shorten(text: string, size = 60): string {
  const chars = Array.from(text);
  return chars.length > size ? `${chars.slice(0, size).join("")}…` : text;
}

export function AnnotatedText({
  blocks, annotations, label = "正文", currentUser, people = [], activeId, defaultActiveId = null, onActiveChange, onCreate,
  defaultShowResolved = false, submitKey, sideFrom = 760, loading = false, now, ...threadActions
}: AnnotatedTextProps) {
  const id = useId();
  const root = useRef<HTMLElement>(null);
  const text = useRef<HTMLDivElement>(null);
  const notes = useRef<HTMLDivElement>(null);
  const picked = useRef<Range | null>(null);
  const width = useWidth(root);
  const [active, setActive] = useControlled<string | null>(activeId, defaultActiveId, onActiveChange);
  const [showResolved, setShowResolved] = useState(defaultShowResolved);
  const [offer, setOffer] = useState<TextAnchor | null>(null);
  const [draft, setDraft] = useState<TextAnchor | null>(null);
  const [message, announce] = useAnnouncer();
  const side = width !== null && width >= sideFrom;

  const resolvedCount = annotations.filter((item) => item.resolved).length;
  const { placed, lost } = useMemo(() => {
    const order = new Map(blocks.map((block, index) => [block.id, index]));
    const found: Array<{ note: Annotation; range: ResolvedRange }> = [];
    const missing: Annotation[] = [];
    for (const note of annotations) {
      if (note.resolved && !showResolved) continue;
      const range = resolveAnchor(blocks, note.anchor);
      if (range) found.push({ note, range });
      else missing.push(note);
    }
    found.sort((a, b) => (order.get(a.range.blockId) ?? 0) - (order.get(b.range.blockId) ?? 0) || a.range.start - b.range.start);
    return { placed: found, lost: missing };
  }, [annotations, blocks, showResolved]);

  // 每条批注的编号写在正文角标和边注上，两边对得上
  const numberOf = new Map(placed.map(({ note }, index) => [note.id, index + 1]));

  // ---- 边注与原文对齐 ----
  useLayoutEffect(() => {
    const column = notes.current;
    const body = text.current;
    if (!column || !body) return;
    const cards = [...column.querySelectorAll<HTMLElement>("[data-note]")];
    if (!side) {
      column.style.minHeight = "";
      for (const card of cards) card.style.top = "";
      return;
    }
    const arrange = () => {
      const base = column.getBoundingClientRect().top;
      const boxes = cards.map((card) => {
        const key = card.dataset.note ?? "";
        const mark = [...body.querySelectorAll<HTMLElement>("[data-marks]")].find((el) => el.dataset.marks?.split(" ").includes(key));
        return { id: key, desired: mark ? mark.getBoundingClientRect().top - base - 4 : 0, height: card.offsetHeight };
      });
      boxes.sort((a, b) => a.desired - b.desired);
      const tops = layoutNotes(boxes, draft ? DRAFT : active, GAP);
      let bottom = 0;
      for (const card of cards) {
        const top = tops.get(card.dataset.note ?? "") ?? 0;
        card.style.top = `${top}px`;
        bottom = Math.max(bottom, top + card.offsetHeight);
      }
      column.style.minHeight = `${bottom}px`;
    };
    arrange();
    const observer = new ResizeObserver(arrange);
    observer.observe(body);
    for (const card of cards) observer.observe(card);
    return () => observer.disconnect();
  }, [side, placed, active, draft]);

  // ---- 选中文字，露出批注按钮 ----
  useEffect(() => {
    if (!onCreate) return;
    let frame = 0;
    let pressing = false;
    const read = () => {
      cancelAnimationFrame(frame);
      // 还在拖选时不露按钮，松手再说，免得它追着光标跳
      if (pressing) return;
      frame = requestAnimationFrame(() => {
        const body = text.current;
        const found = body ? readSelection(body, blocks) : null;
        picked.current = found?.range ?? null;
        setOffer((last) => {
          const next = found?.anchor ?? null;
          return last && next && last.blockId === next.blockId && last.start === next.start && last.end === next.end ? last : next;
        });
      });
    };
    const press = () => {
      pressing = true;
    };
    const release = () => {
      pressing = false;
      read();
    };
    document.addEventListener("selectionchange", read);
    document.addEventListener("pointerdown", press, true);
    document.addEventListener("pointerup", release, true);
    document.addEventListener("pointercancel", release, true);
    return () => {
      cancelAnimationFrame(frame);
      document.removeEventListener("pointerdown", press, true);
      document.removeEventListener("pointerup", release, true);
      document.removeEventListener("pointercancel", release, true);
      document.removeEventListener("selectionchange", read);
    };
  }, [blocks, onCreate]);

  const begin = (anchor: TextAnchor) => {
    setDraft(anchor);
    setOffer(null);
    setActive(null);
    window.getSelection()?.removeAllRanges();
  };
  const goTo = (key: string, where: "text" | "note") => {
    const host = where === "text" ? text.current : notes.current;
    const target = where === "text"
      ? [...(host?.querySelectorAll<HTMLElement>("[data-first-of]") ?? [])].find((el) => el.dataset.firstOf?.split(" ").includes(key))
      : [...(host?.querySelectorAll<HTMLElement>("[data-note]") ?? [])].find((el) => el.dataset.note === key);
    target?.focus({ preventScroll: true });
    target?.scrollIntoView({ block: "nearest" });
  };
  const step = (by: 1 | -1) => {
    if (placed.length === 0) return;
    const at = placed.findIndex(({ note }) => note.id === active);
    const next = placed[at < 0 ? (by > 0 ? 0 : placed.length - 1) : (at + by + placed.length) % placed.length];
    if (!next) return;
    setActive(next.note.id);
    announce(`第 ${numberOf.get(next.note.id) ?? 1} 条批注，共 ${placed.length} 条：${shorten(next.note.anchor.quote, 30)}`);
    requestAnimationFrame(() => goTo(next.note.id, "text"));
  };

  // 重叠处反复点击，在盖住这里的几条批注之间轮换
  const onMark = (ids: readonly string[]) => {
    if (window.getSelection()?.isCollapsed === false) return;
    const at = ids.indexOf(active ?? "");
    const next = at < 0 ? ids[ids.length - 1] : ids[(at + 1) % ids.length];
    if (next !== undefined) setActive(next);
  };

  const renderBlock = (block: TextBlock): ReactNode => {
    const ranges = placed.filter(({ range }) => range.blockId === block.id).map(({ note, range }) => ({ id: note.id, start: range.start, end: range.end }));
    if (draft?.blockId === block.id) ranges.push({ id: DRAFT, start: draft.start, end: draft.end });
    return segmentText(block.text.length, ranges).map(({ start, end, ids }) => {
      const body = block.text.slice(start, end);
      if (ids.length === 0) return <span key={start}>{body}</span>;
      const real = ids.filter((item) => item !== DRAFT);
      const firsts = ranges.filter((range) => range.start === start && range.id !== DRAFT).map((range) => range.id);
      const lead = firsts.length > 0;
      const resolved = real.length > 0 && real.every((item) => annotations.find((note) => note.id === item)?.resolved);
      return (
        <mark
          key={start}
          className="du-workspace-mark"
          data-marks={ids.join(" ")}
          data-first-of={lead ? firsts.join(" ") : undefined}
          data-active={(active !== null && ids.includes(active)) || ids.includes(DRAFT) || undefined}
          data-resolved={resolved || undefined}
          data-depth={Math.min(ids.length, 3)}
          // 一条批注可能被切成几段，只有第一段进 Tab 顺序
          role={lead ? "button" : undefined}
          tabIndex={lead ? 0 : undefined}
          aria-label={lead ? `${body}，第 ${firsts.map((item) => numberOf.get(item)).join("、")} 条批注` : undefined}
          aria-expanded={lead ? active !== null && firsts.includes(active) : undefined}
          onClick={real.length > 0 ? () => onMark(real) : undefined}
          onKeyDown={lead ? (event) => {
            if (event.key !== "Enter" && event.key !== " ") return;
            event.preventDefault();
            onMark(firsts);
            requestAnimationFrame(() => {
              const key = firsts[0];
              if (key !== undefined && event.key === "Enter") goTo(key, "note");
            });
          } : undefined}
        >
          {body}
        </mark>
      );
    });
  };

  const onNoteClick = (event: MouseEvent, key: string) => {
    if (event.defaultPrevented || active === key) return;
    setActive(key);
  };

  const card = (note: Annotation, orphan: boolean) => {
    const on = note.id === active;
    const number = numberOf.get(note.id);
    return (
      <div
        key={note.id}
        className="du-workspace-note"
        data-note={orphan ? undefined : note.id}
        data-active={on || undefined}
        tabIndex={-1}
        role="group"
        aria-label={orphan ? "原文已改动的批注" : `第 ${number} 条批注`}
        onClick={(event) => onNoteClick(event, note.id)}
        onKeyDown={(event) => {
          if (event.key !== "Escape" || !on) return;
          event.stopPropagation();
          setActive(null);
          goTo(note.id, "text");
        }}
      >
        <DiscussionThread
          {...threadActions}
          thread={note}
          currentUser={currentUser}
          people={people}
          now={now}
          submitKey={submitKey}
          expanded={on}
          subject={(
            <button type="button" className="du-workspace-quote" aria-expanded={on} onClick={() => { setActive(on ? null : note.id); if (!orphan) requestAnimationFrame(() => goTo(note.id, "text")); }}>
              {number !== undefined && <b>{number}</b>}
              <span>{shorten(note.anchor.quote)}</span>
            </button>
          )}
        />
      </div>
    );
  };

  if (loading) return <section className="du-workspace-root du-workspace-annotated"><SkeletonRows rows={6} label="正在载入正文" /></section>;

  return (
    <section ref={root} className="du-workspace-root du-workspace-annotated" aria-label={label} data-side={side || undefined}>
      <header className="du-workspace-head">
        <h3>{label}</h3>
        <span className="du-workspace-count">{placed.length + lost.length} 条批注</span>
        <span className="du-workspace-row du-workspace-push">
          {resolvedCount > 0 && (
            <Button size="sm" variant="ghost" aria-pressed={showResolved} onClick={() => setShowResolved(!showResolved)}>
              {showResolved ? "隐藏已解决" : `已解决 ${resolvedCount} 条`}
            </Button>
          )}
          <Button size="sm" variant="ghost" disabled={placed.length === 0} onClick={() => step(-1)}>上一条</Button>
          <Button size="sm" variant="ghost" disabled={placed.length === 0} onClick={() => step(1)}>下一条</Button>
        </span>
      </header>
      <div className="du-workspace-annotated-body">
        <div ref={text} className="du-workspace-text">
          {blocks.map((block) => (
            <div key={block.id} className="du-workspace-text-row" data-kind={block.kind ?? "paragraph"}>
              <div
                className="du-workspace-text-block"
                data-text-block={block.id}
                role={block.kind === "heading" ? "heading" : undefined}
                aria-level={block.kind === "heading" ? 4 : undefined}
              >
                {renderBlock(block)}
              </div>
              {onCreate && block.text.trim() && (
                <IconButton size="xs" icon="chat" label={`批注这一段：${shorten(block.text, 12)}`} className="du-workspace-text-note" onClick={() => begin({ blockId: block.id, start: 0, end: block.text.length, quote: block.text })} />
              )}
            </div>
          ))}
        </div>
        <div ref={notes} className="du-workspace-notes" id={`${id}-notes`}>
          {draft && (
            <div className="du-workspace-note" data-note={DRAFT} data-active="" role="group" aria-label="新批注">
              <div className="du-workspace-quote"><span>{shorten(draft.quote)}</span></div>
              <CommentComposer
                key={`${draft.blockId}-${draft.start}-${draft.end}`}
                autoFocus
                people={people.filter((person) => person.id !== currentUser?.id)}
                label="新批注"
                submitLabel="批注"
                submitKey={submitKey}
                onCancel={() => setDraft(null)}
                onSubmit={async (body) => {
                  const created = await onCreate?.(draft, body);
                  setDraft(null);
                  if (typeof created === "string") setActive(created);
                }}
              />
            </div>
          )}
          {placed.map(({ note }) => card(note, false))}
          {placed.length === 0 && !draft && (
            <Empty art={<Icon name="chat" size="lg" />} title="还没有批注" description={onCreate ? "选中一段文字，或点段落旁的图标开始。" : undefined} />
          )}
        </div>
      </div>
      {lost.length > 0 && (
        <div className="du-workspace-lost">
          <p className="du-workspace-hint"><Icon name="warning" size="sm" />下面 {lost.length} 条批注所指的原文已经改动，讨论仍然保留。</p>
          {lost.map((note) => card(note, true))}
        </div>
      )}
      <Floating
        key={offer ? `${offer.blockId}:${offer.start}:${offer.end}` : "none"}
        open={offer !== null && draft === null}
        anchor={() => picked.current?.getBoundingClientRect() ?? null}
        side="top"
        align="center"
        keepSelection
        className="du-workspace-offer"
        onClose={() => setOffer(null)}
      >
        <Button size="sm" variant="ghost" icon="chat" onClick={() => offer && begin(offer)}>批注</Button>
      </Floating>
      <LiveRegion message={message} />
    </section>
  );
}
