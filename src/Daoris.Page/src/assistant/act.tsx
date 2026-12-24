import { useState } from "react";
import { ToolInput, ToolOutputView } from "@daoris/ui/conversation";
import { Button, Callout, Loading, Stack, Text, TextButton } from "@daoris/ui/foundation";
import { outputOfCall, useOutputs } from "@daoris/ui/outputs";
import type { Row } from "../gen/views.ts";
import { useQuery } from "../core/query.ts";
import type { Store } from "../core/store.ts";
import { ui } from "../core/translate.ts";
import { part } from "../core/view.ts";
import { inputOf } from "../molecules/answering.tsx";
import { actOf } from "./works.ts";

/// A command stands over what it returned, as in a terminal. Whatever else went with it is listed by name.
export function commandIn(input: ReturnType<typeof inputOf>): { command?: string; rest?: ReturnType<typeof inputOf> } {
  if (typeof input === "string") return { command: input.trim() || undefined };
  const { command, ...rest } = input;
  return typeof command === "string" && command.trim() ? { command, rest: Object.keys(rest).length ? rest : undefined } : { command: undefined, rest: input };
}

/// The whole of one act, read when its line is opened: what it was given, what it changed and what came back.
export const ActDetail = part(function ActDetail({ store, session, row, open }: { store: Store; session: string; row: Row; open: (path: string) => void }) {
  const { rows, status } = store.read(), subject = rows.get(session), [again, retry] = useState(0), outputs = useOutputs();
  const read = useQuery(() => subject && actOf(store, subject, row.id).then(act => ({ act, fault: "" }), (fault: Error) => ({ act: undefined, fault: fault.message })),
    [store, session, row.id, status?.stream], { revalidate: row.version + "/" + again });
  if (!read) return <Loading layout="inline" label={ui("loading")} />;
  const { act, fault } = read;
  if (!act) return <Callout tone="warning" actions={<Button size="sm" onClick={() => retry(n => n + 1)}>{ui("retry")}</Button>}>{fault}</Callout>;
  // A change is read by its patch. The call behind it says the same again, and so does what a tool answers where it went well.
  const patched = act.files.some(({ patch }) => patch), runs = row.did?.does === "run", live = !row.ended, input = inputOf(act.input);
  // One that ended without its result being known is not said to have returned nothing.
  const { command, rest } = runs && !patched && (live || act.output !== undefined) ? commandIn(input) : { command: undefined, rest: input };
  const given = !patched && !!act.input.trim() && rest, beside = outputOfCall(outputs.items, row.id), answer = patched && row.ended && !row.state ? undefined : act.output;
  return <Stack gap={2}>
    {given && <ToolInput input={given} />}
    {act.files.map(({ path, patch }) => patch ? <ToolOutputView key={path} output={{ type: "diff", patch, path }} onOpenTarget={open} />
      : <TextButton key={path} onClick={() => open(path)}>{path}</TextButton>)}
    {answer || command ? <ToolOutputView output={{ type: runs ? "terminal" : "text", text: answer ?? "" }} command={command} live={live} />
      : answer === "" && <Text size="sm" tone="subtle">{ui("act.silent")}</Text>}
    {act.cut && <Text size="sm" tone="subtle">{ui("act.cut")}{act.kept !== undefined && beside && beside.kind !== "change" && <> <TextButton onClick={() => outputs.open(beside.id)}>{ui("act.whole")}</TextButton></>}</Text>}
    {act.notKept && <Text size="sm" tone="warning">{ui("inspect.notKept")} {act.notKept}</Text>}
  </Stack>;
});
