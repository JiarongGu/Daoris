import { useEffect, useState } from "react";
import type { Cast, CastVerdict, ProviderView, RoleCast } from "../gen/views.ts";
import type { Store } from "../core/store.ts";
import { cast, say, ui } from "../core/translate.ts";
import { Box } from "../atoms/box.tsx";
import { Button } from "../atoms/button.tsx";
import { Choice, Field } from "../atoms/field.tsx";
import { Heading, Text } from "../atoms/text.tsx";

export function Order({ index, count, move }: {
  index: number; count: number; move: (to: number) => void;
}) {
  return <Box layout="actions">
    <Button disabled={!index} onClick={() => move(index - 1)}>{ui("roles.earlier")}</Button>
    <Button disabled={index + 1 === count} onClick={() => move(index + 1)}>{ui("roles.later")}</Button>
    <Button variant="ghost" onClick={() => move(-1)}>{ui("roles.remove")}</Button>
  </Box>;
}

export function reorder<T>(items: T[], index: number, to: number) {
  const result = [...items];
  result.splice(index, 1);
  if (to >= 0) result.splice(to, 0, items[index]!);
  return result;
}

const choices = (known: string[], value?: string) => [...new Set(["", ...known, value ?? ""])];

function Entry({ value, providers, verdict, edit }: {
  value: Cast; providers: ProviderView[]; verdict?: CastVerdict; edit?: (change: Cast) => void;
}) {
  const { provider, account, model, effort } = value;
  const driver = providers.find(p => p.provider === provider);
  const models = verdict?.models ?? [];
  const unavailable = (name: string) => name === model ? verdict?.problem : models.find(m => m.name === name)?.unavailable;
  return <Box layout="stack">
    {edit ? <>
      <Box layout="toolbar">
        <Choice label={ui("roles.provider")} value={provider ?? ""} options={choices(providers.map(p => p.provider), provider)}
          display={v => v || ui("roles.choose")} edit={v => edit({ provider: v || undefined })} />
        <Choice label={ui("account")} value={account ?? ""} options={choices(driver?.accounts.map(a => a.name) ?? [], account)}
          disabled={v => !!v && !driver?.accounts.find(a => a.name === v)?.enabled}
          display={v => {
            const item = driver?.accounts.find(a => a.name === v);
            return item ? item.name + " · " + say({ key: "accounts." + (verdict?.scopedPhases?.[v] ?? item.phase) }) : v ||
              (!account && verdict?.account ? ui("accounts.inherited", { account: verdict.account }) : ui("accounts.automatic"));
          }} edit={v => edit({ account: v || undefined })} />
      </Box>
      <Box layout="toolbar">
        {(verdict?.discovered || models.length > 0) && <Choice label={ui("model")} value={model ?? ""}
          options={choices(models.map(m => m.name), model)} disabled={v => !!unavailable(v)}
          display={v => unavailable(v) ? v + " · " + ui("accounts.unavailable") : v || ui("roles.choose")}
          edit={v => edit({ model: v || undefined })} />}
        {!verdict?.discovered && <Field label={ui("model")} value={model} edit={v => edit({ model: v || undefined })} />}
        <Field label={ui("effort")} value={effort} edit={v => edit({ effort: v || undefined })} />
      </Box>
    </> : <Text>{cast(value) || ui("settings.none")}</Text>}
    {verdict?.problem ? <Text tone="warning">{model} · {ui("accounts.unavailable")} · {say({ key: verdict.problem })}</Text>
      : edit && verdict && !verdict.canSave ? <Text tone="warning">{ui("roles.resolve")}</Text>
      : provider && !verdict?.discovered && <Text tone="muted">{ui("accounts.unknown")}</Text>}
  </Box>;
}

export function useCasting(store: Store, value?: RoleCast) {
  const { settings, rows, status } = store.read();
  const scope = settings?.selected.id, workspace = settings?.workspace;
  const version = rows.get("accounts")?.version;
  const [result, receive] = useState<{ value: RoleCast; verdicts?: CastVerdict[] }>();
  useEffect(() => {
    if (!scope || !value || version === undefined) return;
    let current = true;
    void store.actions.casting(version, scope, workspace, value).then(
      verdicts => { if (current) receive({ value, verdicts }); },
      () => { if (current) receive({ value }); });
    return () => { current = false; };
  }, [store, scope, workspace, value, version, status?.stream]);
  return result && result.value === value ? result.verdicts : undefined;
}

export function SavedCast({ value, store }: { value: RoleCast; store: Store }) {
  return <Casting value={value} store={store} verdicts={useCasting(store, value)} />;
}

export function Casting({ value, store, verdicts, edit }: {
  value: RoleCast; store: Store; verdicts?: CastVerdict[]; edit?: (value: RoleCast) => void;
}) {
  const providers = store.read().rows.get("accounts")?.providers ?? [];
  const { cast, next } = value;
  return <Box layout="stack">
    <Heading level={3}>{ui("roles.primary")}</Heading>
    <Entry providers={providers} verdict={verdicts?.[0]} value={cast} edit={edit && (change => edit({ ...value, cast: { ...cast, ...change } }))} />
    {next.map((fallback, index) => <Box key={index} edge="top" padding="small" layout="stack">
      <Box layout="split">
        <Heading level={3}>{ui("roles.fallback", { number: String(index + 1) })}</Heading>
        {edit && <Order index={index} count={next.length} move={to => edit({ ...value, next: reorder(next, index, to) })} />}
      </Box>
      <Entry providers={providers} verdict={verdicts?.[index + 1]} value={fallback} edit={edit && (change =>
        edit({ ...value, next: next.with(index, { ...fallback, ...change }) }))} />
    </Box>)}
    {edit && <Button onClick={() => edit({ ...value, next: [...next, {}] })}>{ui("roles.add")}</Button>}
  </Box>;
}
