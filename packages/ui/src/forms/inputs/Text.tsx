import { useEffect, useId, useLayoutEffect, useRef, useState } from "react";
import type { ChangeEvent, ComponentProps, KeyboardEvent, ReactNode, Ref } from "react";
import { Shortcut } from "../../foundation/shortcut.tsx";
import { Spinner } from "../../foundation/spinner.tsx";
import { Icon } from "../../foundation/icon.tsx";
import { IconButton, CopyButton } from "../../foundation/button.tsx";
import { composing, countText, cx, mod, useControlled, useEvent, useMergedRef } from "../core/base.ts";
import type { ValueChange } from "../core/base.ts";
import { useWords } from "../core/words.tsx";
import { useControl } from "../field/Field.tsx";
import type { ControlProps } from "../field/Field.tsx";
import { Frame } from "./Frame.tsx";
import "../styles/base.css";
import "../styles/field.css";
import "../styles/select.css";

type Native<T extends "input" | "textarea"> = Omit<
  ComponentProps<T>,
  "value" | "defaultValue" | "onChange" | "size" | "prefix" | "ref" | keyof ControlProps
>;

export interface TextFieldProps extends ControlProps, Native<"input"> {
  value?: string;
  defaultValue?: string;
  onChange?: ValueChange<string>;
  /** 回车或离开时，内容和上次交出去的不一样才触发 */
  onCommit?: (value: string) => void;
  start?: ReactNode;
  end?: ReactNode;
  prefix?: ReactNode;
  suffix?: ReactNode;
  clearable?: boolean;
  copyable?: boolean;
  loading?: boolean;
  /** 字数上限。只提示不截断：截断会吃掉粘贴进来的内容，而且没有人知道 */
  limit?: number;
  ref?: Ref<HTMLInputElement>;
}

function useCommit(value: string, onCommit?: (value: string) => void) {
  const given = useRef(value);
  // 从得到焦点时的内容算起：外面改的值不算这一次的改动
  const begin = useEvent(() => {
    given.current = value;
  });
  const commit = useEvent(() => {
    if (given.current === value) return;
    given.current = value;
    onCommit?.(value);
  });
  return { begin, commit };
}

function Counter({ id, now, limit }: { id: string; now: number; limit: number }) {
  const words = useWords();
  const over = now > limit;
  // 快满了才需要看
  const near = now >= limit * 0.8;
  return (
    <span id={id} className={cx("du-forms-counter", near && "is-near", over && "is-over")}>
      <span aria-hidden="true">{over ? words.overBy(now - limit) : `${now}/${limit}`}</span>
      <span className="du-foundation-hidden">{words.characters(now, limit)}</span>
    </span>
  );
}

function useTextControl<T extends TextFieldProps | TextAreaProps>(props: T) {
  const {
    value, defaultValue = "", onChange: onValueChange, onCommit, limit,
    id, size, disabled, readOnly, required, invalid, "aria-label": label, "aria-labelledby": labelledBy, "aria-describedby": describedBy,
    ...rest
  } = props;
  const counter = useId();
  const [now, set] = useControlled(value, defaultValue, onValueChange);
  const total = limit === undefined ? 0 : countText(now);
  const over = limit !== undefined && total > limit;
  const control = useControl({
    id, size, disabled, readOnly, required, invalid: invalid ?? (over || undefined), "aria-label": label, "aria-labelledby": labelledBy,
    "aria-describedby": [describedBy, limit === undefined ? "" : counter].filter(Boolean).join(" ") || undefined,
  });
  const input = {
    ...control.native,
    value: now,
    disabled: control.disabled,
    readOnly: control.readOnly,
    "aria-required": control.required || undefined,
    onChange: (event: ChangeEvent<HTMLInputElement | HTMLTextAreaElement>) => set(event.target.value, { reason: "type" }),
  };
  const { begin, commit } = useCommit(now, onCommit);
  return { rest, input, control, counter, total, limit, now, set, begin, commit, onCommit };
}

export function TextField(props: TextFieldProps) {
  const { input, control, counter, total, limit, now, set, begin, commit, onCommit, rest: field } = useTextControl(props);
  const {
    start, end, prefix, suffix, clearable, copyable, loading,
    ref, className, onFocus, onBlur, onKeyDown, type = "text", ...rest
  } = field;
  const box = useRef<HTMLInputElement>(null);
  const merged = useMergedRef(box, ref);
  return (
    <Frame
      control={control}
      className={className}
      start={start}
      end={limit !== undefined || copyable || end ? (
        <>
          {limit === undefined ? null : <Counter id={counter} now={total} limit={limit} />}
          {copyable ? <CopyButton size="xs" value={now} disabled={!now} /> : null}
          {end}
        </>
      ) : undefined}
      prefix={prefix}
      suffix={suffix}
      loading={loading}
      onClear={clearable && now !== "" ? () => {
        set("", { reason: "clear" });
        onCommit?.("");
        box.current?.focus();
      } : false}
    >
      <input
        {...rest}
        {...input}
        ref={merged}
        type={type}
        className="du-forms-input"
        onFocus={(event) => {
          begin();
          onFocus?.(event);
        }}
        onBlur={(event) => {
          commit();
          onBlur?.(event);
        }}
        onKeyDown={(event) => {
          onKeyDown?.(event);
          if (event.defaultPrevented || composing(event)) return;
          if (event.key === "Enter") commit();
          if (event.key === "Escape" && clearable && now !== "" && !control.readOnly) {
            event.preventDefault();
            event.stopPropagation();
            set("", { reason: "clear" });
          }
        }}
      />
    </Frame>
  );
}

export interface TextAreaProps extends ControlProps, Native<"textarea"> {
  value?: string;
  defaultValue?: string;
  onChange?: ValueChange<string>;
  onCommit?: (value: string) => void;
  /** 高度随内容长，从 minRows 到 maxRows，再多就在里面滚动 */
  minRows?: number;
  maxRows?: number;
  limit?: number;
  /** 等宽字体，Tab 键缩进（按 Esc 之后 Tab 恢复为移动焦点） */
  code?: boolean;
  /** 底部左侧的动作 */
  footer?: ReactNode;
  ref?: Ref<HTMLTextAreaElement>;
}

export function TextArea(props: TextAreaProps) {
  const { input, control, counter, total, limit, now, begin, commit, rest: area } = useTextControl(props);
  const { minRows = 3, maxRows = 12, code, footer, ref, className, onFocus, onBlur, onKeyDown, style, ...rest } = area;
  const box = useRef<HTMLTextAreaElement>(null);
  const merged = useMergedRef(box, ref);
  const released = useRef(false);

  const fit = useEvent(() => {
    const node = box.current;
    if (!node) return;
    const look = getComputedStyle(node);
    const row = parseFloat(look.lineHeight) || 20;
    const rim = parseFloat(look.paddingTop) + parseFloat(look.paddingBottom);
    node.style.height = "auto";
    const wanted = node.scrollHeight;
    const most = maxRows * row + rim;
    node.style.height = `${Math.max(minRows * row + rim, Math.min(wanted, most))}px`;
    node.style.overflowY = wanted > most + 1 ? "auto" : "hidden";
  });
  useLayoutEffect(fit, [now, minRows, maxRows, control.size, code, fit]);
  useEffect(() => {
    const node = box.current;
    if (!node) return;
    let width = 0;
    const watch = new ResizeObserver(([entry]) => {
      // 只有宽度变了才会改变折行；自己改的高度不算
      const next = Math.round(entry!.contentRect.width);
      if (next !== width) {
        width = next;
        fit();
      }
    });
    watch.observe(node);
    return () => watch.disconnect();
  }, [fit]);

  const indent = (event: KeyboardEvent<HTMLTextAreaElement>) => {
    const node = event.currentTarget;
    const { selectionStart: from, selectionEnd: to } = node;
    const head = now.lastIndexOf("\n", from - 1) + 1;
    if (from === to && !event.shiftKey) {
      // execCommand 让浏览器自己的撤销还能用
      document.execCommand("insertText", false, "  ");
      return;
    }
    const block = now.slice(head, to);
    const next = event.shiftKey ? block.replace(/^ {1,2}/gm, "") : block.replace(/^/gm, "  ");
    if (next === block) return;
    node.setSelectionRange(head, to);
    document.execCommand("insertText", false, next);
    node.setSelectionRange(from === to ? Math.max(head, from - (block.length - next.length)) : head, head + next.length);
  };

  return (
    <Frame control={control} multiline className={cx(code && "is-code", className)}>
      <textarea
        {...rest}
        {...input}
        ref={merged}
        rows={minRows}
        style={style}
        className="du-forms-input du-forms-scroll"
        spellCheck={code ? false : rest.spellCheck}
        onFocus={(event) => {
          begin();
          onFocus?.(event);
        }}
        onBlur={(event) => {
          released.current = false;
          commit();
          onBlur?.(event);
        }}
        onKeyDown={(event) => {
          onKeyDown?.(event);
          if (event.defaultPrevented || composing(event)) return;
          if (code && event.key === "Escape") released.current = true;
          else if (code && event.key === "Tab" && !released.current && !control.readOnly && !mod(event) && !event.altKey) {
            event.preventDefault();
            indent(event);
          } else if (event.key !== "Shift") released.current = false;
        }}
      />
      {footer || limit !== undefined ? (
        <div className="du-forms-frame-foot">
          <div>{footer}</div>
          {limit === undefined ? null : <Counter id={counter} now={total} limit={limit} />}
        </div>
      ) : null}
    </Frame>
  );
}

export interface PasswordFieldProps extends Omit<TextFieldProps, "type" | "copyable" | "clearable" | "limit"> {
  /** 显示强度。传函数可以换成自己的算法，返回 0 到 4 */
  strength?: boolean | ((value: string) => number);
}

/** 粗略估计：长度最要紧，其次是种类；连号、重复、常见词扣分。只作提示，不作门槛。 */
export function passwordStrength(value: string): number {
  if (!value) return 0;
  const kinds = [/[a-z]/, /[A-Z]/, /\d/, /[^\da-zA-Z]/].filter((kind) => kind.test(value)).length;
  let score = value.length / 5 + (kinds - 1) * 0.6;
  if (/(.)\1{2,}/.test(value)) score -= 0.8;
  if (/(?:0123|1234|2345|3456|4567|5678|6789|abcd|qwer|asdf|password|admin)/i.test(value)) score -= 1.2;
  if (new Set(value).size < 5) score -= 1;
  return Math.max(0, Math.min(4, Math.floor(score)));
}

export function PasswordField({ strength, end, onKeyDown, onKeyUp, onBlur, ...props }: PasswordFieldProps) {
  const words = useWords();
  const meter = useId();
  const [shown, setShown] = useState(false);
  const [caps, setCaps] = useState(false);
  const [now, set] = useControlled(props.value, props.defaultValue ?? "", props.onChange);
  const level = strength && now ? (typeof strength === "function" ? strength(now) : passwordStrength(now)) : -1;
  const watch = (event: KeyboardEvent<HTMLInputElement>) => setCaps(event.getModifierState("CapsLock"));
  return (
    <div className="du-forms-password">
      <TextField
        autoComplete="current-password"
        spellCheck={false}
        {...props}
        value={now}
        onChange={set}
        type={shown ? "text" : "password"}
        aria-describedby={[props["aria-describedby"], strength || caps ? meter : ""].filter(Boolean).join(" ") || undefined}
        onKeyDown={(event) => {
          watch(event);
          onKeyDown?.(event);
        }}
        onKeyUp={(event) => {
          watch(event);
          onKeyUp?.(event);
        }}
        onBlur={(event) => {
          setCaps(false);
          onBlur?.(event);
        }}
        end={(
          <>
            {end}
            <IconButton size="xs" icon={shown ? "eyeOff" : "eye"} label={shown ? words.hidePassword : words.showPassword} aria-pressed={shown} onMouseDown={(event) => event.preventDefault()} onClick={() => setShown(!shown)} />
          </>
        )}
      />
      {strength || caps ? (
        <div id={meter} className="du-forms-strength" data-level={level}>
          {strength ? (
            <span className="du-forms-strength-bars" aria-hidden="true">
              {[1, 2, 3, 4].map((step) => <i key={step} className={level >= step ? "is-on" : undefined} />)}
            </span>
          ) : null}
          <span aria-live="polite">
            {caps ? words.capsLock : level >= 0 ? <><span className="du-foundation-hidden">{words.strengthLabel}：</span>{words.strength[level]}</> : null}
          </span>
        </div>
      ) : null}
    </div>
  );
}

export interface SearchFieldProps extends Omit<TextFieldProps, "type" | "onCommit" | "clearable" | "prefix"> {
  /** 找什么。写在框里，也给读屏 */
  label?: string;
  /** 停笔后才发出的查询，适合拿去请求；清空和回车立刻发出 */
  onSearch?: (query: string) => void;
  delay?: number;
  /** 全局快捷键，例如 "k" 表示 Ctrl/⌘ + K */
  hotkey?: string;
  /** 占满一行。平时宽到 320 为止 */
  block?: boolean;
}

/** 搜索框。用拼音选字时先留在框里，选好了才往外报，免得按拼音把结果筛没了。 */
export function SearchField({ label, onSearch, delay = 250, hotkey, block, value, defaultValue = "", onChange: onValueChange, ref, onKeyDown, end, className, ...rest }: SearchFieldProps) {
  const words = useWords();
  const box = useRef<HTMLInputElement>(null);
  const merged = useMergedRef(box, ref);
  const [now, set] = useControlled(value, defaultValue, onValueChange);
  const [draft, setDraft] = useState(now), typing = useRef(false);
  useEffect(() => {
    if (!typing.current) setDraft(now);
  }, [now]);
  const sent = useRef(now);
  const send = useEvent((query: string) => {
    if (sent.current === query) return;
    sent.current = query;
    onSearch?.(query);
  });
  useEffect(() => {
    const timer = setTimeout(() => send(now), now === "" ? 0 : delay);
    return () => clearTimeout(timer);
  }, [now, delay, send]);
  useEffect(() => {
    if (!hotkey) return;
    const listen = (event: globalThis.KeyboardEvent) => {
      if (!mod(event) || event.shiftKey || event.altKey || event.key.toLowerCase() !== hotkey.toLowerCase()) return;
      event.preventDefault();
      box.current?.focus();
      box.current?.select();
    };
    window.addEventListener("keydown", listen);
    return () => window.removeEventListener("keydown", listen);
  }, [hotkey]);
  return (
    <TextField
      placeholder={label ?? words.search}
      aria-label={label}
      spellCheck={false}
      autoComplete="off"
      {...rest}
      className={cx("du-forms-search", block && "is-block", className)}
      type="search"
      role="searchbox"
      enterKeyHint="search"
      ref={merged}
      value={draft}
      onChange={(next, meta) => {
        setDraft(next);
        if (!typing.current) set(next, meta);
      }}
      onCompositionStart={() => { typing.current = true; }}
      onCompositionEnd={(event) => {
        typing.current = false;
        set(event.currentTarget.value, { reason: "type" });
      }}
      clearable
      start={rest.start ?? <Icon name="search" />}
      end={end ?? (hotkey && now === "" ? <Shortcut keys={`mod+${hotkey}`} /> : undefined)}
      onKeyDown={(event) => {
        onKeyDown?.(event);
        if (event.key === "Enter" && !composing(event)) send(now);
      }}
    />
  );
}

export interface InlineEditProps {
  value: string;
  /** 返回 false 或抛错表示没改成，编辑框留着；可以是异步的 */
  onCommit: (value: string) => void | boolean | Promise<void | boolean>;
  /** 用在标签里：“编辑标题” */
  name: string;
  placeholder?: string;
  disabled?: boolean;
  /** 检查内容，返回说明就不让提交 */
  check?: (value: string) => string | null | undefined;
  /** 开始编辑时先选中哪一段；默认全选。改文件名时可以留下扩展名 */
  selection?: (value: string) => [number, number];
  className?: string;
}

/** 点一下就地改字：标题、文件名、会话名。回车或离开保存，Esc 放弃。 */
export function InlineEdit({ value, onCommit, name, placeholder, disabled, check, selection, className }: InlineEditProps) {
  const words = useWords();
  const [draft, setDraft] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const [problem, setProblem] = useState<string | null>(null);
  const box = useRef<HTMLInputElement>(null);
  const back = useRef<HTMLButtonElement>(null);
  const editing = draft !== null;
  const aim = useEvent(() => {
    const node = box.current;
    if (!node) return;
    node.focus();
    const [from, to] = selection?.(node.value) ?? [0, node.value.length];
    node.setSelectionRange(from, to);
  });
  useLayoutEffect(() => {
    if (editing) aim();
  }, [editing, aim]);

  const leave = (focus: boolean) => {
    setDraft(null);
    setProblem(null);
    if (focus) requestAnimationFrame(() => back.current?.focus());
  };
  const finish = async (focus: boolean) => {
    if (draft === null || busy) return;
    const next = draft.trim();
    if (next === value) return leave(focus);
    const wrong = check?.(next);
    if (wrong) return setProblem(wrong);
    setBusy(true);
    try {
      if ((await onCommit(next)) !== false) leave(focus);
    } catch (reason) {
      setProblem(reason instanceof Error ? reason.message : String(reason));
    } finally {
      setBusy(false);
    }
  };

  if (!editing) {
    return (
      <button
        ref={back}
        type="button"
        disabled={disabled}
        className={cx("du-forms-inline", !value && "is-empty", className)}
        aria-label={`${words.editInline(name)}：${value || words.emptyInline}`}
        onClick={() => setDraft(value)}
        onKeyDown={(event) => {
          if (event.key === "F2") setDraft(value);
        }}
      >
        {value || placeholder || words.emptyInline}
      </button>
    );
  }
  return (
    <span className={cx("du-forms-inline is-editing", problem && "is-wrong", className)}>
      {/* 与文字同一格，宽度跟着内容走，不会跳 */}
      <span className="du-forms-inline-size" aria-hidden="true">{draft || placeholder || " "}</span>
      <input
        ref={box}
        aria-label={name}
        aria-invalid={problem ? true : undefined}
        value={draft}
        placeholder={placeholder}
        readOnly={busy}
        onChange={(event) => {
          setDraft(event.target.value);
          setProblem(null);
        }}
        onBlur={() => void finish(false)}
        onKeyDown={(event) => {
          if (composing(event)) return;
          if (event.key === "Enter") {
            event.preventDefault();
            void finish(true);
          } else if (event.key === "Escape") {
            event.preventDefault();
            event.stopPropagation();
            leave(true);
          }
        }}
      />
      {busy ? <Spinner size="xs" /> : null}
      {problem ? <span role="alert" className="du-forms-inline-note">{problem}</span> : null}
    </span>
  );
}
