import { useMemo } from "react";
import { Field, FieldGroup, ListEditor, Select } from "@daoris/ui/forms";
import { Avatar, Badge, InlineMessage, Row, Stack, Text } from "@daoris/ui/foundation";
import { EffortField, ModelField } from "@daoris/ui/prompt";
import type { Cast, CastVerdict, RoleCast } from "../../gen/views.ts";
import { agentName } from "../../core/branches.ts";
import { useQuery } from "../../core/query.ts";
import { recast } from "../../core/settings.ts";
import type { Screen, Store } from "../../core/store.ts";
import { cast, say, ui } from "../../core/translate.ts";
import { choicesOf, modelOf } from "../../molecules/models.ts";
import { Fields } from "./values.tsx";

export const Maker = ({ name, size = 18 }: { name: string; size?: number }) => <Avatar name={name} size={size} shape="square" decorative />;

/// Why an entry cannot run or be saved as it stands, or that nobody knows yet.
function Verdict({ value, verdict, editing }: { value: Cast; verdict?: CastVerdict; editing?: boolean }) {
  const { problem, saveProblem, discovered } = verdict ?? {};
  return <>
    {problem ? <InlineMessage tone="warning">{ui("accounts.unavailable")} · {say({ key: problem })}</InlineMessage>
      : editing && value.provider && verdict && !discovered && <Text size="sm" tone="subtle">{ui("accounts.unknown")}</Text>}
    {editing && saveProblem && saveProblem !== problem && <InlineMessage tone="warning">{say({ key: saveProblem })}</InlineMessage>}
  </>;
}

/// One entry of a cast: a maker, one of its accounts, a model and how hard it thinks. The models of every maker are in one catalogue. What the account cannot
/// run stays in it, with why, and a model of another maker brings its maker along. What a model can do is what the account of the entry says of it.
function Entry({ value, rows, verdict, edit }: { value: Cast; rows: Screen["rows"]; verdict?: CastVerdict; edit: (change: Cast) => void }) {
  const providers = rows.get("accounts")?.providers ?? [], { provider, account, model, effort } = value, driver = providers.find(p => p.provider === provider);
  const names = [...new Set([...providers.map(p => p.provider), ...provider ? [provider] : []])];
  const accounts = [...new Set([...driver?.accounts.map(a => a.name) ?? [], ...account ? [account] : []])];
  const listed = useMemo(() => choicesOf(rows, value, verdict, { account: value.account ?? verdict?.account }), [rows, value, verdict]);
  const put = (maker: string | undefined, model: string, effort?: string) => edit(maker === provider ? { model, effort } : { provider: maker, model, effort });
  return <Stack gap={2}>
    <Fields>
      <Field label={ui("roles.provider")}><Select clearable value={provider ?? null} placeholder={ui("roles.choose")} onValueChange={v => edit({ provider: v || undefined })}
        options={names.map(name => ({ value: name, label: name, icon: <Maker name={name} /> }))} /></Field>
      <Field label={ui("account")}><Select value={account ?? ""} onValueChange={v => edit({ account: v || undefined })} options={[
        { value: "", label: !account && verdict?.account ? ui("accounts.inherited", { account: verdict.account }) : ui("accounts.automatic") },
        ...accounts.map(name => {
          const item = driver?.accounts.find(a => a.name === name);
          return { value: name, label: item ? name + " · " + say({ key: "accounts." + (verdict?.scopedAccounts?.[name]?.phase ?? item.phase) }) : name,
            disabled: !item ? ui("accounts.noAccount") : !item.enabled && ui("accounts.disabled") };
        }),
      ]} /></Field>
      <Field label={ui("model")}><ModelField models={listed.models} makers={listed.makers} recent={listed.recent} efforts={listed.efforts} value={model && agentName({ provider, model })} effort={effort} placeholder={ui("roles.choose")}
        onPick={({ maker, code }, run) => put(maker, code!, run.effort)} onName={(name, maker, run) => put(maker, name, run.effort)} onClear={() => edit({ model: undefined })} /></Field>
      <EffortField label={ui("effort")} efforts={listed.efforts} model={modelOf(listed, value)} value={effort} onChange={effort => edit({ effort })} />
    </Fields>
    <Verdict editing value={value} verdict={verdict} />
  </Stack>;
}

export function useCasting(store: Store, value?: RoleCast) {
  const { settings, rows, status } = store.read();
  const scope = settings?.selected.id, workspace = settings?.workspace;
  const version = rows.get("accounts")?.version;
  return useQuery(() => scope && value && version !== undefined
    ? store.editor.casting(version, scope, workspace, value) : undefined,
    [store, scope, workspace, value, status?.stream], { revalidate: version });
}

/// Why a cast can't be saved yet, or nothing once Runtime accepts every entry.
export function castProblem(value: RoleCast, verdicts?: CastVerdict[]) {
  const blocked = verdicts?.find(v => !v.canSave);
  return verdicts?.length !== value.next.length + 1 ? ui("roles.unchecked") : blocked && say({ key: blocked.saveProblem ?? "roles.unchecked" });
}

/// Who a role runs on, and who takes over in turn.
export function Casting({ value, store, verdicts, edit }: { value: RoleCast; store: Store; verdicts?: CastVerdict[]; edit?: (value: RoleCast) => void }) {
  const { rows } = store.read(), { cast: first, next } = value;
  const place = (i: number) => i ? ui("roles.fallback", { number: String(i) }) : ui("roles.primary");
  if (!edit) return <Stack gap={2}>{[first, ...next].map((item, i) => <Row key={i} wrap>
    {next.length > 0 && <Badge size="sm" variant={i ? "outline" : "soft"}>{place(i)}</Badge>}
    {item.provider && <Maker name={item.provider} />}<Text>{cast(item) || ui("settings.none")}</Text><Verdict value={item} verdict={verdicts?.[i]} />
  </Row>)}</Stack>;
  return <Stack gap={4}>
    <FieldGroup title={place(0)}><Entry rows={rows} verdict={verdicts?.[0]} value={first} edit={change => edit({ ...value, cast: recast(first, change) })} /></FieldGroup>
    <ListEditor value={next} onValueChange={next => edit({ ...value, next })} create={(): Cast => ({})} nameOf={(_, i) => place(i + 1)} addLabel={ui("roles.add")} empty={ui("roles.alone")}
      renderItem={(item, put, { index }) => <FieldGroup title={place(index + 1)}>
        <Entry rows={rows} verdict={verdicts?.[index + 1]} value={item} edit={change => put(recast(item, change))} /></FieldGroup>} />
  </Stack>;
}
