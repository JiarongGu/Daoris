import type { Permission, Row } from "../gen/views.ts";
import { ui } from "../core/translate.ts";
import { Box } from "../atoms/box.tsx";
import { Button } from "../atoms/button.tsx";
import { Heading, Paragraph, Text } from "../atoms/text.tsx";
import { Icon } from "../atoms/icon.tsx";
import { Time } from "../atoms/time.tsx";
import { cast, Facts, Fold } from "../molecules/facts.tsx";

function Ask({ card }: { card: Permission }) {
  return (
    <Box as="article" className="ask">
      <Fold summary={<Text tone="strong">{card.kind} · {card.subject}</Text>}>
        <Facts items={[
          [ui("record"), card.seq], [ui("doors"), card.doors.join(", ")],
          [ui("deadline"), card.deadline && <Time iso={card.deadline} />],
        ]} />
        <Paragraph tone="soft">{[ui("once"), ui("refuse"), ...card.scopes.map(scope => ui("always", { scope }))].join(" · ")}</Paragraph>
      </Fold>
      <Text tone="small">{card.doors.join(" · ")}{card.deadline && <> · <Time iso={card.deadline} /></>}</Text>
    </Box>
  );
}

export function Home({ latest, asks, visit }: { latest?: Row; asks: Permission[]; visit: (id: string) => void }) {
  const role = latest?.evidence.request?.role;
  const resolved = latest?.evidence.resolved ?? latest?.evidence.opening?.cast;
  const missing = !latest?.folder ? "missingFolder" : !role ? "missingRole" : !resolved?.provider ? "missingCast" : null;
  return (
    <Box className="home scroll">
      <Box className="column">
        <Heading level={1}>{ui("views.home")}</Heading>
        <Box as="section">
          <Heading>{ui("asks")} <Text tone="faint">{asks.length}</Text></Heading>
          {asks.length ? asks.map(card => <Ask key={card.version} card={card} />) : <Paragraph tone="soft">{ui("clear")}</Paragraph>}
        </Box>
        <Box as="section">
          <Heading>{ui("latest")}</Heading>
          {latest ? <>
            <Button variant="ghost" className="latest" onClick={() => visit(latest.id)}>
              <Text tone="title">{latest.text || ui("views.session")}</Text><Icon name="chevron" />
            </Button>
            <Facts items={[[ui("folder"), latest.folder], [ui("role"), role], [ui("resolved"), cast(resolved)]]} />
          </> : <Paragraph tone="soft">{ui("empty")}</Paragraph>}
          {missing && <Paragraph tone="faint">{ui(missing)}</Paragraph>}
        </Box>
      </Box>
    </Box>
  );
}
