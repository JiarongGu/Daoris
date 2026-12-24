import type { ReactNode } from "react";
import { Box } from "../atoms/box.tsx";
import { Button } from "../atoms/button.tsx";
import { Text } from "../atoms/text.tsx";
import "./item.css";

type Words = { mark?: ReactNode; title: ReactNode; trail?: ReactNode; lines?: ReactNode[] };

/// How every list draws one thing: its mark, its title, one short figure at the end, and below them what else is worth a line. It holds no control,
/// so it can stand inside one. The mark's column is kept across a list, so titles line up down the page.
export function ItemWords({ mark, title, trail, lines = [] }: Words) {
  return <Box as="span" data-item={mark === undefined ? "" : "marked"}>
    {mark !== undefined && <Box as="span" data-item-mark="">{mark}</Box>}
    <Box as="span" data-item-title="">{typeof title === "string" ? <Text tone="title">{title}</Text> : title}</Box>
    {trail}
    {lines.map((line, i) => line && <Box as="span" key={i} data-item-line="">{line}</Box>)}
  </Box>;
}

/// A row that leads somewhere, over its whole width. `acts` stand beside it, not in it: a button never holds another.
export function Item({ mark, title, trail, lines, acts, current, disabled, tip, command, onClick }: Words & {
  acts?: ReactNode; current?: "page" | "true"; disabled?: boolean; tip?: string; command?: string; onClick: () => void;
}) {
  const row = <Button full variant="ghost" title={tip} aria-current={current} disabled={disabled} command={command} onClick={onClick}>
    <ItemWords mark={mark} title={title} trail={trail} lines={lines} />
  </Button>;
  return acts ? <Box layout="toolbar"><Box layout="grow">{row}</Box>{acts}</Box> : row;
}
