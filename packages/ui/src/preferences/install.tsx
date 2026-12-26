import { cx } from "../foundation/utils.ts";
import type { RootProps } from "../foundation/utils.ts";
import { NativeSelect } from "../foundation/input.tsx";
import { useId, type ReactNode } from "react";
import { Button } from "../foundation/button.tsx";
import { ExtensionCard, type ExtensionItem, type ExtensionCardProps } from "./extensions.tsx";
import { Preference, type SettingSource } from "./settings.tsx";
import { SettingsRows } from "./rows.tsx";
import { usePreferenceWords } from "./words.ts";
import "./preferences.css";

export interface ExtensionVersionsProps extends RootProps {
  /** 由宿主给出每一栏的实际内容，可以是版本名、停用状态或一组贡献。 */
  current: ReactNode;
  next: ReactNode;
  description?: ReactNode;
  actions?: ReactNode;
}

export function ExtensionVersions({ current, next, description, actions, className, style, ref }: ExtensionVersionsProps) {
  const words = usePreferenceWords();
  return <div style={style} ref={ref} className={cx("du-preferences-versions", className)}>
    <dl>
      <div><dt>{words.running}</dt><dd>{current}</dd></div>
      <div><dt>{words.next}</dt><dd>{next}</dd></div>
    </dl>
    {description != null && <div role="status" className="du-preferences-sub">{description}</div>}
    {actions && <div className="du-preferences-actions">{actions}</div>}
  </div>;
}

export interface ExtensionReviewProps extends RootProps<HTMLElement> {
  /** 检查、选择、安装等动作均由调用者决定。此处可以只有来源和检查状态。 */
  source: ReactNode;
  summary?: ReactNode;
  programs?: readonly { id: string; name: string; description?: ReactNode }[];
  candidates: readonly ExtensionItem[];
  onAction: ExtensionCardProps["onAction"];
  details?: (item: ExtensionItem) => ReactNode;
  /** 候选之外能做的事，例如换一个来源，或按另一种方式安装。 */
  actions?: ReactNode;
  onClose?: () => void;
}

/** 文件夹、目录、连接器等来源都可共用一张预览。卡片的动作和结果来自宿主。 */
export function ExtensionReview({ source, summary, programs, candidates, onAction, details, actions, onClose, className, style, ref }: ExtensionReviewProps) {
  const id = useId(), words = usePreferenceWords();
  return <section style={style} ref={ref} className={cx("du-preferences du-preferences-review", className)} aria-labelledby={id}>
    <div className="du-preferences-bar">
      <strong className="du-preferences-title" id={id}>{words.review}</strong>
      {onClose && <Button variant="ghost" size="sm" onClick={onClose}>{words.closeReview}</Button>}
    </div>
    <div className="du-preferences-sub">{source}</div>
    {summary != null && <div role="status">{summary}</div>}
    {!!programs?.length && <div className="du-preferences-programs">
      <strong>{words.programs}</strong>
      <ul>{programs.map(program => <li key={program.id}>
        <code>{program.name}</code> {program.description}
      </li>)}</ul>
    </div>}
    {actions && <div className="du-preferences-actions">{actions}</div>}
    {candidates.length > 0 && <div className="du-preferences-shelf">
      {candidates.map(item => <ExtensionCard key={item.id} item={item} initialOpen
        onAction={onAction} details={details?.(item)} />)}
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
export interface CapabilityRulesProps<T extends string> extends RootProps {
  rules: readonly CapabilityRule<T>[];
  /** undefined 撤回本层的选择。生效值由调用者重新提供。 */
  onChange: (id: string, value: T | undefined) => void;
}

export function CapabilityRules<T extends string>({ rules, onChange, className, style, ref }: CapabilityRulesProps<T>) {
  return <SettingsRows style={style} ref={ref} className={cx("du-preferences", className)}>
    {rules.map(rule => {
      const format = (value: T) => rule.options.find(choice => choice.value === value)?.label ?? value;
      return <div key={rule.id}>
        <Preference title={rule.title} description={rule.description} inherited={rule.inherited}
          override={rule.override} format={format} error={rule.error}
          onChange={value => onChange(rule.id, value)}>
          {({ id, value, onChange: set, "aria-describedby": hint }) =>
            <NativeSelect size="sm" id={id} value={value} aria-describedby={hint} disabled={!!rule.locked} title={rule.locked} onChange={next => set(next as T)}>
              {!rule.options.some(option => option.value === value) && <option disabled value={value}>{format(value)}</option>}
              {rule.options.map(option => <option key={option.value} value={option.value} disabled={option.disabled}>{option.label}</option>)}
            </NativeSelect>}
        </Preference>
      </div>;
    })}
  </SettingsRows>;
}
