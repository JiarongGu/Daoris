import { useFollow } from "../core/follow.ts";
import { usePlace } from "../core/router.ts";
import { ui } from "../core/translate.ts";
import { Box } from "../atoms/box.tsx";
import { Composer } from "./composer.tsx";
import { RowView } from "./row-view.tsx";
import { Transcript } from "./transcript.tsx";

/// The Daoris assistant in the rail of every place: the owner's conversation with the agent that acts for them, read like a session (the owner's words, the agent's with
/// the tier that ran), what this machine still lacks as its starters while nothing has been said, and her composer under it. Every send carries the place in view, so
/// she is told where the owner is; the page judges nothing from it. The column follows the newest entry while the reader is at the foot.
export function Assistant() {
  const place = usePlace();
  const foot = useFollow();
  return (
    <Box as="section" className="assistant" label={ui("rail.tab.assistant")}>
      <Box className="assistant-story" reference={foot.ref} onScroll={foot.onScroll}>
        <Box className="assistant-column" reference={foot.content}>
          <Transcript id="section/desk" />
          <RowView id="section/starters" />
        </Box>
      </Box>
      <Composer id="composer/desk" carry={{ place }} />
    </Box>
  );
}
