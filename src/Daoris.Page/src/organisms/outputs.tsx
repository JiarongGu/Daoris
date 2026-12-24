import { Loading } from "@daoris/ui/foundation";
import { leadingPeeks, ReadingHead, Shelf, ShelfSplit, type ShelfGroup } from "@daoris/ui/outputs";
import type { BoardFile, CopyItem, PaneArtifact, PaneMaterial, Refusal, Row } from "../gen/views.ts";
import { baseName, draftName, fileName, keptAt, whole, type Ask } from "../core/files.ts";
import { drafts, materialsOf, overview, tally, taskMaterials, useHanded, type Handed, type Index, type Version, type Written } from "../core/outputs.ts";
import { useQuery } from "../core/query.ts";
import { elsewhere, originOf, returnedParts } from "../core/handing.ts";
import type { Pane } from "../core/store.ts";
import { instant, label, say, ui } from "../core/translate.ts";
import { Box } from "../atoms/box.tsx";
import { Button } from "../atoms/button.tsx";
import { Choice } from "../atoms/field.tsx";
import { size } from "../atoms/size.ts";
import { Paragraph, Text } from "../atoms/text.tsx";
import { Time } from "../atoms/time.tsx";
import { Reader, Refused, takes, type Way } from "../molecules/reader.tsx";
import { memoryOf, opens, wayTo, whence, type Desk } from "./desk.ts";
import { Change, Opened, useReading } from "./files.tsx";
import { cameOf, changeLine, fileLine, handedLine, icons, inPart, keptLine, kindWords, openFile, openResult, replies, resultLine, waysOf, type Listing } from "./listed.ts";
import { inOrder, stepsOf } from "./peek.ts";

// Where lists get long enough for looking to be quicker than reading. A result takes two lines in a narrow column, so that is sooner than for bare names.
const findAt = 9;

const ofPart = ({ tab, path }: Pane) => tab === "artifacts" && path?.startsWith("task/") ? path : undefined;
/// What the open thing is called. One of several files of a name is called by where it is from too.
const calledIn = (desk: Listing, pane: Pane) => replies(desk).items.find(({ id }) => id === ofPart(pane))?.title;

// The list can be entirely behind the open result. Its own heading and the copy taken away must identify an earlier version.
function resultCopy(row: Row, name: string) {
  const result = row.task?.result, written = result?.number;
  if (!result?.overtaken) return { written, saveAs: name, note: undefined };
  const draft = ui("desk.draft", { number: String(written) });
  const saveAs = draftName(name, written);
  return { written, saveAs, note: <Text tone="wait">{draft} · {say(result.overtaken)}</Text> };
}

/// One thing a part handed back, read where it was found. A file is read from the part that has it, however many others there are of its name.
function Returned({ store, pane, subject, visit, back }: Desk & { back: Way }) {
  const { rows } = store.read(), parts = returnedParts(rows, subject), path = pane.path!, desk = { store, subject, visit };
  const part = parts.find(({ id }) => path === id || path.startsWith(id + "/file/")), { text, files } = part?.task?.result ?? {}, name = part && path !== part.id ? path.slice(inPart(part, "").length) : undefined;
  const { peeks, items } = replies(desk), { cards, rows: lines } = leadingPeeks(items, peeks), steps = stepsOf([...cards, ...lines].map(({ id }) => id), path, path => store.choosePane({ tab: "artifacts", path }));
  if (!part || (name === undefined ? !text : !files?.some(file => file.name === name))) return <Box layout="stack">
    <ReadingHead name={baseName(path)} back={back} /><Paragraph tone="soft">{ui("inspect.missing")}</Paragraph>
  </Box>;
  const from = originOf(parts, part, subject), place = elsewhere(part, subject), title = part.text ?? part.id, [source, task] = waysOf(desk, part, name), follow = (to: string) => store.choosePane({ tab: "artifacts", path: inPart(part, to) });
  const copy = resultCopy(part, name ?? fileName(title, ".md"));
  if (name === undefined) return <Reader store={store} pane={pane} back={back} steps={steps} name={copy.saveAs} title={title} text={text} breaks source={source}
    note={copy.note ?? <Text tone="caption">{place && place + " · "}<Time brief iso={part.at} /></Text>}
    follow={address => files?.some(({ name }) => name === address) ? () => follow(address) : undefined}
    acts={[...takes({ store, visit, name: copy.saveAs, text: async () => ({ text }) }), task]} />;
  // How it is read is told to the reader by the file's own name, and kept here by the part's.
  return <Opened store={store} pane={{ ...pane, tab: "file", path: name, from: "artifacts" }} subject={part} visit={visit} path={name} written={copy.written} saveAs={copy.saveAs} back={back} steps={steps} source={source}
    note={copy.note ?? <Text tone="caption">{from} · {size(files!.find(file => file.name === name)!.bytes)}</Text>} also={task && [task]}
    choose={to => to.path === name ? store.choosePane({ ...to, tab: "artifacts", path, from: undefined }) : to.path && follow(to.path)} />;
}

const given = (desk: Listing, files: readonly Handed[]): ShelfGroup => ({ id: "handed", title: ui("desk.handed"), items: files.map(file => handedLine(desk, file)) });

/// Everything a conversation has to show, on one page: what it handed back, the files it wrote with what changed in them, and what it was given. The first
/// files that can be looked at show how they begin. What it only read, and what its actions answered, wait in folds, because they explain a result rather
/// than being one.
export function Overview({ store, pane, subject, visit, artifacts, changes = [], materials = [], blocked, rest, earlier }: Desk & {
  artifacts: readonly PaneArtifact[]; changes?: readonly CopyItem[]; materials?: readonly PaneMaterial[];
  /** Why nothing can be said of changes. */ blocked?: Refusal; /** There are more changes than these. */ rest?: boolean; earlier?: () => void;
}) {
  const all = overview(artifacts, changes), { files, others, read, steps } = all, desk = { store, subject, visit }, came = cameOf(desk, all);
  const { path, tab } = pane, shared = new Set([...files, ...others].map(({ path }) => path));
  const current = path === undefined ? undefined : ofPart(pane) ?? (tab === "file" || tab === "changes" ? (shared.has(path) ? "path/" : "read/") + path : tab + "/" + path);
  // A folder without a history has nothing to compare with, which is no trouble. Anything else is said.
  const trouble = blocked && !["inspect.noBase", "inspect.noReservation"].includes(blocked.words.key) ? say(blocked.words) : undefined;
  return <Shelf label={ui("inspect.artifacts")} current={current} findAt={findAt} empty={ui("desk.nothing")} more={earlier && { label: ui("desk.earlier"), onMore: earlier }} groups={[
    { id: "answer", items: came.answer },
    came.parts,
    { id: "files", title: ui("inspect.file"), stat: tally(files.map(({ changed }) => changed)), note: files.length ? trouble : undefined, items: came.files,
      acts: files.length ? [{ id: "browse", icon: "folderOpen", label: ui("desk.browse"), pinned: true, run: () => store.choosePane({ tab: "file" }) }] : [] },
    { id: "patches", title: kindWords("patch"), folded: files.length + others.length > 0, items: came.patches },
    // With more changes than these, a sum would speak for only the first of them.
    { id: "others", title: ui("desk.alsoChanged"), stat: rest ? undefined : tally(others), note: rest ? ui("desk.moreChanges") : files.length ? undefined : trouble,
      acts: others.length ? [{ id: "all", icon: "diff", label: ui("desk.allChanges"), pinned: true, run: () => store.choosePane({ tab: "changes" }) }] : [],
      items: others.map(item => changeLine(desk, item, { from: "artifacts" })) },
    given(desk, materialsOf(materials)),
    { id: "read", title: ui("desk.used"), folded: true, items: read.map(file => fileLine(desk, file as Written)) },
    { id: "steps", title: ui("desk.steps"), folded: true, items: steps.map(step => keptLine(desk, step)) },
  ]} />;
}

/// What came of a conversation, with the thing that is open beside the list or in its place.
export function Outputs({ store, pane, subject, visit, index, earlier, written }: Desk & { index?: Index; earlier: () => void; written: (path?: string) => number | undefined }) {
  const changes = useReading(store, subject, { mode: "changes", path: "" }, written()), handed = useHanded(store, subject), { path, tab } = pane;
  const back: Way = { label: ui("inspect.artifacts"), onBack: () => store.choosePane({ tab: "artifacts" }) };
  const { files, others, read } = overview(index?.artifacts ?? [], changes.page?.items), order = inOrder(files.map(({ path }) => path));
  // One file is written, read or neither, and is followed back to the same turns whether it is open itself or its change is.
  const times = [...files, ...read].find(item => item.path === path)?.times, source = whence({ subject, visit }, times);
  const changed = [...order.filter(path => files.some(file => file.path === path && file.changed)), ...others.map(({ path }) => path)];
  const list = !index ? <Shelf label={ui("inspect.artifacts")} groups={[]} waiting /> : index.refusal ? <Box data-page-slot=""><Refused refusal={index.refusal} /></Box>
    : <Overview store={store} subject={subject} visit={visit} pane={pane} artifacts={index.artifacts} changes={changes.page?.items} blocked={changes.refusal} rest={!!changes.next} materials={handed?.materials} earlier={index.more ? earlier : undefined} />;
  // Code opens at the line that was worked on. Everything else goes on from where it was left.
  return <ShelfSplit key={subject.id} memory={memoryOf(store, subject, "artifacts")} fresh={pane.line !== undefined} list={list} reading={path ? tab + "/" + path : undefined} label={calledIn({ store, subject, visit }, pane) ?? (path ? baseName(path) : ui("inspect.artifacts"))}>
    {path && <Box data-page-slot="">
      {ofPart(pane) ? <Returned key={path} store={store} pane={pane} subject={subject} visit={visit} back={back} />
        : tab === "file" ? <Opened key={path + "#" + pane.line} store={store} subject={subject} visit={visit} pane={pane} path={path} written={written(path)} back={back}
        steps={stepsOf(order, path, to => openFile(store, to, files.find(({ path }) => path === to)?.times[0]))} source={source} />
        : tab === "changes" ? <Change store={store} subject={subject} pane={pane} written={written(path)} back={back} source={source} unreported={!!index && !index.more && !index.refusal && !files.some(file => file.path === path)} item={changes.page?.items?.find(item => item.path === path)}
          steps={stepsOf(changed, path, path => store.choosePane({ tab: "changes", path, from: "artifacts" }))} />
        : tab === "materials" ? handed?.refusal ? <Refused refusal={handed.refusal} /> : handed ? <Given store={store} subject={subject} visit={visit} pane={pane} back={back} files={materialsOf(handed.materials!)} /> : <Loading label={ui("loading")} />
        : <Artifact key={path} store={store} subject={subject} visit={visit} pane={pane} back={back} item={index?.artifacts.find(({ seq }) => String(seq) === path)} kin={index?.artifacts.filter(({ kind }) => kind === "handBack") ?? []} />}
    </Box>}
  </ShelfSplit>;
}

// One output kept in the record. Its words are the record's own, so nothing that happens later changes them.
function Artifact({ store, pane, subject, visit, item, kin, back }: Desk & { item?: PaneArtifact; kin: PaneArtifact[]; back: Way }) {
  const ask: Ask = { mode: "artifact", path: pane.path! };
  const stream = store.read().status?.stream;
  const result = useQuery(() => whole(store.actions, subject, ask), [store, subject.id, pane.path, stream]);
  const other = kin.find(({ seq }) => String(seq) === pane.against && String(seq) !== pane.path);
  const beside = useQuery(() => other && whole(store.actions, subject, { mode: "artifact", path: String(other.seq) }), [store, subject.id, other?.seq, stream]);
  const kind = item?.kind ?? "result";
  // A result kept whole can be a patch, a log or an answer. Only the last is written to be read as an article.
  const name = kind === "handBack" ? fileName(label(subject.title, subject.text) ?? "", ".md")
    : fileName(kindWords(kind) + " " + (item?.turn ?? pane.path), kind === "patch" ? ".diff" : kind === "result" ? ".log" : ".txt");
  if (!result || result.refusal) return <Box layout="stack">
    <ReadingHead name={kindWords(kind)} icon={icons[kind]} back={back} />
    {!result ? <Loading label={ui("loading")} /> : <Refused refusal={result.refusal!}>
      {item && <Button onClick={wayTo({ subject, visit }, item.source).run}>{ui("desk.source")}</Button>}
    </Refused>}
  </Box>;
  return <Reader store={store} pane={pane} back={back} name={name} title={kindWords(kind)} text={result.text} breaks
      note={item && <Text tone="caption">{ui("views.turn", { number: String(item.turn) })} · <Time iso={item.at} /></Text>}
      others={kind !== "handBack" ? [] : kin.filter(({ seq }) => String(seq) !== pane.path).map(({ seq, turn }) => ({
        key: String(seq), name: ui("views.turn", { number: String(turn) }), text: seq === other?.seq ? beside?.text ?? "" : "" }))}
      patch={other && !beside ? <Loading label={ui("loading")} /> : beside?.refusal && <Refused refusal={beside.refusal} />}
      source={item && wayTo({ subject, visit }, item.source)}
      follow={address => opens({ store, pane: { ...pane, from: "artifacts" } }, address)}
      acts={takes({ store, visit, name, text: async () => result })} />;
}

/// A text or a file in all its versions, the newest on show until another is chosen. A text can be read beside any other version of it.
function Versions({ store, pane, visit, subject, name: nameOf, title, back, versions, numbered, breaks }: Desk & {
  name: (version: Version) => string; title?: string; back?: Way; versions: Version[]; numbered: (number: string) => string; breaks?: boolean;
}) {
  const shown = versions.find(({ key }) => key === pane.version) ?? versions[0]!;
  const words = ({ number, at }: Version) => [numbered(String(number)), at && instant(at)].filter(Boolean).join(" · ");
  const which = versions.length > 1 ? <Choice compact label={ui("desk.version")} value={shown.key} options={versions.map(({ key }) => key)}
    display={key => words(versions.find(version => version.key === key)!)}
    edit={version => store.choosePane({ ...pane, version, against: pane.against === version ? undefined : pane.against })} />
    : <Text tone="caption">{words(shown)}</Text>;
  const note = <>{which}{shown.overtaken && <Text tone="wait">{say(shown.overtaken)}</Text>}</>, name = nameOf(shown);
  const source = shown.source ? wayTo({ subject, visit }, shown.source) : undefined;
  if (shown.file) return <Opened key={shown.file.path} store={store} pane={pane} subject={subject} visit={visit} path={keptAt(shown.file)} back={back} note={note} source={source} />;
  return <Reader store={store} pane={pane} back={back} name={name} title={title} text={shown.text} breaks={breaks} note={note} source={source}
    others={versions.filter(({ key, file }) => key !== shown.key && !file).map(version => ({ key: version.key, name: words(version), text: version.text }))}
    acts={takes({ store, visit, name, text: async () => ({ text: shown.text }) })} />;
}

/// One file that was handed over, in every version of it.
function Given({ files, back, store, subject, visit, pane }: Desk & { files: Handed[]; back: Way }) {
  const file = files.find(({ key }) => key === pane.path);
  return file ? <Versions store={store} subject={subject} visit={visit} pane={pane} back={back} name={() => file.name} versions={file.versions} numbered={number => ui("materials.revision", { number })} />
    : <Box layout="stack"><ReadingHead name={pane.path!.replace(/^file\//, "")} back={back} /><Paragraph tone="soft">{ui("inspect.missing")}</Paragraph></Box>;
}

/// A task's result in every draft that came back, the files that came with it, what its parts gave back and what it was given. A file that is open stands
/// beside them or in their place.
export function TaskOutputs({ store, pane, visit, subject }: Desk) {
  const { rows } = store.read(), { path, tab } = pane, desk = { store, subject, visit };
  const versions = drafts(rows, subject), handed = taskMaterials(rows, subject), files: readonly BoardFile[] = subject.task!.result?.files ?? [];
  const file = path && tab === "file" ? resultCopy(subject, path) : undefined;
  // Drafts are counted from one, so what is missing below the oldest on show is in the part of the story that is not loaded yet.
  const oldest = versions.at(-1);
  const more = oldest && oldest.number > 1
    && rows.get("place/" + subject.id)?.children.some(id => rows.get(id)?.kind === "earlier");
  const numbered = (number: number | string) => ui("desk.draft", { number: String(number) });
  const title = ui(subject.task!.repository ? "tasks.submission" : subject.task!.answers ? "tasks.reply" : "tasks.result");
  const back: Way = { label: title, onBack: () => store.choosePane({ tab: "artifacts" }) }, returned = ofPart(pane), reading = returned ?? (tab !== "artifacts" && path ? tab + "/" + path : undefined);
  const list = <Box data-page-slot="" layout="stack">
    <Box padding="compact">
      {versions.length ? <Versions store={store} subject={subject} visit={visit} pane={reading ? { tab: "artifacts" } : pane} name={version => fileName(subject.text ?? "", (version.overtaken || version !== versions[0] ? " " + numbered(version.number) : "") + ".md")} title={title}
        versions={versions} breaks numbered={numbered} />
        : <Paragraph tone="soft">{ui("desk.noResult")}</Paragraph>}
    </Box>
    <Shelf label={ui("inspect.open")} current={reading} findAt={findAt} more={!!more && { label: ui("desk.earlier"), onMore: () => void store.more() }} groups={[
      { id: "files", title: ui("desk.resultFiles"), items: files.map(file => resultLine(desk, file, String(subject.task!.result!.number))) },
      replies(desk),
      given(desk, handed),
    ]} />
  </Box>;
  return <ShelfSplit key={subject.id} memory={memoryOf(store, subject, "artifacts")} list={list} reading={reading} label={calledIn(desk, pane) ?? (path ? baseName(path) : title)}>
    {reading && <Box data-page-slot="">{returned ? <Returned key={path} store={store} subject={subject} visit={visit} pane={pane} back={back} /> : tab === "materials" ? <Given store={store} subject={subject} visit={visit} pane={pane} back={back} files={handed} />
      // The files of a result, and those that were given, are read as any other file is, from where they are kept.
      : <Opened key={path} store={store} subject={subject} visit={visit} pane={pane} path={path!} note={file?.note} saveAs={file?.saveAs} written={file?.written} back={back} steps={stepsOf(inOrder(files.map(({ name }) => name)), path!, to => openResult(store, to))} />}</Box>}
  </ShelfSplit>;
}
