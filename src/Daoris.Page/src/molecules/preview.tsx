import type { RolePreview } from "../gen/views.ts";
import { say, ui } from "../core/translate.ts";
import { Box } from "../atoms/box.tsx";
import { Text } from "../atoms/text.tsx";
import { cast, Facts, Fold } from "./facts.tsx";
import { Panel } from "./press.tsx";

export function Preview({ preview }: { preview: RolePreview }) {
  const { cast: resolved, asking, askSeconds, missing, origins, compaction } = preview;
  return <Panel>
    <Box className="toolbar">
      <Text tone="soft">{ui("resolved")}</Text>
      <Text tone="strong">{cast(resolved)}</Text>
      {preview.pinned && <Text tone="soft">{ui("pinned")}</Text>}
      {missing && <Text tone="warning">{say(missing)}</Text>}
    </Box>
    <Box className="toolbar">
      <Text>{say(preview.harness)}</Text>
      {!!preview.doors.length && <><Text tone="soft">{ui("doors")}</Text><Text>{preview.doors.join(" · ")}</Text></>}
      {!!asking.length && <>
        <Text tone="soft">{ui("askBeforeUse")}</Text>
        <Text tone="strong">{asking.join(" · ")}</Text>
        <Text tone="soft">{ui(askSeconds === 1 ? "oneSecond" : "answerTime", { number: String(askSeconds) })}</Text>
      </>}
    </Box>
    <Box className="toolbar">
      <Text tone="soft">{ui("policy")}</Text>
      <Text>{preview.steps.map(say).join(" → ")}</Text>
    </Box>
    <Fold summary={ui("origins")}>
      {(preview.next.length > 0 || preview.queues.length > 0 || compaction) && <Facts items={[
        [ui("nextAgents"), !!preview.next.length && preview.next.map(agent => cast(agent)).join(" → ")],
        [ui("queues"), !!preview.queues.length && preview.queues.join(" · ")],
        [ui("compactAt"), compaction?.threshold != null && compaction.threshold + "%"],
        [ui("keepTurns"), compaction?.retain],
        [ui("summaryCast"), compaction?.cast && cast(compaction.cast)],
      ]} />}
      <Facts items={Object.entries(origins).map(([key, setting]) => [key, <>
        {setting.value !== undefined && <><Text tone="strong">{setting.value}</Text>{" · "}</>}
        <Text tone="soft">{setting.file} · {setting.path}</Text>
      </>])} />
    </Fold>
  </Panel>;
}
