/** 行文里的一小段代码。短的直接画全，长的先收起；展开后仍很长就换成能滚动的阅读器。 */
import { useId, useMemo, useRef, useState, type CSSProperties, type KeyboardEvent, type ReactNode } from "react";
import { Icon } from "../../foundation/Icon.tsx";
import { Spinner } from "../../foundation/Spinner.tsx";
import { Button, IconButton, CopyButton } from "../../foundation/Button.tsx";
import { cx, type RootProps } from "../../foundation/utils.ts";
import { highlightLines } from "../core/highlight.ts";
import { languageOf, normalLanguage } from "../core/language.ts";
import type { LineRange } from "../core/ranges.ts";
import { splitLines, splitPath, type DeveloperSize } from "../core/text.ts";
import { useHighlighter, useLanguageName } from "../hooks/basics.ts";
import { LineText } from "../parts/LineText.tsx";
import { useWords } from "../words.ts";
import { CodeView } from "./CodeView.tsx";
import "../styles/base.css";
import "../styles/code.css";

export interface CodeBlockProps extends RootProps<HTMLElement> {
  value: string;
  language?: string;
  path?: string;
  /** 代替文件名与语言的标题。 */
  title?: ReactNode;
  size?: DeveloperSize;
  lineNumbers?: boolean;
  firstLine?: number;
  /** 要读者看的几行。 */
  highlights?: readonly LineRange[];
  /** 超过这么多行先收起，默认 24；传 Infinity 不收。 */
  collapseAfter?: number;
  defaultOpen?: boolean;
  /** 还在往外写：末尾有光标，也不收起。 */
  streaming?: boolean;
  defaultWrap?: boolean;
  /** 给了就有「在旁边打开」。 */
  onOpen?: () => void;
  actions?: ReactNode;
}

const READER = 600;

export function CodeBlock({
  value, language: given, path, title, size = "md", lineNumbers = false, firstLine = 1, highlights, collapseAfter = 24,
  defaultOpen = false, streaming, defaultWrap = false, onOpen, actions, className, style, ref,
}: CodeBlockProps) {
  const words = useWords();
  const languageName = useLanguageName();
  const language = given ? normalLanguage(given) : languageOf(path, value);
  const lines = useMemo(() => value === "" ? [] : splitLines(value), [value]);
  const tokensAt = useHighlighter(lines, language);
  const [expanded, setExpanded] = useState(defaultOpen);
  const [wrap, setWrap] = useState(defaultWrap);
  // 只多出两三行时，收起省不了地方，还要人多点一下。
  const long = !streaming && lines.length > collapseAfter + 3;
  const shown = long && !expanded ? lines.slice(0, collapseAfter) : lines;
  const reader = expanded && lines.length > READER;
  const last = shown.length - 1;
  return (
    <figure style={style} ref={ref} className={cx("du-developer-block", className)} data-size={size} data-wrap={wrap || undefined}>
      <figcaption>
        <span className="du-developer-block-title">
          {title ?? (path ? <span className="du-developer-path" title={path}><span>{splitPath(path).folder}</span><strong>{splitPath(path).name}</strong></span> : languageName(given ?? language))}
        </span>
        {streaming && <span className="du-developer-writing"><Spinner size="xs" />{words.writing}</span>}
        <span className="du-developer-tools">
          {actions}
          <IconButton size="xs" icon="wrap" label={words.wrap} pressed={wrap} onClick={() => setWrap(!wrap)} />
          {onOpen && <IconButton size="xs" icon="panelRight" label={words.openBeside} onClick={onOpen} />}
          <CopyButton value={value} size="xs" label={words.copyAll} />
        </span>
      </figcaption>
      {reader ? (
        <CodeView
          className="du-developer-block-reader" value={value} language={language} size={size} variant="bare" toolbar={false}
          firstLine={firstLine} wrap={wrap} onWrapChange={setWrap}
          highlights={highlights?.map((range) => ({ ...range, tone: "accent" as const }))}
        />
      ) : (
        <pre className="du-developer-block-body" tabIndex={0} aria-label={words.codeOf(typeof title === "string" ? title : path ? splitPath(path).name : languageName(given ?? language))}>
          <code style={{ "--du-developer-digits": String(firstLine + lines.length).length } as CSSProperties}>
            {shown.map((line, index) => {
              const number = index + firstLine;
              const marked = highlights?.some((range) => number >= range.start && number <= range.end);
              return (
                <span key={index} className="du-developer-block-line" data-marked={marked || undefined}>
                  {lineNumbers && <span className="du-developer-block-number" aria-hidden="true">{number}</span>}
                  <LineText text={line} tokens={tokensAt(index)} />
                  {streaming && index === last && <span className="du-developer-caret" aria-hidden="true" />}
                </span>
              );
            })}
            {streaming && !shown.length && <span className="du-developer-caret" aria-hidden="true" />}
          </code>
        </pre>
      )}
      {long && (
        <div className="du-developer-block-more" data-expanded={expanded || undefined}>
          <Button size="xs" variant="ghost" icon={expanded ? "chevronUp" : "chevronDown"} aria-expanded={expanded} onClick={() => setExpanded(!expanded)}>
            {expanded ? words.collapse : words.showRest(lines.length - collapseAfter)}
          </Button>
        </div>
      )}
    </figure>
  );
}

/** 一行之内的高亮文字，用在列表、标题与搜索结果里。 */
export function CodeText({ value, language, className, style, ref }: { value: string; language?: string } & RootProps<HTMLElement>) {
  const tokens = useMemo(() => highlightLines([value], normalLanguage(language))[0], [value, language]);
  return <code style={style} ref={ref} className={cx("du-developer-code-text", className)}><LineText text={value} tokens={tokens} /></code>;
}

export interface CodeGroupItem extends Omit<CodeBlockProps, "className" | "size"> { id: string; label: string }

/** 同一件事的几种写法，用标签切换。 */
export function CodeGroup({ items, value, onChange, label, size, className, style, ref }: {
  items: readonly CodeGroupItem[]; value?: string; onChange?: (id: string) => void; label?: string; size?: DeveloperSize;
} & RootProps) {
  const words = useWords();
  const id = useId();
  const root = useRef<HTMLDivElement>(null);
  const [own, setOwn] = useState(items[0]?.id);
  const at = Math.max(0, items.findIndex((item) => item.id === (value ?? own)));
  const current = items[at];
  if (!current) return null;
  const pick = (next: number) => {
    const item = items[(next + items.length) % items.length];
    setOwn(item.id);
    onChange?.(item.id);
    root.current?.querySelectorAll<HTMLElement>('[role="tab"]')[(next + items.length) % items.length]?.focus();
  };
  const press = (event: KeyboardEvent) => {
    if (event.key === "ArrowRight") pick(at + 1);
    else if (event.key === "ArrowLeft") pick(at - 1);
    else if (event.key === "Home") pick(0);
    else if (event.key === "End") pick(items.length - 1);
    else return;
    event.preventDefault();
  };
  const { id: _, label: name, title: __, ...block } = current;
  return (
    <div style={style} ref={ref} className={cx("du-developer-group", className)}>
      <div role="tabpanel" id={`${id}-panel`} aria-label={name}>
        <CodeBlock
          key={current.id} {...block} size={size}
          title={(
            <div ref={root} className="du-developer-tabs" role="tablist" aria-label={label ?? words.versions} onKeyDown={press}>
              {items.map((item, index) => (
                <button
                  key={item.id} type="button" role="tab" aria-selected={index === at} aria-controls={`${id}-panel`}
                  tabIndex={index === at ? 0 : -1} onClick={() => pick(index)}
                >{item.label}</button>
              ))}
            </div>
          )}
        />
      </div>
    </div>
  );
}

/** 文件类型的小图标配路径，变更清单与标签共用。 */
export function PathLabel({ path, icon = false, className, style, ref }: { path: string; icon?: boolean } & RootProps<HTMLSpanElement>) {
  const { folder, name } = splitPath(path);
  return <span style={style} ref={ref} className={cx("du-developer-path", className)} title={path}>{icon && <Icon name="fileCode" size="sm" />}<span>{folder}</span><strong>{name}</strong></span>;
}
