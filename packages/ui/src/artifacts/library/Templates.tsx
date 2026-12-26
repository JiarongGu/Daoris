import type { RootProps } from "../../foundation/utils.ts";
import { useWords } from "../../foundation/words.tsx";
import { useMemo, useState, type ReactNode } from "react";
import { useKind, KindMark } from "../artifact/KindMark.tsx";
import { useAct } from "../core/act.ts";
import { ControlList, controlDefault, missingControls, type Control, type ControlValues } from "../core/Controls.tsx";
import { Button, cx, Icon, isComposing, renderIcon, type IconSource } from "../core/foundation.ts";
import type { Actor, ArtifactKind } from "../types.ts";
import { useArtifactWords } from "../words.tsx";
import { FilterChip } from "./Library.tsx";
import "./library.css";
import "./templates.css";
import { Segments } from "../../foundation/Segments.tsx";
import { SearchField } from "../../forms/inputs/Text.tsx";
import { Dialog } from "../../navigation/overlay/Dialog.tsx";
import { Callout } from "../../foundation/Feedback.tsx";
import { Highlight } from "../../foundation/Text.tsx";
import { Empty } from "../../foundation/Empty.tsx";
import "../revise/ask.css";

export interface ArtifactTemplate {
  id: string;
  title: string;
  kind: ArtifactKind;
  /** 一句话说它能做什么。 */
  about?: string;
  category?: string;
  tags?: readonly string[];
  by?: Actor;
  /** 自己或团队存下的，和自带的分开。 */
  own?: boolean;
  featured?: boolean;
  thumbnail?: ReactNode;
  /** 开始之前要填的几项，例如名称、受众、配色。 */
  inputs?: readonly Control[];
  /** 会用到什么，例如“连接日历”。 */
  needs?: readonly string[];
}

export interface TemplateGalleryProps extends RootProps<HTMLElement> {
  templates: readonly ArtifactTemplate[];
  /** 点开看详情。不给就直接用。 */
  onPreview?: ((template: ArtifactTemplate) => void) | undefined;
  onUse: (template: ArtifactTemplate) => unknown;
  loading?: boolean | undefined;
  error?: string | undefined;
  onRetry?: (() => void) | undefined;
  /** 不用模板，从一句话开始。 */
  onBlank?: (() => void) | undefined;
}

/** 模板库：分类、搜索、推荐的排在最前。 */
export function TemplateGallery({ templates, onPreview, onUse, loading, error, onRetry, onBlank, className, style, ref }: TemplateGalleryProps) {
  const t = useArtifactWords();
  const [category, setCategory] = useState<string>("*");
  const [query, setQuery] = useState("");
  const act = useAct(onUse);
  const [using, setUsing] = useState<string>();
  const categories = useMemo(() => [...new Set(templates.flatMap((template) => (template.category ? [template.category] : [])))], [templates]);
  const needle = query.trim().toLocaleLowerCase();
  const shown = templates
    .filter((template) => (category === "*" || (category === "own" ? template.own : template.category === category))
      && (!needle || [template.title, template.about, ...(template.tags ?? [])].join(" ").toLocaleLowerCase().includes(needle)))
    .sort((a, b) => Number(b.featured ?? false) - Number(a.featured ?? false));
  const use = (template: ArtifactTemplate) => { setUsing(template.id); void act.run(template); };

  return (
    <section style={style} ref={ref} aria-label={t.template.title} aria-busy={Boolean(loading)} className={cx("du-artifacts-templates", className)}>
      <div className="du-artifacts-library-bar">
        <SearchField size="sm" label={t.template.search} value={query} onChange={setQuery} />
        {onBlank && <Button icon="compose" onClick={onBlank}>{t.template.blank}</Button>}
      </div>
      {categories.length > 0 && (
        <div role="group" aria-label={t.template.category} className="du-artifacts-filters">
          <FilterChip selected={category === "*"} onClick={() => setCategory("*")}>{t.library.all}</FilterChip>
          {templates.some((template) => template.own) && <FilterChip selected={category === "own"} onClick={() => setCategory("own")}>{t.template.own}</FilterChip>}
          {categories.map((name) => <FilterChip key={name} selected={category === name} onClick={() => setCategory(category === name ? "*" : name)}>{name}</FilterChip>)}
        </div>
      )}
      {act.error && <Callout size="sm" tone="danger" onDismiss={act.clear}>{act.error}</Callout>}
      {error ? <Empty tone="danger" icon="alert" title={t.template.failed} actions={onRetry && <Button icon="refresh" onClick={onRetry}>{t.common.retry}</Button>} description={<p>{error}</p>} />
        : loading && templates.length === 0 ? <ul className="du-artifacts-template-grid">{Array.from({ length: 6 }, (_, at) => <li key={at} className="du-artifacts-tile du-artifacts-tile-blank"><span /><b /><i /></li>)}</ul>
          : shown.length === 0 ? <Empty icon="search" title={t.template.noMatch} actions={onBlank && <Button icon="compose" onClick={onBlank}>{t.template.blank}</Button>} description={<p>{t.template.noMatchText}</p>} />
            : (
              <ul className="du-artifacts-template-grid">
                {shown.map((template) => (
                  <TemplateCard key={template.id} template={template} query={needle} busy={act.busy && using === template.id} onOpen={() => { if (onPreview) onPreview(template); else use(template); }} onUse={onPreview && (() => use(template))} />
                ))}
              </ul>
            )}
    </section>
  );
}

function TemplateCard({ template, query, busy, onOpen, onUse }: { template: ArtifactTemplate; query: string; busy: boolean; onOpen: () => void; onUse: (() => void) | undefined }) {
  const t = useArtifactWords();
  const look = useKind(template.kind);
  return (
    <li className="du-artifacts-template" data-featured={template.featured || undefined}>
      <div aria-hidden="true" className="du-artifacts-template-face">{template.thumbnail ?? <KindMark kind={template.kind} size="lg" />}</div>
      <div className="du-artifacts-template-text">
        <button type="button" onClick={onOpen}><Highlight query={query}>{template.title}</Highlight></button>
        {template.about && <p>{template.about}</p>}
        <footer>
          <small>{[look.label, template.own ? t.template.own : template.by?.name].filter(Boolean).join(" · ")}</small>
          {onUse && <Button size="xs" variant="soft" busy={busy} onClick={onUse}>{template.inputs?.length ? t.template.start : t.template.use}</Button>}
        </footer>
      </div>
    </li>
  );
}

export interface TemplateDialogProps {
  /** undefined 就是关着。 */
  template: ArtifactTemplate | undefined;
  onClose: () => void;
  /** 画出模板的样子，values 是正在填的内容，可以跟着变。 */
  renderPreview?: ((template: ArtifactTemplate, values: ControlValues) => ReactNode) | undefined;
  onUse: (template: ArtifactTemplate, values: ControlValues) => unknown;
  /** 先聊聊想做什么，再动手。 */
  onDiscuss?: ((template: ArtifactTemplate, values: ControlValues) => unknown) | undefined;
}

/** 模板详情：左边看样子，右边填几项，直接开始或先聊聊。 */
export function TemplateDialog({ template, ...rest }: TemplateDialogProps) {
  return template ? <OpenTemplate key={template.id} template={template} {...rest} /> : null;
}

function OpenTemplate({ template, onClose, renderPreview, onUse, onDiscuss }: TemplateDialogProps & { template: ArtifactTemplate }) {
  const { list: listed } = useWords();
  const t = useArtifactWords();
  const look = useKind(template.kind);
  const inputs = template.inputs ?? [];
  const [values, setValues] = useState<ControlValues>(() => Object.fromEntries(inputs.map((control) => [control.id, controlDefault(control)])));
  const [checked, setChecked] = useState(false);
  const act = useAct((work: () => unknown) => work());
  const go = async (work: () => unknown, strict: boolean) => {
    setChecked(strict);
    if (strict && missingControls(inputs, values).length > 0) return;
    if (await act.run(work)) onClose();
  };
  return (
    <Dialog open width="xl" onOpenChange={onClose} busy={act.busy} title={template.title} description={template.about} className="du-artifacts-template-dialog"
      footer={<>{onDiscuss && <Button variant="ghost" icon="chat" disabled={act.busy} onClick={() => void go(() => onDiscuss(template, values), false)}>{t.template.discuss}</Button>}
        <Button variant="solid" busy={act.busy} onClick={() => void go(() => onUse(template, values), true)}>{t.template.use}</Button></>}>
      <div className="du-artifacts-template-body">
        <div className="du-artifacts-template-view">{renderPreview?.(template, values) ?? template.thumbnail ?? <KindMark kind={template.kind} size="xl" />}</div>
        <div className="du-artifacts-template-side">
          {act.error && <Callout size="sm" tone="danger">{act.error}</Callout>}
          <dl>
            <div><dt>{t.library.kind}</dt><dd>{look.label}</dd></div>
            {template.by && <div><dt>{t.template.by}</dt><dd>{template.by.name}</dd></div>}
            {template.needs?.length ? <div><dt>{t.template.needs}</dt><dd>{listed(template.needs)}</dd></div> : null}
          </dl>
          {inputs.length > 0 && <ControlList controls={inputs} values={values} disabled={act.busy} showMissing={checked} onChange={(id, value) => setValues((old) => ({ ...old, [id]: value }))} />}
        </div>
      </div>
    </Dialog>
  );
}

export interface StartIdea {
  id: string;
  label: string;
  about?: string;
  icon: IconSource;
}

export interface StartPanelProps extends RootProps<HTMLElement> {
  /** “你想做什么”下面的几类。 */
  ideas: readonly StartIdea[];
  onSelect: (idea: StartIdea) => void;
  onSubmit: (text: string, kind: string) => unknown;
  /** 想要的形式，默认让助手自己定。 */
  kinds?: readonly { value: string; label: string; icon?: IconSource }[] | undefined;
  /** 附件、模型这些由外面的输入组件给。 */
  tools?: ReactNode;
}

/** 新建产物的第一屏：说一句，或者从几类里挑一个。 */
export function StartPanel({ ideas, onSelect, onSubmit, kinds, tools, className, style, ref }: StartPanelProps) {
  const t = useArtifactWords();
  const [text, setText] = useState("");
  const [kind, setKind] = useState(kinds?.[0]?.value ?? "");
  const act = useAct(onSubmit);
  const send = async () => { if (text.trim() && await act.run(text.trim(), kind)) setText(""); };
  return (
    <section style={style} ref={ref} aria-label={t.template.startTitle} className={cx("du-artifacts-start", className)}>
      <h2>{t.template.startTitle}</h2>
      <div className="du-artifacts-composer">
        <textarea rows={2} value={text} aria-label={t.template.startPlaceholder} placeholder={t.template.startPlaceholder} readOnly={act.busy} onChange={(event) => { setText(event.target.value); act.clear(); }}
          onKeyDown={(event) => { if (event.key === "Enter" && !event.shiftKey && !isComposing(event)) { event.preventDefault(); void send(); } }} />
        {act.error && <p role="alert">{act.error}</p>}
        <div className="du-artifacts-composer-foot">
          {kinds && <Segments size="sm" label={t.template.form} value={kind} options={kinds} onChange={setKind} />}
          {tools}
          <span className="du-artifacts-composer-end"><Button size="sm" variant="solid" end="arrowRight" busy={act.busy} disabled={!text.trim()} onClick={() => void send()}>{t.template.start}</Button></span>
        </div>
      </div>
      <ul>
        {ideas.map((idea) => (
          <li key={idea.id}>
            <button type="button" onClick={() => onSelect(idea)}>
              {renderIcon(idea.icon, "lg")}<span>{idea.label}{idea.about && <small>{idea.about}</small>}</span><Icon name="arrowUpRight" size="sm" />
            </button>
          </li>
        ))}
      </ul>
    </section>
  );
}
