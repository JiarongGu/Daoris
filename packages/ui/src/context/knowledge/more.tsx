import { useMemo, useState } from "react";
import { Empty } from "../../foundation/empty.tsx";
import { Badge } from "../../foundation/status.tsx";
import { Button } from "../../foundation/button.tsx";
import { Icon } from "../../foundation/icon.tsx";
import { cx, type Tone, isComposing } from "../../foundation/utils.ts";
import { useTask } from "../core/hooks.ts";
import { compactNumber, estimateTokens, matches, percent } from "../core/text.ts";
import type { Awaitable, Hue, LoadStatus, Origin, RootProps } from "../core/types.ts";
import { useContextWords } from "../core/words.tsx";
import { hueStyle, Load, Meta, originIcon, Section } from "../parts/basics.tsx";
import { kindIcon } from "./library.tsx";
import type { KnowledgeDetails, KnowledgeItem, KnowledgePassage, KnowledgeUse } from "./types.ts";
import "../parts/parts.css";
import "./knowledge.css";
import { Segments } from "../../foundation/segments.tsx";
import { SearchField } from "../../forms/inputs/Text.tsx";
import { Dialog } from "../../navigation/overlay/Dialog.tsx";
import { Area, Input } from "../../foundation/input.tsx";
import { Field } from "../../forms/field/Field.tsx";
import { Callout } from "../../foundation/feedback.tsx";
import { Timestamp } from "../../foundation/time.tsx";
import { Highlight } from "../../foundation/text.tsx";
import "../projects/projects.css";

export interface KnowledgeCapacityProps extends RootProps {
  /** 已占用的词元。 */
  used: number;
  /** 能全文放进每次对话的上限。超过后改为查找。 */
  inlineLimit: number;
  /** 能存放的上限；不给就是不限。 */
  storeLimit?: number;
  /** 分几类占用，用来画色块。 */
  groups?: readonly { id: string; label: string; tokens: number; hue?: Hue }[];
}

/** 知识放了多少，以及因此会怎么用：全文带上，还是先查找。 */
export function KnowledgeCapacity({ used, inlineLimit, storeLimit, groups = [], className, id }: KnowledgeCapacityProps) {
  const { capacity: w } = useContextWords();
  const searching = used > inlineLimit;
  const limit = searching ? storeLimit ?? used : inlineLimit;
  const full = storeLimit !== undefined && used >= storeLimit;
  const near = !searching && used > inlineLimit * 0.85;
  const tone: Tone = full ? "danger" : near ? "warning" : "accent";
  const shares = groups.length > 0 ? groups : [{ id: "all", label: w.title, tokens: used, hue: undefined }];
  return (
    <div id={id} className={cx("du-context", "du-context-capacity", className)} data-tone={tone}>
      <div className="du-context-row du-context-between du-context-small">
        <span className="du-context-strong">{w.title}</span>
        <span className="du-context-num du-context-faint">{w.used(compactNumber(used), compactNumber(limit))}（{percent(used, limit)}）</span>
      </div>
      <div role="meter" aria-label={w.title} aria-valuemin={0} aria-valuemax={limit} aria-valuenow={Math.min(used, limit)} className="du-context-shares">
        {shares.map((share, at) => <span key={share.id} title={`${share.label} ${compactNumber(share.tokens)}`} style={{ ...(groups.length > 0 ? hueStyle(share.hue ?? (at % 8) + 1) : {}), width: `${Math.min(100, (share.tokens / Math.max(limit, used, 1)) * 100)}%` }} />)}
      </div>
      {groups.length > 0 && <Meta>{shares.map((share, at) => <span key={share.id}><i className="du-context-dot" style={hueStyle(share.hue ?? (at % 8) + 1)} />{share.label} {compactNumber(share.tokens)}</span>)}</Meta>}
      <p className="du-context-note">{full ? w.over : searching ? w.searching : near ? w.nearly : w.fits}</p>
    </div>
  );
}

export interface KnowledgeNoteDialogProps {
  /** 给了就是修改这一篇。 */
  note?: { title: string; text: string };
  onSubmit: (note: { title: string; text: string }) => Awaitable;
  onClose: () => void;
}

/** 把一段文字放进知识。标题不写时取正文第一行。 */
export function KnowledgeNoteDialog({ note, onSubmit, onClose }: KnowledgeNoteDialogProps) {
  const { knowledge: w, common } = useContextWords();
  const [title, setTitle] = useState(note?.title ?? "");
  const [text, setText] = useState(note?.text ?? "");
  const [tried, setTried] = useState(false);
  const task = useTask();
  const first = text.trim().split("\n")[0]?.replace(/^#+\s*/u, "").slice(0, 40) ?? "";
  const submit = () => {
    setTried(true);
    if (text.trim()) void task.run(() => onSubmit({ title: title.trim() || first, text: text.trim() })).then((done) => { if (done) onClose(); });
  };
  return (
    <Dialog open className="du-context" title={note ? w.noteEdit : w.note} width="lg" onOpenChange={onClose} busy={task.pending} error={task.error} dirty={title !== (note?.title ?? "") || text !== (note?.text ?? "")} onSubmit={submit}
      footer={<><Button onClick={onClose} disabled={task.pending}>{common.cancel}</Button><Button type="submit" variant="solid" busy={task.pending}>{note ? common.save : w.noteAdd}</Button></>}>
      <div className="du-context-stack">
        <Field label={w.noteTitle} optional>{(field) => <Input {...field} value={title} placeholder={first} maxLength={120} onChange={setTitle} />}</Field>
        <Field label={w.noteBody} error={tried && !text.trim() && common.required} action={text && `${common.about} ${common.tokens(compactNumber(estimateTokens(text)))}`}>
          {(field) => <Area {...field} data-autofocus="" autoFocus minRows={10} maxRows={18} value={text} placeholder={w.noteBodyPlaceholder} onChange={setText} />}
        </Field>
      </div>
    </Dialog>
  );
}

export interface KnowledgeDetailProps extends RootProps {
  item: KnowledgeItem;
  /** 读出来的内容。还没到就先给状态。 */
  details?: KnowledgeDetails;
  status?: LoadStatus;
  error?: string;
  onRetry?: () => void;
  onBack?: () => void;
  onUseChange?: (use: KnowledgeUse) => Awaitable;
  onOpenSource?: () => void;
  onOpenUse?: (origin: Origin) => void;
  onEdit?: () => void;
}

/** 一份资料：智能体实际读到了什么，用在了哪里。读漏了在这里就能看出来。 */
export function KnowledgeDetail({ item, details, status = "ready", error, onRetry, onBack, onUseChange, onOpenSource, onOpenUse, onEdit, className, id }: KnowledgeDetailProps) {
  const { knowledge: w, common } = useContextWords();
  const [query, setQuery] = useState("");
  const task = useTask();
  const shown = useMemo(() => details?.passages.filter((each) => matches(query, each.text)) ?? [], [details, query]);
  return (
    <div id={id} className={cx("du-context", "du-context-stack", "du-context-section", className)}>
      {onBack && <div><Button size="sm" variant="ghost" icon="arrowLeft" onClick={onBack}>{w.back}</Button></div>}
      <header className="du-context-row du-context-wrap">
        <Icon name={kindIcon[item.kind]} size="xl" className="du-context-faint" />
        <div className="du-context-grow">
          <h2 className="du-context-detail-title">{item.title}</h2>
          <Meta><span>{w.kinds[item.kind]}</span>{item.source && <span>{item.source}</span>}{item.tokens !== undefined && <span>{common.tokens(compactNumber(item.tokens))}</span>}{item.updatedAt !== undefined && <Timestamp at={item.updatedAt} />}</Meta>
        </div>
        <div className="du-context-actions">
          {onEdit && <Button size="sm" icon="edit" onClick={onEdit}>{common.edit}</Button>}
          {onOpenSource && <Button size="sm" icon="external" onClick={onOpenSource}>{w.openSource}</Button>}
        </div>
      </header>
      {item.problem && <Callout size="sm" tone={item.status === "failed" ? "danger" : "warning"}>{item.problem}</Callout>}
      {onUseChange && (
        <div className="du-context-row du-context-wrap">
          <Segments label={w.use} value={item.use ?? "search"} onChange={(use) => void task.run(() => onUseChange(use))} options={(["always", "search", "off"] as const).map((value) => ({ value, label: w.uses[value] }))} />
          <span className="du-context-note">{w.useHints[item.use ?? "search"]}</span>
        </div>
      )}
      {task.error && <Callout size="sm" tone="danger" live>{task.error}</Callout>}
      <Section level={3} title={w.text} description={w.textHint}>
        <Load status={status} filled={Boolean(details)} error={error} onRetry={onRetry}>
          {details && details.passages.length > 3 && <SearchField label={w.search} value={query} onChange={setQuery} />}
          <div className="du-context-lines du-context-passages" tabIndex={0} role="region" aria-label={w.text}>
            {shown.map((each) => <div key={each.id} className="du-context-passage">{each.locator && <span className="du-context-label">{each.locator}</span>}<div className="du-context-text"><Highlight query={query}>{each.text}</Highlight></div></div>)}
            {details && shown.length === 0 && <p className="du-context-note du-context-pad">{common.nothingFound(query)}</p>}
          </div>
        </Load>
      </Section>
      {details?.usedIn && (
        <Section level={3} title={w.usedIn}>
          {details.usedIn.length === 0 ? <p className="du-context-note">{w.neverCited}</p> : (
            <ul className="du-context-lines">
              {details.usedIn.map((origin) => (
                <li key={origin.id} className="du-context-thread du-context-hit">
                  <Icon name={originIcon[origin.kind]} size="md" className="du-context-faint" />
                  <div className="du-context-grow">{onOpenUse ? <button type="button" className="du-context-cover du-context-clip du-context-block" onClick={() => onOpenUse(origin)}>{origin.title}</button> : origin.title}{origin.quote && <p className="du-context-note du-context-clip">{origin.quote}</p>}</div>
                  {origin.at !== undefined && <Timestamp at={origin.at} className="du-context-faint du-context-small" />}
                </li>
              ))}
            </ul>
          )}
        </Section>
      )}
    </div>
  );
}

export interface KnowledgeProbeProps extends RootProps {
  /** 用宿主真正的查找方法，结果按相关度从高到低。 */
  onSearch: (query: string) => Promise<readonly KnowledgePassage[]>;
  onOpen?: (passage: KnowledgePassage) => void;
  onAlways?: (passage: KnowledgePassage) => Awaitable;
  /** 几个示例问题。 */
  examples?: readonly string[];
}

/** 查找试验：一个问题会取到哪几段，差一点没取到的又是哪几段。回答漏了资料时先来这里看。 */
export function KnowledgeProbe({ onSearch, onOpen, onAlways, examples = [], className, id }: KnowledgeProbeProps) {
  const { probe: w, knowledge } = useContextWords();
  const [query, setQuery] = useState("");
  const [found, setFound] = useState<{ query: string; passages: readonly KnowledgePassage[]; took: number }>();
  const task = useTask();
  const run = (text: string) => {
    if (!text.trim()) return;
    setQuery(text);
    void task.run(async () => {
      const from = performance.now();
      const passages = await onSearch(text.trim());
      setFound({ query: text, passages, took: Math.round(performance.now() - from) });
    });
  };
  const cut = found?.passages.findIndex((each) => each.taken === false) ?? -1;
  return (
    <Section id={id} className={className} level={3} title={w.title} description={w.hint}>
      <div className="du-context-toolbar"><SearchField label={w.label} value={query} onChange={setQuery} onKeyDown={(event) => { if (event.key === "Enter" && !isComposing(event)) { event.preventDefault(); run(query); } }} loading={task.pending} /><Button busy={task.pending} disabled={!query.trim()} onClick={() => run(query)}>{w.run}</Button></div>
      {!found && examples.length > 0 && <div className="du-context-actions">{examples.map((each) => <Button key={each} size="xs" variant="soft" onClick={() => run(each)}>{each}</Button>)}</div>}
      {task.error && <Callout size="sm" tone="danger" live>{task.error}</Callout>}
      <div aria-live="polite">
        {found && found.passages.length === 0 && <Empty art={<Icon name="search" size="xl" />} title={w.none} description={w.noneHint} />}
        {found && found.passages.length > 0 && (
          <div className="du-context-stack du-context-stack-tight">
            <p className="du-context-label">{w.took(found.passages.filter((each) => each.taken !== false).length, found.took)}</p>
            <ol className="du-context-lines">
              {found.passages.map((each, at) => (
                <li key={each.id} className="du-context-passage" data-off={each.taken === false || undefined}>
                  {at === cut && <div className="du-context-cutline">{w.cut}</div>}
                  <div className="du-context-row du-context-wrap">
                    {onOpen ? <button type="button" className="du-context-strong du-context-link" onClick={() => onOpen(each)}>{each.title}</button> : <span className="du-context-strong">{each.title}</span>}
                    <Meta>{each.locator && <span>{each.locator}</span>}{each.score !== undefined && <span className="du-context-num"><i className="du-context-score" style={{ width: `${Math.round(each.score * 36)}px` }} />{w.score(each.score.toFixed(2))}</span>}</Meta>
                    <span className="du-context-grow" />
                    {each.taken === false ? onAlways && <Button size="xs" variant="ghost" action={() => task.run(() => onAlways(each))}>{w.always}</Button> : <Badge tone="success">{w.taken}</Badge>}
                  </div>
                  <div className="du-context-text du-context-small"><Highlight query={found.query}>{each.text}</Highlight></div>
                </li>
              ))}
            </ol>
          </div>
        )}
        {task.pending && !found && <p className="du-context-note">{knowledge.states.reading}</p>}
      </div>
    </Section>
  );
}
