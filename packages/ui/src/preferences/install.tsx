import { NativeSelect } from "../foundation/input.tsx";
import { useId, type ReactNode } from "react";
import { Button } from "../foundation/button.tsx";
import { ExtensionCard, type ExtensionItem, type ExtensionCardProps } from "./extensions.tsx";
import { Preference, type SettingSource } from "./settings.tsx";
import "./preferences.css";

export interface ExtensionVersionsProps {
  /** 由宿主给出每一栏的实际内容，可以是版本名、停用状态或一组贡献。 */
  current: ReactNode;
  next: ReactNode;
  description?: ReactNode;
  actions?: ReactNode;
  labels?: Partial<{ current: string; next: string }>;
}

export function ExtensionVersions({ current, next, description, actions, labels }: ExtensionVersionsProps) {
  return <div className="du-preferences-versions">
    <dl>
      <div><dt>{labels?.current ?? "正在运行"}</dt><dd>{current}</dd></div>
      <div><dt>{labels?.next ?? "下次启动"}</dt><dd>{next}</dd></div>
    </dl>
    {description != null && <div role="status" className="du-preferences-sub">{description}</div>}
    {actions && <div className="du-preferences-actions">{actions}</div>}
  </div>;
}

export interface ExtensionReviewProps {
  /** 检查、选择、安装等动作均由调用者决定。此处可以只有来源和检查状态。 */
  source: ReactNode;
  summary?: ReactNode;
  programs?: readonly { id: string; name: string; detail?: ReactNode }[];
  candidates: readonly ExtensionItem[];
  onAction: ExtensionCardProps["onAction"];
  details?: (item: ExtensionItem) => ReactNode;
  /** 候选之外能做的事，例如换一个来源，或按另一种方式安装。 */
  actions?: ReactNode;
  onClose?: () => void;
  labels?: ExtensionCardProps["labels"] & Partial<{ close: string; programs: string; title: string }>;
}

/** 文件夹、目录、连接器等来源都可共用一张预览。卡片的动作和结果来自宿主。 */
export function ExtensionReview({ source, summary, programs, candidates, onAction, details, actions, onClose, labels }: ExtensionReviewProps) {
  const id = useId();
  return <section className="du-preferences du-preferences-review" aria-labelledby={id}>
    <div className="du-preferences-bar">
      <strong className="du-preferences-title" id={id}>{labels?.title ?? "检查扩展"}</strong>
      {onClose && <Button variant="ghost" size="sm" onClick={onClose}>{labels?.close ?? "关闭预览"}</Button>}
    </div>
    <div className="du-preferences-sub">{source}</div>
    {summary != null && <div role="status">{summary}</div>}
    {!!programs?.length && <div className="du-preferences-programs">
      <strong>{labels?.programs ?? "将启动的程序"}</strong>
      <ul>{programs.map(program => <li key={program.id}>
        <code>{program.name}</code> {program.detail}
      </li>)}</ul>
    </div>}
    {actions && <div className="du-preferences-actions">{actions}</div>}
    {candidates.length > 0 && <div className="du-preferences-shelf">
      {candidates.map(item => <ExtensionCard key={item.id} item={item} initialOpen
        onAction={onAction} details={details?.(item)} labels={labels} />)}
    </div>}
  </section>;
}

export interface CapabilityRule<T extends string> {
  id: string;
  title: string;
  description?: ReactNode;
  inherited: readonly [SettingSource<T>, ...SettingSource<T>[]];
  override?: T;
  options: readonly { value: T; label: string; disabled?: boolean }[];
  error?: ReactNode;
  /** 现在不能改的原因。 */
  locked?: string;
}
export interface CapabilityRulesProps<T extends string> {
  rules: readonly CapabilityRule<T>[];
  /** undefined 撤回本层的选择。生效值由调用者重新提供。 */
  onChange: (id: string, value: T | undefined) => void;
  labels?: Partial<{ inherit: string; source: string; restore: string; here: string }>;
}

export function CapabilityRules<T extends string>({ rules, onChange, labels }: CapabilityRulesProps<T>) {
  return <div className="du-preferences du-preferences-list">
    {rules.map(rule => {
      const format = (value: T) => rule.options.find(choice => choice.value === value)?.label ?? value;
      return <div key={rule.id}>
        <Preference title={rule.title} description={rule.description} inherited={rule.inherited}
          override={rule.override} format={format} error={rule.error} labels={labels}
          onChange={value => onChange(rule.id, value)}>
          {({ id, value, onChange: set, "aria-describedby": hint }) =>
            <NativeSelect size="sm" id={id} value={value} aria-describedby={hint} disabled={!!rule.locked} title={rule.locked} onChange={next => set(next as T)}>
              {!rule.options.some(option => option.value === value) && <option disabled value={value}>{format(value)}</option>}
              {rule.options.map(option => <option key={option.value} value={option.value} disabled={option.disabled}>{option.label}</option>)}
            </NativeSelect>}
        </Preference>
      </div>;
    })}
  </div>;
}
