import type { ReactNode } from "react";
import { Button, Callout, InlineMessage, Row, Spinner, Text, Truncate } from "@daoris/ui/foundation";
import type { Words } from "../gen/views.ts";
import { type Actions, canCheck, canDiscard, canRetry, definite, gist, type Operation } from "../core/press.ts";
import { pressLabel, say, toldOf, ui } from "../core/translate.ts";
import { Box } from "../atoms/box.tsx";
import { Paragraph } from "../atoms/text.tsx";

// What was done is good news. An answer that is only on its way is not, and neither is a save that holds nowhere yet.
const tones: Record<string, "neutral" | "warning"> = { "views.pending": "neutral", "settings.diskOnly": "warning" };

/// What a press came to, in one line.
export const Outcome = ({ words }: { words: Words }) => <InlineMessage tone={tones[words.key] ?? "success"}>{say(words)}</InlineMessage>;

/// Something under way, in one line that takes the place of what it will come to.
export const Underway = ({ children }: { children: ReactNode }) => <InlineMessage icon={<Spinner size={14} />}>{children}</InlineMessage>;

// The editor moved on while these words were under way. They can come back in front of what was typed since.
export function TakeBack({ actions, operation }: { actions: Actions; operation: Operation }) {
  if (!operation.displaced || !definite(operation.reply)) return null;
  return <>
    <Truncate>{gist(operation.draft) ?? ""}</Truncate>
    <Button size="sm" onClick={() => actions.takeBack(operation.request.operationId)}>{ui("press.takeBack")}</Button>
  </>;
}

// Asked again, a press that went without an answer is the same press. Words are never let go of here: the host is asked whether they arrived.
function Again({ actions, operation }: { actions: Actions; operation: Operation }) {
  const { operationId: id } = operation.request;
  return <>
    {canRetry(operation) && <Button size="sm" onClick={() => void actions.retry(id)}>{ui("retry")}</Button>}
    {canCheck(operation) && <Button size="sm" variant="ghost" onClick={() => void actions.check(id)}>{ui("editor.check")}</Button>}
    {canDiscard(operation) && <Button size="sm" variant="ghost" onClick={() => actions.discard(id)}>{ui("discard")}</Button>}
  </>;
}

// One that was answered for good can only be put away with the words it carried.
const Ways = ({ actions, operation }: { actions: Actions; operation: Operation }) => <>
  <TakeBack actions={actions} operation={operation} />
  <Again actions={actions} operation={operation} />
  {operation.displaced && definite(operation.reply) && <Button size="sm" variant="ghost" onClick={() => actions.dismiss(operation.request.operationId)}>{ui("discard")}</Button>}
</>;

/// What became of a press, beside the thing it was made on, with what can still be done about it. Nothing is said of one that simply went through.
/// `children` tell apart several presses of the same act. `said` has more to say of one that went through than the host's words.
export function OperationFeedback({ actions, operation, said, children }: { actions: Actions; operation?: Operation; said?: (operation: Operation) => string | undefined; children?: ReactNode }) {
  if (!operation || operation.reply && !operation.reply.refusal && !operation.reply.outcome) return null;
  const { reply, displaced, request: { verb, row } } = operation, more = reply?.outcome && said?.(operation), act = verb !== "answer" && pressLabel(verb);
  const where = <>{verb === "seen" && <Text>{ui("sessionId")} · {row.slice(8)}</Text>}{children}</>;
  if (reply?.refusal) return <Callout live tone="warning" title={act}
    actions={(displaced || canRetry(operation)) && <Ways actions={actions} operation={operation} />}>{where} {toldOf(reply.refusal)}</Callout>;
  return <Row wrap gap={2}>
    {more ? <InlineMessage tone="success">{more}</InlineMessage> : reply ? <Outcome words={reply.outcome!} /> : <Underway>{act && act + " · "}{ui("views.pending")}</Underway>}{where}<Ways actions={actions} operation={operation} />
  </Row>;
}

export const Feedback = ({ actions, row, names, said }: { actions: Actions; row: string; names: string[]; said?: (operation: Operation) => string | undefined }) =>
  names.map(name => <OperationFeedback key={name} actions={actions} operation={actions.operation(row, name)} said={said} />);

/// The presses nobody answered, wherever they were made, each with the words it carried.
export function Unconfirmed({ actions }: { actions: Actions }) {
  return actions.unconfirmed().map(operation => {
    const { operationId, verb, row, payload } = operation.request, text = (payload as { text?: string } | undefined)?.text;
    const where = row.startsWith("session/") ? ui("sessionId") + " · " + row.slice(8) : row.startsWith("ask/") && "#" + row.slice(4);
    return <Callout key={operationId} live tone="warning" title={[ui("notConfirmed"), pressLabel(verb), where].filter(Boolean).join(" · ")}
      actions={<Again actions={actions} operation={operation} />}>{text && <Box data-page-slot=""><Paragraph lines>{text}</Paragraph></Box>}</Callout>;
  });
}
