// A whole conversation: its head, the flow, the place to write at its foot and what stands beside it. Each part is given; this only arranges them.
import { Input } from "../foundation/input.tsx";
import { Fragment, useEffect, useMemo, useRef, useState, type KeyboardEvent, type ReactNode, type RefObject } from "react";
import { IconButton } from "../foundation/button.tsx";
import { composing, cx, stride, useAction, useLatest, useSize } from "./core/hooks";
import { previewText } from "@daoris/documents";
import { Problem } from "./parts/bar";
import { StateMark } from "./parts/mark";
import { ParticipantMark, ParticipantStack } from "./parts/person";
import { readingLine } from "./core/follow";
import { headingsIn, sectionsOf } from "./core/sections";
import { repliedIn, stretchOf, waitsFor } from "./core/story";
import { asked, type ConversationFlowHandle } from "./flow";
import { useWords } from "./provider";
import { askedRoom } from "./reading";
import { useReadingWords } from "./reading-words";
import type { ConversationEntry, ConversationSize, Handled, Participant, RunState } from "./types";
import "./base.css";
import type { MenuEntryList } from "../navigation/overlay/Menu.tsx";
import { MenuButton } from "../navigation/overlay/MenuButton.tsx";
import "./conversation.css";

export interface ConversationHeaderProps {
  title: string;
  /** 标题下面的一行小字，例如项目或文件夹。 */
  detail?: ReactNode;
  /** 这次是和谁聊，脸画在标题前面。一位就是一张，几位叠在一起。 */
  people?: Participant[];
  state?: RunState;
  /** 给了就能点标题或按 F2 改名。 */
  onRename?: (title: string) => Handled;
  /** 给了就显示返回按钮，适合窄屏。 */
  onBack?: () => void;
  menu?: MenuEntryList;
  /** 放在菜单前面的内容。 */
  children?: ReactNode;
  size?: ConversationSize;
}

/** 原地改名。回车或移开焦点保存，Esc 保留原名。 */
export function NameField({ name, label, onSave, onClose }: { name: string; label: string; onSave: (name: string) => Handled; onClose: () => void }) {
  const [text, setText] = useState(name), save = useAction(onSave), ref = useRef<HTMLInputElement>(null), over = useRef(false);
  useEffect(() => { ref.current?.focus({ preventScroll: true }); ref.current?.select(); }, []);
  const close = () => { over.current = true; onClose(); };
  const keep = async () => {
    const next = text.trim();
    if (over.current || save.busy) return;
    if (!next || next === name || await save.run(next)) close();
    else ref.current?.focus();
  };
  return <span className="du-conversation-name-field"><Input size="sm" ref={ref} value={text} aria-label={label} readOnly={save.busy} aria-busy={save.busy} maxLength={200} onChange={next => { setText(next); save.clear(); }} onBlur={() => { if (!save.problem) void keep(); }}
    onClick={event => event.stopPropagation()} onKeyDown={event => {
      event.stopPropagation();
      if (composing(event)) return;
      if (event.key === "Enter") { event.preventDefault(); void keep(); }
      if (event.key === "Escape") { event.preventDefault(); if (!save.busy) close(); }
    }} /><Problem>{save.problem}</Problem></span>;
}

export function ConversationHeader({ title, detail, people = [], state, onRename, onBack, menu = [], children, size }: ConversationHeaderProps) {
  const words = useWords(), scale = useSize(size), say = words.header, [naming, setNaming] = useState(false), name = useRef<HTMLButtonElement>(null), back = useRef(false), shown = title || say.untitled, mark = state === "idle" || state === "done" ? undefined : state;
  useEffect(() => { if (!naming && back.current) { back.current = false; name.current?.focus(); } }, [naming]);
  const entries: MenuEntryList = [...onRename ? [{ id: "rename", label: say.rename, icon: "edit" as const, shortcut: "F2", onSelect: () => setNaming(true) }] : [], ...menu];
  return <header className="du-conversation du-conversation-header" data-size={scale} onKeyDown={event => { if (event.key === "F2" && onRename && !naming) { event.preventDefault(); setNaming(true); } }}>
    {onBack && <IconButton size="sm" icon="chevronLeft" label={words.back} onClick={onBack} />}
    {people.length > 0 && <span className="du-conversation-header-people">{people.length > 1 ? <ParticipantStack people={people} most={3} size="sm" /> : <ParticipantMark who={people[0]!} size="md" label />}</span>}
    <div className="du-conversation-header-words" data-marked={mark !== undefined && !naming || undefined}>
      {naming && onRename ? <NameField name={title} label={say.renameLabel} onSave={onRename} onClose={() => { back.current = true; setNaming(false); }} />
        : <h2>{mark && <StateMark state={mark} label />}{onRename ? <button ref={name} type="button" title={say.rename} onClick={() => setNaming(true)}>{shown}</button> : <span title={shown}>{shown}</span>}</h2>}
      {detail && <div className="du-conversation-header-detail">{detail}</div>}
    </div>
    <div className="du-conversation-header-acts">{children}<MenuButton entries={entries} /></div>
  </header>;
}

export interface ConversationOutlineProps { flow: RefObject<ConversationFlowHandle | null>; entries: ConversationEntry[]; /** 至少有几个提问才显示。 */ from?: number; most?: number }

/** 这么多节的回答，只问了一次也值得给一条目录。 */
const parted = 3;

/** A line of the outline: a question, or what was answered to it further down. `under` tells the question it stands with. */
interface Mark { key: string; id: string; text: string; late?: boolean; under?: boolean }

/** 问过的话，在右边缘排成一列短线，移上去展开成文字。有事等人决定的那一问颜色不同。回信晚到、隔了别的提问才写出来的回答，列在它自己那一问下面。正在看的那一答分了几节时，各节也列在它下面。 */
export function ConversationOutline({ flow, entries, from = 3, most = 40 }: ConversationOutlineProps) {
  const words = useWords(), say = useReadingWords(), [at, setAt] = useState<string>(), [part, setPart] = useState<string>(), list = useRef<HTMLUListElement>(null), aimed = useRef<{ at: string; part?: string }>(undefined);
  const { marks, stops } = useMemo(() => {
    const asks = entries.filter(asked).slice(-most), replied = repliedIn(entries), order = new Map(entries.map(({ id }, n) => [id, n])), names = asks.map(({ id }) => stretchOf(entries, id));
    const later = replied.flatMap(({ id, of, said }) => of ? [{ of, mark: { key: id, id, late: true, text: [say.later, said && previewText(said.message.text, 80)].filter(Boolean).join(" · ") } satisfies Mark }] : []);
    const marks = asks.flatMap(({ id, message }, n): Mark[] => [{ key: id, id, text: previewText(message.text, 80) },
      ...names[n + 1] === names[n] ? [] : later.filter(({ of }) => of.includes(names[n]!)).map(({ mark }) => ({ ...mark, key: `${id}/${mark.id}`, under: true }))]);
    // What goes back to something that is not in the list stands where it was written.
    for (const { of, mark } of later) if (!of.some(name => names.includes(name))) { const next = marks.findIndex(other => !other.under && order.get(other.id)! > order.get(mark.id)!); marks.splice(next < 0 ? marks.length : next, 0, mark); }
    const first = order.get(asks[0]?.id ?? "") ?? 0;
    return { marks, stops: [...asks.map(({ id }) => id), ...replied.flatMap(({ id }) => order.get(id)! > first ? [id] : [])].sort((a, b) => order.get(a)! - order.get(b)!) };
  }, [entries, most, say]);
  const waits = useMemo(() => { const one = waitsFor(entries); return one && stretchOf(entries, one.id); }, [entries]), last = stops.at(-1);
  // Of a stretch nobody can place there is no line here, so none is said to be the one that is read.
  const reading = at !== undefined && stops.includes(at) ? at : last, current = marks.find(({ id }) => id === reading), sections = useMemo(() => { const own = sectionsOf(entries, reading); return own.length > 1 ? own : []; }, [entries, reading]), many = marks.length > 0 && (marks.length >= from || sections.length >= parted);
  const heading = ({ entry, n }: (typeof sections)[number]) => { const row = flow.current?.room()?.querySelector(`[data-entry="${CSS.escape(entry)}"]`); return row ? headingsIn(row)[n] : undefined; }, headingOf = useLatest(heading);
  useEffect(() => { aimed.current = undefined; }, [last]);
  useEffect(() => {
    const room = flow.current?.room();
    if (!room || !many) return;
    let frame = 0;
    const read = () => {
      frame = 0;
      // Near the end a jump cannot bring its place up to the line. What was pressed is what is read until the reader moves on.
      if (aimed.current) { setAt(aimed.current.at); return setPart(aimed.current.part); }
      const line = readingLine(room, askedRoom);
      let found: string | undefined;
      for (const id of stops) {
        const row = room.querySelector(`[data-entry="${CSS.escape(id)}"]`), node = row?.querySelector("[data-late]") ?? row;
        if (!node || node.getBoundingClientRect().top > line) break;
        found = id;
      }
      setAt(found ?? stops[0]);
      let section: string | undefined;
      for (const one of sections) {
        const node = headingOf.current(one);
        if (!node || node.getBoundingClientRect().top > line) break;
        section = nameOf(one);
      }
      setPart(section);
    };
    const moved = () => { frame ||= requestAnimationFrame(read); }, left = () => { aimed.current = undefined; }, own = ["wheel", "touchmove", "pointerdown", "keydown"] as const, whole = room.closest<HTMLElement>(".du-conversation-flow") ?? room;
    read();
    room.addEventListener("scroll", moved, { passive: true });
    for (const name of own) whole.addEventListener(name, left, { passive: true });
    return () => { room.removeEventListener("scroll", moved); for (const name of own) whole.removeEventListener(name, left); cancelAnimationFrame(frame); };
  }, [flow, stops, many, sections, headingOf]);
  if (!many) return null;
  const within = sections.some(one => nameOf(one) === part) ? part : undefined, stop = within ?? (current ?? marks.at(-1)!).key;
  const toMark = ({ id }: Mark) => { aimed.current = { at: id }; setAt(id); setPart(undefined); flow.current?.toExchange(id); };
  const go = (one: (typeof sections)[number]) => { const node = heading(one); aimed.current = { at: reading!, part: nameOf(one) }; setPart(nameOf(one)); if (node) flow.current?.reveal(node, { start: true }); else flow.current?.toEntry(one.entry); };
  const move = (event: KeyboardEvent) => {
    const presses = [...list.current?.querySelectorAll<HTMLButtonElement>("button") ?? []], to = stride(event.key, presses.indexOf(document.activeElement as HTMLButtonElement), presses.length);
    if (to !== undefined) { event.preventDefault(); presses[to]?.focus(); }
  };
  return <nav className="du-conversation-outline" aria-label={words.flow.outline}><ul ref={list} onKeyDown={move}>{marks.map(mark => <Fragment key={mark.key}><li data-late={mark.late}>
    <button type="button" tabIndex={mark.key === stop ? 0 : -1} aria-current={mark === current && !within ? "location" : undefined} data-within={mark === current && within !== undefined || undefined} data-waits={mark.id === waits || undefined} title={mark.id === waits ? words.states["needs-you"] : undefined} onClick={() => toMark(mark)}><span>{mark.text}</span><i /></button></li>
    {mark === current && sections.map(one => { const name = nameOf(one); return <li key={name} data-section><button type="button" tabIndex={name === stop ? 0 : -1} aria-current={name === within ? "location" : undefined} onClick={() => go(one)}><span>{one.text}</span><i /></button></li>; })}</Fragment>)}</ul></nav>;
}
const nameOf = ({ entry, n }: { entry: string; n: number }) => `${entry}/${n}`;

export interface ConversationProps {
  header?: ReactNode;
  /** 会话流。 */
  children: ReactNode;
  /** 会话流下方，与正文同宽：先是运行活动，再是输入区。 */
  dock?: ReactNode;
  /** 侧面板。宽的时候并排，窄的时候盖在会话流上。 */
  aside?: ReactNode;
  /** 侧面板的标题。 */
  asideLabel?: string;
  asideOpen?: boolean;
  onAsideClose?: () => void;
  size?: ConversationSize;
  className?: string;
}

export function Conversation({ header, children, dock, aside, asideLabel, asideOpen, onAsideClose, size, className }: ConversationProps) {
  const words = useWords(), scale = useSize(size), side = useRef<HTMLElement>(null), from = useRef<HTMLElement>(null), shown = !!aside && !!asideOpen;
  // Laid over the flow it is a place of its own: it takes the focus and gives it back. Beside the flow it does neither.
  useEffect(() => {
    const node = side.current;
    if (!shown || !node || getComputedStyle(node).position !== "absolute") return;
    from.current = document.activeElement instanceof HTMLElement ? document.activeElement : null;
    node.focus({ preventScroll: true });
    return () => { if (from.current?.isConnected) from.current.focus({ preventScroll: true }); };
  }, [shown]);
  return <div className={cx("du-conversation du-conversation-whole", className)} data-size={scale} data-aside={shown || undefined}>
    <div className="du-conversation-main">{header}<div className="du-conversation-room">{children}</div>{dock && <div className="du-conversation-dock"><div>{dock}</div></div>}</div>
    {shown && <><button type="button" className="du-conversation-scrim" tabIndex={-1} aria-label={words.close} onClick={onAsideClose} />
      <aside ref={side} tabIndex={-1} aria-label={asideLabel} onKeyDown={event => { if (event.key === "Escape" && onAsideClose && !event.defaultPrevented) { event.stopPropagation(); onAsideClose(); } }}>
        {(asideLabel || onAsideClose) && <header><h3>{asideLabel}</h3>{onAsideClose && <IconButton size="sm" icon="close" label={words.close} onClick={onAsideClose} />}</header>}<div>{aside}</div></aside></>}
  </div>;
}
