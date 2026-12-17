import type { Declaration, PermissionDecision } from "../gen/views.ts";
import type { Draft } from "../core/press.ts";
import { say, ui } from "../core/translate.ts";
import { Box } from "../atoms/box.tsx";
import { Choice, Field } from "../atoms/field.tsx";
import { Text } from "../atoms/text.tsx";

export const cellLabel = (value: string) => say({ key: "permissions." + (value === "false" ? "refused" : value) });
export const typeLabel = (value: string) => say({ key: "permissions." + value });

export function Decision({ value }: { value: PermissionDecision }) {
  return <Box layout="stack" data="decision">
    <Text tone="strong">{value.kind} · {cellLabel(value.verdict)}</Text>
    {value.by.map(({ name, kind, source, charter }, i) => <Text key={i} tone="soft">
      {ui("permissions.by")} · {name ?? (charter ? ui("permissions.charter") + " #" + charter : ui("status.full"))}
      {" · "}{kind}{source && " · " + source.file + " · " + source.path}
    </Text>)}
    {value.lacking && <Text tone="soft">{ui("permissions.lacking")}</Text>}
    {value.restricted && <Text tone="warning">{ui("permissions.restricted")}</Text>}
  </Box>;
}

type DoorEdit = Declaration & { description?: string; input?: string };

export function PermissionDraft({ draft, edit }: { draft: Draft; edit: (text: string) => void }) {
  if (draft.kind === "grant") {
    const approval: Declaration = JSON.parse(draft.text);
    return <Box layout="stack">
      <Text tone="warning">{ui(draft.reset ? "permissions.revoking" : "permissions.granting")}</Text>
      <Text>{draft.scope} · {approval.kind} · {typeLabel(approval.is)}</Text>
    </Box>;
  }
  if (draft.reset) return <Text>{ui("settings.remove")}</Text>;
  if (draft.kind === "cell") return <Choice label={ui("permissions.cell")} options={["allow", "ask", "false"]}
    display={cellLabel} value={String(JSON.parse(draft.text))} edit={v => edit(v === "false" ? v : JSON.stringify(v))} />;
  if (draft.kind === "seconds") return <Field label={ui("permissions.wait")} value={draft.text} edit={edit} />;
  const value: DoorEdit = JSON.parse(draft.text);
  const patch = (fields: Partial<DoorEdit>) => edit(JSON.stringify({ ...value, ...fields }));
  return <>
    <Box layout="toolbar">
      <Field label={ui("kind")} value={value.kind} edit={kind => patch({ kind })} />
      <Choice label={ui("permissions.type")} options={["tool", "mcp", "plugin", "own"]} display={typeLabel}
        value={value.is} edit={type => patch({ is: type as Declaration["is"] })} />
    </Box>
    <Field label={ui("permissions.description")} value={value.description} edit={s => patch({ description: s || undefined })} />
    <Text tone="muted">{ui("permissions.schema")}</Text>
    <Field multiline label={ui("permissions.schema")} value={value.input} edit={s => patch({ input: s || undefined })} />
  </>;
}
