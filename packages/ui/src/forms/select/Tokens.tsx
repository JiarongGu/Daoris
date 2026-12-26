import { useId, useMemo, useRef, useState } from "react";
import type { ReactNode, Ref } from "react";
import { Icon } from "../../foundation/Icon.tsx";
import { writeClipboard, type RootProps } from "../../foundation/utils.ts";
import { composing, cx, mod, useControlled, useMergedRef } from "../core/base.ts";
import type { ChangeMeta, ValueChange } from "../core/base.ts";
import { Popup } from "../core/Popup.tsx";
import { useWords } from "../core/words.tsx";
import { useControl } from "../field/Field.tsx";
import type { ControlProps } from "../field/Field.tsx";
import { Frame } from "../inputs/Frame.tsx";
import { OptionList, useWalk } from "./List.tsx";
import { buildRows, useSource } from "./options.ts";
import type { Loader, Option } from "./options.ts";
import "../styles/base.css";
import "../styles/select.css";

export interface TokenFieldProps extends ControlProps, Pick<RootProps, "className" | "style"> {
  value?: readonly string[];
  defaultValue?: readonly string[];
  onChange?: ValueChange<string[]>;
  placeholder?: string;
  /** 建议；写建议以外的也可以 */
  options?: readonly Option<string>[];
  load?: Loader<string>;
  /** 每一段先过一遍：去空格、统一大小写 */
  tidy?: (text: string) => string;
  /** 不合格的返回说明。不合格的仍然收下并标红，让人就地改，而不是把粘贴的内容丢掉 */
  check?: (text: string) => string | null | undefined;
  max?: number;
  /** 除回车外还在哪些字符处断开 */
  splitOn?: RegExp;
  start?: ReactNode;
  ref?: Ref<HTMLInputElement>;
}

/** 一段一段地填：标签、邮箱、文件规则。中文逗号、顿号、分号也认；双击或回车可以改已有的一段。 */
export function TokenField(props: TokenFieldProps) {
  const {
    value, defaultValue, onChange: onValueChange, placeholder, options, load, tidy = (text) => text.trim(), check, max = Infinity,
    splitOn = /[\n\t,，、;；]+/, className, start, ref, ...rest
  } = props;
  const words = useWords();
  const listId = useId();
  const noteId = useId();
  const [now, set] = useControlled<readonly string[], [ChangeMeta]>(
    value, defaultValue ?? [], onValueChange as ((next: readonly string[], meta: ChangeMeta) => void) | undefined,
  );
  const [text, setText] = useState("");
  const [note, setNote] = useState("");
  const [aimed, setAimed] = useState(-1);
  const [editing, setEditing] = useState<{ at: number; text: string } | null>(null);
  const [open, setOpen] = useState(false);
  const [chosen, setChosen] = useState(false);
  const frame = useRef<HTMLDivElement>(null);
  const box = useRef<HTMLInputElement>(null);
  const merged = useMergedRef(box, ref);

  const problems = now.map((one) => check?.(one) || null);
  const firstWrong = problems.findIndex(Boolean);
  const control = useControl({
    ...rest,
    invalid: rest.invalid ?? (firstWrong >= 0 || undefined),
    "aria-describedby": [rest["aria-describedby"], noteId].filter(Boolean).join(" "),
  });
  const still = control.disabled || control.readOnly;

  const suggests = options !== undefined || load !== undefined;
  const source = useSource({ options, load, query: text, open: open && suggests });
  const rows = useMemo(
    () => buildRows(source.options.filter((option) => !now.includes(option.value)), text, load ? false : true),
    [source.options, now, text, load],
  );
  const walk = useWalk(rows, { id: listId, reset: `${open}:${text}` });
  const visible = open && suggests && !still && !editing && rows.length > 0;

  const add = (parts: readonly string[], reason: ChangeMeta["reason"]) => {
    const next = [...now];
    let said = "";
    for (const part of parts.map(tidy).filter(Boolean)) {
      if (next.includes(part)) said = words.tokenRepeated(part);
      else if (next.length >= max) said = words.limitReached(max);
      else next.push(part);
    }
    if (next.length !== now.length) set(next, { reason });
    setNote(said);
    return next.length > now.length;
  };
  const take = (raw: string) => {
    if (!raw.trim()) return;
    // 重复的留在框里，让人看见是哪一个
    if (add([raw], "create") || !tidy(raw)) setText("");
  };
  const drop = (at: number, aim = -1) => {
    set(now.filter((_, index) => index !== at), { reason: "remove" });
    setNote("");
    setAimed(aim);
  };
  const finishEdit = () => {
    if (!editing) return;
    const next = tidy(editing.text);
    setEditing(null);
    if (!next) return drop(editing.at);
    if (next === now[editing.at]) return;
    if (now.includes(next)) return setNote(words.tokenRepeated(next));
    set(now.map((one, at) => (at === editing.at ? next : one)), { reason: "type" });
    setNote("");
  };

  const said = note || (firstWrong >= 0 ? problems[firstWrong] || words.tokenInvalid(now[firstWrong]!) : "");
  return (
    <div style={props.style}
      className={cx("du-forms-multi", className)}
      onBlur={(event) => {
        if (event.currentTarget.contains(event.relatedTarget)) return;
        // 写了一半就离开，也算写完了
        take(text);
        setOpen(false);
        setAimed(-1);
      }}
    >
      <Frame ref={frame} control={control} multiline start={start} className="is-tags">
        <div className="du-forms-tags">
          {now.map((one, at) => (editing?.at === at ? (
            <span key={`${at}:edit`} className="du-forms-token is-editing">
              <input
                autoFocus
                aria-label={words.editInline(one)}
                size={Math.max(2, editing.text.length + 1)}
                value={editing.text}
                onFocus={(event) => event.currentTarget.select()}
                onChange={(event) => setEditing({ at, text: event.target.value })}
                onBlur={finishEdit}
                onKeyDown={(event) => {
                  event.stopPropagation();
                  if (composing(event)) return;
                  if (event.key === "Enter") {
                    event.preventDefault();
                    finishEdit();
                    box.current?.focus();
                  } else if (event.key === "Escape") {
                    event.preventDefault();
                    setEditing(null);
                    box.current?.focus();
                  }
                }}
              />
            </span>
          ) : (
            <span
              key={`${at}:${one}`}
              className={cx("du-forms-token", aimed === at && "is-aimed", problems[at] && "is-wrong")}
              title={problems[at] ?? one}
              onDoubleClick={() => {
                if (!still) setEditing({ at, text: one });
              }}
            >
              <span className="du-forms-token-label">{one}</span>
              {still ? null : (
                <button type="button" tabIndex={-1} aria-label={words.removeItem(one)} onMouseDown={(event) => event.preventDefault()} onClick={() => drop(at)}>
                  <Icon name="close" size="xs" />
                </button>
              )}
            </span>
          )))}
          <input
            {...control.native}
            ref={merged}
            role={suggests ? "combobox" : undefined}
            aria-autocomplete={suggests ? "list" : undefined}
            aria-expanded={suggests ? visible : undefined}
            aria-controls={visible ? listId : undefined}
            aria-activedescendant={visible && chosen && walk.active >= 0 ? walk.rowId(walk.active) : undefined}
            aria-required={control.required || undefined}
            autoComplete="off"
            spellCheck={false}
            className="du-forms-input"
            size={Math.max(4, text.length + 1)}
            placeholder={now.length ? undefined : placeholder ?? words.tokenHint}
            disabled={control.disabled}
            readOnly={control.readOnly}
            value={text}
            onFocus={() => setOpen(true)}
            onChange={(event) => {
              const next = event.target.value;
              setNote("");
              setAimed(-1);
              setChosen(false);
              setOpen(true);
              // 组词途中不断开：顿号可能是输入法正在换的字
              if (!(event.nativeEvent as InputEvent).isComposing && splitOn.test(next)) {
                const parts = next.split(splitOn);
                const last = parts.pop() ?? "";
                add(parts, "create");
                setText(last);
              } else setText(next);
            }}
            onCompositionEnd={(event) => {
              const next = event.currentTarget.value;
              if (!splitOn.test(next)) return;
              const parts = next.split(splitOn);
              setText(parts.pop() ?? "");
              add(parts, "create");
            }}
            onPaste={(event) => {
              const pasted = event.clipboardData.getData("text/plain");
              if (still || !splitOn.test(pasted.trim())) return;
              event.preventDefault();
              add((text + pasted).split(splitOn), "paste");
              setText("");
            }}
            onKeyDown={(event) => {
              if (still || composing(event)) return;
              if (event.key === "Enter") {
                if (aimed >= 0) {
                  event.preventDefault();
                  setEditing({ at: aimed, text: now[aimed]! });
                  setAimed(-1);
                } else if (visible && chosen && walk.row?.kind === "option") {
                  event.preventDefault();
                  add([walk.row.option.value], "pick");
                  setText("");
                  setChosen(false);
                } else if (text.trim()) {
                  event.preventDefault();
                  take(text);
                }
              } else if (event.key === "Backspace" && text === "" && now.length) {
                event.preventDefault();
                if (aimed >= 0) drop(aimed, Math.min(aimed, now.length - 2));
                else setAimed(now.length - 1);
              } else if (event.key === "Delete" && aimed >= 0) {
                event.preventDefault();
                drop(aimed, aimed < now.length - 1 ? aimed : -1);
              } else if (event.key === "ArrowLeft" && event.currentTarget.selectionEnd === 0 && now.length) {
                event.preventDefault();
                setAimed(aimed < 0 ? now.length - 1 : Math.max(0, aimed - 1));
              } else if (event.key === "ArrowRight" && aimed >= 0) {
                event.preventDefault();
                setAimed(aimed + 1 < now.length ? aimed + 1 : -1);
              } else if (event.key === "Escape" && aimed >= 0) {
                event.preventDefault();
                event.stopPropagation();
                setAimed(-1);
              } else if (mod(event) && event.key.toLowerCase() === "c" && aimed >= 0) {
                event.preventDefault();
                void writeClipboard(now[aimed]!);
              } else if (visible && event.key === "ArrowDown" && !chosen) {
                event.preventDefault();
                setChosen(true);
              } else if (visible && event.key !== "Home" && event.key !== "End" && walk.onKey(event)) setChosen(true);
            }}
          />
        </div>
      </Frame>
      <span id={noteId} role="status" className={cx("du-forms-token-note", firstWrong >= 0 && "is-wrong")}>{said}</span>
      <Popup open={visible} onClose={() => setOpen(false)} anchor={frame} width="equal" className={cx("du-forms-picker", !chosen && "is-loose")}>
        <OptionList
          walk={walk}
          source={source}
          query={text}
          picked={() => false}
          onSelect={(row) => {
            if (row.kind !== "option") return;
            add([row.option.value], "pick");
            setText("");
          }}
        />
      </Popup>
    </div>
  );
}
