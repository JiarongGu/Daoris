import { useMergedRef } from "../foundation/hooks.ts";
import type { RootProps } from "../foundation/utils.ts";
import { useFileWords } from "./words.ts";
import { useEffect, useId, useLayoutEffect, useRef, useState } from "react";
import type { DragEvent, KeyboardEvent } from "react";
import { VisuallyHidden } from "../foundation/Text.tsx";
import { Spinner } from "../foundation/Spinner.tsx";
import { Icon } from "../foundation/Icon.tsx";
import { IconButton } from "../foundation/Button.tsx";
import "./base.css";
import "./navigate.css";
import { isOutsideDrag, readFileDrag, wantsCopy } from "./drag.ts";
import type { FileDrag } from "./drag.ts";
import { commandKey, composing, cx, useWidth } from "./hooks.ts";
import { MenuButton } from "../navigation/overlay/MenuButton.tsx";
import type { FileMoveEvent, PathSegment } from "./types.ts";

export interface PathSuggestion {
  /** 选中后填进输入框的完整路径。 */
  path: string;
  /** 显示的名字，不写就显示路径。 */
  label?: string;
  hint?: string;
}

/** 返回一句话表示去不了，什么都不返回表示已经去了。 */
export type PathAnswer = string | null | undefined | void;

export interface PathBarProps extends RootProps {
  path: readonly PathSegment[];
  onNavigate: (id: string) => void;
  /** 路径的文字形式。不写就用各级名字拼。 */
  text?: string;
  /** 拼路径用的分隔符。 */
  separator?: string;

  onBack?: () => void;
  onForward?: () => void;
  onUp?: () => void;
  canBack?: boolean;
  canForward?: boolean;
  canUp?: boolean;

  /** 写了就能直接键入路径。点空白处、Ctrl+L 或 F4 进入。 */
  onSubmitPath?: (text: string) => PathAnswer | Promise<PathAnswer>;
  suggest?: (text: string) => readonly PathSuggestion[] | Promise<readonly PathSuggestion[]>;
  /** 应用负责写剪贴板。返回 false 表示没成。 */
  onCopyPath?: (text: string) => void | boolean | Promise<void | boolean>;

  /** 把文件拖到某一级上。 */
  onMove?: (event: FileMoveEvent) => void;
  canDrop?: (drag: FileDrag, targetId: string) => boolean | string;
  onHoverOpen?: (id: string) => void;

  loading?: boolean;
}

/** 路径：看在哪、回上级、去同级、直接键入。窄的时候收起中间几级，首尾一直看得见。 */
export function PathBar(props: PathBarProps) {
  const w = useFileWords();
  const { path, onNavigate, separator = " / ", onBack, onForward, onUp, onSubmitPath, onCopyPath, onMove, canDrop, onHoverOpen, loading, className } = props;
  const text = props.text ?? path.map((segment) => segment.name).join(separator);
  const [editing, setEditing] = useState(false);
  const [copied, setCopied] = useState<"done" | "failed" | null>(null);
  const [over, setOver] = useState<{ id: string; refusal: string | null } | null>(null);
  const [cut, setCut] = useState<{ from: number; to: number }>({ from: 0, to: 0 });
  const root = useRef<HTMLDivElement>(null);
  const outer = useMergedRef(root, props.ref);
  const room = useRef<HTMLDivElement>(null);
  const ruler = useRef<HTMLDivElement>(null);
  const blank = useRef<HTMLButtonElement>(null);
  const width = useWidth(room);

  /* 先量出每一级的自然宽度，再决定收起哪几级。 */
  const names = path.map((segment) => segment.name).join("\n");
  useLayoutEffect(() => {
    const parts = Array.from(ruler.current?.children ?? []).map((part) => part.getBoundingClientRect().width);
    const total = parts.reduce((sum, part) => sum + part, 0);
    const space = width - 28;
    let from = 0;
    let to = 0;
    if (space > 0 && total > space && parts.length > 2) {
      from = 1;
      to = 1;
      let used = total + 40;
      while (used > space && to < parts.length - 1) {
        used -= parts[to] ?? 0;
        to += 1;
      }
      if (used > space) from = 0;
    }
    setCut((before) => (before.from === from && before.to === to ? before : { from, to }));
  }, [names, width]);

  useEffect(() => {
    if (copied === null) return;
    const timer = setTimeout(() => setCopied(null), 1600);
    return () => clearTimeout(timer);
  }, [copied]);

  const hovering = useRef<{ id: string; timer: ReturnType<typeof setTimeout> } | null>(null);
  const calm = () => {
    if (hovering.current) clearTimeout(hovering.current.timer);
    hovering.current = null;
  };
  useEffect(() => calm, []);

  const receive = (segment: PathSegment, last: boolean) =>
    onMove && {
      onDragOver: (event: DragEvent) => {
        const held = readFileDrag();
        if (!held || isOutsideDrag(event.dataTransfer)) return;
        let refusal: string | null = null;
        if (last) refusal = w.alreadyHere;
        else if (segment.locked) refusal = w.lockedHere;
        else if (held.ids.includes(segment.id)) refusal = w.notInItself;
        else if (canDrop) {
          const answer = canDrop(held, segment.id);
          if (answer !== true) refusal = answer || w.notHere;
        }
        event.preventDefault();
        event.dataTransfer.dropEffect = refusal ? "none" : wantsCopy(event) ? "copy" : "move";
        if (over?.id !== segment.id || over.refusal !== refusal) setOver({ id: segment.id, refusal });
        if (!refusal && onHoverOpen && hovering.current?.id !== segment.id) {
          calm();
          hovering.current = { id: segment.id, timer: setTimeout(() => onHoverOpen(segment.id), 900) };
        }
      },
      onDragLeave: (event: DragEvent) => {
        if (event.currentTarget.contains(event.relatedTarget as Node | null)) return;
        calm();
        setOver(null);
      },
      onDrop: (event: DragEvent) => {
        const held = readFileDrag();
        const refused = over?.id === segment.id && over.refusal !== null;
        calm();
        setOver(null);
        if (!held) return;
        event.preventDefault();
        if (!refused && !last) onMove({ ids: held.ids, entries: held.entries, targetId: segment.id, copy: wantsCopy(event) });
      },
    };

  const step = (segment: PathSegment, index: number) => {
    const last = index === path.length - 1;
    return (
      <li key={segment.id} className="du-files-path-step" data-last={last || undefined}>
        {index > 0 &&
          (segment.siblings && segment.siblings.length > 0 ? (
            <MenuButton
              label={w.siblingsOf(segment.name)}
              size="xs"
              icon="chevronRight"
              className="du-files-path-fork"
              align="start"
              entries={[{ type: "choice", id: "siblings", value: segment.id, options: segment.siblings.map((other) => ({ value: other.id, label: other.name, icon: "folder" })), onChange: onNavigate }]}
            />
          ) : (
            <span className="du-files-path-gap" aria-hidden="true">
              <Icon name="chevronRight" size="xs" />
            </span>
          ))}
        <button
          type="button"
          className="du-files-path-name"
          aria-current={last ? "location" : undefined}
          title={over?.id === segment.id && over.refusal ? over.refusal : segment.name}
          data-over={over?.id === segment.id ? (over.refusal ? "no" : "yes") : undefined}
          onClick={() => onNavigate(segment.id)}
          {...receive(segment, last)}
        >
          {segment.icon ?? (index === 0 && <Icon name="home" size="sm" />)}
          <span>{segment.name}</span>
        </button>
      </li>
    );
  };

  const hidden = path.slice(cut.from, cut.to);
  const copy = async () => {
    try {
      setCopied((await onCopyPath?.(text)) === false ? "failed" : "done");
    } catch {
      setCopied("failed");
    }
  };

  return (
    <div style={props.style}
      ref={outer}
      className={cx("du-files-root du-files-path", className)}
      onKeyDown={(event) => {
        if (event.key === "F4" || (commandKey(event) && event.key.toLowerCase() === "l")) {
          if (!onSubmitPath) return;
          event.preventDefault();
          setEditing(true);
        } else if (event.altKey && !editing) {
          const act = event.key === "ArrowLeft" ? props.canBack && onBack : event.key === "ArrowRight" ? props.canForward && onForward : event.key === "ArrowUp" ? props.canUp !== false && onUp : null;
          if (!act) return;
          event.preventDefault();
          act();
        }
      }}
    >
      {(onBack || onForward || onUp) && (
        <div className="du-files-path-travel">
          {onBack && <IconButton icon="chevronLeft" label={w.back} size="sm" disabled={!props.canBack} onClick={onBack} />}
          {onForward && <IconButton icon="chevronRight" label={w.forward} size="sm" disabled={!props.canForward} onClick={onForward} />}
          {onUp && <IconButton icon="arrowUp" label={w.up} size="sm" disabled={props.canUp === false} onClick={onUp} />}
        </div>
      )}
      <div ref={room} className="du-files-path-field" data-editing={editing || undefined}>
        {editing && onSubmitPath ? (
          <PathInput
            text={text}
            onSubmit={onSubmitPath}
            suggest={props.suggest}
            onClose={(refocus) => {
              setEditing(false);
              if (refocus) requestAnimationFrame(() => blank.current?.focus());
            }}
          />
        ) : (
          <>
            <nav aria-label={w.whereItIs} className="du-files-path-nav">
              <ol className="du-files-path-steps">
                {path.slice(0, cut.from).map((segment, index) => step(segment, index))}
                {hidden.length > 0 && (
                  <li className="du-files-path-step">
                    {cut.from > 0 && (
                      <span className="du-files-path-gap" aria-hidden="true">
                        <Icon name="chevronRight" size="xs" />
                      </span>
                    )}
                    <MenuButton
                      label={w.foldedLevels(hidden.length)}
                      size="xs"
                      align="start"
                      entries={hidden.map((segment) => ({ id: segment.id, label: segment.name, icon: "folder", onSelect: () => onNavigate(segment.id) }))}
                    />
                  </li>
                )}
                {path.slice(cut.to).map((segment, index) => step(segment, cut.to + index))}
              </ol>
            </nav>
            {onSubmitPath && <button ref={blank} type="button" className="du-files-path-blank" aria-label={w.typePath} title={w.typePathKey} onClick={() => setEditing(true)} />}
          </>
        )}
        {loading && <Spinner size="sm" label={w.opening} className="du-files-path-busy" />}
        {onCopyPath && !editing && (
          <IconButton icon={copied === "done" ? "check" : copied === "failed" ? "warning" : "copy"} label={copied === "done" ? w.pathCopied : copied === "failed" ? w.pathNotCopied : w.copyPath} size="xs" className="du-files-path-copy" data-state={copied ?? undefined} onClick={() => void copy()} />
        )}
        <VisuallyHidden role="status">{copied === "done" ? w.pathCopied : copied === "failed" ? w.pathNotCopied : ""}</VisuallyHidden>
        <div ref={ruler} className="du-files-path-ruler" aria-hidden="true">
          {path.map((segment, index) => (
            <span key={segment.id} className="du-files-path-step">
              {index > 0 && <span className="du-files-path-gap" />}
              <span className="du-files-path-name">
                {(segment.icon || index === 0) && <span style={{ width: 14 }} />}
                <span>{segment.name}</span>
              </span>
            </span>
          ))}
        </div>
      </div>
    </div>
  );
}

function PathInput({ text, onSubmit, suggest, onClose }: {
  text: string;
  onSubmit: (text: string) => PathAnswer | Promise<PathAnswer>;
  suggest?: PathBarProps["suggest"];
  onClose: (refocus: boolean) => void;
}) {
  const w = useFileWords();
  const [value, setValue] = useState(text);
  const [problem, setProblem] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const [list, setList] = useState<readonly PathSuggestion[]>([]);
  const [at, setAt] = useState(-1);
  const input = useRef<HTMLInputElement>(null);
  const alive = useRef(true);
  const id = useId();

  useLayoutEffect(() => {
    input.current?.focus();
    input.current?.select();
  }, []);

  useEffect(() => {
    alive.current = true;
    return () => {
      alive.current = false;
    };
  }, []);

  /* 只认最后一次询问的回答，先问后到的丢掉。 */
  useEffect(() => {
    if (!suggest || value === text) {
      setList([]);
      return;
    }
    let stale = false;
    const timer = setTimeout(async () => {
      try {
        const answer = await suggest(value);
        if (stale) return;
        setList(answer.slice(0, 8));
        setAt(-1);
      } catch {
        if (!stale) setList([]);
      }
    }, 120);
    return () => {
      stale = true;
      clearTimeout(timer);
    };
  }, [value, text, suggest]);

  const submit = async (wanted: string) => {
    const target = wanted.trim();
    if (target === "" || target === text) {
      onClose(true);
      return;
    }
    setBusy(true);
    setProblem(null);
    let answer: PathAnswer;
    try {
      answer = await onSubmit(target);
    } catch {
      answer = w.cannotOpen;
    }
    if (!alive.current) return;
    setBusy(false);
    if (answer) {
      setProblem(answer);
      input.current?.focus();
    } else onClose(true);
  };

  const onKeyDown = (event: KeyboardEvent<HTMLInputElement>) => {
    if (composing(event)) return;
    event.stopPropagation();
    if ((event.key === "ArrowDown" || event.key === "ArrowUp") && list.length > 0) {
      event.preventDefault();
      const size = list.length + 1;
      setAt(((at + 1 + (event.key === "ArrowDown" ? 1 : -1) + size) % size) - 1);
    } else if (event.key === "Tab" && list.length > 0 && !event.shiftKey) {
      event.preventDefault();
      setValue(list[Math.max(0, at)]?.path ?? value);
    } else if (event.key === "Enter") {
      event.preventDefault();
      if (!busy) void submit(at >= 0 ? (list[at]?.path ?? value) : value);
    } else if (event.key === "Escape") {
      event.preventDefault();
      if (list.length > 0) setList([]);
      else onClose(true);
    }
  };

  return (
    <div className="du-files-path-edit">
      <input
        ref={input}
        role="combobox"
        aria-label={w.path}
        aria-expanded={list.length > 0}
        aria-controls={`${id}-list`}
        aria-activedescendant={at >= 0 ? `${id}-${at}` : undefined}
        aria-autocomplete="list"
        aria-invalid={problem !== null}
        aria-describedby={problem ? `${id}-problem` : undefined}
        aria-busy={busy}
        value={at >= 0 ? (list[at]?.path ?? value) : value}
        spellCheck={false}
        autoComplete="off"
        className="du-files-path-input"
        onChange={(event) => {
          setValue(event.target.value);
          setProblem(null);
        }}
        onKeyDown={onKeyDown}
        onBlur={() => {
          if (!busy) onClose(false);
        }}
      />
      {busy && <Spinner size="sm" />}
      {problem && (
        <p id={`${id}-problem`} role="alert" className="du-files-path-problem">
          {problem}
        </p>
      )}
      {list.length > 0 && !problem && (
        <ul id={`${id}-list`} role="listbox" aria-label={w.maybePlaces} className="du-files-path-list">
          {list.map((one, index) => (
            <li
              key={one.path}
              id={`${id}-${index}`}
              role="option"
              aria-selected={index === at}
              className="du-files-path-option"
              /* 按下时不能让输入框失去焦点，否则还没点中就关了。 */
              onPointerDown={(event) => event.preventDefault()}
              onMouseDown={(event) => event.preventDefault()}
              onClick={() => void submit(one.path)}
            >
              <Icon name="folder" />
              <span>{one.label ?? one.path}</span>
              {one.hint && <small>{one.hint}</small>}
            </li>
          ))}
        </ul>
      )}
    </div>
  );
}
