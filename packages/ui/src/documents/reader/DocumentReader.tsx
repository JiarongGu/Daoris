import { useEffect, useLayoutEffect, useMemo, useRef, useState, type HTMLAttributes, type PointerEvent, type ReactNode } from "react";
import { IconButton } from "../../foundation/Button.tsx";
import { useControlled, useElementSize, useLatest, useMergedRef } from "../../foundation/hooks.ts";
import { commandKey, cx, isComposing, type RootProps } from "../../foundation/utils.ts";
import { useWords } from "../../foundation/words.tsx";
import { CommentPanel, CommentThread, MarginNotes, type CommentHandlers, type MarginNote } from "../annotate/Comments.tsx";
import { CommentComposer } from "../annotate/CommentComposer.tsx";
import { SelectionToolbar, useDraftHighlight, type SelectionAction, type TextSelection } from "../annotate/Selection.tsx";
import { Article, contentInView, headingNumbers, placeMarks, revealMark, type ArticleProps, type RevisionView } from "../article/Article.tsx";
import { anchorAt, indexContent, indexElement, LEAF, leafElement, leafElements, rangeOf, resolveAnchor } from "../core/anchor.ts";
import type { ResolvedAnchor, TextAnchor } from "../core/anchor.ts";
import { firstRect, reveal, scrollerOf, viewOf } from "../core/dom.ts";
import type { Block, DocumentContent } from "@daoris/documents";
import { flattenOutline, outlineOf, type Source } from "../core/model.ts";
import type { Annotation, HighlightTone, Person, Revision } from "../core/people.ts";
import { FindBar, FindResults, useFind } from "../locate/Find.tsx";
import { useActiveHeading, visibleLeaf } from "../locate/follow.ts";
import { BackToTop, DocumentOutline, OutlineRail, ReadingProgress } from "../locate/Outline.tsx";
import { PagedArticle } from "../pages/PagedArticle.tsx";
import { Popup } from "../parts/Popup.tsx";
import { pendingRevisions, RevisionBar, RevisionCard, SuggestionComposer, type RevisionHandlers } from "../review/Revisions.tsx";
import { useDocumentWords } from "../words.tsx";
import { defaultReading, ReadingSettings, stepText, type ReadingPreferences } from "./ReadingSettings.tsx";
import { DocumentSkeleton, DocumentState } from "./States.tsx";
import "./reader.css";

/** 新写的一条：只有颜色就是划线，有话就是批注。 */
export interface AnnotationDraft {
  anchor: TextAnchor;
  tone?: HighlightTone;
  text?: string;
  /** 话里 @ 到的人。 */
  mentions?: string[];
}

export interface SuggestionDraft {
  anchor: TextAnchor;
  insert: string;
  reason?: string;
}

export interface DocumentReaderProps extends Omit<HTMLAttributes<HTMLElement>, "title" | "content">, Pick<RootProps<HTMLElement>, "ref"> {
  title: ReactNode;
  /** 还没到时不给，会显示占位。 */
  content?: DocumentContent | readonly Block[] | undefined;
  /** 代替正文，例如打不开、没有权限。 */
  state?: ReactNode;
  /** 篇首，跟着正文一起滚动。 */
  header?: ReactNode;
  /** 正文上方的一行，例如有新版本。 */
  notice?: ReactNode;
  sources?: readonly Source[] | undefined;

  /** 正在读的人。只有自己的批注能改能删。 */
  me?: Person | undefined;
  annotations?: readonly Annotation[] | undefined;
  /** 给了它才能划线、写批注。返回 Promise 时等它完成。 */
  onAnnotate?: ((draft: AnnotationDraft) => unknown) | undefined;
  /** 批注里可以 @ 的人。 */
  people?: readonly Person[] | undefined;
  comments?: CommentHandlers | undefined;

  revisions?: readonly Revision[] | undefined;
  onSuggest?: ((draft: SuggestionDraft) => unknown) | undefined;
  review?: (RevisionHandlers & { onAcceptAll?: () => unknown; onRejectAll?: () => unknown }) | undefined;

  onQuote?: ((selection: TextSelection) => void) | undefined;
  selectionActions?: readonly SelectionAction[] | undefined;

  /** 正在看的那条标注或建议，没有是 null。不给就自己管。 */
  currentMark?: string | null | undefined;
  onCurrentMarkChange?: ((id: string | null) => void) | undefined;
  preferences?: ReadingPreferences | undefined;
  onPreferencesChange?: ((preferences: ReadingPreferences) => void) | undefined;
  /** 交给正文的其余设置：onLink、onTask、onImage、parts、numbered。 */
  article?: Pick<ArticleProps, "parts" | "numbered" | "citations" | "sourceList" | "onOpenLink" | "onTask" | "onImage" | "onHeadingLink" | "writing" | "after" | "prefix"> | undefined;

  /** 工具条左右两端。 */
  start?: ReactNode;
  actions?: ReactNode;
  defaultOutline?: boolean;
  /** 快捷键在哪里有效：inside 是焦点在阅读器里，page 是整个窗口只有它一个主角。 */
  shortcuts?: "inside" | "page";
}

type Panel = "comments" | "find" | undefined;
type Draft = { kind: "comment" | "suggest"; anchor: TextAnchor };

const none: readonly never[] = [];
const DRAFT = "du-draft";

/**
 * 完整的阅读器：目录、正文、旁注、查找、校阅、翻页和阅读设置。
 * 宽的时候三栏；窄一些目录收成一条细栏；再窄，批注改为贴着那段文字弹出。
 */
export function DocumentReader({
  title, content: given, state, header, notice, sources, me, annotations = none, onAnnotate, people, comments = {}, revisions = none, onSuggest, review = {},
  onQuote, selectionActions, currentMark, onCurrentMarkChange, preferences: givenPreferences, onPreferencesChange, article: options = {}, start: leading, actions,
  defaultOutline = true, shortcuts = "inside", className, ref, ...rest
}: DocumentReaderProps) {
  const words = useDocumentWords();
  const common = useWords();
  const root = useRef<HTMLElement>(null);
  const outer = useMergedRef(root, ref);
  const text = useRef<HTMLElement>(null);
  const settingsButton = useRef<HTMLButtonElement>(null);
  const size = useElementSize(root);
  const [preferences, setPreferences] = useControlled(givenPreferences, defaultReading, onPreferencesChange);
  const [current, setCurrent] = useControlled<string | null>(currentMark, null, onCurrentMarkChange);
  const active = current ?? undefined;
  const setActive = (id: string | undefined) => setCurrent(id ?? null);
  /* 用键盘按的标注，焦点要跟到批注里去。 */
  const [keyed, setKeyed] = useState(false);
  const [outlined, setOutlined] = useState(defaultOutline);
  const [settings, setSettings] = useState(false);
  const [finding, setFinding] = useState(false);
  const [panel, setPanel] = useState<Panel>();
  const [draft, setDraft] = useState<Draft>();
  const [view, setView] = useState<RevisionView>("marks");
  /* 指针停在哪一段，那段旁边露出批注整段的按钮。 */
  const [near, setNear] = useState<{ leaf: string; top: number }>();

  const paged = preferences.mode === "paged";
  const width = size?.width ?? 1200;
  // 会有旁注的文章，正文右边要多留一栏，目录就晚一点再摊开
  const noted = Boolean(onAnnotate || onSuggest) || annotations.length > 0 || revisions.length > 0;
  const room = width >= (noted ? 1240 : 1000) ? "wide" : width >= 720 ? "mid" : "narrow";
  const beside = !paged && panel === undefined && width >= 940;

  const content = useMemo(() => (given ? contentInView(given, revisions, view) : undefined), [given, revisions, view]);
  const empty = content !== undefined && content.blocks.length === 0;
  const ready = !state && content !== undefined && !empty;
  const version = `${preferences.mode}|${ready}`;
  const places = useMemo(() => (content ? placeMarks(content, [...annotations, ...revisions]) : new Map<string, ResolvedAnchor>()), [content, annotations, revisions]);
  const outline = useMemo(() => (content ? outlineOf(content) : []), [content]);
  const headings = useMemo(() => flattenOutline(outline).map((item) => item.id), [outline]);
  const numbers = useMemo(() => (content && options.numbered ? headingNumbers(content) : undefined), [content, options.numbered]);
  const [section, holdSection] = useActiveHeading(text, headings, version);
  const find = useFind(text, { version, enabled: finding });
  useDraftHighlight(text, draft?.anchor);

  const pending = useMemo(() => pendingRevisions(revisions, places), [revisions, places]);
  const talking = annotations.filter((annotation) => !annotation.resolved && (annotation.comments?.length ?? 0) > 0);

  /* 每一节有几条没解决的批注，写在目录行尾。 */
  const counts = useMemo(() => {
    const map = new Map<string, number>();
    if (!content || annotations.length === 0) return map;
    const index = indexContent(content);
    const starts = headings.map((id) => ({ id, from: index.starts[index.places.get(id) ?? -1] ?? Infinity }));
    for (const annotation of annotations) {
      const from = !annotation.resolved && annotation.comments?.length ? places.get(annotation.id)?.from : undefined;
      const owner = from === undefined ? undefined : starts.findLast((start) => start.from <= from)?.id;
      if (owner !== undefined) map.set(owner, (map.get(owner) ?? 0) + 1);
    }
    return map;
  }, [content, annotations, places, headings]);

  /* ---------- 改字号、换翻阅方式之后，仍停在刚才那一段 ---------- */

  const stay = useRef<{ leaf: string; top: number; flows: boolean }>(undefined);
  const changePreferences = (next: ReadingPreferences) => {
    const leaf = text.current && visibleLeaf(text.current);
    // 还停在篇首时不用找回来，否则会把标题滚走
    if (text.current && leaf && leaf !== leafElements(text.current)[0]) {
      stay.current = { leaf: leaf.getAttribute(LEAF) ?? "", top: leaf.getBoundingClientRect().top - viewOf(scrollerOf(text.current)).top, flows: !paged && next.mode === "scroll" };
    }
    setPreferences(next);
  };
  useLayoutEffect(() => {
    const kept = stay.current;
    stay.current = undefined;
    const leaf = kept && text.current ? leafElement(text.current, kept.leaf) : null;
    if (!kept || !leaf) return;
    if (!kept.flows) { reveal(leaf, { align: true, at: 0.04, smooth: false }); return; }
    const scroller = scrollerOf(leaf);
    scroller.scrollTop += leaf.getBoundingClientRect().top - viewOf(scroller).top - kept.top;
  }, [preferences]);

  const goSection = (id: string) => {
    const heading = text.current && leafElement(text.current, id);
    if (!heading) return;
    holdSection(id);
    reveal(heading, { align: true, at: 0.06, flash: true });
  };
  const show = (id: string) => {
    setActive(id);
    // 只有修订视图里才标着建议
    if (view !== "marks" && revisions.some((revision) => revision.id === id)) setView("marks");
    // 已解决的批注要等它重新标出来
    requestAnimationFrame(() => { if (text.current) revealMark(text.current, id, { at: 0.35 }); });
  };
  const closeFind = () => {
    setFinding(false);
    if (panel === "find") setPanel(undefined);
    text.current?.focus({ preventScroll: true });
  };
  const draftBox = () => {
    if (!text.current || !draft) return undefined;
    const place = resolveAnchor(indexElement(text.current), draft.anchor);
    const range = place && rangeOf(text.current, place.spans);
    return range && firstRect(range);
  };
  const endDraft = () => {
    setDraft(undefined);
    // 输入框没了，焦点别掉到页面外面
    requestAnimationFrame(() => { if (!document.activeElement || document.activeElement === document.body) text.current?.focus({ preventScroll: true }); });
  };
  const settle = (result: unknown): unknown => {
    if (result instanceof Promise) return result.then(endDraft);
    endDraft();
    return undefined;
  };
  const write = draft && (draft.kind === "comment"
    ? <section aria-label={words.addComment} className="du-documents-thread" data-active=""><CommentComposer people={people?.filter((person) => person.id !== me?.id)} autoFocus onCancel={endDraft} onSubmit={(said, mentions) => settle(onAnnotate?.({ anchor: draft.anchor, text: said, mentions }))} /></section>
    : <SuggestionComposer anchor={draft.anchor} onCancel={endDraft} onSubmit={(said) => settle(onSuggest?.({ anchor: draft.anchor, ...said }))} />);

  const comment = (anchor: TextAnchor) => { setActive(undefined); setNear(undefined); setDraft({ kind: "comment", anchor }); };
  const commentLeaf = (leaf: string) => {
    if (!text.current) return;
    const index = indexElement(text.current), at = index.places.get(leaf);
    const anchor = at === undefined ? undefined : anchorAt(index, index.starts[at], index.starts[at] + index.leaves[at].text.length);
    if (anchor) comment(anchor);
  };
  const pointNear = (event: PointerEvent<HTMLDivElement>) => {
    const leaf = event.target instanceof Element ? event.target.closest<HTMLElement>(`[${LEAF}]`) : null, id = leaf?.getAttribute(LEAF);
    if (leaf && id && id !== near?.leaf && leaf.textContent?.trim()) setNear({ leaf: id, top: leaf.getBoundingClientRect().top - event.currentTarget.getBoundingClientRect().top });
  };

  /* ---------- 旁注 ---------- */

  const handlers: CommentHandlers = { ...comments, onShow: show };
  const cardOf = (id: string): ReactNode => {
    const annotation = annotations.find((item) => item.id === id);
    if (annotation) return <CommentThread annotation={annotation} me={me?.id} people={people} current={active === id} onCurrentChange={setActive} {...handlers} />;
    const revision = revisions.find((item) => item.id === id);
    return revision && (revision.state ?? "open") === "open" ? <RevisionCard revision={revision} current={active === id} onCurrentChange={setActive} onAccept={review.onAccept} onReject={review.onReject} onUndo={review.onUndo} /> : null;
  };
  const notes: MarginNote[] = !beside ? [] : [
    ...annotations.filter((annotation) => places.has(annotation.id) && (annotation.id === active || (!annotation.resolved && (annotation.comments?.length ?? 0) > 0))).map((annotation) => annotation.id),
    ...(view === "marks" ? pending.map((revision) => revision.id) : []),
  ].sort((a, b) => (places.get(a)?.from ?? 0) - (places.get(b)?.from ?? 0)).map((id) => ({ id, content: cardOf(id) }));
  if (beside && draft) {
    const from = content ? resolveAnchor(indexContent(content), draft.anchor)?.from ?? 0 : 0;
    const at = notes.findIndex((note) => (places.get(note.id)?.from ?? 0) > from);
    notes.splice(at < 0 ? notes.length : at, 0, { id: DRAFT, content: write, locate: () => draftBox()?.top });
  }
  const hasMargin = beside && notes.length > 0;
  const floating = !beside && active !== undefined && !draft && panel !== "comments" ? cardOf(active) : null;

  const pressMark = (id: string | undefined) => {
    const byKey = id !== undefined && (document.activeElement?.matches("[data-du-mark]:focus-visible") ?? false);
    setKeyed(byKey);
    setActive(id);
    if (id !== undefined && byKey && beside) requestAnimationFrame(() => root.current?.querySelector<HTMLElement>(`[data-note="${CSS.escape(id)}"] > *`)?.focus({ preventScroll: true }));
  };
  const leaveMark = () => {
    const mark = active !== undefined && document.activeElement?.closest("[data-note]") ? text.current?.querySelector<HTMLElement>(`[data-du-mark~="${CSS.escape(active)}"]`) : null;
    setActive(undefined);
    mark?.focus({ preventScroll: true });
  };

  /* ---------- 快捷键 ---------- */

  const openFind = () => {
    setFinding(true);
    requestAnimationFrame(() => root.current?.querySelector<HTMLInputElement>(".du-documents-find input")?.select());
  };
  const step = (by: 1 | -1) => {
    const list = (view === "marks" && pending.length > 0 ? pending : [...talking].sort((a, b) => (places.get(a.id)?.from ?? 0) - (places.get(b.id)?.from ?? 0))).filter((item) => places.has(item.id));
    if (list.length === 0) return;
    const at = list.findIndex((item) => item.id === active);
    show(list[at < 0 ? (by > 0 ? 0 : list.length - 1) : (at + by + list.length) % list.length].id);
  };
  const onKey = useLatest((event: KeyboardEvent) => {
    if (event.defaultPrevented || isComposing(event) || !ready) return;
    if (shortcuts === "inside" && !(event.target instanceof Node && root.current?.contains(event.target))) return;
    const typing = event.target instanceof Element && event.target.closest("input, textarea, [contenteditable]") !== null;
    if (commandKey(event) && !event.altKey) {
      const key = event.key.toLowerCase();
      if (key === "f" && !event.shiftKey) openFind();
      else if (key === "g" && finding) (event.shiftKey ? find.previous : find.next)();
      else if (key === "=" || key === "+") changePreferences({ ...preferences, scale: stepText(preferences.scale, 1) });
      else if (key === "-") changePreferences({ ...preferences, scale: stepText(preferences.scale, -1) });
      else if (key === "0") changePreferences({ ...preferences, scale: 1 });
      else return;
    } else if (event.key === "F3") {
      if (!finding) openFind();
      else (event.shiftKey ? find.previous : find.next)();
    } else if (event.altKey && !typing && (event.key === "ArrowDown" || event.key === "ArrowUp")) step(event.key === "ArrowDown" ? 1 : -1);
    else if (event.key === "Escape" && !typing) {
      if (finding) closeFind();
      else if (active !== undefined) leaveMark();
      else if (panel) setPanel(undefined);
      else return;
    } else return;
    event.preventDefault();
  });
  useEffect(() => {
    const listener = (event: KeyboardEvent) => { onKey(event); };
    document.addEventListener("keydown", listener);
    return () => document.removeEventListener("keydown", listener);
  }, [onKey]);

  /* ---------- 画出来 ---------- */

  const reads = ready && content ? (
    <Article ref={text} tabIndex={-1} {...options} content={given ?? content} sources={sources} annotations={annotations} revisions={revisions} revisionView={view}
      currentMark={active} onCurrentMarkChange={pressMark} before={header}
      scale={preferences.scale} measure={preferences.measure} typeface={preferences.typeface} leading={preferences.leading} indent={preferences.indent} justify={preferences.justify} />
  ) : null;
  const layoutKey = [preferences.scale, preferences.measure, preferences.typeface, preferences.leading, preferences.indent, preferences.justify].join("|");

  return (
    <section ref={outer} aria-label={typeof title === "string" ? title : undefined} {...rest} className={cx("du-documents-reader", className)} data-room={room} data-mode={preferences.mode} data-over={width < 900 || undefined}>
      <header className="du-documents-reader-bar">
        {leading}
        {ready && room === "wide" && !paged && outline.length > 0 && <IconButton size="sm" icon="panelLeft" label={words.outline} pressed={outlined} onClick={() => setOutlined(!outlined)} />}
        <div className="du-documents-reader-title">{title}</div>
        {ready && (
          <>
            <IconButton size="sm" icon="search" label={words.find} shortcut="mod+f" pressed={finding} onClick={() => (finding ? closeFind() : openFind())} />
            <IconButton ref={settingsButton} size="sm" icon="text" label={words.reading} aria-haspopup="dialog" aria-expanded={settings} onClick={() => setSettings(!settings)} />
            {(onAnnotate || annotations.length > 0) && (
              <IconButton size="sm" icon="chat" label={words.comments} badge={talking.length} pressed={panel === "comments"} onClick={() => setPanel(panel === "comments" ? undefined : "comments")} />
            )}
          </>
        )}
        {actions}
      </header>
      {ready && !paged && <ReadingProgress root={text} version={layoutKey} />}
      {ready && revisions.length > 0 && (
        <RevisionBar className="du-documents-reader-review" revisions={revisions} places={places} current={active} onSelect={show} view={view} onViewChange={setView} onAcceptAll={review.onAcceptAll} onRejectAll={review.onRejectAll} />
      )}
      <div className="du-documents-reader-main">
        {ready && !paged && room === "wide" && outlined && outline.length > 0 && (
          <aside className="du-documents-reader-outline">
            <DocumentOutline items={outline} current={section} numbers={numbers} onSelect={goSection} filterable={headings.length > 12} note={(id) => counts.get(id)} />
          </aside>
        )}
        <div className="du-documents-reader-stage">
          {ready && outline.length > 0 && room !== "narrow" && (paged || room === "mid" || !outlined) && <OutlineRail className="du-documents-reader-rail" items={outline} current={section} numbers={numbers} onSelect={goSection} />}
          {finding && ready && <FindBar className="du-documents-reader-find" find={find} onClose={closeFind} list={panel === "find"} onListChange={(open) => setPanel(open ? "find" : undefined)} />}
          {paged && reads ? (
            <div className="du-documents-reader-paged">{notice}<PagedArticle version={layoutKey}>{reads}</PagedArticle></div>
          ) : (
            <div className="du-documents-reader-scroll">
              {notice && <div className="du-documents-reader-notice">{notice}</div>}
              <div className="du-documents-reader-page" data-margin={hasMargin || undefined}>
                <div className="du-documents-reader-text" onPointerOver={onAnnotate && ready ? pointNear : undefined} onPointerLeave={() => setNear(undefined)}>
                  {near && !draft && room !== "narrow" && <IconButton size="xs" icon="chat" label={words.commentParagraph} className="du-documents-reader-near" style={{ top: near.top }} onClick={() => commentLeaf(near.leaf)} />}
                  {state || (content === undefined ? <DocumentSkeleton /> : empty ? <>{header}<DocumentState kind="empty" /></> : reads)}
                </div>
                {hasMargin && <MarginNotes notes={notes} root={text} current={draft ? DRAFT : active} version={`${layoutKey}|${view}|${width}`} />}
              </div>
            </div>
          )}
          {ready && !paged && <BackToTop className="du-documents-reader-top" root={text} version={layoutKey} />}
        </div>
        {ready && panel && (
          <aside className="du-documents-reader-panel" aria-label={panel === "find" ? words.findResults : words.comments}>
            <header><strong>{panel === "find" ? words.findResults : words.comments}</strong><IconButton size="xs" icon="close" label={common.close} hint={false} onClick={() => setPanel(undefined)} /></header>
            {panel === "find"
              ? <FindResults find={find} />
              : <CommentPanel annotations={annotations} places={places} me={me?.id} people={people} current={active} onCurrentChange={(id) => (places.has(id) ? show(id) : setActive(id))} {...handlers} />}
          </aside>
        )}
      </div>
      {ready && (
        <SelectionToolbar root={text} enabled={draft === undefined} actions={selectionActions} onQuote={onQuote}
          onHighlight={onAnnotate && ((selection, tone) => { void onAnnotate({ anchor: selection.anchor, tone }); })}
          onComment={onAnnotate && ((selection) => comment(selection.anchor))}
          onSuggest={onSuggest && view === "marks" ? (selection) => { setActive(undefined); setDraft({ kind: "suggest", anchor: selection.anchor }); } : undefined} />
      )}
      {settings && ready && (
        <Popup role="dialog" aria-label={words.reading} anchor={settingsButton.current} align="end" takeFocus onClose={() => setSettings(false)}>
          <ReadingSettings value={preferences} onChange={changePreferences} />
        </Popup>
      )}
      {!beside && draft && (
        <Popup key="draft" role="dialog" aria-label={draft.kind === "comment" ? words.addComment : words.suggest} anchor={draftBox} within={text.current} stay takeFocus onClose={endDraft} className="du-documents-reader-card">{write}</Popup>
      )}
      {floating && active !== undefined && (
        <Popup key={active} role="dialog" aria-label={words.comments} within={text.current} align="start" takeFocus={keyed} onClose={() => setActive(undefined)} className="du-documents-reader-card"
          anchor={() => { const mark = text.current?.querySelector(`[data-du-mark~="${CSS.escape(active)}"]`); return mark ? firstRect(mark) : undefined; }}>
          {floating}
        </Popup>
      )}
    </section>
  );
}
