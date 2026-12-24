import type { RolePreview } from "../gen/views.ts";
import { cast, say, ui } from "../core/translate.ts";
import { Box } from "../atoms/box.tsx";
import { CodeBlock } from "../atoms/code.tsx";
import { Text } from "../atoms/text.tsx";
import { Facts, Fold } from "./facts.tsx";

export function Preview({ preview }: { preview: RolePreview }) {
  const { cast: resolved, asking, askSeconds, missing, origins, compaction } = preview;
  return <Box layout="panel">
    <Box layout="toolbar">
      <Text tone="soft">{ui("resolved")}</Text>
      <Text tone="strong">{cast(resolved)}</Text>
      {preview.pinned && <Text tone="soft">{ui("pinned")}</Text>}
      {missing && <Text tone="warning">{say(missing)}</Text>}
    </Box>
    <Box layout="toolbar">
      <Text>{say(preview.harness)}</Text>
      {!!preview.doors.length && <><Text tone="soft">{ui("doors")}</Text><Text>{preview.doors.join(" · ")}</Text></>}
      {!!asking.length && <>
        <Text tone="soft">{ui("askBeforeUse")}</Text>
        <Text tone="strong">{asking.join(" · ")}</Text>
        <Text tone="soft">{ui(askSeconds === 1 ? "oneSecond" : "answerTime", { number: String(askSeconds) })}</Text>
      </>}
    </Box>
    <Box layout="toolbar">
      <Text tone="soft">{ui("policy")}</Text>
      <Text>{preview.steps.map(say).join(" → ")}</Text>
    </Box>
    {preview.plugins.length > 0 && <Fold summary={ui("installedPlugins")}>
      {preview.plugins.map(plugin => <Box layout="stack" key={plugin.name + "/" + plugin.source}>
        <Box layout="toolbar">
          <Text tone="strong">{plugin.name}</Text>
          <Text tone="soft">{plugin.source}</Text>
        </Box>
        {plugin.tools.map(tool => <Box layout="panel" key={tool.name}>
          <Box layout="split">
            <Text tone="strong">{tool.name}</Text>
            <Text tone="state">{say(tool.permission)}</Text>
          </Box>
          <Text>{tool.description}</Text>
          <Fold summary={ui("argumentSchema")}><CodeBlock language="json" text={tool.schema} /></Fold>
        </Box>)}
      </Box>)}
    </Fold>}
    {preview.rules.length > 0 && <Fold summary={ui("activeRules")}>
      <Facts items={preview.rules.map(rule => [rule.kind, <>
        <Text tone="strong">{say(rule.permission)}</Text>{" · "}<Text tone="soft">{rule.source}</Text>
      </>])} />
    </Fold>}
    <Fold summary={<Box as="span" data-setting="origins">{ui("origins")}</Box>}>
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
  </Box>;
}
