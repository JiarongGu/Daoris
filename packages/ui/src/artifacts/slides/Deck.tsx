import { useEffect, useLayoutEffect, useRef, useState, type DragEvent, type KeyboardEvent, type ReactNode, type RefObject } from "react";
import { useAct } from "../core/act.ts";
import { moved } from "../core/format.ts";
import { Button, cx, Icon, IconButton, isComposing, useControlled, useElementSize } from "../core/foundation.ts";
import { Resizer } from "../core/parts.tsx";
import { revealWithin } from "../core/reveal.ts";
import type { ArtifactStatus } from "../types.ts";
import { useArtifactWords } from "../words.tsx";
import { SlideShow } from "./Show.tsx";
import "../artifact/workbench.css";
import "../revise/ask.css";
import { useContextMenu } from "../../navigation/overlay/MenuButton.tsx";
import { Menu, type MenuEntryList } from "../../navigation/overlay/Menu.tsx";
import { Segments } from "../../foundation/segments.tsx";
import { Callout } from "../../foundation/feedback.tsx";
import { Empty } from "../../foundation/empty.tsx";
import "./deck.css";

export interface Slide {
  id: string;
  title: string;
  /** 讲的时候给自己看的话。 */
  notes?: string;
  /** 放映时跳过。 */
  hidden?: boolean;
  /** 从这一页开始的新章节。 */
  section?: string;
  status?: ArtifactStatus;
  problem?: string;
}

export interface SlideRenderContext {
  /** 第几页，从 1 开始。 */
  number: number;
  total: number;
  /** thumbnail 时可以画得简单些，不要放能点的东西。 */
  mode: "stage" | "thumbnail" | "show";
}

export interface SlideDeckProps {
  title: string;
  slides: readonly Slide[];
  /** 画一页。按 width × height 的固定大小画，缩放由这里负责。 */
  renderSlide: (slide: Slide, context: SlideRenderContext) => ReactNode;
  width?: number | undefined;
  height?: number | undefined;
  value?: string | undefined;
  defaultValue?: string | undefined;
  onChange?: ((id: string) => void) | undefined;
  onReorder?: ((slides: Slide[]) => unknown) | undefined;
  onNotesChange?: ((slide: Slide, notes: string) => unknown) | undefined;
  onAdd?: ((after: Slide | undefined) => unknown) | undefined;
  onDuplicate?: ((slide: Slide) => unknown) | undefined;
  onHide?: ((slide: Slide, hidden: boolean) => unknown) | undefined;
  onDelete?: ((slide: Slide) => unknown) | undefined;
  /** 请助手改这一页。 */
  onAsk?: ((slide: Slide) => void) | undefined;
  onRetry?: ((slide: Slide) => unknown) | undefined;
  /** 盖在当前页上的一层：批注、框选。坐标按 0 到 1 的比例。 */
  overlay?: ((slide: Slide) => ReactNode) | undefined;
  /** 放映时要不要给讲者视图。 */
  presenter?: boolean | undefined;
  className?: string | undefined;
}

/** 幻灯片：缩略图、当前页、备注、总览、放映。缩略图可以拖动排序，Alt 加上下键也行。 */
export function SlideDeck({ title, slides, renderSlide, width = 1280, height = 720, value, defaultValue, onChange, onReorder, onNotesChange, onAdd, onDuplicate, onHide, onDelete, onAsk, onRetry, overlay, presenter = true, className }: SlideDeckProps) {
  const t = useArtifactWords();
  const [current, setCurrent] = useControlled(value, defaultValue ?? slides[0]?.id ?? "", onChange);
  const found = slides.findIndex((slide) => slide.id === current);
  const [last, setLast] = useState(0);
  // 当前页被删掉时，停在原来的位置上，而不是跳回第一页。
  const index = found >= 0 ? found : Math.min(last, Math.max(0, slides.length - 1));
  useEffect(() => { if (found >= 0) setLast(found); }, [found]);
  const slide = slides[index];
  const [layout, setLayout] = useState<"page" | "overview">("page");
  const [showing, setShowing] = useState<"show" | "presenter">();
  const [notes, setNotes] = useState(Boolean(onNotesChange ?? slides.some((item) => item.notes)));
  const [notesHeight, setNotesHeight] = useState(112);
  const act = useAct((work: () => unknown) => work());
  const root = useRef<HTMLElement>(null);
  const size = useElementSize(root);
  const slim = size !== undefined && size.width < 640;

  const go = (to: number) => { const target = slides[Math.max(0, Math.min(slides.length - 1, to))]; if (target) setCurrent(target.id); };
  const place = (from: number, to: number) => { if (onReorder && from !== to && to >= 0 && to < slides.length) void act.run(() => onReorder(moved(slides, from, to))); };
  const entriesFor = (item: Slide): MenuEntryList => {
    const at = slides.indexOf(item);
    return [
      onAsk && { id: "ask", label: t.slides.ask, icon: "sparkle", onSelect: () => onAsk(item) },
      item.status === "failed" && onRetry && { id: "retry", label: t.common.retry, icon: "refresh", onSelect: () => act.run(() => onRetry(item)) },
      { type: "separator" },
      onAdd && { id: "add", label: t.slides.addAfter, icon: "plus", onSelect: () => act.run(() => onAdd(item)) },
      onDuplicate && { id: "duplicate", label: t.slides.duplicate, icon: "copy", onSelect: () => act.run(() => onDuplicate(item)) },
      onHide && { id: "hide", label: item.hidden ? t.slides.unhide : t.slides.hide, icon: item.hidden ? "eye" : "eyeOff", onSelect: () => act.run(() => onHide(item, !item.hidden)) },
      { type: "separator" },
      onReorder && at > 0 && { id: "up", label: t.slides.up, icon: "arrowUp", shortcut: "alt+up", onSelect: () => place(at, at - 1) },
      onReorder && at < slides.length - 1 && { id: "down", label: t.slides.down, icon: "arrowDown", shortcut: "alt+down", onSelect: () => place(at, at + 1) },
      { type: "separator" },
      onDelete && { id: "delete", label: t.common.remove, icon: "trash", danger: true, disabledReason: slides.length === 1 ? t.slides.lastOne : undefined, onSelect: () => act.run(() => onDelete(item)) },
    ];
  };

  if (!slide) return <Empty fill icon="monitor" title={t.slides.empty} actions={onAdd && <Button variant="solid" icon="plus" onClick={() => void act.run(() => onAdd(undefined))}>{t.slides.add}</Button>} />;
  const context = (at: number, mode: SlideRenderContext["mode"]): SlideRenderContext => ({ number: at + 1, total: slides.length, mode });

  return (
    <section ref={root} aria-label={title} className={cx("du-artifacts-deck", className)} data-layout={layout} data-narrow={slim || undefined}
      onKeyDown={(event) => {
        if (event.defaultPrevented || isComposing(event) || event.altKey || event.ctrlKey || event.metaKey || (event.target as HTMLElement).closest("input, textarea, [role=radiogroup], [role=separator]")) return;
        if (event.key === "PageDown" || event.key === "ArrowRight") go(index + 1);
        else if (event.key === "PageUp" || event.key === "ArrowLeft") go(index - 1);
        else return;
        event.preventDefault();
      }}>
      <Thumbnails slides={slides} index={index} width={width} height={height} overview={layout === "overview"} render={(item, at) => renderSlide(item, context(at, "thumbnail"))} entriesFor={entriesFor}
        onPick={go} onOpen={() => setLayout("page")} onMove={onReorder && place} onAdd={onAdd && (() => void act.run(() => onAdd(slides[slides.length - 1])))} />
      {layout === "page" && (
        <div className="du-artifacts-deck-main">
          {act.problem && <Callout size="sm" tone="danger" onDismiss={act.clear}>{act.problem}</Callout>}
          <div className="du-artifacts-deck-stage">
            <SlideFit width={width} height={height}>
              {slide.status === "generating" ? <div className="du-artifacts-deck-wait"><span className="du-artifacts-shimmer">{t.slides.making(index + 1)}</span></div>
                : slide.status === "failed" ? <Empty fill tone="danger" icon="alert" title={t.slides.failed} actions={onRetry && <Button busy={act.busy} icon="refresh" onClick={() => void act.run(() => onRetry(slide))}>{t.common.retry}</Button>} description={slide.problem} />
                  : renderSlide(slide, context(index, "stage"))}
            </SlideFit>
            {overlay && slide.status !== "generating" && slide.status !== "failed" && <OverlayFit width={width} height={height}>{overlay(slide)}</OverlayFit>}
          </div>
          {notes && (
            <>
              <Resizer label={t.slides.resizeNotes} side="bottom" value={notesHeight} min={64} max={280} initial={112} onChange={setNotesHeight} />
              <Notes key={slide.id} slide={slide} height={notesHeight} onChange={onNotesChange} />
            </>
          )}
        </div>
      )}
      <footer className="du-artifacts-deck-bar">
        <Segments size="sm" iconOnly label={t.slides.layout} value={layout} onChange={setLayout} options={[{ value: "page", label: t.slides.page, icon: "panelLeft" }, { value: "overview", label: t.slides.overview, icon: "grid" }]} />
        <IconButton icon="text" label={t.slides.notes} size="sm" pressed={notes && layout === "page"} disabled={layout === "overview"} onClick={() => setNotes(!notes)} />
        <div className="du-artifacts-deck-pager">
          <IconButton icon="chevronLeft" label={t.slides.previous} size="sm" disabled={index === 0} onClick={() => go(index - 1)} />
          <PageJump number={index + 1} total={slides.length} onJump={(number) => go(number - 1)} />
          <IconButton icon="chevronRight" label={t.slides.next} size="sm" disabled={index === slides.length - 1} onClick={() => go(index + 1)} />
        </div>
        <Menu label={t.common.actionsOf(slide.title)} entries={entriesFor(slide)} align="end" side="top" trigger={<IconButton icon="more" label={t.common.moreActions} size="sm" />} />
        <span className="du-artifacts-split">
          <Button size="sm" icon="play" onClick={() => setShowing("show")}>{t.slides.present}</Button>
          <Menu label={t.slides.presentHow} align="end" side="top" trigger={<IconButton icon="chevronUp" variant="outline" size="sm" label={t.slides.presentHow} />}
            entries={presenter ? [{ id: "presenter", label: t.slides.presenter, description: t.slides.presenterAbout, icon: "monitor", onSelect: () => setShowing("presenter") }, { id: "start", label: t.slides.fromStart, icon: "play", onSelect: () => { go(slides.findIndex((item) => !item.hidden)); setShowing("show"); } }] : []} />
        </span>
      </footer>
      {showing && <SlideShow title={title} slides={slides} startAt={slide.id} width={width} height={height} presenter={showing === "presenter"} renderSlide={(item, at) => renderSlide(item, context(at, "show"))} onClose={(at) => { setShowing(undefined); setCurrent(at); }} />}
    </section>
  );
}

/** 固定大小的内容按比例放进所在的空间，永远完整可见。 */
export function SlideFit({ width, height, children, className }: { width: number; height: number; children: ReactNode; className?: string }) {
  const box = useRef<HTMLDivElement>(null);
  const scale = useFit(box, width, height);
  return (
    <div ref={box} className={cx("du-artifacts-fit", className)}>
      <div style={{ width: width * scale, height: height * scale }}><div className="du-artifacts-fit-page" style={{ width, height, transform: `scale(${scale})` }}>{children}</div></div>
    </div>
  );
}

function OverlayFit({ width, height, children }: { width: number; height: number; children: ReactNode }) {
  const box = useRef<HTMLDivElement>(null);
  const scale = useFit(box, width, height);
  return <div ref={box} className="du-artifacts-fit du-artifacts-fit-over"><div style={{ width: width * scale, height: height * scale }}>{children}</div></div>;
}

function useFit(box: RefObject<HTMLDivElement | null>, width: number, height: number): number {
  const [scale, setScale] = useState(0);
  useLayoutEffect(() => {
    const node = box.current;
    if (!node) return;
    const measure = () => { if (node.clientWidth > 0) setScale(Math.min(node.clientWidth / width, node.clientHeight > 0 ? node.clientHeight / height : Infinity)); };
    measure();
    const observer = new ResizeObserver(measure);
    observer.observe(node);
    return () => observer.disconnect();
  }, [box, width, height]);
  return scale;
}

interface ThumbnailsProps {
  slides: readonly Slide[];
  index: number;
  width: number;
  height: number;
  overview: boolean;
  render: (slide: Slide, index: number) => ReactNode;
  entriesFor: (slide: Slide) => MenuEntryList;
  onPick: (index: number) => void;
  onOpen: () => void;
  onMove: ((from: number, to: number) => void) | undefined;
  onAdd: (() => void) | undefined;
}

function Thumbnails({ slides, index, width, height, overview, render, entriesFor, onPick, onOpen, onMove, onAdd }: ThumbnailsProps) {
  const t = useArtifactWords();
  const list = useRef<HTMLOListElement>(null);
  const [dragged, setDragged] = useState<number>();
  const [gap, setGap] = useState<number>();
  const refocus = useRef(false);
  useEffect(() => {
    const item = list.current?.querySelector<HTMLElement>("[aria-current=true]");
    revealWithin(list.current, item?.closest("li"));
    if (refocus.current) { refocus.current = false; item?.focus(); }
  }, [index, overview, slides]);

  const keyed = (event: KeyboardEvent<HTMLOListElement>) => {
    if (isComposing(event) || !(event.target as HTMLElement).matches(".du-artifacts-thumb")) return;
    const all = [...(list.current?.querySelectorAll<HTMLElement>(".du-artifacts-thumb") ?? [])];
    const top = all[0]?.closest("li")?.offsetTop;
    const wide = Math.max(1, all.filter((node) => node.closest("li")?.offsetTop === top).length);
    const step = { ArrowDown: wide, ArrowUp: -wide, ArrowRight: 1, ArrowLeft: -1 }[event.key];
    if (event.altKey && onMove && (event.key === "ArrowUp" || event.key === "ArrowDown")) {
      event.preventDefault();
      refocus.current = true;
      onMove(index, index + (event.key === "ArrowDown" ? 1 : -1));
      return;
    }
    if (event.key === "Enter" && overview) { event.preventDefault(); onOpen(); return; }
    const to = event.key === "Home" ? 0 : event.key === "End" ? slides.length - 1 : step === undefined ? undefined : index + step;
    if (to === undefined) return;
    event.preventDefault();
    event.stopPropagation();
    refocus.current = true;
    onPick(to);
  };
  const over = (event: DragEvent<HTMLLIElement>, at: number) => {
    if (dragged === undefined) return;
    event.preventDefault();
    event.dataTransfer.dropEffect = "move";
    const box = event.currentTarget.getBoundingClientRect();
    const after = overview || getComputedStyle(list.current ?? event.currentTarget).flexDirection === "row" ? event.clientX > box.left + box.width / 2 : event.clientY > box.top + box.height / 2;
    setGap(after ? at + 1 : at);
  };
  const drop = () => {
    if (dragged !== undefined && gap !== undefined) onMove?.(dragged, gap > dragged ? gap - 1 : gap);
    setDragged(undefined);
    setGap(undefined);
  };
  return (
    <ol ref={list} aria-label={t.slides.all} className="du-artifacts-thumbs" onKeyDown={keyed} onDrop={(event) => { event.preventDefault(); drop(); }} onDragLeave={(event) => { if (!event.currentTarget.contains(event.relatedTarget as Node | null)) setGap(undefined); }}>
      {slides.map((slide, at) => (
        <Thumbnail key={slide.id} slide={slide} number={at + 1} current={at === index} width={width} height={height} entries={() => entriesFor(slide)} draggable={Boolean(onMove)}
          mark={dragged === undefined || gap === dragged || gap === dragged + 1 ? undefined : gap === at ? "before" : gap === slides.length && at === slides.length - 1 ? "after" : undefined} lifted={dragged === at}
          onPick={() => onPick(at)} onOpen={overview ? onOpen : undefined} onDragStart={() => setDragged(at)} onDragEnd={() => { setDragged(undefined); setGap(undefined); }} onDragOver={(event) => over(event, at)}>
          {render(slide, at)}
        </Thumbnail>
      ))}
      {onAdd && <li className="du-artifacts-thumb-add"><button type="button" onClick={onAdd}><Icon name="plus" size="md" />{t.slides.add}</button></li>}
    </ol>
  );
}

function Thumbnail({ slide, number, current, width, height, entries, draggable, mark, lifted, onPick, onOpen, onDragStart, onDragEnd, onDragOver, children }: {
  slide: Slide; number: number; current: boolean; width: number; height: number; entries: () => MenuEntryList; draggable: boolean; mark: "before" | "after" | undefined; lifted: boolean;
  onPick: () => void; onOpen: (() => void) | undefined; onDragStart: () => void; onDragEnd: () => void; onDragOver: (event: DragEvent<HTMLLIElement>) => void; children: ReactNode;
}) {
  const t = useArtifactWords();
  const context = useContextMenu(t.common.actionsOf(slide.title), entries);
  return (
    <li data-gap={mark} data-lifted={lifted || undefined} data-hidden={slide.hidden || undefined} draggable={draggable} onContextMenu={context.onContextMenu} onDragOver={onDragOver} onDragEnd={onDragEnd}
      onDragStart={(event) => { event.dataTransfer.effectAllowed = "move"; event.dataTransfer.setData("text/plain", slide.title); onDragStart(); }}>
      {slide.section && <span className="du-artifacts-thumb-section">{slide.section}</span>}
      <button type="button" className="du-artifacts-thumb" aria-current={current} tabIndex={current ? 0 : -1} aria-label={t.slides.pageOf(number, slide.title, Boolean(slide.hidden))} onClick={onPick} onDoubleClick={onOpen}>
        <span aria-hidden="true" className="du-artifacts-thumb-number">{number}</span>
        <span aria-hidden="true" inert className="du-artifacts-thumb-face" style={{ aspectRatio: `${width} / ${height}` }}>
          {slide.status === "generating" ? <i className="du-artifacts-thumb-wait" /> : slide.status === "failed" ? <Icon name="alert" size="lg" /> : <SlideFit width={width} height={height}>{children}</SlideFit>}
          {slide.hidden && <em><Icon name="eyeOff" size="sm" /></em>}
        </span>
      </button>
      {context.menu}
    </li>
  );
}

function Notes({ slide, height, onChange }: { slide: Slide; height: number; onChange: ((slide: Slide, notes: string) => unknown) | undefined }) {
  const t = useArtifactWords();
  const [text, setText] = useState(slide.notes ?? "");
  const act = useAct(onChange);
  const save = () => { if (text !== (slide.notes ?? "")) void act.run(slide, text); };
  return (
    <div className="du-artifacts-deck-notes" style={{ height }}>
      {onChange
        ? <textarea value={text} aria-label={t.slides.notes} placeholder={t.slides.notesPlaceholder} onChange={(event) => setText(event.target.value)} onBlur={save} />
        : <p tabIndex={0}>{slide.notes || <span>{t.slides.noNotes}</span>}</p>}
      {act.problem && <small role="alert">{act.problem}</small>}
    </div>
  );
}

function PageJump({ number, total, onJump }: { number: number; total: number; onJump: (number: number) => void }) {
  const t = useArtifactWords();
  const [text, setText] = useState<string>();
  const settle = () => { const to = Number(text); if (text && Number.isInteger(to) && to >= 1 && to <= total) onJump(to); setText(undefined); };
  return (
    <span className="du-artifacts-jump">
      <input inputMode="numeric" value={text ?? number} aria-label={t.slides.jump(number, total)} style={{ width: `${Math.max(2, String(total).length) + 1}ch` }} onFocus={(event) => event.currentTarget.select()}
        onChange={(event) => setText(event.target.value.replace(/\D/gu, ""))} onBlur={settle}
        onKeyDown={(event) => { if (event.key === "Enter" && !isComposing(event)) { event.preventDefault(); settle(); event.currentTarget.select(); } if (event.key === "Escape") { event.stopPropagation(); setText(undefined); } }} />
      <span aria-hidden="true">/ {total}</span>
    </span>
  );
}
