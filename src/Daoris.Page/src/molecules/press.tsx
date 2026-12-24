import { type Actions, canRetry, definite, gist, type Operation } from "../core/press.ts";
import { pressLabel, say, ui } from "../core/translate.ts";
import type { PressReply } from "../gen/views.ts";
import { Button } from "../atoms/button.tsx";
import { Box } from "../atoms/box.tsx";
import { Icon, Spinner } from "../atoms/icon.tsx";
import { Paragraph, Text } from "../atoms/text.tsx";

export function command(actions: Actions, row: string, version: number, name: string) {
  const primary = name === "send" || name === "start" || name === "resume";
  const submit = () => void actions.run(row, version, name);
  const button = <Button key={name} command={name} variant={primary ? "primary" : name === "stop" ? "danger" : "default"}
    busy={actions.busy(row, name)} onClick={submit}>{pressLabel(name)}</Button>;
  return { name, button, submit };
}

function Result({ reply }: { reply?: PressReply }) {
  if (!reply) return <><Spinner /><Text tone="soft">{ui("views.pending")}</Text></>;
  if (reply.refusal) return <Text tone="warning"><Icon name="alert" /> {say(reply.refusal.words)} {reply.refusal.text}</Text>;
  return reply.outcome && <Text tone="soft">{say(reply.outcome)}</Text>;
}

function Retry({ actions, operation }: { actions: Actions; operation: Operation }) {
  if (!canRetry(operation)) return null;
  const id = operation.request.operationId;
  return <>
    <Button onClick={() => void actions.retry(id)}>{ui("retry")}</Button>
    {operation.reply && <Button onClick={() => actions.discard(id)}>{ui("discard")}</Button>}
  </>;
}

// The editor moved on while these words were under way. They can come back in front of what was typed since.
export function TakeBack({ actions, operation }: { actions: Actions; operation: Operation }) {
  if (!operation.displaced) return null;
  return <>
    <Text tone="preview">{gist(operation.draft)}</Text>
    <Button onClick={() => actions.takeBack(operation.request.operationId)}>{ui("press.takeBack")}</Button>
  </>;
}

export function Unconfirmed({ actions }: { actions: Actions }) {
  return actions.unconfirmed().map(operation => {
    const { operationId, verb, row, payload } = operation.request;
    const text = (payload as { text?: string } | undefined)?.text;
    return <Box as="article" key={operationId} layout="panel" role="status">
      <Box layout="toolbar">
        <Text tone="warning">{ui("notConfirmed")}</Text>
        <Text tone="strong">{pressLabel(verb)}</Text>
        {row.startsWith("session/") && <Text>{ui("sessionId")} · {row.slice(8)}</Text>}
        {row.startsWith("ask/") && <Text>#{row.slice(4)}</Text>}
        <Retry actions={actions} operation={operation} />
      </Box>
      {text && <Paragraph lines>{text}</Paragraph>}
    </Box>;
  });
}

export function OperationFeedback({ actions, operation, children }: {
  actions: Actions; operation?: Operation; children?: React.ReactNode;
}) {
  if (!operation || operation.reply && !operation.reply.refusal && !operation.reply.outcome) return null;
  const { verb, row, operationId } = operation.request;
  return <Box layout="toolbar" role="status" data-page-slot="">
    {!operation.reply?.outcome && verb !== "answer" && <Text tone="strong">{pressLabel(verb)}</Text>}
    {verb === "seen" && <Text>{ui("sessionId")} · {row.slice(8)}</Text>}
    {children}
    <Result reply={operation.reply} />
    <TakeBack actions={actions} operation={operation} />
    {operation.displaced && definite(operation.reply) && <Button onClick={() => actions.dismiss(operationId)}>{ui("discard")}</Button>}
    <Retry actions={actions} operation={operation} />
  </Box>;
}

export function Feedback({ actions, row, names }: { actions: Actions; row: string; names: string[] }) {
  return names.map(name => <OperationFeedback key={name} actions={actions} operation={actions.operation(row, name)} />);
}
