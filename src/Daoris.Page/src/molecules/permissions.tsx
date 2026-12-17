import type { Declaration, Permission, PermissionReceipt, Words } from "../gen/views.ts";
import { askRow, type Actions } from "../core/press.ts";
import { say, ui } from "../core/translate.ts";
import { Box } from "../atoms/box.tsx";
import { Button } from "../atoms/button.tsx";
import { Field } from "../atoms/field.tsx";
import { Time } from "../atoms/time.tsx";
import { Heading, Paragraph, Text } from "../atoms/text.tsx";
import { Facts, Fold } from "./facts.tsx";
import { Feedback } from "./press.tsx";

function rule(name: string, declaration?: Declaration) {
  return declaration ? name + " · " + declaration.kind + " · " + declaration.is : name;
}

function Details({ card, receipt }: { card: Permission; receipt?: PermissionReceipt }) {
  return <Fold summary={<>
    <Text tone="strong">{say(card.action) + " #" + card.seq}</Text>
    {receipt && <Text tone="live">{say(receipt.outcome)}</Text>}
    {receipt?.grant && <Text tone="strong">{say(receipt.grant)}</Text>}
    {receipt?.late && <Text tone="warning">{ui("late")} #{receipt.late}</Text>}
  </>}>
    <Facts items={[
      [ui("record"), card.seq],
      [ui("kind"), card.kind],
      [ui("subject"), card.subject],
      [ui("sessionId"), card.session],
      [ui("role"), card.role],
      [ui("permissions.asked"), card.askedAt && <Time iso={card.askedAt} />],
      [ui("gate"), card.gate],
      [ui("held"), card.held],
      [ui("take"), card.version || undefined],
      [ui("doors"), card.doors.length > 0 && card.doors.map(name => rule(name, card.declarations?.[name])).join(", ")],
      [ui("input"), card.input],
      [ui("choice"), receipt?.choice && say(receipt.choice)],
      [ui("permissions.answered"), receipt?.answeredAt && <>{receipt.author && say(receipt.author)} <Time iso={receipt.answeredAt} /></>],
      [ui("permissions.verdict"), receipt?.decidedAt && <>{say(receipt.outcome)} · <Time iso={receipt.decidedAt} /></>],
      [ui("permissions.ended"), receipt?.endedAt && <Time iso={receipt.endedAt} />],
      [ui("settings.grants"), receipt?.grantedAt && <Time iso={receipt.grantedAt} />],
      [ui("end"), receipt?.word],
      [ui("deadline"), card.deadline && <Time iso={card.deadline} />],
    ]} />
  </Fold>;
}

export function Requests({ cards, actions, receipt }: {
  cards: Permission[]; actions: Actions; receipt?: PermissionReceipt;
}) {
  return cards.length > 0 || receipt ? <Box as="section" edge="section" layout="stack">
    <Heading>{ui("asks")} <Text tone="faint">{cards.length}</Text></Heading>
    {cards.map(card => <Ask key={card.version} card={card} actions={actions} />)}
    {receipt && <Receipt receipt={receipt} />}
  </Box> : null;
}

export function Ask({ card, actions }: { card: Permission; actions: Actions }) {
  const row = askRow(card);
  const reason = actions.draft(row).text;
  const answer = (choice: Words) => actions.run(row, card.version, "answer", {
    answer: choice.key, scope: choice.args?.scope, text: card.deliversRefusalReason && choice.key === "refuse" && reason || undefined,
  });
  return <Box as="article" layout="panel" tone="prompt" data={row} tabIndex={-1}>
    <Box layout="split">
      <Details card={card} />
      {card.deadline && <Text tone="small">{ui("deadline")} · <Time iso={card.deadline} /></Text>}
    </Box>
    {card.prompt && <Text tone="strong">{say(card.prompt)}</Text>}
    {card.earlier && <Box layout="stack">
      <Text tone="warning">{ui("views.earlierGrant")}</Text>
      {Object.entries(card.earlier).map(([name, declaration]) => <Text key={name}>{rule(name, declaration)}</Text>)}
    </Box>}
    {card.input && <Paragraph lines>{card.input}</Paragraph>}
    {card.doors.length > 0 && <Box layout="toolbar">
      <Text tone="soft">{ui("doors")}</Text>
      <Text tone="warning">{card.doors.join(" · ")}</Text>
    </Box>}
    {card.deliversRefusalReason && card.choices.some(choice => choice.key === "refuse") &&
      <Field label={ui("refusalReason")} value={reason} edit={text => actions.edit(row, { text })} />}
    <Box layout="toolbar">
      {card.choices.map(choice => <Button key={say(choice)} variant={choice.key === "once" ? "primary" : "default"}
        disabled={actions.busy(row, "answer")} onClick={() => void answer(choice)}>{say(choice)}</Button>)}
    </Box>
    <Feedback actions={actions} row={row} names={["answer"]} />
  </Box>;
}

export function Receipt({ receipt }: { receipt: PermissionReceipt }) {
  return <Box layout="stack">
    <Details card={receipt.card} receipt={receipt} />
    {receipt.retained.map((item, i) => <Text key={i} tone="warning">
      {ui("permissions.retained")} · {item.door} · {ui("sessionId")} {item.session} · {item.reason}
    </Text>)}
    {receipt.revocations.map(item => <Text key={item.door} tone="warning">
      {ui("permissions.revoked")} · {item.door} · #{item.seq} · <Time iso={item.at} />
    </Text>)}
    {receipt.word && <Text tone="soft">{receipt.word}</Text>}
    {receipt.text && <Paragraph lines>{receipt.text}</Paragraph>}
  </Box>;
}
