import { MenuButton } from "../navigation/overlay/MenuButton.tsx";
import { useEffect, useMemo, useRef, useState, type CSSProperties, type KeyboardEvent, type ReactNode } from "react";
import { Icon } from "./core/icons.tsx";
import { Button, IconButton } from "../foundation/button.tsx";
import { Trouble } from "./controls.tsx";
import { idleDeck, useDeckPick, type MediaDeck } from "./core/deck.ts";
import { cx, isComposing } from "./core/hooks.ts";
import { formatTime } from "./core/time.ts";
import type { Marker, MarkerTone } from "./core/types.ts";
import { useMediaWords } from "./core/words.tsx";
import "./styles/base.css";
import "./styles/markers.css";
import "./styles/wave.css";

export interface MarkerListProps {
  markers: readonly Marker[];
  deck?: MediaDeck;
  /** 没有播放机时给当前秒数。 */
  time?: number;
  onSeek?: (time: number) => void;
  /** 给了就能添加、改字、改时间、换颜色和删除。 */
  onChange?: (markers: Marker[]) => void;
  /** 新标记的署名。 */
  author?: string;
  empty?: ReactNode;
  label?: string;
  className?: string;
  style?: CSSProperties;
}

const tones: MarkerTone[] = ["accent", "warning", "success", "info", "danger", "neutral"];

/** 新标记的 id 只要和现有的不同。 */
function freshId(markers: readonly Marker[]): string {
  let serial = markers.length + 1;
  while (markers.some((marker) => marker.id === `marker-${serial}`)) serial += 1;
  return `marker-${serial}`;
}

/** 在时间轴上留话。写在当前位置，点一条跳过去；删错了可以撤销。 */
export function MarkerList({ markers, deck, time = 0, onSeek, onChange, author, empty, label, className, style }: MarkerListProps) {
  const words = useMediaWords();
  const sorted = useMemo(() => [...markers].sort((a, b) => a.time - b.time), [markers]);
  const tenth = useDeckPick(deck ?? idleDeck, (now) => Math.floor((deck ? now : time) * 10 + 1e-6)) / 10;
  const current = sorted.findLast((marker) => marker.time <= tenth + 0.05 && tenth < (marker.end ?? marker.time + 4));
  const [draft, setDraft] = useState("");
  // 开始打字的那一刻才是想标的地方，写完时声音早已走远
  const [held, setHeld] = useState<number | null>(null);
  const [editing, setEditing] = useState<string | null>(null);
  const [gone, setGone] = useState<Marker | null>(null);
  const input = useRef<HTMLInputElement>(null);

  const go = (marker: Marker) => {
    deck?.seek(marker.time);
    onSeek?.(marker.time);
  };
  const update = (id: string, part: Partial<Marker>) => onChange?.(markers.map((marker) => (marker.id === id ? { ...marker, ...part } : marker)));
  const add = () => {
    const text = draft.trim();
    if (!text || !onChange) return;
    onChange([...markers, { id: freshId(markers), time: held ?? (deck ? deck.time() : time), label: text, tone: "accent", ...(author ? { author } : {}) }]);
    setDraft("");
    setHeld(null);
    setGone(null);
  };
  const remove = (marker: Marker) => {
    onChange?.(markers.filter((item) => item.id !== marker.id));
    setGone(marker);
    setEditing(null);
    input.current?.focus({ preventScroll: true });
  };

  return (
    <section className={cx("du-media-markers", className)} style={style} aria-label={label ?? words.markers}>
      {onChange && (
        <div className="du-media-marker-new">
          <span aria-hidden="true">{formatTime(held ?? tenth, { digits: 1 })}</span>
          <input ref={input} value={draft} placeholder={words.markerPlaceholder} aria-label={words.markerAddAt(formatTime(held ?? tenth))}
            onChange={(event) => {
              const { value } = event.currentTarget;
              setDraft(value);
              if (!value) setHeld(null);
              else if (held === null) setHeld(deck ? deck.time() : time);
            }}
            onKeyDown={(event) => {
              if (isComposing(event)) return;
              if (event.key === "Enter") add();
              else if (event.key === "Escape" && draft) {
                event.stopPropagation();
                setDraft("");
                setHeld(null);
              }
            }} />
          <IconButton size="sm" icon="plus" label={words.markerAdd} disabled={!draft.trim()} onClick={add} />
        </div>
      )}
      {sorted.length ? (
        <ul>
          {sorted.map((marker) => (
            <li key={marker.id} data-tone={marker.tone ?? "accent"} aria-current={marker === current ? "true" : undefined}>
              {editing === marker.id ? (
                <MarkerEditor marker={marker} onLeave={() => setEditing(null)}
                  onSave={(text) => {
                    update(marker.id, { label: text });
                    setEditing(null);
                  }} />
              ) : (
                <button type="button" className="du-media-marker-main" onClick={() => go(marker)}
                  onDoubleClick={onChange ? () => setEditing(marker.id) : undefined}>
                  <time>{formatTime(marker.time)}{marker.end !== undefined && `–${formatTime(marker.end)}`}</time>
                  <span>{marker.label}{marker.author && <small>{marker.author}</small>}</span>
                </button>
              )}
              {onChange && editing !== marker.id && (
                <div className="du-media-marker-acts">
                  <IconButton size="sm" icon="edit" label={words.edit} onClick={() => setEditing(marker.id)} />
                  <IconButton size="sm" icon={<Icon name="here" size="md" />} label={words.markerHere} onClick={() => {
                    const now = deck ? deck.time() : time;
                    update(marker.id, { time: now, ...(marker.end === undefined ? {} : { end: now + marker.end - marker.time }) });
                  }} />
                  <MenuButton icon="more" size="sm" label={words.markerTone} entries={[{
                    type: "choice",
                    id: "tone",
                    label: words.markerTone,
                    value: marker.tone ?? "accent",
                    options: tones.map((tone) => ({ value: tone, label: words.tones[tone] })),
                    onChange: (tone) => update(marker.id, { tone: tone as MarkerTone }),
                  }]} />
                  <IconButton size="sm" icon="trash" label={words.remove} onClick={() => remove(marker)} />
                </div>
              )}
            </li>
          ))}
        </ul>
      ) : empty ?? <Trouble icon="flag" compact>{words.markerEmpty}</Trouble>}
      {gone && onChange && (
        <div className="du-media-marker-gone" role="status">
          <span>{words.markerRemoved(gone.label)}</span>
          <Button size="sm" variant="ghost" onClick={() => {
            // 撤销期间可能又加了同号的，换个号放回去
            onChange([...markers, markers.some((marker) => marker.id === gone.id) ? { ...gone, id: freshId(markers) } : gone]);
            setGone(null);
          }}>{words.undo}</Button>
          <IconButton size="sm" icon="close" label={words.close} onClick={() => setGone(null)} />
        </div>
      )}
    </section>
  );
}

function MarkerEditor({ marker, onSave, onLeave }: { marker: Marker; onSave: (label: string) => void; onLeave: () => void }) {
  const words = useMediaWords();
  const [text, setText] = useState(marker.label);
  const input = useRef<HTMLInputElement>(null);
  const left = useRef(false);
  useEffect(() => input.current?.select(), []);
  const settle = (save: boolean) => {
    // 回车之后输入框消失，还会再来一次 blur
    if (left.current) return;
    left.current = true;
    if (save && text.trim() && text.trim() !== marker.label) onSave(text.trim());
    else onLeave();
  };
  const keys = (event: KeyboardEvent) => {
    if (isComposing(event)) return;
    if (event.key === "Enter") settle(true);
    else if (event.key === "Escape") {
      event.preventDefault();
      event.stopPropagation();
      settle(false);
    }
  };
  return <input ref={input} className="du-media-marker-edit" value={text} aria-label={words.markerLabel} onChange={(event) => setText(event.currentTarget.value)} onKeyDown={keys} onBlur={() => settle(true)} />;
}
