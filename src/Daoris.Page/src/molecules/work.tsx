import type { ComponentProps, ReactNode } from "react";
import { Box } from "../atoms/box.tsx";
import { Button } from "../atoms/button.tsx";
import { Icon } from "../atoms/icon.tsx";
import { Heading, Text } from "../atoms/text.tsx";
import "./work.css";

/// One piece of work on one line: its kind, its name and how it stands.
export function WorkLine({ icon, name, detail, open }: { icon: ComponentProps<typeof Icon>["name"]; name: ReactNode; detail?: ReactNode; open: () => void }) {
  return <Button full variant="ghost" onClick={open}><Box as="span" data-made=""><Icon name={icon} /><Text tone="title">{name}</Text>{detail}</Box></Button>;
}

export function Section({ title, count, children }: { title: string; count?: number; children: ReactNode }) {
  return <Box as="section" layout="stack">
    <Heading level={3}>{title}{count !== undefined && <> <Text tone="faint">{count}</Text></>}</Heading>
    <Box>{children}</Box>
  </Box>;
}
