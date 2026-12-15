import { memo } from "react";
import type { Row, SessionSection } from "../gen/views.ts";
import { ui, say } from "../core/translate.ts";
import { Box } from "../atoms/box.tsx";
import { Button } from "../atoms/button.tsx";
import { Icon } from "../atoms/icon.tsx";
import { Heading, Paragraph, Text } from "../atoms/text.tsx";
import { Time } from "../atoms/time.tsx";

type Navigation = { place: string; visit: (place: string) => void };
const sections: SessionSection[] = ["needsYou", "active", "earlier"];

const SessionItem = memo(function SessionItem({ row, place, visit }: Navigation & { row: Row }) {
  const title = row.text || ui("views.session");
  const agent = row.evidence.resolved?.provider ?? row.evidence.opening?.provider ?? ui("views.unreported");
  const state = row.wait ?? row.detail;
  return (
    <Button variant="ghost" className="session-item" aria-current={place === row.id ? "page" : undefined}
      onClick={() => visit(row.id)} title={[title, row.folder, agent].join("\n")}>
      <Text tone="title">{title}</Text><Time brief iso={row.at} />
      {row.latest && <Text tone="preview">{row.latest}</Text>}
      <Text tone="meta">{row.folder} · {agent}</Text>
      <Text tone="state">{state && say(state)}</Text>
    </Button>
  );
});

export function Sessions({ sessions, place, visit }: Navigation & { sessions: Row[] }) {
  return (
    <Box as="nav" className="sessions" label={ui("views.list")}>
      <Button variant="ghost" className="home-link" aria-current={place === "home" ? "page" : undefined}
        onClick={() => visit("home")}><Icon name="home" />{ui("views.home")}</Button>
      <Heading>{ui("views.list")}</Heading>
      {!sessions.length && <Paragraph tone="faint">{ui("empty")}</Paragraph>}
      {sections.map(section => {
        const group = sessions.filter(row => row.section === section);
        return group.length > 0 && <Box as="section" key={section} data-section={section}>
          <Heading level={3}>{ui(section)} <Text tone="faint">{group.length}</Text></Heading>
          {group.map(row => <SessionItem key={row.id} row={row} place={place} visit={visit} />)}
        </Box>;
      })}
    </Box>
  );
}
