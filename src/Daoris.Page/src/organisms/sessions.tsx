import { memo } from "react";
import type { Row, SessionSection } from "../gen/views.ts";
import { ui, say, label } from "../core/translate.ts";
import { Box } from "../atoms/box.tsx";
import { Button } from "../atoms/button.tsx";
import { Icon } from "../atoms/icon.tsx";
import { Heading, Text } from "../atoms/text.tsx";
import { Time } from "../atoms/time.tsx";
import "./sessions.css";

type Navigation = { place: string; visit: (place: string) => void };
const sections: SessionSection[] = ["needsYou", "active", "earlier"];

const SessionItem = memo(function SessionItem({ row, place, visit }: Navigation & { row: Row }) {
  const title = label(row.title, row.text);
  const agent = label(row.evidence.missingProvider, row.evidence.resolved?.provider);
  return (
    <Button variant="ghost" full aria-current={place === row.id ? "page" : undefined}
      onClick={() => visit(row.id)} title={[title, row.folder, agent].join("\n")}>
      <Box as="span" region="session-item">
        <Text tone="title">{title}</Text><Time brief iso={row.at} />
        {row.latest && <Box as="span" region="session-preview"><Text tone="preview">{row.latest}</Text></Box>}
        <Text tone="meta">{row.folder} · {agent}</Text>
        <Box as="span" region="session-detail">
          <Text tone={row.section === "needsYou" ? "attention" : "state"}>{row.detail && say(row.detail)}</Text>
        </Box>
      </Box>
    </Button>
  );
});

export function Sessions({ sessions, place, visit }: Navigation & { sessions: Row[] }) {
  return (
    <Box as="nav" region="sessions" fill="page" padding="compact" edge="end" shadow="overlay" label={ui("views.list")}>
      <Button variant="ghost" full aria-current={place === "home" ? "page" : undefined}
        onClick={() => visit("home")}><Icon name="home" /><Text tone="strong">{ui("views.home")}</Text></Button>
      <Box region="group-title"><Heading>{ui("views.list")}</Heading></Box>
      {sections.map(section => {
        const group = sessions.filter(row => row.section === section);
        return group.length > 0 && <Box as="section" key={section} data-section={section}>
          <Box region="group-title"><Heading level={3} attention={section === "needsYou"}>
            {ui(section)} <Text tone="faint">{group.length}</Text>
          </Heading></Box>
          {group.map(row => <SessionItem key={row.id} row={row} place={place} visit={visit} />)}
        </Box>;
      })}
    </Box>
  );
}
