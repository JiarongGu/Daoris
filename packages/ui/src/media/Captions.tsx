import { useDeferredValue, useEffect, useMemo, useRef, useState, memo, type CSSProperties, type KeyboardEvent, type ReactNode } from "react";
import { Icon } from "./core/icons.tsx";
import { Button, IconButton } from "../foundation/button.tsx";
import { Trouble } from "./controls.tsx";
import { cueIndexAt, cuesAt } from "./core/captions.ts";
import { idleDeck, useDeckPick, type MediaDeck } from "./core/deck.ts";
import { cx, isComposing, revealIn, useLatest } from "./core/hooks.ts";
import { formatTime, parseTime } from "./core/time.ts";
import type { Cue } from "./core/types.ts";
import { useMediaWords } from "./core/words.tsx";
import "./styles/base.css";
import "./styles/captions.css";

export type CaptionSize = "small" | "medium" | "large";

export interface CaptionLayerProps {
  cues: readonly Cue[];
  /** 接上播放机，字幕自己跟着走。 */
  deck?: MediaDeck;
  /** 没有播放机时给当前秒数。 */
  time?: number;
  size?: CaptionSize;
  /** 控制条出来时抬高，别被挡住。 */
  raised?: boolean;
  language?: string;
  className?: string;
}

/** 压在画面上的字幕。父元素要有 position: relative。 */
export function CaptionLayer({ cues, deck, time = 0, size = "medium", raised, language, className }: CaptionLayerProps) {
  // 只在换句时重画，不跟着每一帧
  const shown = useDeckPick(deck ?? idleDeck, (now) => cuesAt(cues, deck ? now : time).map((cue) => cue.id).join("\n"));
  const lines = shown ? shown.split("\n").map((id) => cues.find((cue) => cue.id === id)) : [];
  return (
    <div className={cx("du-media-captions", className)} data-size={size} data-raised={raised ? "" : undefined} lang={language}>
      {lines.map((cue) => cue && (
        <p key={cue.id}><span>{cue.speaker && <b>{cue.speaker}：</b>}{cue.text}</span></p>
      ))}
    </div>
  );
}

export interface TranscriptProps {
  /** 按开始时间排好的句子。 */
  cues: readonly Cue[];
  deck?: MediaDeck;
  time?: number;
  onSeek?: (time: number) => void;
  /** 给了就可以改字和时间。 */
  onCueChange?: (cue: Cue) => void;
  onCueRemove?: (cue: Cue) => void;
  /** 顶上的查找框。默认显示。 */
  searchable?: boolean;
  /** 查找框旁边的内容，例如导出。 */
  actions?: ReactNode;
  empty?: ReactNode;
  label?: string;
  language?: string;
  className?: string;
  style?: CSSProperties;
}

/** 整篇字幕：跟着声音走，点一句跳过去，能查找，能当场改。高度由外面给。 */
export function Transcript({
  cues, deck, time = -1, onSeek, onCueChange, onCueRemove, searchable = true, actions, empty, label, language, className, style,
}: TranscriptProps) {
  const words = useMediaWords();
  const current = useDeckPick(deck ?? idleDeck, (now) => cueIndexAt(cues, deck ? now : time));
  const list = useRef<HTMLOListElement>(null);
  const [follow, setFollow] = useState(true);
  const [query, setQuery] = useState("");
  const [at, setAt] = useState(0);
  const [editing, setEditing] = useState<string | null>(null);
  const term = useDeferredValue(query.trim().toLowerCase());

  const found = useMemo(
    () => (term ? cues.flatMap((cue, index) => (`${cue.speaker ?? ""} ${cue.text}`.toLowerCase().includes(term) ? [index] : [])) : []),
    [cues, term],
  );
  const hit = found.length ? found[Math.min(at, found.length - 1)] : -1;

  const show = (index: number, smooth = true) => {
    const item = list.current?.querySelector<HTMLElement>(`[data-cue="${index}"]`);
    if (list.current && item) revealIn(list.current, item, "y", smooth);
  };
  const latestShow = useLatest(show);

  useEffect(() => {
    if (follow && !editing && !term && current >= 0) latestShow.current(current);
  }, [current, follow, editing, term, latestShow]);
  useEffect(() => {
    if (hit >= 0) latestShow.current(hit);
  }, [hit, latestShow]);

  const seek = (cue: Cue) => {
    deck?.seek(cue.start);
    onSeek?.(cue.start);
    setFollow(true);
  };
  const pick = useLatest(seek);
  const change = useLatest((cue: Cue) => {
    onCueChange?.(cue);
    setEditing(null);
  });
  const remove = useLatest((cue: Cue) => {
    onCueRemove?.(cue);
    setEditing(null);
  });
  // 交给每一行的函数保持不变，换句时只重画两行
  const [handlers] = useState(() => ({
    pick: (cue: Cue) => pick.current(cue),
    edit: (cue: Cue) => setEditing(cue.id),
    leave: () => setEditing(null),
    change: (cue: Cue) => change.current(cue),
    remove: (cue: Cue) => remove.current(cue),
  }));

  const searchKeys = (event: KeyboardEvent<HTMLInputElement>) => {
    if (isComposing(event)) return;
    if (event.key === "Enter" && found.length) {
      event.preventDefault();
      setAt((old) => (Math.min(old, found.length - 1) + (event.shiftKey ? -1 : 1) + found.length) % found.length);
    } else if (event.key === "Escape" && query) {
      event.stopPropagation();
      setQuery("");
    }
  };
  // 是人在滚，不是我们在滚
  const wander = () => follow && setFollow(false);
  const lost = !follow && !term && !editing && current >= 0;

  return (
    <section className={cx("du-media-transcript", className)} style={style} aria-label={label ?? words.transcript} lang={language}>
      {(searchable || actions) && cues.length > 0 && (
        <div className="du-media-transcript-top">
          {searchable && (
            <label className="du-media-search">
              <Icon name="search" size="md" />
              <input type="search" value={query} placeholder={words.transcriptSearch} aria-label={words.transcriptSearch} onKeyDown={searchKeys}
                onChange={(event) => {
                  setQuery(event.currentTarget.value);
                  setAt(0);
                }} />
              {term && <output>{found.length ? words.transcriptFound(Math.min(at, found.length - 1) + 1, found.length) : words.transcriptNone}</output>}
            </label>
          )}
          {actions}
        </div>
      )}
      {cues.length ? (
        <ol ref={list} onWheel={wander} onTouchMove={wander}>
          {cues.map((cue, index) => (
            <CueRow key={cue.id} cue={cue} index={index} current={index === current} hit={index === hit} term={term}
              editing={editing === cue.id} editable={onCueChange !== undefined} removable={onCueRemove !== undefined} {...handlers} />
          ))}
        </ol>
      ) : empty ?? <Trouble icon="captions">{words.transcriptEmpty}</Trouble>}
      {lost && (
        <button type="button" className="du-media-transcript-back" onClick={() => {
          setFollow(true);
          show(current);
        }}>{words.transcriptFollow}</button>
      )}
    </section>
  );
}

interface CueRowProps {
  cue: Cue;
  index: number;
  current: boolean;
  hit: boolean;
  term: string;
  editing: boolean;
  editable: boolean;
  removable: boolean;
  pick: (cue: Cue) => void;
  edit: (cue: Cue) => void;
  leave: () => void;
  change: (cue: Cue) => void;
  remove: (cue: Cue) => void;
}

const CueRow = memo(function CueRow({ cue, index, current, hit, term, editing, editable, removable, pick, edit, leave, change, remove }: CueRowProps) {
  const words = useMediaWords();
  const button = useRef<HTMLButtonElement>(null);
  const was = useRef(editing);
  useEffect(() => {
    // 改完一句，焦点回到这一句
    if (was.current && !editing) button.current?.focus({ preventScroll: true });
    was.current = editing;
  }, [editing]);
  if (editing) {
    return <li data-cue={index} data-editing=""><CueEditor cue={cue} removable={removable} onSave={change} onCancel={leave} onRemove={remove} /></li>;
  }
  return (
    <li data-cue={index} data-hit={hit ? "" : undefined} aria-current={current ? "true" : undefined}>
      <button ref={button} type="button" className="du-media-cue-time" aria-label={`${formatTime(cue.start)} ${cue.text}`} onClick={() => pick(cue)}>
        {formatTime(cue.start)}
      </button>
      <p onClick={() => {
        // 正在选字就别跳走
        if (window.getSelection()?.isCollapsed ?? true) pick(cue);
      }}>
        {cue.speaker && <b><Highlight text={cue.speaker} term={term} /></b>}
        <Highlight text={cue.text} term={term} />
      </p>
      {editable && <IconButton size="sm" icon="edit" label={words.edit} className="du-media-cue-edit" onClick={() => edit(cue)} />}
    </li>
  );
});

/** 把找到的字标出来。大小写折叠后长度会变的少数文字不标，免得错位。 */
function Highlight({ text, term }: { text: string; term: string }) {
  const lower = text.toLowerCase();
  if (!term || lower.length !== text.length || !lower.includes(term)) return text;
  const parts: ReactNode[] = [];
  let from = 0;
  for (let at = lower.indexOf(term); at >= 0; at = lower.indexOf(term, from)) {
    parts.push(text.slice(from, at), <mark key={at}>{text.slice(at, at + term.length)}</mark>);
    from = at + term.length;
  }
  parts.push(text.slice(from));
  return parts;
}

function CueEditor({ cue, removable, onSave, onCancel, onRemove }: {
  cue: Cue; removable: boolean; onSave: (cue: Cue) => void; onCancel: () => void; onRemove: (cue: Cue) => void;
}) {
  const words = useMediaWords();
  const [text, setText] = useState(cue.text);
  const [start, setStart] = useState(formatTime(cue.start, { digits: 2 }));
  const [end, setEnd] = useState(formatTime(cue.end, { digits: 2 }));
  const [problem, setProblem] = useState("");
  const box = useRef<HTMLTextAreaElement>(null);
  useEffect(() => {
    box.current?.focus();
    box.current?.setSelectionRange(box.current.value.length, box.current.value.length);
  }, []);

  const save = () => {
    // 没动过的时间保留原值，不因显示两位小数而丢掉精度
    const from = start === formatTime(cue.start, { digits: 2 }) ? cue.start : parseTime(start);
    const to = end === formatTime(cue.end, { digits: 2 }) ? cue.end : parseTime(end);
    if (from === null || to === null) return setProblem(words.cueTimeUnreadable);
    if (to <= from) return setProblem(words.cueBackwards);
    if (!text.trim()) return setProblem(words.cueBlank);
    onSave({ ...cue, text: text.trim(), start: from, end: to });
  };
  const keys = (event: KeyboardEvent) => {
    if (isComposing(event)) return;
    if (event.key === "Escape") {
      event.preventDefault();
      event.stopPropagation();
      onCancel();
    } else if (event.key === "Enter" && !(event.target instanceof HTMLButtonElement) && (!(event.target instanceof HTMLTextAreaElement) || !event.shiftKey)) {
      event.preventDefault();
      save();
    }
  };
  return (
    <div className="du-media-cue-editor" onKeyDown={keys}>
      <textarea ref={box} rows={2} value={text} aria-label={words.cueText} aria-invalid={problem === words.cueBlank || undefined}
        onChange={(event) => { setText(event.currentTarget.value); setProblem(""); }} />
      <div className="du-media-cue-times">
        <label>{words.cueStart}<input value={start} inputMode="decimal" onChange={(event) => { setStart(event.currentTarget.value); setProblem(""); }} /></label>
        <label>{words.cueEnd}<input value={end} inputMode="decimal" onChange={(event) => { setEnd(event.currentTarget.value); setProblem(""); }} /></label>
        <span className="du-media-gap" />
        {removable && <IconButton size="sm" icon="trash" label={words.remove} onClick={() => onRemove(cue)} />}
        <Button size="sm" variant="ghost" onClick={onCancel}>{words.cancel}</Button>
        <Button size="sm" variant="solid" onClick={save}>{words.save}</Button>
      </div>
      {problem && <p className="du-media-note" role="alert">{problem}</p>}
    </div>
  );
}
