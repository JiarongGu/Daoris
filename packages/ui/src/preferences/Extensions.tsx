import { cx } from "../foundation/utils.ts";
import type { RootProps } from "../foundation/utils.ts";
import { Empty } from "../foundation/Empty.tsx";
import { InlineMessage } from "../foundation/Feedback.tsx";
import { ProgressBar } from "../foundation/Loading.tsx";
import { Badge } from "../foundation/Status.tsx";
import { Avatar } from "../foundation/Avatar.tsx";
import type { Tone } from "../foundation/utils.ts";
import { Checkbox } from "../forms/choice/Choice.tsx";
import { SearchField } from "../forms/inputs/Text.tsx";
import { Field, Select, Switch } from "../forms/index.ts";
import { Button } from "../foundation/Button.tsx";
import { useControlled } from "../foundation/hooks.ts";
import { useWords } from "../foundation/words.tsx";
import { useEffect, useId, useRef, useState, type HTMLAttributes, type ReactNode } from "react";
import { matchesPreference } from "./Settings.tsx";
import { usePreferenceWords } from "./words.ts";
import "./preferences.css";
import "./services/services.css";

export interface Contribution {
  id: string;
  title: string;
  hint?: string;
  enabled?: boolean;
  onChange?: (enabled: boolean) => void;
  description?: ReactNode;
}

export interface ExtensionAction {
  id: string;
  label: string;
  primary?: boolean;
  disabled?: boolean;
  busy?: boolean;
  hint?: string;
  /** 先在原处问一次。words 说清会发生什么，label 是确认按钮上的字。 */
  confirm?: { words: ReactNode; label: string };
}

/** 整个扩展的开关。由宿主说明它管哪里、什么时候生效。 */
export interface ExtensionToggle {
  label: string;
  on: boolean;
  disabled?: boolean;
  /** 不能拨动的原因，或拨动后何时生效。 */
  hint?: string;
  onChange: (on: boolean) => void;
}

export interface ExtensionItem {
  id: string;
  title: string;
  description?: string;
  author?: string;
  version?: string;
  installed?: boolean;
  enabled?: boolean;
  emblem?: ReactNode;
  /** 标签由宿主给出，允许任意种类和多种贡献并存。 */
  kinds: readonly string[];
  status?: { label: string; tone?: Tone };
  contributions?: readonly Contribution[];
  actions: readonly ExtensionAction[];
  progress?: { label: string; fraction?: number };
  error?: string;
  toggle?: ExtensionToggle;
  /** 收起时也要看见的话，例如文件有变化、刚才那次操作的结果。 */
  notice?: ReactNode;
  /** 只用来搜索，不显示。 */
  terms?: readonly string[];
}

export interface ExtensionActionsProps extends Pick<RootProps, "className" | "style"> {
  /** 这些操作作用在谁身上，读屏靠它分清几个同名按钮。 */
  title: string;
  actions: readonly ExtensionAction[];
  onAction: (action: string) => void;
  variant?: "ghost" | "outline";
}

/** 一排操作。要确认的先在原处展开说明，Esc 或取消后焦点回到原来的按钮。 */
export function ExtensionActions({ title, actions, onAction, variant = "ghost", className, style }: ExtensionActionsProps) {
  const [asking, ask] = useState<string>();
  const question = useRef<HTMLDivElement>(null), row = useRef<HTMLDivElement>(null), from = useRef<string>(undefined);
  const words = useWords(), asked = actions.find(action => action.id === asking && action.confirm);
  useEffect(() => {
    if (asked) question.current?.querySelector("button")?.focus();
    else if (from.current) {
      const left = from.current;
      from.current = undefined;
      [...row.current?.querySelectorAll<HTMLElement>("[data-action]") ?? []].find(node => node.dataset.action === left)?.focus();
    }
  }, [asked?.id]);
  const close = () => { from.current = asking; ask(undefined); };
  if (asked) return <div style={style} ref={question} className={cx("du-preferences-asking", className)} role="group" aria-label={`${asked.label} ${title}`}
    onKeyDown={event => { if (event.key === "Escape") { event.stopPropagation(); close(); } }}>
    <p>{asked.confirm!.words}</p>
    <div className="du-preferences-actions">
      <Button size="sm" variant="ghost" onClick={close}>{words.cancel}</Button>
      <Button size="sm" variant="solid" tone="danger" disabled={asked.disabled} onClick={() => { close(); onAction(asked.id); }}>{asked.confirm!.label}</Button>
    </div>
  </div>;
  return <div style={style} ref={row} className={cx("du-preferences-actions", className)}>{actions.map(action =>
    <Button key={action.id} data-action={action.id} size="sm" variant={action.primary ? "solid" : variant} hint={action.hint} disabled={action.disabled} busy={action.busy}
      aria-label={`${action.label} ${title}`} onClick={() => action.confirm ? ask(action.id) : onAction(action.id)}>{action.label}</Button>)}
  </div>;
}

export interface ExtensionCardProps extends Pick<RootProps<HTMLElement>, "ref"> {
  item: ExtensionItem;
  onAction: (id: string, action: string) => void;
  details?: ReactNode;
  initialOpen?: boolean;
  /** 给了就由宿主记着展开没有。 */
  open?: boolean;
  onOpenChange?: (open: boolean) => void;
  /** 放在卡片本身上的属性，例如让宿主的导航认得它。 */
  attributes?: ExtensionAttributes;
}
export type ExtensionAttributes = HTMLAttributes<HTMLElement> & { [name: `data-${string}`]: string | undefined };

/** 一项贡献可以出现在多个地方。由宿主声明实际可用操作、身份和进度。 */
export function ExtensionCard({ item, onAction, details, initialOpen, open: given, onOpenChange, attributes, ref }: ExtensionCardProps) {
  const words = usePreferenceWords();
  const [open, show] = useControlled(given, !!initialOpen, onOpenChange);
  const id = useId(), { toggle } = item;
  const hasMore = !!item.contributions?.length || details != null;
  return <article ref={ref} {...attributes} data-open={open || undefined} className="du-preferences-extension" aria-labelledby={id}>
    <header>
      {item.emblem ? <span className="du-preferences-emblem" aria-hidden="true">{item.emblem}</span> : <Avatar name={item.title} shape="square" size="lg" decorative />}
      <div className="du-preferences-title">
        <strong id={id}>{item.title}</strong>
        <div className="du-preferences-sub">{[item.author, item.version].filter(Boolean).join(" · ")}</div>
      </div>
      {item.status && <Badge size="sm" tone={item.status.tone} role="status">{item.status.label}</Badge>}
      {toggle && <span title={toggle.hint}><Switch aria-label={toggle.label} checked={toggle.on} disabled={toggle.disabled} onChange={toggle.onChange} /></span>}
    </header>
    {item.description && <p>{item.description}</p>}
    {item.kinds.length > 0 && <div className="du-preferences-tags">{item.kinds.map(kind => <Badge key={kind} size="sm">{kind}</Badge>)}</div>}
    {item.progress && <ProgressBar size="sm" showLabel max={1} label={item.progress.label} value={item.progress.fraction} />}
    {item.error && <InlineMessage tone="danger">{item.error}</InlineMessage>}
    {item.notice}
    {(hasMore || item.actions.length > 0) && <div className="du-preferences-foot">
      {hasMore && <Button size="sm" variant="ghost" aria-expanded={open} aria-controls={id + "-detail"} onClick={() => show(!open)}>
        {open ? words.collapse : words.expand}
      </Button>}
      {item.actions.length > 0 && <ExtensionActions title={item.title} actions={item.actions} onAction={action => onAction(item.id, action)} />}
    </div>}
    {hasMore && <div className="du-preferences-extension-more" id={id + "-detail"} hidden={!open}>
      {item.contributions?.map(entry => <div className="du-preferences-part" key={entry.id}>
        <div className="du-preferences-part-line">
          <span>{entry.title}{entry.hint && <span className="du-preferences-sub">{entry.hint}</span>}</span>
          {entry.enabled !== undefined && <Switch aria-label={entry.title} checked={entry.enabled} disabled={!entry.onChange} onChange={entry.onChange} />}
        </div>
        {entry.description}
      </div>)}
      {details}
    </div>}
  </article>;
}

export interface ExtensionCatalogProps extends RootProps {
  items: readonly ExtensionItem[];
  onAction: ExtensionCardProps["onAction"];
  details?: (item: ExtensionItem) => ReactNode;
  filters?: (kind: ReactNode) => ReactNode;
  /** 宿主自己有搜索框时把词传进来，这里就不再放一个。 */
  query?: string;
  /** 展开着哪一张。给了就由宿主记着，null 是都收着。 */
  open?: string | null;
  onOpenChange?: (id: string | null) => void;
  attributes?: (item: ExtensionItem) => ExtensionAttributes;
}

export function ExtensionCatalog({ items, onAction, details, filters, query: asked, open, onOpenChange, attributes, className, style, ref }: ExtensionCatalogProps) {
  const words = usePreferenceWords();
  const [typed, search] = useState("");
  const query = asked ?? typed, mixed = items.some(item => !item.installed);
  const [selected, select] = useState("");
  const [installed, only] = useState(false);
  const kinds = [...new Set(items.flatMap(item => item.kinds))];
  const kind = kinds.includes(selected) ? selected : "";
  const shown = items.filter(item => (!installed || !mixed || item.installed) && (!kind || item.kinds.includes(kind)) &&
    matchesPreference(query, [item.title, item.id, item.author, item.description, ...item.kinds, ...item.terms ?? [],
      ...item.contributions?.map(entry => entry.title) ?? []]));
  const type = <Field label={words.kind}>
    <Select value={kind} onChange={value => select(value ?? "")} options={[{ value: "", label: words.allKinds },
      ...kinds.map(value => ({ value, label: value }))]} />
  </Field>;
  return <div style={style} ref={ref} className={cx("du-preferences", className)}>
    {filters?.(type)}
    {(asked === undefined || !filters || mixed) && <div className="du-preferences-bar">
      {asked === undefined && <SearchField label={words.searchExtensions} value={query} onChange={search} />}
      {!filters && <div className="du-preferences-kind">{type}</div>}
      {mixed && <Checkbox checked={installed} onChange={on => only(on)} label={words.installed} />}
    </div>}
    {!shown.length && <Empty icon="search" title={words.noExtensions} actions={(typed || kind || installed) && <Button size="sm" onClick={() => { search(""); select(""); only(false); }}>{words.reset}</Button>} />}
    <div className="du-preferences-shelf">{shown.map(item =>
      <ExtensionCard key={item.id} item={item} onAction={onAction} details={details?.(item)} attributes={attributes?.(item)}
        open={open === undefined ? undefined : open === item.id} onOpenChange={onOpenChange && (on => onOpenChange(on ? item.id : null))} />)}
    </div>
  </div>;
}
