import { type Actions, canRetry, type Operation } from "../core/press.ts";
import { pressLabel, say, ui } from "../core/translate.ts";
import type { PressReply } from "../gen/views.ts";
import { Button } from "../atoms/button.tsx";
import { Box } from "../atoms/box.tsx";
import { Paragraph, Text } from "../atoms/text.tsx";

export function command(actions: Actions, row: string, version: number, name: string) {
  const primary = name === "send" || name === "start" || name === "resume";
  const submit = () => void actions.run(row, version, name);
  const button = <Button key={name} command={name} variant={primary ? "primary" : name === "stop" ? "danger" : "default"}
    disabled={actions.busy(row, name)} onClick={submit}>{pressLabel(name)}</Button>;
  return { name, button, submit };
}

function Result({ reply }: { reply?: PressReply }) {
  if (!reply) return <Text tone="soft">{ui("views.pending")}</Text>;
  if (reply.refusal) return <Text tone="warning">{say(reply.refusal.words)} {reply.refusal.text}</Text>;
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
  const { verb, row } = operation.request;
  return <Box layout="toolbar" role="status">
    {!operation.reply?.outcome && verb !== "answer" && <Text tone="strong">{pressLabel(verb)}</Text>}
    {verb === "seen" && <Text>{ui("sessionId")} · {row.slice(8)}</Text>}
    {children}
    <Result reply={operation.reply} />
    <Retry actions={actions} operation={operation} />
  </Box>;
}

export function Feedback({ actions, row, names }: { actions: Actions; row: string; names: string[] }) {
  return names.map(name => <OperationFeedback key={name} actions={actions} operation={actions.operation(row, name)} />);
}
