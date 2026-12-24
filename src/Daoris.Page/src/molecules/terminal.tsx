import { useState } from "react";
import { CommandInput, TerminalView, useRecall, type TerminalState } from "@daoris/ui/developer";
import { Button } from "@daoris/ui/foundation";
import type { Actions } from "../core/press.ts";
import { say, ui } from "../core/translate.ts";
import type { Row, Signal } from "../gen/views.ts";
import { Box } from "../atoms/box.tsx";
import { Paragraph, Text } from "../atoms/text.tsx";
import { Fold } from "./facts.tsx";
import { Feedback } from "./press.tsx";
import { typedLines, useRuns } from "./runs.ts";
import "./terminal.css";

export function Terminal({ row, actions, folder }: { row?: Row; actions: Actions; folder?: string }) {
  return row ? <Shell key={row.id} row={row} actions={actions} folder={folder} /> : <Paragraph>{ui("views.unavailable")}</Paragraph>;
}

/// How the host's mark on a command reads in a terminal's title.
const stands = (signal?: Signal): TerminalState => signal === "live" ? "running" : signal === "ok" ? "done" : signal === "fail" ? "failed" : "idle";

/// One session's terminal: the command under way or the last one, its output as it is written, and one place to type. What is typed starts a
/// command or a script while none runs and answers the program while one listens.
function Shell({ row, actions, folder }: { row: Row; actions: Actions; folder?: string }) {
  const { id, version, terminal, acts, state } = row;
  const { reading, earlier } = useRuns(row);
  const operation = terminal?.operation, input = id + "/input";
  const answering = acts.includes("input"), ready = acts.includes("run"), running = acts.includes("cancel");
  const draft = actions.draft(id), line = actions.draft(input);
  const value = answering ? line.key === operation ? line.text : "" : draft.text;
  const typed = typedLines(answering ? input : id), history = useRecall(typed.lines, value);
  const [opened, open] = useState(false);

  const edit = (text: string) => answering ? actions.edit(input, { text, key: operation }) : actions.edit(id, { text }, "run");
  const remember = () => { typed.remember(value); history.rest(); };
  const submit = () => {
    if (answering) {
      if (actions.busy(id, "input")) return;
      remember();
      reading.follow(true);
      void actions.run(id, version, "input", { operation, text: value }, reply => {
        if (!reply.refusal && line === actions.draft(input)) actions.edit(input);
      });
    } else if (ready && value.trim() && !actions.busy(id, "run")) {
      remember();
      void actions.run(id, version, "run", { text: value }, reply => {
        if (!reply.refusal && draft === actions.draft(id)) actions.edit(id);
      });
    }
  };
  const press = async (verb: "eof" | "cancel") => { if (!actions.busy(id, verb)) await actions.run(id, version, verb, { operation }); };
  const cancel = running ? () => press("cancel") : undefined;
  const hint = answering ? ui("terminal.answer") : ready ? ui("terminal.prompt") : running && state ? say(state) : ui("terminal.unavailable");

  return <Box region="terminal" data-terminal="">
    {folder && <Text tone="meta">{folder}</Text>}
    {earlier.length > 0 && <Fold onToggle={open} summary={ui("terminal.earlier", { count: String(earlier.length) })}>
      {opened && <Box data-earlier="">{earlier.map(run => <Box key={run.operation}>
        <TerminalView fit={16} reading={run.reading} command={run.command} state={stands(run.signal)} status={run.state && say(run.state)} />
        {run.problem && <Paragraph lines>{run.problem}</Paragraph>}
      </Box>)}</Box>}
    </Fold>}
    <Box data-shell="">
      <TerminalView reading={reading} label={ui("output")} command={terminal?.command} state={running ? "running" : stands(row.signal)}
        toolbar={!!terminal || running} status={state && say(state)} emptyLabel={terminal || !state ? undefined : say(state)}
        emptyHint={!terminal && ready && ui("terminal.help")}
        onStop={cancel}
        foot={<CommandInput label={ui(answering ? "terminal.input" : "terminal.command")} placeholder={hint} value={value} onChange={edit} onSubmit={submit}
          onRecall={history.recall} answering={answering} readOnly={!answering && !ready} onStop={cancel}
          onEnd={answering ? () => void press("eof") : undefined}>
          {answering && <Button size="sm" variant="ghost" busy={actions.busy(id, "eof")} action={() => press("eof")}>{ui("press.eof")}</Button>}
          {(answering || ready) && <Button size="sm" variant="solid" busy={actions.busy(id, answering ? "input" : "run")}
            disabled={!answering && !value.trim()} onClick={submit}>{ui(answering ? "press.input" : "press.run")}</Button>}
        </CommandInput>} />
    </Box>
    {state?.key === "terminal.missing" ? <Paragraph>{ui(state.args?.program === "pwsh" ? "terminal.missing.pwsh" : "terminal.missing.help")}</Paragraph> :
      terminal?.problem && <Paragraph lines>{terminal.problem}</Paragraph>}
    <Feedback row={id} actions={actions} names={["run", "input", "eof", "cancel"]} />
  </Box>;
}
