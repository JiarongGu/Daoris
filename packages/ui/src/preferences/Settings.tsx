import { cx } from "../foundation/utils.ts";
import type { RootProps } from "../foundation/utils.ts";
import { useId, useState, type ReactNode } from "react";
import { Checkbox } from "../forms/choice/Choice.tsx";
import { SearchField } from "../forms/inputs/Text.tsx";
import { Button, TextButton } from "../foundation/Button.tsx";
import { Empty } from "../foundation/Empty.tsx";
import { InlineMessage } from "../foundation/Feedback.tsx";
import { NativeSelect } from "../foundation/Input.tsx";
import { fold } from "../foundation/search.ts";
import { SettingsOrigins, SettingsPart, SettingsRow, SettingsRows } from "./Rows.tsx";
import { usePreferenceWords } from "./words.ts";
import "./preferences.css";
import "./draft.css";

export interface Scope {
  id: string;
  name: string;
  hint?: string;
}
export interface SettingSource<T> extends Scope {
  value: T;
}

export interface PreferenceProps<T> extends RootProps<HTMLElement> {
  title: string;
  description?: ReactNode;
  /** 默认值优先级最低，后面的来源依次覆盖前面。 */
  inherited: readonly [SettingSource<T>, ...SettingSource<T>[]];
  /** 缺省时沿用上级。false、0 和空字符串都是有效覆盖。 */
  override?: T;
  /** 输入控件可使用提供的 id 和 aria-describedby 关联说明。 */
  children: (props: {
    id: string; "aria-describedby": string; value: T; onChange: (next: T) => void;
  }) => ReactNode;
  onChange: (next: T | undefined) => void;
  format: (value: T) => ReactNode;
  error?: ReactNode;
}

/** 一条受控设置，写明值从哪里来。恢复继承时把 undefined 交回调用方，随后显示上级的实时值。 */
export function Preference<T>({ title, description, inherited, override, children, onChange, format, error, className, style, ref }: PreferenceProps<T>) {
  const id = useId(), words = usePreferenceWords(), [open, show] = useState(false);
  const local = override !== undefined, active = inherited[inherited.length - 1]!;
  const layers = [...inherited.map(({ name, value }) => ({ origin: name, value: format(value) })), ...local ? [{ origin: words.here, value: format(override) }] : []];
  return <SettingsRow className={className} style={style} ref={ref} title={<label htmlFor={id}>{title}</label>} data-local={local || undefined}
    from={<TextButton tone={local ? "accent" : "neutral"} end={open ? "chevronUp" : "chevronDown"} aria-expanded={open} onClick={() => show(!open)}>{local ? words.here : words.inherit(active.name)}</TextButton>}
    description={<span id={id + "-help"}>{description}{error && <InlineMessage tone="danger">{error}</InlineMessage>}</span>}
    control={<>{local && <Button size="sm" variant="ghost" onClick={() => onChange(undefined)}>{words.restore}</Button>}{children({ id, "aria-describedby": id + "-help", value: local ? override : active.value, onChange })}</>}>
    {open && <SettingsOrigins label={words.source} items={layers.map((layer, at) => ({ ...layer, relation: at === layers.length - 1 ? words.inEffect : words.covered }))} />}
  </SettingsRow>;
}

export interface SettingsGroup {
  id: string;
  title: string;
  description?: string;
  items: readonly { id: string; title: string; terms?: string; modified?: boolean; content: ReactNode }[];
}

export interface SettingsDirectoryProps extends RootProps {
  groups: readonly SettingsGroup[];
  scopes?: readonly Scope[];
  scope?: string;
  onScopeChange?: (id: string) => void;
}

export function matchesPreference(query: string, values: readonly (string | undefined)[]) {
  const text = fold(values.join(" "));
  return fold(query).trim().split(/\s+/).every(part => text.includes(part));
}

/** 能查找、能只看改过的一组组设置。过滤只是藏起来，控件的状态还在。切换作用域时由父组件提供相应的值。 */
export function SettingsDirectory({ groups, scopes, scope, onScopeChange, className, style, ref }: SettingsDirectoryProps) {
  const words = usePreferenceWords(), [query, search] = useState(""), [changed, only] = useState(false);
  const visible = groups.map(group => ({
    group, items: group.items.map(item => (!changed || item.modified) && matchesPreference(query, [group.title, group.description, item.title, item.terms])),
  }));
  return <div style={style} ref={ref} className={cx("du-preferences", className)}>
    <div className="du-preferences-bar">
      {scopes && <NativeSelect size="sm" aria-label={words.scope} value={scope} onChange={onScopeChange}>
        {scopes.map(s => <option key={s.id} value={s.id}>{s.name}</option>)}
      </NativeSelect>}
      <SearchField label={words.search} value={query} onChange={search} />
      <Checkbox checked={changed} onChange={on => only(on)} label={words.changed} />
    </div>
    {visible.every(({ items }) => !items.some(Boolean)) && <Empty icon="search" title={words.empty} actions={<Button size="sm" onClick={() => { search(""); only(false); }}>{words.reset}</Button>} />}
    {visible.map(({ group, items }) => <SettingsPart key={group.id} title={group.title} description={group.description} hidden={!items.some(Boolean)}>
      <SettingsRows>{group.items.map((item, i) => <div key={item.id} hidden={!items[i]}>{item.content}</div>)}</SettingsRows>
    </SettingsPart>)}
  </div>;
}

export interface ChangeBarProps extends RootProps {
  /** 例如待保存的项、重启提示，也可以是冲突或错误。 */
  children: ReactNode;
  busy?: boolean;
  onSave: () => void;
  onUndo: () => void;
}

/** 改了几项、还没应用时，停在底部的一条。 */
export function ChangeBar({ children, busy, onSave, onUndo, className, style, ref }: ChangeBarProps) {
  const words = usePreferenceWords();
  return <div style={style} ref={ref} className={cx("du-preferences-draft-foot du-preferences-changebar", className)} aria-busy={busy}>
    <span role="status" className="du-preferences-draft-why">{children}</span>
    <Button size="sm" variant="ghost" disabled={busy} onClick={onUndo}>{words.undo}</Button>
    <Button size="sm" variant="solid" busy={busy} onClick={onSave}>{busy ? words.saving : words.apply}</Button>
  </div>;
}
