import type { HTMLAttributes, ReactNode } from "react";
import { Avatar, AvatarGroup } from "../../foundation/avatar.tsx";
import { useNow } from "../../foundation/hooks.ts";
import { cx } from "../../foundation/utils.ts";
import { useWords } from "../../foundation/words.tsx";
import type { DocumentStats } from "../core/model.ts";
import { fullTime, whenText } from "../core/people.ts";
import type { Moment, Person } from "../core/people.ts";
import { useDocumentWords } from "../words.tsx";
import "./header.css";

export interface DocumentHeaderProps extends Omit<HTMLAttributes<HTMLElement>, "title"> {
  /** 标题上方的小字：所在项目、文档种类。 */
  eyebrow?: ReactNode;
  title: ReactNode;
  summary?: ReactNode;
  authors?: readonly Person[] | undefined;
  updated?: Moment | undefined;
  /** 来自 statsOf，显示字数和阅读时间。 */
  stats?: DocumentStats | undefined;
  tags?: ReactNode;
  actions?: ReactNode;
}

/** 篇首：标题、摘要、谁写的、何时更新、要读多久。 */
export function DocumentHeader({ eyebrow, title, summary, authors = [], updated, stats, tags, actions, className, ...rest }: DocumentHeaderProps) {
  const words = useDocumentWords();
  const { locale } = useWords();
  const now = useNow(60_000);
  const facts = [
    updated !== undefined && <time key="updated" title={fullTime(updated, locale)}>{words.updated(whenText(updated, now, locale))}</time>,
    stats && stats.words > 0 && <span key="words">{words.wordCount(new Intl.NumberFormat(locale).format(stats.words))}</span>,
    stats && stats.minutes > 0 && <span key="minutes">{words.minutes(stats.minutes)}</span>,
  ].filter(Boolean);
  return (
    <header {...rest} className={cx("du-documents-header", className)}>
      {eyebrow && <div className="du-documents-header-eyebrow">{eyebrow}</div>}
      <h1>{title}</h1>
      {summary && <p>{summary}</p>}
      {(authors.length > 0 || facts.length > 0 || actions) && (
        <div className="du-documents-header-line">
          {authors.length > 0 && (
            <span className="du-documents-header-authors">
              <AvatarGroup label={authors.map((person) => person.name).join("、")} size="sm" max={3} hiddenNames={authors.slice(3).map((person) => person.name)}>
                {authors.map((person) => <Avatar key={person.id} name={person.name} src={person.avatar} shape={person.kind === "agent" ? "square" : "circle"} icon={person.kind === "agent" && !person.avatar ? "agent" : undefined} size="sm" decorative />)}
              </AvatarGroup>
              <span>{authors.slice(0, 2).map((person) => person.name).join("、")}</span>
            </span>
          )}
          {facts}
          {actions && <span className="du-documents-header-actions">{actions}</span>}
        </div>
      )}
      {tags && <div className="du-documents-header-tags">{tags}</div>}
    </header>
  );
}
