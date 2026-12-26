import type { HTMLAttributes, ReactNode } from "react";
import { Avatar, AvatarGroup } from "../../foundation/avatar.tsx";
import { useNow } from "../../foundation/hooks.ts";
import { cx, type RootProps } from "../../foundation/utils.ts";
import { useWords } from "../../foundation/words.tsx";
import type { DocumentStats } from "../core/model.ts";
import { fullTime } from "../../foundation/format.ts";
import { relativeTime } from "../../foundation/time.tsx";
import type { Moment, Person } from "../core/people.ts";
import { useDocumentWords } from "../words.tsx";
import "./header.css";

export interface DocumentHeaderProps extends Omit<HTMLAttributes<HTMLElement>, "title">, Pick<RootProps<HTMLElement>, "ref"> {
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
export function DocumentHeader({ eyebrow, title, summary, authors = [], updated, stats, tags, actions, className, ref, ...rest }: DocumentHeaderProps) {
  const { list: listed } = useWords();
  const words = useDocumentWords();
  const common = useWords(), { locale } = common;
  const now = useNow(60_000);
  const facts = [
    updated !== undefined && <time key="updated" title={fullTime(updated, locale)}>{words.updated(relativeTime(updated, now, common))}</time>,
    stats && stats.words > 0 && <span key="words">{words.wordCount(new Intl.NumberFormat(locale).format(stats.words))}</span>,
    stats && stats.minutes > 0 && <span key="minutes">{words.minutes(stats.minutes)}</span>,
  ].filter(Boolean);
  return (
    <header ref={ref} {...rest} className={cx("du-documents-header", className)}>
      {eyebrow && <div className="du-documents-header-eyebrow">{eyebrow}</div>}
      <h1>{title}</h1>
      {summary && <p>{summary}</p>}
      {(authors.length > 0 || facts.length > 0 || actions) && (
        <div className="du-documents-header-line">
          {authors.length > 0 && (
            <span className="du-documents-header-authors">
              <AvatarGroup label={listed(authors.map((person) => person.name))} size="sm" max={3} hiddenNames={authors.slice(3).map((person) => person.name)}>
                {authors.map((person) => <Avatar key={person.id} name={person.name} src={person.avatar} kind={person.kind} size="sm" decorative />)}
              </AvatarGroup>
              <span>{listed(authors.slice(0, 2).map((person) => person.name))}</span>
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
