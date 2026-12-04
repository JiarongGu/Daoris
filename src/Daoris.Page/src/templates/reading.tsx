import type { ReactNode } from "react";
import { ui } from "../core/translate.ts";
import { useFollow } from "../core/follow.ts";
import { usePlace } from "../core/router.ts";
import { Box } from "../atoms/box.tsx";
import { Button } from "../atoms/button.tsx";
import { Icon } from "../atoms/icon.tsx";
import "./reading.css";

/// A place's pane: its bar, one scrolling reading column (72ch, centred), and the composer docked under it where the place takes words. With `follow` the column
/// follows what grows at its foot while the reader is there, and once they scroll up it holds its place and offers *Newest*, which stands on the dock's top edge
/// whatever the dock holds.
export function Reading({ bar, dock, follow = false, children }: { bar: ReactNode; dock?: ReactNode; follow?: boolean; children: ReactNode }) {
  const foot = useFollow();
  const place = usePlace();   // one pane serves every place: a place opens at its top, never where the last one was scrolled
  return (
    <Box className="reading">
      {bar}
      <Box className="reading-scroll" key={place} reference={follow ? foot.ref : undefined} onScroll={follow ? foot.onScroll : undefined}>
        <Box className="reading-column" reference={follow ? foot.content : undefined}>{children}</Box>
      </Box>
      <Box className="reading-foot">
        {follow && foot.behind ? <Box className="reading-newest"><Button size="sm" onClick={foot.toFoot}><Icon name="send" />{ui("transcript.newest")}</Button></Box> : null}
        {dock ? <Box className="reading-dock">{dock}</Box> : null}
      </Box>
    </Box>
  );
}
