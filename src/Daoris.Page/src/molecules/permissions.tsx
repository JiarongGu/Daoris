import type { Permission, PermissionReceipt, Words } from "../gen/views.ts";
import { askRow, type Actions } from "../core/press.ts";
import { say, ui } from "../core/translate.ts";
import { Box } from "../atoms/box.tsx";
import { Button } from "../atoms/button.tsx";
import { Field } from "../atoms/field.tsx";
import { Time } from "../atoms/time.tsx";
import { Paragraph, Text } from "../atoms/text.tsx";
import { Facts, Fold } from "./facts.tsx";
import { Feedback, Panel } from "./press.tsx";

// Views names the runtime's doors. For a workspace's own doors keep the
// authored names, even when one happens to spell a catalogue key.
function title(card: Permission) {
  const name = card.action ? say(card.action) : card.doors.join(" · ") || ui("permission");
  return name + " #" + card.seq;
}

function Details({ card, receipt }: { card: Permission; receipt?: PermissionReceipt }) {
  return <Fold summary={<>
    <Text tone="strong">{title(card)}</Text>
    {receipt && <Text tone="live">{say(receipt.outcome)}</Text>}
    {receipt?.grant && <Text tone="strong">{say(receipt.grant)}</Text>}
    {receipt?.late && <Text tone="warning">{ui("late")} #{receipt.late}</Text>}
  </>}>
    <Facts items={[
      [ui("record"), card.seq],
      [ui("kind"), card.kind],
      [ui("subject"), card.subject],
      [ui("sessionId"), card.session],
      [ui("gate"), card.gate],
      [ui("held"), card.held],
      [ui("take"), card.version || undefined],
      [ui("doors"), card.doors.length > 0 && card.doors.map(name => {
        const declaration = card.declarations?.[name];
        return declaration ? name + " · " + declaration.kind + " · " + declaration.is : name;
      }).join(", ")],
      [ui("input"), card.input],
      [ui("choice"), receipt?.choice && say(receipt.choice)],
      [ui("end"), receipt?.word],
      [ui("deadline"), card.deadline && <Time iso={card.deadline} />],
    ]} />
  </Fold>;
}

export function Ask({ card, actions }: { card: Permission; actions: Actions }) {
  const row = askRow(card);
  const reason = actions.draft(row).text;
  const answer = (choice: Words) => actions.run(row, card.version, "answer", {
    answer: choice.key, scope: choice.args?.scope, text: card.deliversRefusalReason && choice.key === "refuse" && reason || undefined,
  });
  return <Panel tone="prompt">
    <Box className="split">
      <Details card={card} />
      {card.deadline && <Text tone="small">{ui("deadline")} · <Time iso={card.deadline} /></Text>}
    </Box>
    {card.prompt && <Text tone="strong">{say(card.prompt)}</Text>}
    {card.input && <Paragraph lines>{card.input}</Paragraph>}
    {card.action && card.doors.length > 0 && <Box className="toolbar">
      <Text tone="soft">{ui("doors")}</Text>
      <Text tone="warning">{card.doors.join(" · ")}</Text>
    </Box>}
    {card.deliversRefusalReason && card.choices.some(choice => choice.key === "refuse") &&
      <Field label={ui("refusalReason")} value={reason} edit={text => actions.edit(row, { text })} />}
    <Box className="toolbar">
      {card.choices.map(choice => <Button key={say(choice)} variant={choice.key === "once" ? "primary" : "default"}
        disabled={actions.busy(row, "answer")} onClick={() => void answer(choice)}>{say(choice)}</Button>)}
    </Box>
    <Feedback actions={actions} row={row} names={["answer"]} />
  </Panel>;
}

export function Receipt({ receipt }: { receipt: PermissionReceipt }) {
  return <Box className="stack">
    <Details card={receipt.card} receipt={receipt} />
    {receipt.word && <Text tone="soft">{receipt.word}</Text>}
    {receipt.text && <Paragraph lines>{receipt.text}</Paragraph>}
  </Box>;
}
