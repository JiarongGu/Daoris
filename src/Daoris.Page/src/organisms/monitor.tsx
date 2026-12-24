import { useEffect, useState } from "react";
import { TextButton } from "@daoris/ui/foundation";
import type { CopyReturn, PressReply } from "../gen/views.ts";
import type { Store } from "../core/store.ts";
import { useQuery } from "../core/query.ts";
import { crews, nameOf } from "../core/team.ts";
import { say, ui } from "../core/translate.ts";
import { part } from "../core/view.ts";
import { Box } from "../atoms/box.tsx";
import { Button } from "../atoms/button.tsx";
import { Icon } from "../atoms/icon.tsx";
import { Heading, Text } from "../atoms/text.tsx";
import { Time } from "../atoms/time.tsx";
import { Allowances, ResetHorizon } from "../molecules/account.tsx";
import { Consumption, StorageGauge } from "../molecules/consumption.tsx";
import { Facts } from "../molecules/facts.tsx";
import { Admissions, Capacity, LoadHistory, Programs, useLoadSamples } from "../molecules/machine.tsx";
import { Loading } from "../molecules/notice.tsx";
import { Tally } from "./team.tsx";
import "./monitor.css";

type Visit = (place: string, target?: string) => void;
type Props = { store: Store; visit: Visit };

const views = { team: "team.now", machine: "machine.title", usage: "usage.title" } as const;

/// What goes on across all the work: who of the team is at it now, what the computer carries for them and what the accounts have left. One of them is open
/// at a time, and only an open one asks for anything. The team's figures stand on its button, so they are read without opening it.
export const Monitor = part(function Monitor({ store, visit }: Props) {
  const kind = store.actions.draft("monitor").kind;
  const { rows, status, refusal } = store.read(), members = crews(rows).flatMap(crew => crew.members);
  return <Box region="monitor" layout="stack" edge="section">
    <Box layout="toolbar">
      <Button variant="ghost" command="team" onClick={() => visit("home", "team")}>
        <Icon name="person" /><Text tone="strong">{ui(views.team)}</Text><Tally members={members} />
      </Button>
      {(["machine", "usage"] as const).map(key => <Button key={key} variant="ghost" command={key} aria-expanded={kind === key}
        onClick={() => store.monitor(key === kind ? "" : key)}>
        <Icon name="chevron" /><Text tone="strong">{ui(views[key])}</Text>
      </Button>)}
    </Box>
    {kind && (!status?.ready || refusal ? <Loading>{ui("views.replaying")}</Loading>
      : kind === "machine" ? <Machine key={status.stream} store={store} visit={visit} /> : <Usage key={status.stream} store={store} />)}
  </Box>;
});

function Problem({ reply }: { reply?: PressReply }) {
  if (!reply) return <Loading>{ui("machine.refreshing")}</Loading>;
  return <Text tone="warning">{reply.refusal ? say(reply.refusal.words) : ui("views.unreported")} {reply.refusal?.text}</Text>;
}

/// A copy that is given back. What it could still lose comes first.
function Return({ item }: { item: CopyReturn }) {
  return <Box layout="panel">
    <Text tone="strong">{item.id}</Text>
    {item.atRisk.map(path => <Text key={path} tone="attention">{path}</Text>)}
    <Facts items={[[ui("machine.save"), item.save], [ui("machine.pending"), item.pending]]} />
  </Box>;
}

// The agent a piece of work is for, and the way to the task it works on.
function For({ session, store, visit }: Props & { session: string }) {
  const { rows } = store.read(), agent = rows.get("session/" + session), task = agent?.within ? rows.get(agent.within) : undefined;
  if (!agent) return ui("views.entry.session", { name: session });
  return <TextButton onClick={() => visit(task?.id ?? agent.id)}>{[nameOf(agent), task?.text ?? agent.text].filter(Boolean).join(" · ")}</TextButton>;
}

function Machine({ store, visit }: Props) {
  // The host samples it for as long as this panel is open, and says why where it cannot.
  const row = store.read().rows.get("machine"), load = row?.machine, history = useLoadSamples(load);
  // Walking the copies can be expensive. Scan only on opening and explicit refresh.
  const [scan, refresh] = useState(0);
  const disk = useQuery(() => store.actions.query("home", 0, "disk"), [store, scan]);
  return <Box region="monitor-body">
    {load ? <Capacity value={load} /> : <Box role="status">{row?.detail ? <Text tone="attention">{say(row.detail)} {row.text}</Text> : <Loading>{ui("machine.refreshing")}</Loading>}</Box>}
    <LoadHistory samples={history} />
    {load && <Admissions places={load.places} who={session => <For session={session} store={store} visit={visit} />} />}
    {load && <Programs programs={load.programs} at={load.at} />}
    <Box as="section" layout="stack" edge="top" padding="regular" label={ui("machine.disk")}>
      <Box layout="split">
        <Heading level={3}>{ui("machine.disk")}</Heading>
        <Box layout="toolbar">
          {disk?.readAt && <Time iso={disk.readAt} />}
          <Button disabled={!disk} onClick={() => refresh(scan + 1)}>{ui("press.refresh")}</Button>
        </Box>
      </Box>
      {disk?.disk ? <>
        <StorageGauge label={ui("machine.used")} used={disk.disk.bytes} budget={disk.disk.budget} />
        {disk.disk.returns.map(item => <Return key={item.id} item={item} />)}
      </> : <Problem reply={disk} />}
    </Box>
  </Box>;
}

function Usage({ store }: { store: Store }) {
  const { rows } = store.read();
  const providers = rows.get("accounts")?.providers ?? [];
  const days = store.list("usage").flatMap(row => row.usage ? [row.usage] : []);
  // A provider with nothing to tell takes no card: the empty line below stands for all of them.
  const telling = providers.filter(({ accounts, reported }) => accounts.length + reported.length > 0);
  useEffect(() => {
    const accounts = store.read().rows.get("accounts");
    if (accounts) void store.actions.run(accounts.id, accounts.version, "inspect");
  }, [store]);
  return <Box region="monitor-body">
    <ResetHorizon providers={providers} />
    <Heading level={3}>{ui("usage.window")}</Heading>
    {!telling.length && <Text tone="caption">{ui("usage.none")}</Text>}
    <Box region="monitor-accounts" layout="cards">
      {telling.flatMap(({ provider, accounts, reported }) => [...accounts, ...reported].map((account, i) =>
        <Box key={provider + "/" + i} as="article" layout="panel" data="allowance" label={provider + " " + (account.name ?? ui("usage.default"))}>
          <Box layout="split">
            <Text tone="strong">{account.name ?? ui("usage.default")}</Text>
            <Text tone="caption">{provider}{i >= accounts.length && " · " + ui("usage.fromRun")}</Text>
          </Box>
          <Allowances account={account} />
        </Box>))}
    </Box>
    {days.length ? <Consumption rows={days} /> : <>
      <Heading level={3}>{ui("usage.turns")}</Heading>
      <Text tone="caption">{ui("usage.empty")}</Text>
    </>}
  </Box>;
}
