import type { Permission, Row } from "../gen/views.ts";
import { label, say, ui } from "../core/translate.ts";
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
        <Paragraph tone="soft">{card.choices.map(say).join(" · ")}</Paragraph>
      </Fold>
      <Text tone="small">{card.doors.join(" · ")}{card.deadline && <> · <Time iso={card.deadline} /></>}</Text>
    </Box>
  );
}

export function Home({ page, latest, asks, visit }: { page?: Row; latest?: Row; asks: Permission[]; visit: (id: string) => void }) {
  return (
    <Box className="home scroll">
      <Box className="column">
        <Heading level={1}>{ui("views.home")}</Heading>
        <Box as="section">
          <Heading>{ui("asks")} <Text tone="faint">{asks.length}</Text></Heading>
          {asks.map(card => <Ask key={card.version} card={card} />)}
        </Box>
        {page && <Box as="section">
          <Heading>{ui("latest")}</Heading>
          {latest && <>
            <Button variant="ghost" onClick={() => visit(latest.id)}>
              <Text tone="title">{label(latest.title, latest.text)}</Text><Icon name="chevron" />
            </Button>
            <Facts items={[[ui("folder"), latest.folder], [ui("role"), latest.evidence.request?.role],
              [ui("resolved"), cast(latest.evidence.resolved, latest.evidence.missingProvider)]]} />
          </>}
          {page.detail && <Paragraph tone="soft">{say(page.detail)}</Paragraph>}
        </Box>}
      </Box>
    </Box>
  );
}
