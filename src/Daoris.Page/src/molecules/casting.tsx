import type { Cast, ProviderView, RoleCast } from "../gen/views.ts";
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

function Entry({ value, providers, edit }: {
  value: Cast; providers: ProviderView[]; edit?: (change: Cast) => void;
}) {
  const { provider, account, model, effort } = value;
  const driver = providers.find(p => p.provider === provider);
  const selected = driver?.accounts.find(a => a.name === account);
  const list = account ? selected : driver;
  const models = list?.models ?? [];
  const unavailable = (name: string) => {
    const choice = models.find(m => m.name === name);
    if (choice?.unavailable) return say(choice.unavailable);
    if (name && !choice && list?.discovered) return ui("accounts.notOffered");
  };
  const problem = provider && !driver?.homeVariable ? ui("accounts.noDriver")
    : account && !selected?.enabled ? ui("accounts.noAccount")
    : selected && ["signedOut", "expired", "signingIn"].includes(selected.phase) ? say({ key: "accounts." + selected.phase })
    : model && unavailable(model);
  return <Box layout="stack">
    {edit ? <>
      <Box layout="toolbar">
        <Choice label={ui("roles.provider")} value={provider ?? ""} options={choices(providers.map(p => p.provider), provider)}
          display={v => v || ui("roles.choose")} edit={v => edit({ provider: v || undefined })} />
        <Choice label={ui("account")} value={account ?? ""} options={choices(driver?.accounts.map(a => a.name) ?? [], account)}
          disabled={v => !!v && !driver?.accounts.find(a => a.name === v)?.enabled}
          display={v => {
            const item = driver?.accounts.find(a => a.name === v);
            return item ? item.name + " · " + say({ key: "accounts." + item.phase }) : v || ui("settings.automatic");
          }} edit={v => edit({ account: v || undefined })} />
      </Box>
      <Box layout="toolbar">
        {(list?.discovered || models.length > 0) && <Choice label={ui("model")} value={model ?? ""}
          options={choices(models.map(m => m.name), model)} disabled={v => !!unavailable(v)}
          display={v => unavailable(v) ? v + " · " + ui("accounts.unavailable") : v || ui("roles.choose")}
          edit={v => edit({ model: v || undefined })} />}
        {!list?.discovered && <Field label={ui("model")} value={model} edit={model => edit({ model })} />}
        <Field label={ui("effort")} value={effort} edit={v => edit({ effort: v || undefined })} />
      </Box>
    </> : <Text>{cast(value) || ui("settings.none")}</Text>}
    {problem ? <Text tone="warning">{model} · {ui("accounts.unavailable")} · {problem}</Text>
      : provider && !list?.discovered && <Text tone="muted">{ui("accounts.unknown")}</Text>}
  </Box>;
}

export function Casting({ value, providers, edit }: {
  value: RoleCast; providers: ProviderView[]; edit?: (value: RoleCast) => void;
}) {
  const { cast, next } = value;
  return <Box layout="stack">
    <Heading level={3}>{ui("roles.primary")}</Heading>
    <Entry providers={providers} value={cast} edit={edit && (change => edit({ ...value, cast: { ...cast, ...change } }))} />
    {next.map((fallback, index) => <Box key={index} edge="top" padding="small" layout="stack">
      <Box layout="split">
        <Heading level={3}>{ui("roles.fallback", { number: String(index + 1) })}</Heading>
        {edit && <Order index={index} count={next.length} move={to => edit({ ...value, next: reorder(next, index, to) })} />}
      </Box>
      <Entry providers={providers} value={fallback} edit={edit && (change =>
        edit({ ...value, next: next.with(index, { ...fallback, ...change }) }))} />
    </Box>)}
    {edit && <Button onClick={() => edit({ ...value, next: [...next, {}] })}>{ui("roles.add")}</Button>}
  </Box>;
}
