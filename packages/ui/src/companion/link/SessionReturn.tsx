import type { RootProps } from "../../foundation/utils.ts";
import type { ReactNode } from "react";
import { Button, CopyButton, Counter, cx, StateMark, Timestamp } from "../base.ts";
import type { SessionRef } from "../types.ts";
import { useCompanionWords } from "../words.tsx";
import "./link.css";

export type SessionPlace = "here" | "main";

export interface SessionFaceProps { session: SessionRef; className?: string; children?: ReactNode }

/** 认出一个会话要看的几样：标题、状态、项目、最后一句。 */
export function SessionFace({ session, className, children }: SessionFaceProps) {
  const words = useCompanionWords();
  const { title, state, project, last, at, unread = 0 } = session;
  return (
    <div className={cx("du-companion-face", className)}>
      {state && <StateMark state={state} iconOnly size="md" />}
      <div className="du-companion-face-words">
        <b>{title}</b>
        {last && <p>{last}</p>}
        {(project || at !== undefined) && <small>{project}{project && at !== undefined && " · "}{at !== undefined && <Timestamp at={at} />}</small>}
      </div>
      {unread > 0 && <Counter value={unread} tone="accent" label={words.link.unread(unread)} />}
      {children}
    </div>
  );
}

export interface SessionReturnProps extends RootProps<HTMLElement> {
  session: SessionRef;
  /** 能在哪里打开，第一个是主按钮。默认只在主窗口。 */
  places?: readonly SessionPlace[];
  onOpen: (session: SessionRef, place: SessionPlace) => void;
}

/** 回到一个会话。session.link 有值时可以复制地址，贴到文档或日历里以后再回来。 */
export function SessionReturn({ session, places = ["main"], onOpen, className, style, ref }: SessionReturnProps) {
  const words = useCompanionWords();
  return (
    <article style={style} ref={ref} aria-label={session.title} className={cx("du-companion-link", className)}>
      <SessionFace session={session} />
      <div className="du-companion-link-acts">
        {places.map((place, at) => (
          <Button key={place} size="sm" variant={at === 0 ? "solid" : "outline"} icon={place === "main" ? "expand" : "chat"} onClick={() => onOpen(session, place)}>
            {places.length === 1 ? words.link.back : words.link[place]}
          </Button>
        ))}
        {session.link && <CopyButton value={session.link} variant="ghost">{words.link.copy}</CopyButton>}
      </div>
    </article>
  );
}
