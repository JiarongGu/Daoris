import type { HTMLAttributes, ReactNode } from "react";
import { cx, type RootProps } from "./utils.ts";
import "./person.css";

export interface PersonProps extends HTMLAttributes<HTMLSpanElement>, Pick<RootProps<HTMLSpanElement>, "ref"> {
  name: string;
  /** 头像，用 Avatar。旁边就是名字，所以给它 decorative。 */
  avatar?: ReactNode;
  /** 名字后面的小标记。 */
  tags?: ReactNode;
  /** 名字后面的浅色字：分工、厂家、型号。空的和与名字相同的略过。 */
  details?: readonly (string | false | undefined)[] | undefined;
  /** 第二行，给了就排成两行。 */
  description?: ReactNode;
  /** 名字只给读屏，画面上只留头像。 */
  nameless?: boolean | undefined;
  /** 点名字。 */
  onOpen?: (() => void) | undefined;
}

/** 头像加名字。谁说的、谁做的、交给谁，在哪一组里都是它。 */
export function Person({ name, avatar, tags, details = [], description, nameless, onOpen, className, ref, ...rest }: PersonProps) {
  const quiet = details.filter((part): part is string => !!part && part !== name);
  const line = <>
    {onOpen ? <button type="button" className="du-foundation-person-name" onClick={onOpen}>{name}</button> : <span className={nameless ? "du-foundation-hidden" : "du-foundation-person-name"}>{name}</span>}
    {tags}
    {quiet.map((part) => <small key={part}>{part}</small>)}
  </>;
  return (
    <span ref={ref} {...rest} className={cx("du-foundation-person", className)}>
      {avatar}
      {description ? <span className="du-foundation-person-words"><span className="du-foundation-person-line">{line}</span><small>{description}</small></span> : line}
    </span>
  );
}
