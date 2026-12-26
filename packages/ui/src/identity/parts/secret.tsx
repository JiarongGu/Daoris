import { cx } from "../../foundation/utils.ts";
import type { RootProps } from "../../foundation/utils.ts";
import { useState, type ReactNode } from "react";
import { cleanSecret, looksBroken } from "../core/secret.ts";
import { useAccessWords } from "../settings.tsx";
import { Button, Checkbox, CopyButton, Icon, PasswordField } from "./shared.ts";
import "../styles/base.css";

export interface SecretFieldProps extends RootProps {
  /** undefined 是没动过。已有存好的密钥时，没动过就是保留它。 */
  value: string | undefined;
  onChange: (value: string | undefined) => void;
  /** 已经存好的那个的提示，例如“····9f2c”。 */
  saved?: string;
  /** 存在哪里，由宿主说。 */
  store?: string;
  /** 看出是哪家的钥匙或哪里不对。 */
  recognize?: (secret: string) => { label: string; wrong?: boolean } | undefined;
  placeholder?: string;
  disabled?: boolean;
  autoFocus?: boolean;
  "aria-label"?: string;
}

/** 贴密钥的格子。粘贴时去掉引号、变量名和空白；存好的只露结尾，要换才打开。 */
export function SecretField({ value, onChange, saved, store, recognize, placeholder, disabled, autoFocus, "aria-label": label, className, style, ref }: SecretFieldProps) {
  const words = useAccessWords().secret, kept = saved !== undefined && value === undefined;
  const known = value ? recognize?.(value) : undefined;
  if (kept) return (
    <div style={style} ref={ref} className={cx("du-identity-secret-kept", className)}>
      <Icon name="key" size="md" /><code>{saved}</code>
      {!disabled && <Button size="sm" variant="ghost" onClick={() => onChange("")}>{words.change}</Button>}
    </div>
  );
  return (
    <div style={style} ref={ref} className={cx("du-identity-secret", className)}>
      <PasswordField aria-label={label} value={value ?? ""} placeholder={placeholder ?? words.placeholder} disabled={disabled} autoFocus={autoFocus || saved !== undefined} autoComplete="off" name="secret"
        onChange={onChange}
        onPaste={(event) => {
          const text = event.clipboardData.getData("text"), node = event.currentTarget;
          // 只在整段替换时收拾；插到中间的是人在改，原样放进去。
          if (node.selectionStart !== 0 || node.selectionEnd !== node.value.length) return;
          event.preventDefault();
          onChange(cleanSecret(text));
        }} />
      <div className="du-identity-secret-notes">
        {value && looksBroken(value) ? <span data-tone="warning"><Icon name="warning" size="sm" />{words.broken}</span>
          : known ? <span data-tone={known.wrong ? "warning" : "success"}><Icon name={known.wrong ? "warning" : "check"} size="sm" />{known.label}</span> : null}
        {store && <span><Icon name="lock" size="sm" />{words.storedIn(store)}</span>}
        {saved !== undefined && <Button size="xs" variant="ghost" onClick={() => onChange(undefined)}>{words.keep}</Button>}
      </div>
    </div>
  );
}

export interface SecretOnceProps extends RootProps {
  /** 刚发出来的密钥。关掉之后宿主就不该再给出它。 */
  secret: string;
  title?: ReactNode;
  description?: ReactNode;
  onDone: () => void;
}

/** 只显示这一次的密钥。复制过或说一声已经存好，才让关掉。 */
export function SecretOnce({ secret, title, description, onDone, className, style, ref }: SecretOnceProps) {
  const words = useAccessWords().secret, [safe, setSafe] = useState(false);
  return (
    <div style={style} ref={ref} className={cx("du-identity du-identity-once", className)}>
      <strong>{title ?? words.onceTitle}</strong>
      <p>{description ?? words.onceDetail}</p>
      <div className="du-identity-once-value"><code>{secret}</code><CopyButton value={secret} variant="outline" onCopied={() => setSafe(true)}>{words.copy}</CopyButton></div>
      <div className="du-identity-acts">
        <Checkbox label={words.saved} checked={safe} onChange={setSafe} />
        <Button size="sm" variant="solid" disabledReason={safe ? undefined : words.saveFirst} onClick={onDone}>{words.done}</Button>
      </div>
    </div>
  );
}
