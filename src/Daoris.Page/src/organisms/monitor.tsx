import { useEffect, useState } from "react";
import type { Cost, MachineView, PressReply, TurnReading, UsageDay } from "../gen/views.ts";
import type { Store } from "../core/store.ts";
import { lang, say, ui } from "../core/translate.ts";
import { Box } from "../atoms/box.tsx";
import { Button } from "../atoms/button.tsx";
import { Heading, Text } from "../atoms/text.tsx";
import { Time } from "../atoms/time.tsx";
import { Allowances, Resets } from "../molecules/account.tsx";
import { Facts, Fold } from "../molecules/facts.tsx";

export function Monitor({ store }: { store: Store }) {
  const kind = store.actions.draft("monitor").kind;
  const { status, refusal } = store.read();
  return <Box region="monitor" layout="stack" edge="section">
    <Box layout="toolbar">
      {(["machine", "usage"] as const).map(key => <Button key={key} command={key} aria-expanded={kind === key}
        onClick={() => store.actions.edit("monitor", { kind: key === kind ? "" : key })}>
        {ui(key === "machine" ? "machine.title" : "usage.title")}
      </Button>)}
    </Box>
    {kind && (status?.ready && !refusal ? kind === "machine" ?
      <Machine key={status.stream} store={store} /> : <Usage key={status.stream} store={store} />
      : <Text>{ui("views.replaying")}</Text>)}
  </Box>;
}

function number(n: number) {
  return n.toLocaleString(lang, { maximumFractionDigits: 2 });
}

function capacity({ memory, processors }: Cost) {
  return ui("machine.capacity", { memory: number(memory / 1048576), cpu: number(processors) });
}

function Load({ value }: { value: MachineView }) {
  const { at, available, total, processors, idle, headroom, places, programs } = value;
  return <>
    <Time iso={at} />
    <Facts items={[
      [ui("machine.memory"), ui("machine.mib", { available: number(available / 1048576), total: number(total / 1048576) })],
      [ui("machine.idle"), number(idle) + " / " + number(processors)],
      [ui("machine.headroom"), capacity(headroom)],
    ]} />
    <Heading level={3}>{ui("machine.places")}</Heading>
    {!places.length && <Text tone="caption">{ui("machine.empty")}</Text>}
    {places.map((p, i) => <Box layout="panel" key={i}>
      <Box layout="split">
        <Text tone="strong">{say({ key: "machine." + p.kind })} · {p.key}</Text>
        <Text tone="state">{say(p.state)}</Text>
      </Box>
      <Text tone="state">{[p.repository, ui("views.session") + " " + p.session, ...p.groups].filter(Boolean).join(" · ")}</Text>
      <Facts items={[[ui("machine.estimate"), capacity(p.estimate)], [ui("machine.reserved"), p.reserved && capacity(p.reserved)]]} />
    </Box>)}
    <Heading level={3}>{ui("machine.programs")}</Heading>
    {!programs.length && <Text tone="caption">{ui("machine.noPrograms")}</Text>}
    {programs.map(p => <Box key={p.started + "/" + p.pid} layout="stack">
      <Box layout="split">
        <Text tone="strong">{p.program} · {p.pid}</Text>
        <Text>{p.end ? say({ key: "machine." + p.end.toLowerCase() }) : ui("terminal.running")} {p.code}</Text>
      </Box>
      <Text tone="caption">{p.tree} · <Time iso={p.started} /> {p.ended && <>— <Time iso={p.ended} /></>}</Text>
    </Box>)}
  </>;
}

function Problem({ reply }: { reply?: PressReply }) {
  if (!reply) return <Text tone="caption">{ui("machine.refreshing")}</Text>;
  return <Text tone="warning">{reply.refusal ? say(reply.refusal.words) : ui("views.unreported")} {reply.refusal?.text}</Text>;
}

function Machine({ store }: { store: Store }) {
  const [sample, show] = useState<PressReply>();
  const [disk, report] = useState<PressReply>();
  useEffect(() => {
    let active = true, timer: number;
    async function read() {
      const reply = await store.actions.query("home", 0, "load");
      if (!active) return;
      show(reply);
      timer = window.setTimeout(read, 2000);
    }
    void read();
    return () => { active = false; window.clearTimeout(timer); };
  }, [store]);
  // Walking the copies can be expensive. Scan only on opening and explicit refresh.
  useEffect(() => {
    if (disk) return;
    let active = true;
    void store.actions.query("home", 0, "disk").then(result => { if (active) report(result); });
    return () => { active = false; };
  }, [disk, store]);
  return <>
    {sample?.load ? <Load value={sample.load} /> : <Problem reply={sample} />}
    <Box layout="split">
      <Heading level={3}>{ui("machine.disk")}</Heading>
      <Button disabled={!disk} onClick={() => report(undefined)}>{ui("press.refresh")}</Button>
    </Box>
    {disk?.disk ? <>
      <Text>{ui("machine.bytes", { used: number(disk.disk.bytes), budget: number(disk.disk.budget) })}</Text>
      {disk.readAt && <Time iso={disk.readAt} />}
      {disk.disk.returns.map(item => <Box key={item.id} layout="panel">
        <Text tone="strong">{item.id}</Text>
        <Facts items={[[ui("machine.save"), item.save], [ui("machine.pending"), item.pending]]} />
        {item.atRisk.map(path => <Text key={path} tone="attention">{path}</Text>)}
      </Box>)}
    </> : <Problem reply={disk} />}
  </>;
}

function tokens({ input, output }: UsageDay | TurnReading) {
  return (input ?? ui("views.unreported")) + " / " + (output ?? ui("views.unreported"));
}

function Day({ group }: { group: UsageDay }) {
  const { provider, account, day, repository, role, model, readings } = group;
  return <Box layout="panel">
    <Box layout="split">
      <Text tone="strong">{provider} · {account ?? ui("usage.default")}</Text>
      <Text>{day}</Text>
    </Box>
    <Text>{repository ?? ui("usage.unscoped")} · {role} · {model ?? ui("views.unreported")}</Text>
    {readings.some(t => t.input == null || t.output == null) && <Text tone="attention">{ui("usage.partial")}</Text>}
    <Fold summary={ui("usage") + " · " + tokens(group)}>
      {readings.map((t, i) => <Box layout="stack" key={i}>
        <Text tone="strong">{ui("views.session")} {t.session} · {ui("views.turn", { number: String(t.turn) })}</Text>
        <Facts items={[
          [ui("accounts.reported"), t.at ? <Time iso={t.at} /> : ui("views.unreported")],
          [ui("usage.completed"), <Time iso={t.ended} />],
          [ui("usage"), tokens(t)],
          [ui("usage.cost"), t.cost ? t.cost.amount + " " + t.cost.currency : ui("views.unreported")],
        ]} />
      </Box>)}
    </Fold>
  </Box>;
}

function Usage({ store }: { store: Store }) {
  const { rows } = store.read();
  const providers = rows.get("accounts")?.providers ?? [];
  const days = [...rows.values()].filter(row => row.usage).sort((a, b) => b.usage!.day.localeCompare(a.usage!.day));
  useEffect(() => {
    const accounts = store.read().rows.get("accounts");
    if (accounts) void store.actions.run(accounts.id, accounts.version, "inspect");
  }, [store]);
  return <>
    <Heading level={3}>{ui("usage.window")}</Heading>
    {!providers.length && <Text tone="caption">{ui("usage.none")}</Text>}
    {providers.map(({ provider, accounts, reported, sharedResets }) => <Box key={provider} layout="panel">
      <Text tone="strong">{provider}</Text>
      <Resets shared={sharedResets} />
      {!accounts.length && !reported.length && <Text tone="caption">{ui("usage.none")}</Text>}
      {[...accounts, ...reported].map((a, i) => <Box key={i} layout="stack" edge="top">
        <Text tone="strong">{a.name ?? ui("usage.default")} {i >= accounts.length && "· " + ui("usage.fromRun")}</Text>
        <Allowances usage={a.usage} shared={sharedResets} />
      </Box>)}
    </Box>)}
    <Heading level={3}>{ui("usage.turns")}</Heading>
    {!days.length && <Text tone="caption">{ui("usage.empty")}</Text>}
    {days.map(r => <Day key={r.id} group={r.usage!} />)}
  </>;
}
