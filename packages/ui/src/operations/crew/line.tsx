// 一位成员一行：它是谁、此刻怎样、手上有几件。整行可以按；展开的内容由使用方接在下面。
import { cx } from "../../foundation/utils.ts";
import type { RootProps } from "../../foundation/utils.ts";
import { Fragment, type ReactNode } from "react";
import type { CrewLoad, CrewTurn } from "../core/crew.ts";
import { useClock, useWords } from "../settings.tsx";
import type { Moment, Participant, Tone } from "../types.ts";
import { Elapsed, When } from "../parts/bits.tsx";
import { Badge, Icon, ParticipantMark } from "../parts/shared.ts";
import "../base.css";
import "./crew.css";

const tones: Record<CrewTurn, Tone> = { you: "warning", busy: "accent", held: "neutral", free: "success", off: "neutral", done: "neutral" };
const parts = ["you", "busy", "held", "waiting"] as const;
/** 画出来的格子最多这么多，更多的只写在文字里。 */
const most = 12;

/** 手上各有几件，一件一格。没有的不说；一件也没有就什么都不画。 */
export function LoadBar({ load, className, style, ref }: { load: CrewLoad } & RootProps<HTMLSpanElement>) {
  const { loads } = useWords().crew, said = ([...parts, "done"] as const).filter((part) => load[part]);
  const cells = parts.flatMap((part) => Array.from({ length: load[part] ?? 0 }, () => part)).slice(0, most);
  if (!said.length) return null;
  return (
    <span style={style} ref={ref} className={cx("du-operations-load", className)}>
      {cells.length > 0 && <span aria-hidden="true">{cells.map((part, at) => <i key={at} data-part={part} data-tone={part === "waiting" ? "neutral" : tones[part]} />)}</span>}
      <span>{said.map((part) => loads[part](load[part]!)).join(" · ")}</span>
    </span>
  );
}

export interface CrewLineProps extends RootProps {
  who: Participant;
  turn: CrewTurn;
  /** 名字后面的小牌子，例如“负责”“复核”。 */
  tag?: string;
  /** 宿主对处境的说法，代替默认的那个词。 */
  said?: ReactNode;
  /** 从什么时候起这样。在做的写做了多久，其余写多久以前。 */
  at?: Moment;
  /** 下面的几行，空的不占地方。 */
  lines?: readonly ReactNode[];
  load?: CrewLoad;
  /** 给了就是可以展开的一行。 */
  open?: boolean;
  hint?: string;
  onClick?: () => void;
  /** 行尾的按钮。它们不在整行的按钮里面。 */
  actions?: ReactNode;
}

export function CrewLine({ who, turn, tag, said, at, lines = [], load, open, hint, onClick, actions, className, style, ref }: CrewLineProps) {
  const { turns } = useWords().crew, now = useClock(), runs = [who.maker, who.model].filter((part) => part && part !== who.name).join(" ");
  const body = (
    <>
      <ParticipantMark who={who} size="md" />
      <span className="du-operations-member-words">
        <span className="du-operations-member-name"><strong>{who.name}</strong>{runs && <small>{runs}</small>}{tag && <Badge size="sm">{tag}</Badge>}</span>
        <span className="du-operations-member-now"><i aria-hidden="true" /><span>{said ?? turns[turn]}</span>{at !== undefined && (turn === "busy" ? <Elapsed from={at} to={now} /> : <When at={at} />)}</span>
        {lines.map((line, n) => <Fragment key={n}>{line && <span className="du-operations-member-text">{line}</span>}</Fragment>)}
        {load && <LoadBar load={load} />}
      </span>
      {open !== undefined && <Icon name="chevronDown" size="sm" className="du-operations-member-turn" />}
    </>
  );
  return (
    <div style={style} ref={ref} className={cx("du-operations du-operations-member", className)} data-turn={turn} data-tone={tones[turn]}>
      {onClick ? <button type="button" className="du-operations-member-line" title={hint} aria-expanded={open} onClick={onClick}>{body}</button> : <div className="du-operations-member-line">{body}</div>}
      {actions && <span className="du-operations-member-acts">{actions}</span>}
    </div>
  );
}
