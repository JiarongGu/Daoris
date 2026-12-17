import type { Actions } from "../core/press.ts";
import { say, ui } from "../core/translate.ts";
import type { Row } from "../gen/views.ts";
import { Box } from "../atoms/box.tsx";
import { Button } from "../atoms/button.tsx";
import { Field } from "../atoms/field.tsx";
import { Output } from "../atoms/timeline.tsx";
import { Paragraph, Text } from "../atoms/text.tsx";
import { Feedback } from "./press.tsx";

export function Terminal({ row, actions, folder }: { row?: Row; actions: Actions; folder?: string }) {
  if (!row) return <Paragraph>{ui("views.unavailable")}</Paragraph>;
  const { id, version, terminal, acts } = row;
  const operation = terminal?.operation;
  const draft = actions.draft(id);
  const input = id + "/input";
  const line = actions.draft(input);
  const pending = line.key === operation ? line.text : "";
  const run = () => {
    if (draft.text.trim()) void actions.run(id, version, "run", { text: draft.text });
  };
  const send = () => void actions.run(id, version, "input", { operation, text: pending }, reply => {
    if (!reply.refusal && line === actions.draft(input)) actions.edit(input);
  });
  return <Box region="terminal" layout="stack">
    <Text tone="meta">{folder}</Text>
    {acts.includes("run") && <>
      <Field label={ui("terminal.command")} value={draft.text} edit={text => actions.edit(id, { text }, "run")} submit={run} />
      <Text tone="caption">{ui("terminal.help")}</Text>
      <Box layout="actions"><Button variant="primary" onClick={run}
        disabled={!draft.text.trim() || actions.busy(id, "run")}>{ui("press.run")}</Button></Box>
    </>}
    {!acts.length && <Text tone="muted">{ui("terminal.unavailable")}</Text>}
    {terminal && <>
      <Paragraph lines>{terminal.argv.map(arg => !arg || /\s/.test(arg) ? '"' + arg + '"' : arg).join(" ")}</Paragraph>
      <Box layout="split" role="status">
        <Text tone={terminal.problem ? "warning" : "strong"}>{say(row.state!)}</Text>
        {acts.includes("cancel") && <Button variant="danger" disabled={actions.busy(id, "cancel")}
          onClick={() => void actions.run(id, version, "cancel", { operation })}>{ui("press.stop")}</Button>}
      </Box>
      {terminal.problem && <Paragraph lines>{terminal.problem}</Paragraph>}
      {terminal.truncated && <Text tone="attention">{ui("terminal.truncated")}</Text>}
      <Output key={operation} follow label={ui("output")} text={row.text || ui("tasks.emptyOutput")} />
      {acts.includes("input") && <>
        <Field label={ui("terminal.input")} value={pending} edit={text => actions.edit(input, { text, key: operation })} submit={send} />
        <Box layout="actions">
          <Button disabled={actions.busy(id, "eof")} onClick={() => void actions.run(id, version, "eof", { operation })}>{ui("press.eof")}</Button>
          <Button variant="primary" onClick={send} disabled={actions.busy(id, "input")}>{ui("press.input")}</Button>
        </Box>
      </>}
    </>}
    <Feedback row={id} actions={actions} names={["run", "input", "eof", "cancel"]} />
  </Box>;
}
