import type { RowState } from "../gen/contract.ts";
import { Box } from "../atoms/box.tsx";
import { Link } from "../atoms/button.tsx";
import { Text } from "../atoms/text.tsx";
import { Time } from "../atoms/time.tsx";
import { StateMark } from "./state-mark.tsx";
import "./side-item.css";

/// One conversation in the side panel: its state mark, its title, one line of where and what, and when. A press opens it where the row says what it opens; the one
/// shown is marked current.
export function SideItem({ href, state, title, sub, iso, current, data }: { href?: string; data: string; state: RowState; title: string; sub?: string; iso?: string; current: boolean }) {
  const inside = (
    <>
      <StateMark state={state} quiet />
      <Text tone="title">{title}</Text>
      {iso ? <Time iso={iso} brief /> : <Box />}
      {sub ? <Box className="side-sub"><Text tone="faint">{sub}</Text></Box> : null}
    </>
  );
  return href ? <Link href={href} className="side-item" current={current} data={data}>{inside}</Link> : <Box className="side-item" data={data}>{inside}</Box>;
}
