import type { Permission, PermissionReceipt } from "../gen/views.ts";
import { named } from "../core/input.ts";
import { rule, say, scoped, ui } from "../core/translate.ts";
import { Box } from "../atoms/box.tsx";
import { Time } from "../atoms/time.tsx";
import { Paragraph, Text } from "../atoms/text.tsx";
import { Facts, Fold } from "./facts.tsx";

// The record behind a card. A person decides on what stands above it.
function Record({ card, receipt }: { card: Permission; receipt?: PermissionReceipt }) {
  return <Facts items={[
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
    [ui("input"), (receipt || card.input && named(card.input)) && card.input],
    [ui("choice"), receipt?.choice && scoped(receipt.choice)],
    [ui("permissions.answered"), receipt?.answeredAt && <>{receipt.author && say(receipt.author)} <Time iso={receipt.answeredAt} /></>],
    [ui("permissions.verdict"), receipt?.decidedAt && <>{say(receipt.outcome)} · <Time iso={receipt.decidedAt} /></>],
    [ui("permissions.ended"), receipt?.endedAt && <Time iso={receipt.endedAt} />],
    [ui("settings.grants"), receipt?.grantedAt && <Time iso={receipt.grantedAt} />],
    [ui("end"), receipt?.word],
    [ui("deadline"), card.deadline && <Time iso={card.deadline} />],
  ]} />;
}

/// What became of a card: what was asked for and how it ended, then whatever the person should know of a standing grant.
export function Receipt({ receipt, who }: { receipt: PermissionReceipt; who?: string }) {
  return <Box layout="stack">
    <Fold summary={<>
      {who && <Text tone="strong">{who}</Text>}
      <Text tone={who ? undefined : "strong"}>{say(receipt.card.action)}</Text>
      <Text tone="live">{say(receipt.outcome)}</Text>
      {receipt.grant && <Text tone="strong">{scoped(receipt.grant)}</Text>}
      {receipt.late && <Text tone="warning">{ui("late")} #{receipt.late}</Text>}
    </>}><Record card={receipt.card} receipt={receipt} /></Fold>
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
