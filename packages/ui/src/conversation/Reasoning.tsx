// What an agent thought before it spoke. While it thinks its last line shows through; once it speaks one quiet line is left.
import type { RootProps } from "../foundation/utils.ts";
import { useEffect, useId, useRef, type Ref, type UIEvent } from "react";
import { Icon } from "../foundation/Icon.tsx";
import { elapsed, duration } from "./core/clock";
import { cx, useSize } from "./core/hooks";
import { Part, useFoldable } from "./core/Seek";
import { previewText } from "@daoris/documents";
import { Elapsed } from "./parts/Elapsed";
import { Fold } from "./parts/Fold";
import { MessageProse } from "./MessageProse";
import { useWords } from "./ConversationProvider";
import type { ConversationHandlers, ConversationSize, ReasoningData } from "./types";
import "./base.css";
import "./reasoning.css";

export interface ReasoningProps extends Pick<RootProps, "className" | "style"> {
  reasoning: ReasoningData;
  open?: boolean;
  defaultOpen?: boolean;
  onOpenChange?: (open: boolean) => void;
  size?: ConversationSize;
  onOpenLink?: ConversationHandlers["onOpenLink"];
}

export function Reasoning({ reasoning: { text = "", state, startedAt, endedAt }, open: held, defaultOpen = false, onOpenChange, size, onOpenLink, className, style }: ReasoningProps) {
  const words = useWords(), scale = useSize(size), [open, turn] = useFoldable("text", ({ part }) => part === "text", held, defaultOpen, onOpenChange), id = useId(), body = useRef<HTMLDivElement>(null), foot = useRef(true);
  const live = state === "running", took = elapsed(startedAt, endedAt, 0), has = !!text.trim();
  useEffect(() => { const node = body.current; if (live && open && node && foot.current) node.scrollTop = node.scrollHeight; }, [text, live, open]);
  if (state === "withheld") return <p style={style} className={cx("du-conversation du-conversation-reasoning-none", className)} data-size={scale}>{words.reasoning.withheld}</p>;

  const said = live ? words.reasoning.running : state === "stopped" ? words.reasoning.stopped : took !== undefined && endedAt !== undefined ? words.reasoning.done(duration(took, words)) : words.reasoning.doneUntimed;
  // Only the end of it can show in two lines, so only the end is worked on.
  const peek = live && !open && has ? previewText(text.slice(-360).replace(/^\S*\s/, "")) : "";
  const line = <><span className={cx(live && "du-conversation-shimmer")}>{said}</span>{live && <Elapsed from={startedAt} live />}</>;
  return <div style={style} className={cx("du-conversation du-conversation-reasoning", className)} data-state={state} data-size={scale}>
    {has ? <button type="button" className="du-conversation-reasoning-line" aria-expanded={open} aria-controls={id} onClick={turn}>{line}<span className="du-conversation-turning"><Icon name="chevronRight" size="sm" /></span></button>
      : <p className="du-conversation-reasoning-line">{line}</p>}
    {peek && <p className="du-conversation-reasoning-peek" aria-hidden="true"><span>{peek}</span></p>}
    {has && <Fold open={open} id={id}><Part id="text" ref={body as Ref<HTMLElement | null>} className="du-conversation-reasoning-body" tabIndex={0} role="group" aria-label={words.reasoning.doneUntimed}
      onScroll={(event: UIEvent<HTMLElement>) => { const node = event.currentTarget; foot.current = node.scrollHeight - node.clientHeight - node.scrollTop < 24; }}><MessageProse text={text} onOpenLink={onOpenLink} size={scale} /></Part></Fold>}
  </div>;
}
