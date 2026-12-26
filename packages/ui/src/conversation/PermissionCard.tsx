// An act that waits for the person. While it waits it is the same request the composer shows; once settled, one line says what was decided.
import { cx } from "../foundation/utils.ts";
import type { RootProps } from "../foundation/utils.ts";
import { PermissionRequest, type PermissionRequestProps } from "../prompt/request/RequestDock.tsx";
import { useSize } from "./core/hooks";
import { Part, useFoldable } from "./core/Seek";
import { listOf } from "./core/text";
import { StateMark } from "./parts/StateMark";
import { useWords } from "./ConversationProvider";
import { ToolInput, ToolOutputView } from "./ToolCard";
import type { ConversationSize, Handled, PermissionAnswer, PermissionData } from "./types";
import "./base.css";
import "./asking.css";

export interface PermissionCardProps extends RootProps, Pick<PermissionRequestProps, "about" | "held" | "children"> {
  permission: PermissionData;
  onAnswer?: (answer: PermissionAnswer) => Handled;
  size?: ConversationSize;
}

export function PermissionCard({ permission, onAnswer, about, held, children, size, className, style, ref }: PermissionCardProps) {
  const words = useWords(), scale = useSize(size), say = words.permission, [open, turn] = useFoldable("asked", ({ part }) => part.startsWith("call/asked/"), undefined, permission.risk === "high");
  const { call, state, answer: given } = permission;
  if (state === "waiting") {
    const more = !!call && (typeof call.input === "object" || call.output !== undefined);
    return <div className={className} style={style} ref={ref} data-waits>
      <PermissionRequest permission={permission} onAnswer={onAnswer} about={about} held={held} overComposer={false} open={open} onOpenChange={turn} details={more && <div className="du-conversation du-conversation-asking-more" data-size={scale}>
        {call.input !== undefined && <Part id="call/asked/input"><ToolInput input={call.input} size={scale} /></Part>}
        {listOf(call.output).map((output, n) => <Part id={`call/asked/output/${n}`} key={n}><ToolOutputView output={output} size={scale} /></Part>)}
      </div>}>{children}</PermissionRequest>
    </div>;
  }
  return <div style={style} ref={ref} className={cx("du-conversation du-conversation-settled", className)} data-size={scale}>
    <StateMark state={state === "allowed" ? "done" : state === "pending" ? "waiting" : "stopped"} size="md" />
    <p>
      <span data-part={permission.outcome ? "outcome" : "choice"}>{permission.outcome ?? (given ? say.answered(given.by ?? words.you, given.label) : say[state])}</span>
      <span data-part="title">{permission.title}</span>
      {permission.outcome && given && <span data-part="choice">{say.answered(given.by ?? words.you, given.label)}</span>}
      {given?.note && <q data-part="note">{given.note}</q>}
    </p>
  </div>;
}
