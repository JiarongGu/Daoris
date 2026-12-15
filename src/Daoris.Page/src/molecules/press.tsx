import type { ReactNode } from "react";
import type { Actions } from "../core/press.ts";
import { say, ui } from "../core/translate.ts";
import type { PressReply } from "../gen/views.ts";
import { Button } from "../atoms/button.tsx";
import { Box } from "../atoms/box.tsx";
import { Text } from "../atoms/text.tsx";
import "./press.css";

export function Panel({ tone, children }: { tone?: "accent" | "prompt"; children: ReactNode }) {
  return <Box as={tone === "prompt" ? "article" : "div"} className={tone ? "panel " + tone : "panel"}>{children}</Box>;
}

type Target = { actions: Actions; row: string; version: number };
export function Control({ actions, row, version, name }: Target & { name: string }) {
  const primary = name === "send" || name === "start" || name === "resume";
  return <Button variant={primary ? "primary" : name === "stop" ? "danger" : "default"}
    disabled={actions.busy(row, name)} onClick={() => void actions.run(row, version, name)}>
    {say({ key: "press." + name })}
  </Button>;
}

function Result({ reply, retry }: { reply?: PressReply; retry: () => void }) {
  if (!reply) return <Text tone="soft">{ui("views.pending")}</Text>;
  if (reply.refusal) return <>
    <Text tone="warning">{say(reply.refusal.words)} {reply.refusal.text}</Text>
    {reply.retryable && <Button onClick={retry}>{ui("retry")}</Button>}
  </>;
  return reply.outcome && <Text tone="soft">{say(reply.outcome)}</Text>;
}

export function Feedback({ actions, row, names }: { actions: Actions; row: string; names: string[] }) {
  return names.map(name => {
    const operation = actions.operation(row, name);
    if (!operation || operation.reply && !operation.reply.refusal && !operation.reply.outcome) return null;
    return <Box key={name} className="toolbar" role="status">
      {!operation.reply?.outcome && name !== "answer" && <Text tone="strong">{say({ key: "press." + name })}</Text>}
      <Result reply={operation.reply} retry={() => void actions.retry(row, name, operation.request.operationId)} />
    </Box>;
  });
}
