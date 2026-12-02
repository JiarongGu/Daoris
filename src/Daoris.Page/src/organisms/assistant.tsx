import { useFollow } from "../core/follow.ts";
import { ui } from "../core/translate.ts";
import { Box } from "../atoms/box.tsx";
import { Composer } from "./composer.tsx";
import { RowView } from "./row-view.tsx";
import { Transcript } from "./transcript.tsx";

/// The Daoris assistant in the rail of every place: the owner's conversation with the agent that acts for them, read like a session (the owner's words, the agent's with
/// the tier that ran), what this machine still lacks as its starters while nothing has been said, and her composer under it. Views stamps the place in view on every
/// send, so she is told where the owner is; her unsent words are kept in the page's memory while the rail changes tab or the window changes place. The column follows the newest entry while the reader is at the foot.
export function Assistant() {
  const foot = useFollow();
  return (
    <Box as="section" className="assistant" label={ui("rail.tab.assistant")}>
      <Box className="assistant-story" reference={foot.ref} onScroll={foot.onScroll}>
        <Box className="assistant-column" reference={foot.content}>
          <Transcript id="section/desk" />
          <RowView id="section/starters" />
        </Box>
      </Box>
      <Composer id="composer/desk" keep="assistant" />
    </Box>
  );
}
