import { useState } from "react";
import type { Row } from "../gen/views.ts";
import type { Visit } from "../core/navigation.ts";
import { siteAt, tries } from "../core/opening.ts";
import { gistOf } from "../core/outputs.ts";
import { waiting } from "../core/team.ts";
import type { Store } from "../core/store.ts";
import { listed, ui } from "../core/translate.ts";
import { part } from "../core/view.ts";
import { Box } from "../atoms/box.tsx";
import { Button } from "../atoms/button.tsx";
import { Icon } from "../atoms/icon.tsx";
import { Mark } from "../atoms/mark.tsx";
import { Greeting } from "../atoms/greeting.tsx";
import { Entry } from "../molecules/entry.tsx";
import { Receipt } from "../molecules/permissions.tsx";
import { Unconfirmed } from "../molecules/press.tsx";
import { Section } from "../molecules/section.tsx";
import { Attention, SignIn } from "../organisms/attention.tsx";
import { Dependencies } from "../organisms/dependencies.tsx";
import { Monitor } from "../organisms/monitor.tsx";
import { Everyone } from "../organisms/team.tsx";
import { Heading, Text } from "../atoms/text.tsx";
import { Options } from "../organisms/opening.tsx";
import { Standby } from "../organisms/standby.tsx";
import { placeAt } from "../assistant/list.ts";
import { gist } from "../assistant/sessions.tsx";
import { Opening } from "../assistant/opening.tsx";
import { ParticipantMark, ParticipantStack } from "@daoris/ui/conversation";
import { chosenIn, matesOf, namedRole, rolesOf } from "../molecules/who.tsx";
import { groundAt } from "../core/regulars.ts";
import "./home.css";

const shown = 5;

function Entries({ title, rows, visit }: { title: string; rows: Row[]; visit: Visit }) {
  const [all, show] = useState(false);
  if (!rows.length) return null;
  return <Section title={title} count={rows.length}>
    <Box>{(all ? rows : rows.slice(0, shown)).map(row => <Button key={row.id} variant="ghost" full onClick={() => visit(row.id)}>
      <Entry tight row={row} preview={gist((row.task?.result && gistOf(row.task.result)) ?? row.latest ?? "")} />
    </Button>)}</Box>
    {rows.length > shown && <Box layout="toolbar">
      <Button variant="ghost" aria-expanded={all} onClick={() => show(!all)}>{all ? ui("show.less") : ui("home.all", { number: String(rows.length) })}</Button>
    </Box>}
  </Section>;
}

// A permission that ran out while nobody looked. One the person settled is already told by the work that went on with it.
function Missed({ store, visit }: { store: Store; visit: Visit }) {
  const receipt = store.receipts()[0];
  if (!receipt) return null;
  const agent = store.read().rows.get("session/" + receipt.card.session);
  return <Box as="section" edge="section" layout="split">
    <Receipt receipt={receipt} who={agent?.who} />
    {agent && <Button variant="ghost" onClick={() => visit(agent.within ?? agent.id)}>{agent.text}</Button>}
  </Box>;
}

// Whom the start is with, as the question names them: whoever was chosen, or the one role. The team is nobody in particular.
function company(store: Store) {
  const screen = store.read(), { role } = store.actions.draft("home"), called = chosenIn(store);
  const mates = called.length ? matesOf(screen, groundAt(siteAt(store)), called) : [];
  return called.length ? called.flatMap(({ companion }) => mates.find(({ id }) => id === companion) ?? [])
    : role?.trim() ? [rolesOf(store).find(({ who }) => who.name === role.trim()) ?? namedRole(role.trim())] : [];
}

/// The question and the editor stay together. The name beside Send opens the whole directory.
const Start = part(function Start({ store, visit, fresh }: { store: Store; visit: Visit; fresh: boolean }) {
  const { actions } = store;
  const [example, cycle] = useState(0);
  const { direct, text } = actions.draft("home"), project = placeAt(store), people = company(store), [one] = people;
  const who = listed(people.map(({ who }) => who.name)), asked = !one ? "home.ask" : direct ? "home.with" : "home.give";
  return <Box column="regular">
    <Greeting stacked={fresh} mark={people.length > 1 ? <ParticipantStack people={people.map(({ who }) => who)} most={4} size={fresh ? 48 : 34} /> : one ? <ParticipantMark who={one.who} size={fresh ? 56 : 34} /> : fresh && <Mark />}>
      {project ? ui(`${asked}In`, { project, who }) : ui(asked, { who })}</Greeting>
    <Box region="home-box" layout="stack">
      <Opening store={store} visit={visit} />
    </Box>
    {store.read().rows.has("notice/signIn") ? <Box region="home-connect"><SignIn store={store} visit={visit} /></Box>
    : fresh && !one && <Box region="home-tries" role="group" label={ui("home.try")}>
      {!text && !project && <>
        <Button variant="ghost" onClick={() => { actions.edit("home", { text: ui(tries[example]!) }); visit("home", "compose"); }}>
          <Icon name="forward" />{ui(tries[example]!)}
        </Button>
        <Button variant="ghost" aria-label={ui("home.another")} title={ui("home.another")} onClick={() => cycle((example + 1) % tries.length)}><Icon name="refresh" /></Button>
      </>}
    </Box>}
    <Box region="home-options"><Options store={store} /></Box>
  </Box>;
});

/// The first page. It opens with the one question a person comes with, so new work never moves under what arrives below it: what waits for them, what is
/// under way and what came back. With nothing there yet the question has the page to itself.
export const Home = part(function Home({ store, visit }: { store: Store; visit: Visit }) {
  const screen = store.read(), { rows, section } = screen, page = rows.has("place/home");
  const pending = waiting(screen), count = pending.asks.length + pending.waits.length;
  if (section && section !== "compose") return <Box key={section} scroll><Box layout="stack" column="regular">
    <Heading level={1}>{ui(section === "team" ? "nav.members" : "nav.inbox")}</Heading>
    {section === "team" ? <Everyone store={store} visit={visit} /> : <>
      <Unconfirmed actions={store.actions} />
      <Attention store={store} visit={visit} />
      {!count && !store.actions.unconfirmed().length && <Text tone="muted">{ui("nav.caughtUp")}</Text>}
      <Missed store={store} visit={visit} />
    </>}
  </Box></Box>;
  const composing = page && section === "compose";
  const list = composing ? [] : rows.get("sessions")?.children.flatMap(id => {
    const row = rows.get(id);
    return row && !row.navigation?.archived ? [row] : [];
  }) ?? [];
  const waits = count > 0 || !!store.receipts().length;
  const fresh = composing || page && !list.length && !waits;
  return (
    <Box scroll>
      <Box region="home">
        {fresh ? <Box region="home-above" /> : <Box region="home-top" />}
        <Box region="home-start">
          <Unconfirmed actions={store.actions} />
          {page ? <Start store={store} visit={visit} fresh={fresh} /> : !waits && <Standby store={store} visit={visit} />}
        </Box>
        {!composing && <Box region="home-lists"><Box column="regular">
          <Attention store={store} visit={visit} />
          <Missed store={store} visit={visit} />
          <Entries title={ui("active")} rows={list.filter(row => row.section === "active")} visit={visit} />
          <Entries title={ui("home.results")} rows={list.filter(row => row.section === "earlier")} visit={visit} />
          <Dependencies rows={rows} actions={store.actions} turn={store.dependencyPage} />
          {page && (!fresh || !!store.actions.draft("monitor").kind) && <Monitor store={store} visit={visit} />}
        </Box></Box>}
        {fresh && <Box region="home-below" />}
      </Box>
    </Box>
  );
});
