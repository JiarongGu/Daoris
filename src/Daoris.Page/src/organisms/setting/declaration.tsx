import { Field, Select, TextArea, TextField } from "@daoris/ui/forms";
import { InlineMessage, Stack, Text } from "@daoris/ui/foundation";
import type { Declaration, PermissionDecision } from "../../gen/views.ts";
import { cellLabel } from "../../core/settings.ts";
import { say, ui } from "../../core/translate.ts";
import { Fields } from "./values.tsx";

export const typeLabel = (value: string) => say({ key: "permissions." + value });

/// What the gate says to a request, and each rule that decided it. One that differs from the choice beside it stands out.
export function Decision({ value, differs }: { value: PermissionDecision; differs?: boolean }) {
  const words = ui("permissions.effect", { verdict: cellLabel(value.verdict) });
  return <Stack gap={1} data-row="decision">
    {differs ? <InlineMessage tone="warning" live={false}>{words}</InlineMessage> : <Text weight="medium">{words}</Text>}
    {value.by.map(({ name, kind, source, charter }, i) => <Text key={i} size="sm" tone="subtle">
      {ui("permissions.by")} · {name ?? (charter ? ui("permissions.charter") + " #" + charter : ui("status.full"))}
      {" · "}{kind}{source?.file && " · " + source.file + " · " + source.path}
    </Text>)}
    {value.lacking && <Text size="sm" tone="subtle">{ui("permissions.lacking")}</Text>}
    {value.restricted && <Text size="sm" tone="warning">{ui("permissions.restricted")}</Text>}
  </Stack>;
}

type DoorEdit = Declaration & { description?: string; input?: string };

export function DeclarationDraft({ text, edit }: { text: string; edit: (text: string) => void }) {
  const value: DoorEdit = JSON.parse(text);
  const patch = (fields: Partial<DoorEdit>) => edit(JSON.stringify({ ...value, ...fields }));
  return <>
    <Fields>
      <Field label={ui("kind")}><TextField value={value.kind} onValueChange={kind => patch({ kind })} /></Field>
      <Field label={ui("permissions.type")}><Select value={value.is} options={(["tool", "mcp", "plugin", "own"] as const).map(is => ({ value: is, label: typeLabel(is) }))}
        onValueChange={is => { if (is) patch({ is }); }} /></Field>
    </Fields>
    <Field label={ui("permissions.description")}><TextField value={value.description ?? ""} onValueChange={s => patch({ description: s || undefined })} /></Field>
    <Field label={ui("permissions.schema")}><TextArea code minRows={4} value={value.input ?? ""} onValueChange={s => patch({ input: s || undefined })} /></Field>
  </>;
}
