import type { Setting } from "../core/settings.ts";
import { ui } from "../core/translate.ts";
import { Box } from "../atoms/box.tsx";
import { Button } from "../atoms/button.tsx";
import { Paragraph, Text } from "../atoms/text.tsx";

export function SettingItem({ item, edit, locked }: {
  item: Setting; edit: (reset: boolean) => void; locked: boolean;
}) {
  const { row, title, current, contributions, state, target } = item;
  const action = row.modified ? ui("settings.edit") : row.additive ? ui("settings.add") : ui("settings.override");
  return <Box as="article" data-command={target} tabIndex={-1} edge="top" padding="compact" layout="stack"
    tone={row.modified ? "accent" : undefined}>
    <Box layout="split">
      <Box layout="toolbar">
        <Text tone="strong">{title}</Text>
        {row.modified && <Text tone="live">{state}</Text>}
      </Box>
      {row.path ? <Box layout="actions">
        {row.modified && <Button variant="ghost" disabled={locked} aria-label={ui("settings.reset") + " " + title}
          onClick={() => edit(true)}>{ui("settings.reset")}</Button>}
        <Button disabled={locked} aria-label={action + " " + title} onClick={() => edit(false)}>{action}</Button>
      </Box> : <Text tone="caption">{ui("settings.readOnly")}</Text>}
    </Box>
    <Paragraph lines>{current.value}</Paragraph>
    <Text tone="muted">{[row.modified ? ui("settings.active") : state, current.origin].filter(Boolean).join(" · ")}</Text>
    {contributions.map(({ value, origin, relation }, index) => <Box key={index}>
      <Text tone="caption">{relation} · {origin}</Text>
      <Paragraph lines tone="soft">{value}</Paragraph>
    </Box>)}
  </Box>;
}
