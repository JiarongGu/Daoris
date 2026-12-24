import { useEffect, useLayoutEffect, useMemo, useRef, useState, type ReactNode } from "react";
import { formatRanges } from "@daoris/ui/developer";
import { Loading } from "@daoris/ui/foundation";
import { ChangeCount, ReadingHead, Shelf, ShelfSplit, type ShelfAct } from "@daoris/ui/outputs";
import type { CopyItem, CopyPage, Row } from "../gen/views.ts";
import { baseName, folderOf, inspect, picture, wasGiven, whole, type Ask } from "../core/files.ts";
import { overview, tally, type Index } from "../core/outputs.ts";
import { locationOf } from "../core/overview.ts";
import { controls } from "../core/press.ts";
import { useQuery } from "../core/query.ts";
import { useSource } from "../core/source.ts";
import type { Pane, Store } from "../core/store.ts";
import { instant, label, ui } from "../core/translate.ts";
import { Box } from "../atoms/box.tsx";
import { Button } from "../atoms/button.tsx";
import { DiffView, type Send } from "../atoms/diff.tsx";
import { ApplicationLink } from "../atoms/document.tsx";
import { Field } from "../atoms/field.tsx";
import { size } from "../atoms/size.ts";
import { Paragraph, Text } from "../atoms/text.tsx";
import { Time } from "../atoms/time.tsx";
import { Facts, Fold } from "../molecules/facts.tsx";
import { Feedback } from "../molecules/press.tsx";
import { Document, forms, isDocument, paperOf } from "../molecules/paper.tsx";
import { Head, Reader, Refused, takes, type Headed, type Way } from "../molecules/reader.tsx";
import { Segments } from "../molecules/tabs.tsx";
import { memoryOf, opens, placeOf, whence, type Desk } from "./desk.ts";
import { changeLine } from "./listed.ts";
import { stepsOf } from "./peek.ts";

// A line this deep opens a little above itself. Nearer ones are read from the top, with everything before them in place.
const deep = 2000, above = 60;

/// One reading of the conversation's folder. A list turns its pages and a text grows as it is read. It is read again when `moved` says the agent
/// wrote there and when the person comes back to the window: a text that stayed the same keeps all that has arrived, and one that changed starts
/// over. What comes later belongs to the version it was asked from, so it is refused once that version is gone.
export function useReading(store: Store, session: Row, ask: Ask, moved?: unknown) {
  // Turning a page takes the control that was pressed away with it. The reading itself keeps the focus.
  const hold = useRef<HTMLElement>(null);
  const [query, change] = useState<{ trail: number[]; stamp?: string }>({ trail: [0] });
  const offset = query.trail.at(-1)!;
  const { mode, path, line, observation } = ask;
  const first = line && line > deep ? line - above : undefined;
  const again = useMemo(() => ({}), [query, moved]);
  const read = (offset: number, stamp?: string, line?: number) => inspect(store.actions, session, { mode, path, line, observation, offset, stamp });
  const result = useQuery(() => read(offset, query.stamp, offset ? undefined : first),
    [store, session.id, store.read().status?.stream, mode, path, first, observation, query.trail], { revalidate: again });
  const { page, readAt, warning } = result ?? {};
  const source = useSource(page, read);
  // A new first page can arrive while Retry has focus, even before its click. Its removal then leaves the keyboard on the body.
  const failed = !!(result?.refusal || source.refusal), wasFailed = useRef(false);
  useLayoutEffect(() => {
    if (wasFailed.current && !failed && document.activeElement === document.body) hold.current?.focus({ preventScroll: true });
    wasFailed.current = failed;
  }, [failed]);
  const stamp = query.stamp ?? page?.stamp;
  const paged = query.trail.length > 1;
  useEffect(() => {
    if (!result) return;
    const validate = () => change({ trail: query.trail, stamp: paged ? stamp : undefined });
    window.addEventListener("focus", validate);
    return () => window.removeEventListener("focus", validate);
  }, [query, result, stamp, paged]);
  const turn = (trail: number[], stamp?: string) => { hold.current?.focus(); change({ trail, stamp }); };
  const next = page?.items ? page.next : undefined;
  return {
    hold, page, readAt, warning, first, text: source.text, more: source.more, growing: source.loading, stopped: source.refusal,
    loading: !result, refusal: result?.refusal,
    ended: page?.text !== undefined && !source.more && !source.loading && !source.refusal,
    refresh: () => { source.restart(); turn([0]); },
    previous: paged ? () => turn(query.trail.slice(0, -1), stamp) : undefined,
    next: next == null ? undefined : () => turn([...query.trail, next], stamp),
  };
}
type Reading = ReturnType<typeof useReading>;

function Pages({ reading }: { reading: Reading }) {
  return (reading.previous || reading.next) && <Box layout="toolbar">
    {reading.previous && <Button onClick={reading.previous}>{ui("map.previous")}</Button>}
    {reading.next && <Button onClick={reading.next}>{ui("map.next")}</Button>}
  </Box>;
}

function Provenance({ page, readAt }: { page: CopyPage; readAt?: string }) {
  return <Fold summary={ui("show.details")}><Facts items={[
    [ui("inspect.snapshot"), readAt && <Time iso={readAt} />],
    [ui("inspect.modified"), page.modified && <Time iso={page.modified} />],
    [ui("inspect.bytes"), page.bytes],
    [ui("inspect.base"), page.base], [ui("candidate"), page.candidate],
    [ui("tasks.branch"), page.destination && page.destination + " · " + page.head],
  ]} /></Fold>;
}

// The lines a person picked go to the agent under the name of the file. Lines of the file itself say which they are, and lines of a patch carry
// their own signs.
const useSend = (store: Store, session: Row, path: string, numbered = false): Send | undefined =>
  controls(session, store.read().status?.asks).composer.includes("send") ? {
    label: ui("inspect.send"), disabled: store.actions.busy(session.id, "send"),
    run: (text, lines) => void store.actions.sendLines(session, numbered ? path + "#" + formatRanges(lines) : path, text),
  } : undefined;

/// The folder a conversation works in, and any file of it. `written` is the last time the agent is known to have written the open one.
export function Files({ store, pane, subject, visit, written }: Desk & { written?: number }) {
  const path = pane.path ?? "", [typing, type] = useState<string>();
  const open = (to: string, at?: string) => store.choosePane({ tab: "file", path: to || undefined, at });
  const root = locationOf(subject).at?.name || ui("folder"), parts = path.split("/").filter(Boolean), above = folderOf(path);
  const crumbs = [{ id: "", label: root, onSelect: () => open("") },
    ...parts.map((part, i) => { const id = parts.slice(0, i + 1).join("/"); return { id, label: part, onSelect: () => open(id) }; })];
  return <Box layout="stack">
    {typing !== undefined && <Box data-escape="" onKeyDown={event => {
      if (event.key !== "Escape" || event.nativeEvent.isComposing || event.keyCode === 229) return;
      event.preventDefault();
      event.stopPropagation();
      type(undefined);
    }}><Field label={ui("inspect.path")} value={typing} edit={type} submit={() => { type(undefined); open(typing.trim().replaceAll("\\", "/")); }} /></Box>}
    <Opened store={store} pane={pane} subject={subject} visit={visit} path={path} written={written} crumbs={crumbs}
      back={wasGiven(path) ? { label: ui("inspect.artifacts"), onBack: () => store.choosePane({ tab: "artifacts" }) } : { label: baseName(above) || root, onBack: () => open(above, path) }}
      also={[{ id: "goTo", icon: "enter", label: ui("desk.goTo"), run: () => type(path) }]} />
  </Box>;
}

// A path is taken for a folder until it is read when its name ends in nothing, so walking down folders keeps their line on top.
const namesFolder = (path: string) => !/[^./][^/]*\.[^./]+$/.test(path);

/// What stands at one place: a file laid out for its kind, or a list of what a folder holds. `labelled` is a file something else on the page already names.
export function Opened({ store, pane, choose = store.choosePane, subject, visit, path, saveAs = path, written, back, steps, labelled, note, source, crumbs, also = [] }: Desk & {
  path: string; saveAs?: string; written?: number; labelled?: boolean; back?: Way; steps?: Headed["steps"]; /** What to say of it instead of its time and size. */ note?: ReactNode; /** The way to the line it came from. */ source?: ShelfAct;
  crumbs?: { id: string; label: string; onSelect: () => void }[]; also?: ShelfAct[];
}) {
  const { observation, line } = pane;
  const reading = useReading(store, subject, { mode: isDocument(path) ? "save" : picture(path) ? "preview" : "file", path, line, observation: observation?.toString() }, written);
  const { page, readAt, refusal, text, first } = reading;
  // Only a whole text can be set beside another. The start of one would call the rest of it removed.
  const complete = reading.ended && !first;
  const send = useSend(store, subject, path, true);
  const open = (path: string) => choose({ tab: "file", path });
  const shelf = subject.id + "\n" + path;
  const stamp = page?.stamp;
  useEffect(() => {
    if (text !== undefined && stamp && readAt && complete) store.shelf.keep(shelf, { key: stamp, at: readAt, text });
  }, [store, shelf, stamp, text, readAt, complete]);
  const earlier = store.shelf.of(shelf).filter(({ key }) => key !== stamp).toReversed();
  const since = pane.against || !complete ? undefined : earlier[0];
  const file: Ask = { mode: "file", path };
  const paper = useMemo(() => complete && text !== undefined ? paperOf(path, text) : undefined, [path, text, complete]);
  const missing = line !== undefined && reading.ended && (first ?? 1) + text!.split("\n").length <= line;
  const base = pane.against === "base", listed = !pane.from;
  const links = !page?.items && text ? [...new Set(/\.(log|txt)$|(^|\/)[^.]+$/i.test(path) ? text.match(/https?:\/\/[^\s<>"')]+/gi) : [])].slice(0, 10) : [];
  const again: ShelfAct = { id: "refresh", icon: "refresh", label: ui("press.refresh"), run: reading.refresh }, more = [again, ...placeOf(store, subject, path, listed), ...also];
  const save = () => whole(store.actions, subject, { mode: "save", path }), folder = page ? !!page.items : namesFolder(path);
  const heading = (acts: Headed["acts"], detail = note) => <Head name={path} back={back} steps={steps} bare={labelled} acts={acts} note={detail} />;
  const folderHead = () => crumbs ? <ReadingHead name={baseName(path)} crumbs={crumbs} acts={[...also.map(act => ({ ...act, pinned: true })), again]} /> : heading([again]);
  // A format the window cannot draw can still be taken as it is.
  const taken = refusal && ["inspect.binary", "inspect.large"].includes(refusal.words.key) && store.read().rows.has(subject.id) ? takes({ store, visit, name: saveAs, file: save }) : [];
  return <Box layout="stack" padding={labelled ? "regular" : undefined} reference={reading.hold} tabIndex={-1}>
    {reading.loading ? <>{folder ? folderHead() : heading(more)}<Loading label={ui("loading")} /></>
      : refusal ? <>{folder ? folderHead() : heading([...taken, ...more])}<Refused refusal={refusal} retry={reading.refresh}>
        {reading.previous && <Button onClick={reading.previous}>{ui("map.previous")}</Button>}
        {first && <Button onClick={() => choose({ ...pane, line: undefined })}>{ui("code.start")}</Button>}
      </Refused></>
      : page?.items ? <>
        {folderHead()}
        <Shelf key={path} label={baseName(path) || ui("inspect.file")} current={pane.at} empty={ui("inspect.empty")} groups={[{ id: "folder", most: Infinity, items: page.items.map(item => ({
          id: item.path, name: baseName(item.path), title: item.path, icon: item.folder ? "folderOpen" : undefined, bytes: item.folder ? undefined : item.bytes,
          acts: item.folder ? undefined : placeOf(store, subject, item.path, true), onOpen: () => open(item.path) })) }]} />
        <Pages reading={reading} />
      </>
      : page && isDocument(path) ? <Document key={path} store={store} visit={visit} name={path} saveAs={saveAs} bytes={page.bytes} line={stamp}
        head={acts => heading([source, ...acts, ...more], note)}
        file={watch => whole(store.actions, subject, { mode: "save", path }, page, watch)} />
      : page && <Reader name={path} back={back} steps={steps} bare={labelled} store={store} pane={pane} choose={choose} text={text} image={page.image} complete={page.image !== undefined || complete} line={line} source={source}
        rest={{ first, more: reading.more, loading: reading.growing, send }}
        note={note ?? <Text tone="caption">{page.modified && <><Time brief iso={page.modified} /> · </>}{page.bytes !== undefined && size(page.bytes)}</Text>}
        others={!complete ? [] : earlier.map(({ key, at, text }) => ({ key, name: ui("desk.readAt", { time: instant(at!) }), text }))}
        more={page.candidate ? [{ key: "base", name: ui("desk.base") }] : []}
        patch={base && page.candidate ? <Patch store={store} choose={choose} session={subject} path={path} moved={written} /> : undefined}
        follow={address => opens({ store, pane, choose }, address, path)}
        acts={[...takes({ store, visit, name: saveAs, file: save, text: page.image ? undefined : () => whole(store.actions, subject, file, first ? undefined : page) }),
          ...paper ? forms(saveAs, paper) : [], ...more]}>
        <Feedback actions={store.actions} row={subject.id} names={["send"]} />
        {reading.stopped && <Refused refusal={reading.stopped} retry={reading.refresh} />}
        {missing && <Text tone="attention">{ui("inspect.line")}</Text>}
        {since && text !== undefined && since.text !== text && <Box layout="toolbar" role="status">
          <Text tone="muted">{ui("desk.changedSince", { time: instant(since.at!) })}</Text>
          <Button variant="ghost" onClick={() => choose({ ...pane, against: since.key })}>{ui("desk.seeChange")}</Button>
        </Box>}
        {!since && reading.warning && <Text tone="muted">{label(reading.warning)}</Text>}
        {first && <Box layout="toolbar"><Button onClick={() => choose({ ...pane, line: undefined })}>{ui("code.start")}</Button></Box>}
      </Reader>}
    {links.map(link => <ApplicationLink key={link} address={link} />)}
    {page && !page.items && <Provenance page={page} readAt={readAt} />}
  </Box>;
}

function Patch({ store, choose = store.choosePane, session, path, committed, moved }: { store: Store; choose?: Desk["choose"]; session: Row; path: string; committed?: boolean; moved?: unknown }) {
  const reading = useReading(store, session, { mode: committed ? "committed" : "changes", path }, moved);
  const send = useSend(store, session, path);
  const { page, refusal, text } = reading;
  return <Box layout="stack" reference={reading.hold} tabIndex={-1}>
    {reading.loading ? <Loading label={ui("loading")} />
      // A file nobody changed has no patch to show, which is an answer and not a failure.
      : refusal?.words.key === "inspect.missing" ? <Paragraph tone="soft">{ui("desk.same")}</Paragraph>
      : refusal ? <Refused refusal={refusal} retry={reading.refresh} /> : page && text !== undefined && <>
        <Feedback actions={store.actions} row={session.id} names={["send"]} />
        {reading.stopped && <Refused refusal={reading.stopped} retry={reading.refresh} />}
        <DiffView patch={text} path={path} more={reading.more} loading={reading.growing} send={send}
          open={(_, line) => choose({ tab: "file", path, line })} />
        <Provenance page={page} />
      </>}
  </Box>;
}

/// What changed in one file, with how much, the way to the file itself and the way to the turns that wrote it. A change nobody here reported says so,
/// because someone else may have made it.
export function Change({ store, pane, subject, written, back, steps, source, item, unreported }: Omit<Desk, "visit"> & {
  written?: number; back: Way; steps?: Headed["steps"]; source?: ShelfAct; /** The line it has in the list of changes. */ item?: CopyItem; unreported?: boolean;
}) {
  const path = pane.path!, { committed } = pane, folder = folderOf(path);
  return <Box layout="stack">
    <Head name={path} back={back} steps={steps} note={(folder || item) && <>
      {folder && <Text tone="caption">{folder}</Text>} {item && <ChangeCount added={item.added ?? 0} removed={item.removed ?? 0} />}
    </>} acts={[
      source,
      { id: "file", icon: "file", label: ui("desk.openFile"), pinned: true, run: () => store.choosePane({ tab: "file", path, committed, from: pane.from ?? "changes" }) },
      ...placeOf(store, subject, path)]} />
    {unreported && <Text tone="muted">{ui("desk.unreported")}</Text>}
    <Patch key={path + committed} store={store} session={subject} path={path} committed={committed} moved={written} />
  </Box>;
}

type Shown = Desk & { index?: Index; written: (path?: string) => number | undefined };

/// Everything that differs from where the work began, file by file, with the one that is open beside the list or in its place. What this conversation
/// reported writing leads, and what it did not stands apart.
export function Changes({ store, pane, subject, visit, index, written }: Shown) {
  // What is committed alone is another list, with pages and a version of its own.
  return <Changed key={subject.id + "/" + !!pane.committed} store={store} pane={pane} subject={subject} visit={visit} index={index} written={written} />;
}

function Changed({ store, pane, subject, visit, index, written }: Shown) {
  const { path, committed } = pane, show = (to: Partial<Pane>) => store.choosePane({ tab: "changes", committed, ...to });
  const reading = useReading(store, subject, { mode: committed ? "committed" : "changes", path: "" }, written()), { page, refusal, readAt } = reading;
  const items: CopyItem[] = page?.items ?? [], { files, others } = overview(index?.artifacts ?? [], items), mine = files.filter(({ changed }) => changed);
  const order = [...mine, ...others].map(({ path }) => path), from = files.find(file => file.path === path)?.times, complete = !reading.next && !reading.previous;
  const line = (item: CopyItem, times?: typeof files[number]["times"]) => changeLine({ store, subject, visit }, item, { committed }, times);
  const all = complete ? tally(items) : undefined, back: Way = { label: ui("inspect.changes"), onBack: () => show({}) };
  const list = <Box data-page-slot="" layout="stack" reference={reading.hold} tabIndex={-1}>
    <Box layout="split">
      <Segments label={ui("inspect.changes")} options={["working", "committed"]} display={which => ui(which === "working" ? "inspect.working" : "inspect.committed")}
        value={committed ? "committed" : "working"} choose={which => store.choosePane({ tab: "changes", committed: which === "committed" || undefined })} />
      <Box layout="toolbar">{all && <ChangeCount added={all.added} removed={all.removed} />}<Button variant="ghost" onClick={reading.refresh}>{ui("press.refresh")}</Button></Box>
    </Box>
    {reading.loading ? <Shelf label={ui("inspect.changes")} groups={[]} waiting />
      // Work without version control has no beginning to compare with. What it made is still all there.
      : refusal ? <Refused refusal={refusal} retry={reading.refresh}>
        <Button onClick={() => store.choosePane({ tab: "artifacts" })}>{ui("inspect.artifacts")}</Button>
      </Refused> : page && <>
        <Shelf label={ui("inspect.changes")} current={path && "path/" + path} empty={ui("inspect.clean")} groups={[
          { id: "mine", title: ui("desk.mine"), most: 20, stat: complete ? tally(mine.map(({ changed }) => changed)) : undefined, items: mine.map(({ changed, times }) => line(changed!, times)) },
          { id: "others", title: mine.length ? ui("desk.alsoChanged") : undefined, most: 20, stat: complete ? tally(others) : undefined, items: others.map(item => line(item)) }]} />
        <Pages reading={reading} />
        <Provenance page={page} readAt={readAt} />
      </>}
  </Box>;
  return <ShelfSplit memory={memoryOf(store, subject, committed ? "committed" : "changes")} fresh={pane.line !== undefined} list={list} reading={path ? pane.tab + "/" + path : undefined} label={path ? baseName(path) : ui("inspect.changes")}>
    {path && <Box data-page-slot="">{pane.tab === "file"
      ? <Opened key={path + "#" + pane.line} store={store} pane={pane} subject={subject} visit={visit} path={path} written={written(path)} back={back} source={whence({ subject, visit }, from)} />
      : <Change store={store} pane={pane} subject={subject} written={written(path)} back={back} source={whence({ subject, visit }, from)} item={items.find(item => item.path === path)}
        unreported={!!index && !index.more && !index.refusal && !from} steps={stepsOf(order, path, path => show({ path }))} />}</Box>}
  </ShelfSplit>;
}
