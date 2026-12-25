import { Input } from "../foundation/input.tsx";
import { useId, useLayoutEffect, useRef, useState } from "react";
import type { KeyboardEvent } from "react";
import "./base.css";
import { checkName, splitName } from "./format.ts";
import { composing, cx } from "./hooks.ts";

export interface NameFieldProps {
  value: string;
  /** 同一层已有的名字，不含自己。 */
  taken?: readonly string[];
  /** 文件夹没有扩展名，整个名字一起选中。 */
  folder?: boolean;
  /** 正在起第一个名字：不改也算确定。 */
  fresh?: boolean;
  label?: string;
  placeholder?: string;
  /** 替换内置的名字检查。返回 null 表示可以用。 */
  validate?: (name: string) => string | null;
  onCommit: (name: string) => void;
  onCancel: () => void;
  className?: string;
}

/**
 * 就地改名。打开时只选中主名，再按 F2 依次选中全名和扩展名。
 * 回车确定，Esc 放弃；离开时名字能用就保存，不能用就放弃。
 */
export function NameField({ value, taken = [], folder, fresh, label = "新名字", placeholder, validate, onCommit, onCancel, className }: NameFieldProps) {
  const [text, setText] = useState(value);
  const [touched, setTouched] = useState(false);
  const input = useRef<HTMLInputElement>(null);
  const done = useRef(false);
  const round = useRef(0);
  const hint = useId();
  const problem = validate ? validate(text) : checkName(text, taken);
  const changedType = !folder && value !== "" && problem === null && splitName(text.trim()).extension.toLowerCase() !== splitName(value).extension.toLowerCase();

  useLayoutEffect(() => {
    const element = input.current;
    if (!element) return;
    element.focus();
    element.setSelectionRange(0, folder ? value.length : splitName(value).stem.length);
    /* 只在打开时选一次。 */
  }, []);

  const finish = (save: boolean) => {
    if (done.current) return;
    done.current = true;
    const name = text.trim();
    if (save && problem === null && (fresh || name !== value)) onCommit(name);
    else onCancel();
  };

  const onKeyDown = (event: KeyboardEvent<HTMLInputElement>) => {
    event.stopPropagation();
    if (composing(event)) return;
    if (event.key === "Enter") {
      event.preventDefault();
      if (problem && (fresh || text.trim() !== value)) setTouched(true);
      else finish(true);
    } else if (event.key === "Escape") {
      event.preventDefault();
      finish(false);
    } else if (event.key === "F2") {
      event.preventDefault();
      round.current = (round.current + 1) % 3;
      const stem = splitName(text).stem.length;
      const [from, to] = round.current === 0 ? [0, stem] : round.current === 1 ? [0, text.length] : [Math.min(stem + 1, text.length), text.length];
      event.currentTarget.setSelectionRange(from, to);
    }
  };

  const shown = problem !== null && touched && (fresh || text.trim() !== value) ? problem : null;
  return (
    <span className={cx("du-files-rename", className)} onPointerDown={(event) => event.stopPropagation()} onDoubleClick={(event) => event.stopPropagation()} onClick={(event) => event.stopPropagation()}>
      <Input
        ref={input}
        value={text}
        aria-label={label}
        aria-invalid={shown !== null}
        aria-describedby={shown || changedType ? hint : undefined}
        placeholder={placeholder}
        spellCheck={false}
        autoComplete="off"
        className="du-files-rename-input"
        onChange={(next) => {
          setText(next);
          setTouched(true);
        }}
        onBlur={() => finish(true)}
        onKeyDown={onKeyDown}
        onDragStart={(event) => {
          event.preventDefault();
          event.stopPropagation();
        }}
      />
      {shown ? (
        <span id={hint} role="alert" className="du-files-rename-note" data-tone="danger">
          {shown}
        </span>
      ) : (
        changedType && (
          <span id={hint} role="status" className="du-files-rename-note" data-tone="warning">
            扩展名变了，可能打不开
          </span>
        )
      )}
    </span>
  );
}
