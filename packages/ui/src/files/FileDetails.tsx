import type { RootProps } from "../foundation/utils.ts";
import { useFileWords } from "./words.ts";
import { Area } from "../foundation/input.tsx";
import { useId, useRef, useState } from "react";
import type { ReactNode } from "react";
import { Empty } from "../foundation/empty.tsx";
import { Icon } from "../foundation/icon.tsx";
import { IconButton, TextButton } from "../foundation/button.tsx";
import "./base.css";
import "./details.css";
import { hueVars, StatusMark, Tag } from "./columns.tsx";
import { describeKind, describeSelection, formatBytes, formatClock, formatFullTime, kindLabel, kindOf } from "./format.ts";
import { FileGlyph, FileThumb } from "./glyph.tsx";
import { composing, cx } from "./hooks.ts";
import { NameField } from "./NameField.tsx";
import type { FileEntry, FileKind, FileTag } from "./types.ts";

export interface FileFact {
  label: string;
  value: ReactNode;
  /** 写了就能一键复制。 */
  copy?: string;
}

export interface FileTagChange {
  added: readonly FileTag[];
  removed: readonly FileTag[];
  /** 改完之后的标签。选了多项时是大家共有的那部分，各自独有的不动。 */
  tags: readonly FileTag[];
}

function tagChange(before: readonly FileTag[], tags: readonly FileTag[]): FileTagChange {
  return {
    added: tags.filter((tag) => !before.some((other) => other.id === tag.id)),
    removed: before.filter((tag) => !tags.some((other) => other.id === tag.id)),
    tags,
  };
}

export interface FileDetailsProps extends RootProps<HTMLElement> {
  /** 一项看明细，多项看合计，没有就看 fallback。 */
  entries: readonly FileEntry[];
  /** 所在位置的文字。 */
  location?: string;
  onReveal?: (entry: FileEntry) => void;
  /** 加在内置信息后面的几条。 */
  facts?: readonly FileFact[];
  onCopy?: (text: string) => void;

  /** 同层其他名字，用于改名时查重。 */
  taken?: readonly string[];
  onRename?: (entry: FileEntry, name: string) => void;
  onFavorite?: (entry: FileEntry, favorite: boolean) => void;
  onOpen?: (entry: FileEntry) => void;

  /** 能选的标签。写了 onTagsChange 才能改。 */
  tagChoices?: readonly FileTag[];
  onTagsChange?: (entries: readonly FileEntry[], change: FileTagChange) => void;
  /** 键入一个还没有的标签。返回新标签。 */
  onCreateTag?: (label: string) => FileTag;

  onNoteChange?: (entry: FileEntry, note: string) => void;
  /** 主要操作，画在名字下面。 */
  actions?: ReactNode;
  /** 更多内容，例如版本和历史。 */
  children?: ReactNode;
  /** 一项都没选时显示什么。 */
  fallback?: ReactNode;
  onClose?: () => void;
}

/** 选中项目的明细。选了多项就看合计，标签可以一起改。 */
export function FileDetails(props: FileDetailsProps) {
  const w = useFileWords();
  const { entries, className, onClose, fallback } = props;
  const only = entries.length === 1 ? entries[0] : undefined;
  return (
    <section style={props.style} ref={props.ref} aria-label={w.facts} className={cx("du-files-root du-files-info", className)}>
      {onClose && <IconButton icon="close" label={w.hideFacts} size="xs" className="du-files-info-close" onClick={onClose} />}
      {entries.length === 0 ? (
        (fallback ?? (
          <Empty art={<Icon name="info" size="xl" />} title={w.pickForFacts} description={w.factsHere} />
        ))
      ) : only ? (
        <Single key={only.id} {...props} entry={only} />
      ) : (
        <Several {...props} />
      )}
    </section>
  );
}

function Single(props: FileDetailsProps & { entry: FileEntry }) {
  const w = useFileWords();
  const { entry, location, facts = [], taken, onRename, onFavorite, onOpen, onTagsChange, tagChoices, onCreateTag, onNoteChange, onReveal, onCopy } = props;
  const [renaming, setRenaming] = useState(false);
  const title = useRef<HTMLButtonElement>(null);
  const kind = kindOf(entry);
  const rows: FileFact[] = [{ label: w.kind, value: describeKind(w, entry) }];
  if (kind === "folder") rows.push({ label: w.contents, value: entry.count === undefined ? "—" : w.itemCount(entry.count) });
  if (entry.size !== undefined) rows.push({ label: w.size, value: <span title={w.bytes(entry.size.toLocaleString("zh-Hans"))}>{formatBytes(entry.size)}</span> });
  if (entry.width !== undefined && entry.height !== undefined) rows.push({ label: w.dimensions, value: `${entry.width} × ${entry.height}` });
  if (entry.duration !== undefined) rows.push({ label: w.length, value: formatClock(entry.duration) });
  if (entry.modifiedAt !== undefined) rows.push({ label: w.changed, value: formatFullTime(w, entry.modifiedAt) });
  if (entry.createdAt !== undefined) rows.push({ label: w.created, value: formatFullTime(w, entry.createdAt) });
  if (entry.owner) rows.push({ label: w.addedBy, value: entry.owner });
  if (location)
    rows.push({
      label: w.place,
      value: onReveal ? (
        <TextButton onClick={() => onReveal(entry)}>
          {location}
        </TextButton>
      ) : (
        location
      ),
      copy: location,
    });
  if (entry.status) rows.push({ label: w.sync, value: <StatusMark entry={entry} words /> });
  rows.push(...facts);

  return (
    <>
      <div className="du-files-info-preview" data-kind={kind}>
        {onOpen ? (
          <button type="button" className="du-files-info-open" aria-label={w.openNamed(entry.name)} title={w.openIt} onClick={() => onOpen(entry)}>
            <FileThumb entry={entry} glyphSize={88} fit="contain" />
          </button>
        ) : (
          <FileThumb entry={entry} glyphSize={88} fit="contain" />
        )}
      </div>
      <div className="du-files-info-title">
        {renaming && onRename ? (
          <NameField
            value={entry.name}
            folder={kind === "folder"}
            taken={taken}
            onCommit={(name) => {
              setRenaming(false);
              onRename(entry, name);
              requestAnimationFrame(() => title.current?.focus());
            }}
            onCancel={() => {
              setRenaming(false);
              requestAnimationFrame(() => title.current?.focus());
            }}
          />
        ) : onRename && !entry.locked ? (
          <button ref={title} type="button" className="du-files-info-name" title={w.clickToRename} onClick={() => setRenaming(true)}>
            {entry.name}
            <Icon name="edit" size="sm" />
          </button>
        ) : (
          <h3 className="du-files-info-name">{entry.name}</h3>
        )}
        {onFavorite && (
          <IconButton icon="star" label={entry.favorite ? w.unstar : w.star} size="xs" pressed={entry.favorite ?? false} className="du-files-info-star" onClick={() => onFavorite(entry, !entry.favorite)} />
        )}
      </div>
      {entry.locked && (
        <p className="du-files-info-lock">
          <Icon name="lock" size="sm" />
          {entry.lockedReason ?? w.lockedAll}
        </p>
      )}
      {props.actions && <div className="du-files-info-actions">{props.actions}</div>}
      <dl className="du-files-info-facts">
        {rows.map((row) => (
          <div key={row.label}>
            <dt>{row.label}</dt>
            <dd>
              {row.value}
              {row.copy !== undefined && onCopy && <CopyMark text={row.copy} label={row.label} onCopy={onCopy} />}
            </dd>
          </div>
        ))}
      </dl>
      {(onTagsChange || (entry.tags?.length ?? 0) > 0) && (
        <TagEditor tags={entry.tags ?? []} choices={tagChoices ?? []} onCreate={onCreateTag} onChange={onTagsChange && ((tags) => onTagsChange([entry], tagChange(entry.tags ?? [], tags)))} />
      )}
      {(onNoteChange || entry.note) && <Note note={entry.note ?? ""} onChange={onNoteChange && ((note) => onNoteChange(entry, note))} />}
      {props.children}
    </>
  );
}

function CopyMark({ text, label, onCopy }: { text: string; label: string; onCopy: (text: string) => void }) {
  const w = useFileWords();
  const [done, setDone] = useState(false);
  return (
    <IconButton icon={done ? "check" : "copy"} label={done ? w.copied : w.copyNamed(label)} size="xs" className="du-files-info-copy" onClick={() => {
        onCopy(text);
        setDone(true);
      }} onBlur={() => setDone(false)} onPointerLeave={() => setDone(false)} />
  );
}

function Several({ entries, onTagsChange, tagChoices, onCreateTag, actions, children }: FileDetailsProps) {
  const w = useFileWords();
  const kinds = new Map<FileKind, number>();
  for (const entry of entries) kinds.set(kindOf(entry), (kinds.get(kindOf(entry)) ?? 0) + 1);
  const bytes = entries.reduce((sum, entry) => sum + (entry.size ?? 0), 0);
  /* 大家都有的标签才算“现有”，改动只动这一部分。 */
  const shared = (entries[0]?.tags ?? []).filter((tag) => entries.every((entry) => entry.tags?.some((other) => other.id === tag.id)));
  return (
    <>
      <div className="du-files-info-pile" aria-hidden="true">
        {entries.slice(0, 3).map((entry, index) => (
          <FileThumb key={entry.id} entry={entry} glyphSize={56} className={`du-files-info-pile-${index}`} />
        ))}
      </div>
      <div className="du-files-info-title">
        <h3 className="du-files-info-name">{describeSelection(w, entries)}</h3>
      </div>
      {actions && <div className="du-files-info-actions">{actions}</div>}
      <dl className="du-files-info-facts">
        {[...kinds].sort((a, b) => b[1] - a[1]).map(([kind, count]) => (
          <div key={kind}>
            <dt className="du-files-info-kind">
              <FileGlyph kind={kind} size={15} />
              {kindLabel(w, kind)}
            </dt>
            <dd>{count}</dd>
          </div>
        ))}
        {bytes > 0 && (
          <div>
            <dt>{w.inAll}</dt>
            <dd>{formatBytes(bytes)}</dd>
          </div>
        )}
      </dl>
      {onTagsChange && <TagEditor label={w.sharedTags} tags={shared} choices={tagChoices ?? []} onCreate={onCreateTag} onChange={(tags) => onTagsChange(entries, tagChange(shared, tags))} />}
      {children}
    </>
  );
}

interface TagEditorProps {
  label?: string;
  tags: readonly FileTag[];
  choices: readonly FileTag[];
  onChange?: (tags: readonly FileTag[]) => void;
  onCreate?: (label: string) => FileTag;
}

function TagEditor({ label: ownLabel, tags, choices, onChange, onCreate }: TagEditorProps) {
  const w = useFileWords();
  const label = ownLabel ?? w.tags;
  const [text, setText] = useState("");
  const [open, setOpen] = useState(false);
  const [at, setAt] = useState(0);
  const input = useRef<HTMLInputElement>(null);
  const id = useId();
  const word = text.trim().toLocaleLowerCase();
  const left = choices.filter((choice) => !tags.some((tag) => tag.id === choice.id) && choice.label.toLocaleLowerCase().includes(word));
  const fresh = word !== "" && onCreate !== undefined && ![...choices, ...tags].some((tag) => tag.label.toLocaleLowerCase() === word);
  const count = left.length + (fresh ? 1 : 0);
  const active = Math.min(at, count - 1);

  const add = (index: number) => {
    const tag = left[index] ?? (fresh ? onCreate?.(text.trim()) : undefined);
    if (!tag) return;
    onChange?.([...tags, tag]);
    setText("");
    setAt(0);
    input.current?.focus();
  };

  return (
    <div className="du-files-info-part">
      <h4 id={`${id}-label`}>{label}</h4>
      <div
        className="du-files-info-tags"
        data-editable={onChange !== undefined || undefined}
        onClick={(event) => {
          if (event.target === event.currentTarget) input.current?.focus();
        }}
      >
        {tags.map((tag) => (
          <Tag key={tag.id} tag={tag} onRemove={onChange && (() => onChange(tags.filter((other) => other.id !== tag.id)))} />
        ))}
        {onChange && (
          <input
            ref={input}
            role="combobox"
            aria-labelledby={`${id}-label`}
            aria-expanded={open && count > 0}
            aria-controls={`${id}-list`}
            aria-activedescendant={open && active >= 0 ? `${id}-${active}` : undefined}
            aria-autocomplete="list"
            value={text}
            placeholder={tags.length === 0 ? w.addTag : w.anotherTag}
            onFocus={() => setOpen(true)}
            onBlur={() => setOpen(false)}
            onChange={(event) => {
              setText(event.target.value);
              setAt(0);
              setOpen(true);
            }}
            onKeyDown={(event) => {
              if (composing(event)) return;
              if (event.key === "ArrowDown" || event.key === "ArrowUp") {
                event.preventDefault();
                setOpen(true);
                if (count > 0) setAt((active + (event.key === "ArrowDown" ? 1 : -1) + count) % count);
              } else if (event.key === "Enter") {
                event.preventDefault();
                if (open && count > 0) add(active);
              } else if (event.key === "Escape" && open) {
                event.preventDefault();
                event.stopPropagation();
                setOpen(false);
              } else if (event.key === "Backspace" && text === "" && tags.length > 0) onChange(tags.slice(0, -1));
            }}
          />
        )}
        {open && count > 0 && (
          <ul id={`${id}-list`} role="listbox" aria-labelledby={`${id}-label`} className="du-files-info-choices">
            {left.map((tag, index) => (
              <li key={tag.id} id={`${id}-${index}`} role="option" aria-selected={index === active} onMouseDown={(event) => event.preventDefault()} onClick={() => add(index)}>
                <span className="du-files-dot" style={hueVars(tag.hue)} />
                <span>{tag.label}</span>
              </li>
            ))}
            {fresh && (
              <li id={`${id}-${left.length}`} role="option" aria-selected={active === left.length} onMouseDown={(event) => event.preventDefault()} onClick={() => add(left.length)}>
                <Icon name="plus" size="xs" />
                <span>{w.newTag(text.trim())}</span>
              </li>
            )}
          </ul>
        )}
      </div>
    </div>
  );
}

function Note({ note, onChange }: { note: string; onChange?: (note: string) => void }) {
  const w = useFileWords();
  const [draft, setDraft] = useState(note);
  const [from, setFrom] = useState(note);
  const id = useId();
  if (from !== note) {
    setFrom(note);
    setDraft(note);
  }
  return (
    <div className="du-files-info-part">
      <h4 id={id}>{w.notes}</h4>
      {onChange ? (
        <Area
          aria-labelledby={id}
          className="du-files-info-note"
          value={draft}
          placeholder={w.writeNote}
          minRows={2}
          onChange={setDraft}
          onBlur={() => draft !== note && onChange(draft)}
          onKeyDown={(event) => {
            if (composing(event)) return;
            if (event.key === "Enter" && (event.ctrlKey || event.metaKey)) event.currentTarget.blur();
            else if (event.key === "Escape" && draft !== note) {
              event.stopPropagation();
              setDraft(note);
            }
          }}
        />
      ) : (
        <p>{note}</p>
      )}
    </div>
  );
}

/* ---------- 空间用量 ---------- */

export interface StorageShare {
  kind: FileKind;
  bytes: number;
}

export interface StorageMeterProps extends RootProps<HTMLElement> {
  shares: readonly StorageShare[];
  /** 一共有多少空间。不写就只比较各类占多少。 */
  capacity?: number;
  /** 用到几成时提醒，默认九成。 */
  warnAt?: number;
  selectedKind?: FileKind | null;
  onSelectKind?: (kind: FileKind | null) => void;
  label?: string;
}

/** 空间用在哪了。点一类可以筛出来。 */
export function StorageMeter({ shares, capacity, warnAt = 0.9, selectedKind = null, onSelectKind, label: ownLabel, className, style, ref }: StorageMeterProps) {
  const w = useFileWords();
  const label = ownLabel ?? w.space;
  const used = shares.reduce((sum, share) => sum + share.bytes, 0);
  const whole = Math.max(capacity ?? used, used, 1);
  const sorted = [...shares].filter((share) => share.bytes > 0).sort((a, b) => b.bytes - a.bytes);
  const part = capacity ? used / capacity : 0;
  const tight = part >= warnAt;
  const hues: Record<FileKind, string> = {
    folder: "2", image: "4", video: "7", audio: "8", document: "5", pdf: "1", sheet: "3", slides: "2", text: "6", code: "6", design: "8", model: "5", font: "7", archive: "2", other: "6",
  };
  const paint = (kind: FileKind) => ({ background: kind === "other" ? "var(--du-faint, var(--du-subtle))" : `var(--du-hue-${hues[kind]})` });
  return (
    <section style={style} ref={ref} aria-label={label} className={cx("du-files-root du-files-meter", className)}>
      <p className="du-files-meter-text">
        <strong>{formatBytes(used)}</strong>
        {capacity !== undefined && <span> / {formatBytes(capacity)}</span>}
        {tight && <em>{part >= 1 ? w.spaceFull : w.onlyLeft(formatBytes(capacity! - used))}</em>}
      </p>
      <div className="du-files-meter-bar" data-tight={tight || undefined} role="img" aria-label={w.usedOf(formatBytes(used), capacity === undefined ? "" : w.ofTotal(formatBytes(capacity)))}>
        {sorted.map((share) => (
          <span key={share.kind} data-dim={(selectedKind !== null && selectedKind !== share.kind) || undefined} title={`${kindLabel(w, share.kind)} ${formatBytes(share.bytes)}`} style={{ width: `${(share.bytes / whole) * 100}%`, ...paint(share.kind) }} />
        ))}
      </div>
      <ul className="du-files-meter-list">
        {sorted.map((share) => {
          const inside = (
            <>
              <span className="du-files-dot" style={paint(share.kind)} />
              <span>{kindLabel(w, share.kind)}</span>
              <span className="du-files-num">{formatBytes(share.bytes)}</span>
            </>
          );
          return (
            <li key={share.kind}>
              {onSelectKind ? (
                <button type="button" aria-pressed={selectedKind === share.kind} onClick={() => onSelectKind(selectedKind === share.kind ? null : share.kind)}>
                  {inside}
                </button>
              ) : (
                <span>{inside}</span>
              )}
            </li>
          );
        })}
      </ul>
    </section>
  );
}
