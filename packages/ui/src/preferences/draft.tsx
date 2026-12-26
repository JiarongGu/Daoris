import { useEffect, useLayoutEffect, useRef, useState, type ComponentPropsWithRef, type KeyboardEvent, type ReactNode } from "react";
import { Button } from "../foundation/button.tsx";
import { Callout } from "../foundation/feedback.tsx";
import { useRoving } from "../foundation/hooks.ts";
import { Icon } from "../foundation/icon.tsx";
import { cx, isComposing, type RootProps } from "../foundation/utils.ts";
import { usePreferenceWords } from "./words.ts";
import "./draft.css";
import "./rows.css";

export interface SettingsConflict {
  /** 发生了什么，例如“编辑期间，这项设置已被改动”。 */
  title: ReactNode;
  /** 别处改成了什么。原样显示，换行也留着。 */
  now: ReactNode;
  /** 仍要用自己的。不给就是此处做不到。 */
  onKeep?: () => void;
}

export interface SettingsDraftProps extends Omit<ComponentPropsWithRef<"div">, "children"> {
  children: ReactNode;
  onSave: () => void;
  onDiscard: () => void;
  busy?: boolean;
  /** 现在不能保存的原因。写在按钮旁边，不用停上去才知道。 */
  blocked?: string;
  /** 已经动过。没动过时按 Esc 直接收起，动过就不让一个键丢掉内容。 */
  dirty?: boolean;
  conflict?: SettingsConflict;
}

/** 正在写的一条设置。打开时焦点进来，收起后焦点回到它所在的那一行。Ctrl 或 ⌘ 加回车保存。 */
export function SettingsDraft({ children, onSave, onDiscard, busy, blocked, dirty, conflict, className, onKeyDown, ...rest }: SettingsDraftProps) {
  const box = useRef<HTMLDivElement>(null), words = usePreferenceWords();
  useLayoutEffect(() => {
    const own = box.current!, origin = own.parentElement?.closest<HTMLElement>("[tabindex='-1']");
    // 用方向键走页签的人还没有说要进来。
    if (!document.activeElement?.closest("[role=tablist]")) own.querySelector<HTMLElement>("textarea, input, [role=combobox], button")?.focus();
    return () => {
      const at = document.activeElement;
      if (!at || at === document.body || own.contains(at)) origin?.focus({ preventScroll: true });
    };
  }, []);
  const press = (event: KeyboardEvent<HTMLDivElement>) => {
    onKeyDown?.(event);
    if (event.defaultPrevented || isComposing(event)) return;
    if (event.key === "Enter" && (event.ctrlKey || event.metaKey) && !blocked && !busy) {
      event.preventDefault();
      onSave();
    } else if (event.key === "Escape" && !dirty) {
      event.preventDefault();
      event.stopPropagation();
      onDiscard();
    }
  };
  return <div {...rest} ref={box} aria-busy={busy || undefined} className={cx("du-preferences-draft", className)} onKeyDown={press}>
    {children}
    {conflict && <Callout live tone="warning" title={conflict.title} actions={conflict.onKeep && <Button size="sm" onClick={conflict.onKeep}>{words.keep}</Button>}>
      <span className="du-preferences-draft-label">{words.now}</span>
      <div className="du-preferences-draft-now">{conflict.now}</div>
    </Callout>}
    <div className="du-preferences-draft-foot">
      <span role="status" className="du-preferences-draft-why">{!busy && blocked && <><Icon name="info" size="sm" /> {blocked}</>}</span>
      <Button size="sm" variant="ghost" disabled={busy} onClick={onDiscard}>{words.discard}</Button>
      <Button size="sm" variant="solid" busy={busy} disabledReason={busy ? undefined : blocked} onClick={onSave}>{busy ? words.saving : words.save}</Button>
    </div>
  </div>;
}

export interface SettingsConfirmProps extends Pick<RootProps, "className" | "style"> {
  /** 按钮上的字。 */
  children: string;
  /** 读屏听到的整句，说清动的是哪一个。 */
  label: string;
  /** 再问一次时说明会发生什么。 */
  words: ReactNode;
  confirm: string;
  cancel: string;
  tone?: "danger" | "accent";
  locked?: string;
  /** 一出现就在问，例如人刚从列表里挑了它。 */
  asking?: boolean;
  onConfirm: () => void;
}

/** 影响会一直留着的事，在原地说清后果再做，不弹窗。 */
export function SettingsConfirm({ children, label, words, confirm, cancel, tone = "danger", locked, asking = false, onConfirm, className, style }: SettingsConfirmProps) {
  const [open, ask] = useState(asking), opener = useRef<HTMLButtonElement>(null), first = useRef<HTMLButtonElement>(null), back = useRef(false);
  useEffect(() => {
    if (open) first.current?.focus();
    else if (back.current) opener.current?.focus();
    back.current = false;
  }, [open]);
  const leave = () => { back.current = true; ask(false); };
  if (!open) return <Button className={className} style={style} ref={opener} size="sm" variant="ghost" tone={tone === "danger" ? "danger" : undefined} aria-label={label} disabledReason={locked} onClick={() => ask(true)}>{children}</Button>;
  return <div style={style} role="group" aria-label={label} className={cx("du-preferences-confirm", className)} onKeyDown={event => {
    if (event.key !== "Escape" || isComposing(event)) return;
    event.stopPropagation();
    event.preventDefault();
    leave();
  }}>
    <span>{words}</span>
    <div className="du-preferences-acts">
      <Button ref={first} size="sm" variant="ghost" onClick={leave}>{cancel}</Button>
      <Button size="sm" variant="solid" tone={tone} disabledReason={locked} onClick={() => { ask(false); onConfirm(); }}>{confirm}</Button>
    </div>
  </div>;
}

export interface SettingsChoiceOption {
  value: string;
  label: string;
  /** 选中后的语气。只给有轻重之分的选择，例如允许、询问、拒绝。 */
  tone?: "success" | "warning" | "danger";
}

export interface SettingsChoiceProps extends RootProps {
  label: string;
  options: readonly SettingsChoiceOption[];
  value?: string;
  /** 不能改的原因。 */
  locked?: string;
  onChange: (value: string) => void;
}

/** 两三个里选一个，按下就生效。方向键只移动焦点，不会一路走一路改。 */
export function SettingsChoice({ label, options, value, locked, onChange, className, style, ref }: SettingsChoiceProps) {
  const move = useRoving({ selector: "button", loop: false });
  return <div style={style} ref={ref} role="group" aria-label={label} title={locked} className={cx("du-preferences-choice", className)} onKeyDown={move}>
    {options.map(option => <button key={option.value} type="button" aria-pressed={option.value === value} data-tone={option.tone} disabled={!!locked}
      onClick={() => { if (option.value !== value) onChange(option.value); }}>{option.label}</button>)}
  </div>;
}
