import type { ReactNode, Ref } from "react";
import { Box } from "../atoms/box.tsx";
import { Heading, Text } from "../atoms/text.tsx";

/// One titled part of a page, set off from the part before it by a hairline and its own air, never by a box. `count` says how much it holds.
export function Section({ title, count, acts, attention, first, id, reference, children }: {
  title: ReactNode; count?: number; acts?: ReactNode; attention?: boolean; first?: boolean; id?: string; reference?: Ref<HTMLElement>; children?: ReactNode;
}) {
  const heading = <Heading attention={attention}>{title}{count !== undefined && <> <Text tone="faint">{count}</Text></>}</Heading>;
  return <Box as="section" id={id} reference={reference} edge={first ? undefined : "section"} layout="stack">
    {acts ? <Box layout="split">{heading}{acts}</Box> : heading}
    {children}
  </Box>;
}
