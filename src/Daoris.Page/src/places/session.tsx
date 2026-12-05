import { show, ui } from "../core/translate.ts";
import { useRow } from "../core/views.tsx";
import { Bar } from "../molecules/bar.tsx";
import { StateLine } from "../molecules/state-line.tsx";
import { Dock } from "../organisms/dock.tsx";
import { Parts } from "../organisms/parts.tsx";
import { RailChip } from "../organisms/rail.tsx";
import { SideList } from "../organisms/side-list.tsx";
import { Transcript } from "../organisms/transcript.tsx";
import { Reading } from "../templates/reading.tsx";
import { Shell } from "../templates/shell.tsx";

/// One session's page: her own (the line of class `main`: the bar names who is cast, her stream with a handout card where she opened sessions, her asks and her composer, and the panel's Sessions and Decisions), or a line's transcript: a bar with the line's title, where it stands (its state, the cause its unit worded and how long), and its parts; the story
/// in time order with its delivery run inline as one card and a digest where the owner left off; under it the open waits, the queued words and the composer (with the line's acts: hand over, finish, stop the turn, stop); and
/// beside it the panel (Changes, Checks, Agents, Decisions). The column follows the newest entry while the reader is at the foot.
export function Session({ place }: { place: string }) {
  const header = useRow("section/session");
  const line = useRow(header?.children[0] ?? "");
  const hers = line?.class === "main";
  return (
    <Shell place={place} side={<SideList region="region/side" place={place} />} kind={hers ? "main" : "session"}>
      <Reading
        follow
        bar={<Bar title={line ? show(line.title) : ui("home.connecting")} sub={line?.detail ? show(line.detail) : undefined} mark={line ? <StateLine row={line} /> : undefined} parts={line && !hers ? <Parts ids={line.children} /> : undefined} end={hers ? undefined : <RailChip />} />}
        dock={line ? <Dock line={line} /> : undefined}
      >
        <Transcript id="section/story" />
      </Reading>
    </Shell>
  );
}
