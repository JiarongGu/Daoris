import { NativeSelect } from "../foundation/input.tsx";
import { Checkbox } from "../forms/choice/Choice.tsx";
import { SearchField } from "../forms/inputs/Text.tsx";
import { Button } from "../foundation/button.tsx";
import { useId, useState, type ReactNode } from "react";
import "./preferences.css";

export interface Scope {
  id: string;
  name: string;
  hint?: string;
}
export interface SettingSource<T> extends Scope {
  value: T;
}

export interface PreferenceProps<T> {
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
  labels?: Partial<{ inherit: string; source: string; restore: string; here: string }>;
}

/** 一条受控设置。恢复继承时把 undefined 交回调用方，随后显示上级的实时值。 */
export function Preference<T>({ title, description, inherited, override, children, onChange, format, error, labels }: PreferenceProps<T>) {
  const id = useId();
  const active = inherited[inherited.length - 1]!;
  const local = override !== undefined;
  const effective = local ? override : active.value;
  return <div className="du-preferences-row" data-local={local || undefined}>
    <div className="du-preferences-name">
      <label htmlFor={id}>{title}</label>
      <div id={id + "-help"}>
        {description && <div className="du-preferences-sub">{description}</div>}
        {error && <div role="alert" className="du-preferences-error">{error}</div>}
      </div>
      <div className="du-preferences-commands">
        <details>
          <summary>{local ? labels?.here ?? "此处已修改" : (labels?.inherit ?? "沿用") + " · " + active.name}</summary>
          <ol aria-label={labels?.source ?? "配置来源"}>{inherited.map(source =>
            <li key={source.id}><span title={source.hint}>{source.name}</span><b>{format(source.value)}</b></li>)}
            {local && <li><span>{labels?.here ?? "此处已修改"}</span><b>{format(override)}</b></li>}
          </ol>
        </details>
        {local && <Button size="sm" variant="ghost" onClick={() => onChange(undefined)}>
          {labels?.restore ?? "恢复继承"}
        </Button>}
      </div>
    </div>
    <div className="du-preferences-control">{children({ id, "aria-describedby": id + "-help", value: effective, onChange })}</div>
  </div>;
}

export interface SettingsGroup {
  id: string;
  title: string;
  description?: string;
  items: readonly { id: string; title: string; terms?: string; modified?: boolean; content: ReactNode }[];
}

export interface SettingsDirectoryProps {
  groups: readonly SettingsGroup[];
  scopes?: readonly Scope[];
  scope?: string;
  onScopeChange?: (id: string) => void;
  labels?: Partial<{ scope: string; search: string; changed: string; empty: string; reset: string }>;
}

function matches(query: string, values: (string | undefined)[]) {
  const text = values.join(" ").normalize("NFKC").toLocaleLowerCase();
  return query.trim().normalize("NFKC").toLocaleLowerCase().split(/\s+/).every(part => text.includes(part));
}

/** 设置目录保留过滤前的控件状态。切换作用域时由父组件提供相应的值。 */
export function SettingsDirectory({ groups, scopes, scope, onScopeChange, labels }: SettingsDirectoryProps) {
  const [query, search] = useState("");
  const [changed, only] = useState(false);
  const visible = groups.map(group => {
    const items = group.items.map(item => (!changed || item.modified) && matches(query, [group.title, group.description, item.title, item.terms]));
    return { group, items };
  });
  const empty = visible.every(({ items }) => !items.some(Boolean));
  const name = labels?.search ?? "搜索设置";
  return <div className="du-preferences">
    <div className="du-preferences-bar">
      {scopes && <NativeSelect size="sm" aria-label={labels?.scope ?? "设置范围"} value={scope} onChange={onScopeChange}>
        {scopes.map(s => <option key={s.id} value={s.id}>{s.name}</option>)}
      </NativeSelect>}
      <SearchField label={name} value={query} onChange={search} />
      <Checkbox checked={changed} onChange={on => only(on)} label={labels?.changed ?? "仅看已修改"} />
    </div>
    {empty && <div className="du-preferences-blank" role="status">
      {labels?.empty ?? "没有符合条件的设置"}
      <Button size="sm" variant="ghost" onClick={() => { search(""); only(false); }}>{labels?.reset ?? "清除筛选"}</Button>
    </div>}
    {visible.map(({ group, items }) => <section key={group.id} hidden={!items.some(Boolean)}>
      <h3>{group.title}</h3>
      {group.description && <p className="du-preferences-sub">{group.description}</p>}
      <div className="du-preferences-list">
        {group.items.map((item, i) => <div key={item.id} hidden={!items[i]}>{item.content}</div>)}
      </div>
    </section>)}
  </div>;
}

export interface ChangeBarProps {
  /** 例如待保存的项、重启提示，也可以是冲突或错误。 */
  children: ReactNode;
  busy?: boolean;
  onSave: () => void;
  onUndo: () => void;
  labels?: Partial<{ save: string; saving: string; discard: string }>;
}

export function ChangeBar({ children, busy, onSave, onUndo, labels }: ChangeBarProps) {
  return <div className="du-preferences-save" aria-busy={busy}>
    <div role="status">{children}</div>
    <Button size="sm" variant="ghost" disabled={busy} onClick={onUndo}>{labels?.discard ?? "撤销修改"}</Button>
    <Button size="sm" variant="solid" busy={busy} onClick={onSave}>
      {busy ? labels?.saving ?? "保存中…" : labels?.save ?? "应用"}
    </Button>
  </div>;
}

export { matches as matchesPreference };
