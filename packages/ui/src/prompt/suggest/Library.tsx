import { cx } from "../../foundation/utils.ts";
import type { RootProps } from "../../foundation/utils.ts";
import { useMemo, useState, type FormEvent } from "react";
import { TextField } from "../../forms/inputs/Text.tsx";
import { Button, TextButton } from "../../foundation/Button.tsx";
import { Icon } from "../../foundation/Icon.tsx";
import { OptionList } from "../core/Options.tsx";
import type { PromptTemplate } from "../types.ts";
import { usePromptWords } from "../words.tsx";
import { fillTemplate, parseTemplate } from "./template.ts";
import "../styles/back.css";
import "../styles/pickers.css";
import { Segments } from "../../foundation/Segments.tsx";
import "../styles/suggest.css";

export interface TemplateFormProps extends RootProps<HTMLFormElement> {
  template: PromptTemplate;
  onUse: (text: string) => void;
  onBack?: (() => void) | undefined;
}

/** 补全提示词里的空格，下面同时看得到填好的样子。 */
export function TemplateForm({ template, onUse, onBack, className, style, ref }: TemplateFormProps) {
  const words = usePromptWords();
  const parsed = useMemo(() => parseTemplate(template.body), [template.body]);
  const [values, setValues] = useState<Record<string, string>>(() => Object.fromEntries(parsed.blanks.map(blank => [blank.name, blank.preset])));
  const left = parsed.blanks.filter(blank => !values[blank.name]?.trim()).length;
  const set = (name: string, value: string) => setValues(before => ({ ...before, [name]: value }));
  const send = (event: FormEvent) => { event.preventDefault(); onUse(fillTemplate(parsed, values)); };
  return (
    <form style={style} ref={ref} className={cx("du-prompt-template", className)} onSubmit={send}>
      <button type="button" className="du-prompt-back" onClick={onBack} disabled={!onBack}>{onBack && <Icon name="chevronLeft" size="md" />}<span>{template.title}</span></button>
      <div className="du-prompt-template-body">
        {parsed.blanks.map((blank, i) => (
          <div key={blank.name} className="du-prompt-template-blank"><span>{blank.name}</span>
            {blank.options.length > 0 && blank.options.length <= 5 ? <Segments size="sm" label={blank.name} value={values[blank.name]} options={blank.options.map(option => ({ value: option, label: option }))} onChange={value => set(blank.name, value)} />
              : <TextField size="sm" aria-label={blank.name} placeholder={blank.options.length ? words.list(blank.options) : words.library.blank} value={values[blank.name] ?? ""} onChange={value => set(blank.name, value)} {...(i === 0 ? { "data-autofocus": "" } : {})} />}
          </div>
        ))}
        <p className="du-prompt-template-result" aria-label={words.library.result}>
          {parsed.parts.map((part, i) => typeof part === "string" ? part : <mark key={i} data-empty={values[part.blank]?.trim() ? undefined : ""}>{values[part.blank]?.trim() || part.blank}</mark>)}
        </p>
      </div>
      <footer><small role="status">{left ? words.library.missing(left) : ""}</small><Button type="submit" size="sm" variant="solid">{words.library.use}</Button></footer>
    </form>
  );
}

export interface PromptLibraryProps extends Pick<RootProps, "className" | "style"> {
  templates: readonly PromptTemplate[];
  /** 有空格的会先补全。 */
  onUse: (text: string, template: PromptTemplate) => void;
  onManage?: () => void;
}

export function PromptLibrary({ templates, onUse, onManage, className, style }: PromptLibraryProps) {
  const words = usePromptWords();
  const [open, setOpen] = useState<string>();
  const template = templates.find(item => item.id === open);
  if (template) return <TemplateForm className={className} style={style} key={template.id} template={template} onBack={() => setOpen(undefined)} onUse={text => onUse(text, template)} />;
  return (
    <OptionList className={className} style={style} label={words.library.title} search={words.library.search}
      items={templates.map(item => ({ id: item.id, label: item.title, description: item.description ?? fillTemplate(parseTemplate(item.body), {}), icon: item.icon ?? "bookmark", group: item.category, more: parseTemplate(item.body).blanks.length > 0, keywords: [item.body] }))}
      onSelect={id => { const found = templates.find(item => item.id === id)!; if (parseTemplate(found.body).blanks.length) setOpen(id); else onUse(found.body, found); }}
      footer={onManage && <TextButton tone="neutral" end="arrowUpRight" onClick={onManage} className="du-prompt-link">{words.library.manage}</TextButton>} />
  );
}
