import { useEffect, useLayoutEffect, useRef, useState, type ReactNode } from "react";
import type { ConversationListHandle } from "@daoris/ui/conversation";
import { floating } from "@daoris/ui/navigation";
import type { Pane as Column, Store } from "../core/store.ts";
import { besideOf, Column as SideColumn, useDesk, type Beside as Kind } from "../core/desk.ts";
import { standing, useFound } from "../core/found.ts";
import { direct, useLanding } from "../core/landing.ts";
import { useLeftAt } from "../core/left.ts";
import { address, bring, enter, everyone, siteAt } from "../core/opening.ts";
import { keyOf } from "../core/where.ts";
import { askedIn, type Visit } from "../core/navigation.ts";
import { waiting } from "../core/team.ts";
import { useFilesStayOut } from "../core/page-box.ts";
import { quiet } from "../core/press.ts";
import { openChoosing } from "../core/choosing.ts";
import { facingHere } from "../core/running.ts";
import { useShortcuts, type Shortcut } from "../core/shortcuts.ts";
import { say, ui } from "../core/translate.ts";
import { writing } from "../core/typing.ts";
import { part } from "../core/view.ts";
import { Box } from "../atoms/box.tsx";
import { Mark } from "../atoms/mark.tsx";
import { Button, IconButton } from "../atoms/button.tsx";
import { Icon } from "../atoms/icon.tsx";
import { Pane } from "../atoms/pane.tsx";
import { Text } from "../atoms/text.tsx";
import { Notice } from "../molecules/notice.tsx";
import { Feedback } from "../molecules/press.tsx";
import { AccountMenu } from "../organisms/account-menu.tsx";
import { Beside, besideTitle } from "../organisms/beside.tsx";
import { Search } from "../organisms/search.tsx";
import type { MenuDialog } from "../organisms/application-menu.tsx";
import { TitleStrip } from "../organisms/title-strip.tsx";
import { Sessions } from "../assistant/sessions.tsx";
import "./shell.css";

// A visit that failed, or an edit of the list made from a menu that is gone. Neither has a control of its own on the page.
const Failures = part(function Failures({ store: { actions, read } }: { store: Store }) {
  const { place } = read();
  return <>
    {actions.operation(place, "select")?.reply?.refusal && <Feedback actions={actions} row={place} names={["select"]} />}
    {actions.failedEdits().map(row => <Feedback key={row} actions={actions} row={row} names={quiet} />)}
  </>;
});

const Places = part(function Places({ store, home, visit }: { store: Store; home?: boolean; visit: Visit }) {
  const screen = store.read(), current = screen.section ?? (home && screen.place === "home" && keyOf(siteAt(store)) ? "compose" : screen.place);
  const here = (name: string) => current === name ? "page" as const : undefined;
  if (!home) return <>
    <Button variant="ghost" size="nav" full aria-current={here("settings")} title={ui("views.settings") + " (Ctrl+,)"} onClick={() => visit("settings", "settingsSearch")}>
      <Icon name="settings" />{ui("views.settings")}{store.editor.dirty() && <Text tone="attention">{ui("settings.unsaved")}</Text>}</Button>
  </>;
  const { asks, waits } = waiting(screen), count = asks.length + waits.length;
  return <>
    <Box region="list-brand">
      <Button variant="ghost" size="brand" aria-label={ui("views.home")} title={ui("views.home")} onClick={() => visit("home")}>
        <Mark />{ui("views.shell")}
      </Button>
      <IconButton icon="search" label={ui("search")} command="search" aria-haspopup="dialog" onClick={() => store.seek({})} />
    </Box>
    <Button variant="ghost" size="nav" full command="new" aria-current={here("compose")} title={ui("strip.start")} onClick={() => visit("home", "compose")}>
      <Icon name="edit" />{ui("press.branch")}
    </Button>
    <Button variant="ghost" size="nav" full command="assistant" aria-current={here("home")} title={ui("nav.assistant.hint")} onClick={() => visit("home", "assistant")}>
      <Icon name="chat" />{ui("nav.assistant")}
    </Button>
    <Button variant="ghost" size="nav" full command="inbox" aria-current={here("attention")} onClick={() => visit("home", "attention")}>
      <Icon name="bell" />{ui("nav.inbox")}{count > 0 && <Text tone="attention">{count}</Text>}
    </Button>
    <Button variant="ghost" size="nav" full command="members" aria-current={here("team")} onClick={() => visit("home", "team")}><Icon name="person" />{ui("nav.members")}</Button>
    <Button variant="ghost" size="nav" full command="plugins" onClick={() => visit("settings", "extensions")}><Icon name="plugin" />{ui("nav.plugins")}</Button>
  </>;
});

// What the desktop has to say about itself, over every place.
const Told = part(function Told({ store }: { store: Store }) {
  const { place, status, refusal } = store.read();
  const [dismissed, dismiss] = useState(0);
  const loss = status?.restart;
  const restart = loss && [...loss.previous ?? [], loss].find(item => item.revision > dismissed);
  return <>
    {restart && <Notice strip tone="attention" urgent
      acts={<Button onClick={() => dismiss(restart.revision)}>{ui("dismiss")}</Button>}><Text>{ui("restart")} · {restart.text}</Text></Notice>}
    {/* Until a page has been read at all, the page says so in its own room. */}
    {refusal && place && <Notice strip tone="attention" acts={<Button onClick={store.retry}>{ui("retry")}</Button>}>
      <Text>{say(refusal.words)} {refusal.text}</Text>
    </Notice>}
    <Failures store={store} />
  </>;
});

/// The window: the list on the left, the place in the middle, and what stands beside it on the right. The keys that work everywhere are here, and
/// so is where the focus goes after each of them.
export const Shell = part(function Shell({ store, children }: { store: Store; children: (visit: Visit, leave: () => void) => ReactNode }) {
  const screen = store.read(), { place, seeking } = screen;
  const desk = useDesk(store), { pane, available } = desk;
  // The reader can give what stands beside the page the whole window, until they put it away.
  const [wide, fill] = useState(false), full = wide && !!pane, covered = desk.covered || full;
  const [dialog, present] = useState<MenuDialog>();
  const main = useRef<HTMLElement>(null), list = useRef<ConversationListHandle>(null);
  const { land, leave } = useLanding(main);
  useFound(screen, main);
  useLeftAt(store.stop(), main);
  useFilesStayOut();

  // Settings is an errand from the work. What would cover it keeps out of its way, and stands beside the work again afterwards, over the whole window if it did.
  const filled = useRef(false);
  const stepAside = () => {
    if (place !== "settings") filled.current = full;
    store.reading("settings").yielded = !!pane && desk.covered;
  };
  const travel = (step: -1 | 1) => {
    if (!store.canTravel(step)) return;
    stepAside();
    desk.closeDrawer();
    fill(false);
    land("main");
    void store.travel(step);
  };
  const comeBack = useRef(() => {});
  comeBack.current = async () => {
    const { place: next, section, top } = store.origin();
    desk.closeDrawer();
    land("main");
    if (!await store.comeBack()) return;
    fill(filled.current);
    // What covered the work has the keyboard again. Otherwise words go on where they were being written, and a page that was read down stays where it was read.
    if (filled.current || main.current?.inert) land("beside");
    else if (next.startsWith("session/") || next === "home" && (!section || section === "compose") && !top) land("compose");
  };
  const go = useRef<Visit>(() => {});
  go.current = async (next, target, line) => {
    desk.closeDrawer();
    // What stands on the desk leads back to the line it came from.
    if (target?.startsWith("row:")) {
      line = { row: target.slice(4) };
      target = undefined;
    }
    fill(false);
    // A desk that covers the place steps aside for its line.
    if (line && desk.covered && store.pane()) store.choosePane();
    if (next === "settings") stepAside();
    // Over a small window the task and the extensions cover the page they lead to.
    else if (!line && pane && desk.covered && besideOf(pane) !== "inspect") store.choosePane();
    const composing = next === "home" && target === "compose";
    if (target === "assistant") {
      enter(store, { kind: "none" });
      // What was said with it before stands last in the list, under every project.
      list.current?.showProject("");
      target = "compose";
    }
    if (target === "brief" || target && direct.has(target)) (target === "brief" ? everyone : address)(store, store.actions.draft("home").role);
    if (next === "settings" && target) void store.editor.reach(target);
    // Home reads the machine only for a page that asks, so say what is wanted before it opens.
    if (target === "machine" || target === "usage") store.actions.edit("monitor", { kind: target });
    const section = composing ? "compose" : target === "team" || target === "attention" ? target : undefined;
    land("main");
    if (!await store.open({ place: next }, undefined, { section, line, from: line && standing(main.current) })) return;
    const { rows } = store.read(), row = rows.get(next);
    // Whoever comes to answer is led to the words that ask. Where none do, the place opens as it always does.
    if (target === "answer") {
      const asks = row && askedIn(rows, row);
      if (asks) return store.lead({ row: asks.id, asks: true });
      target = undefined;
    }
    // An act that asks for more, on a task or a conversation, stands in its form beside the page, whatever stood there.
    if (target && row && store.tasks.begin(row, target)) {
      store.choosePane({ tab: "work" });
      return;
    }
    // A conversation is ready for the next words. One opened at a line is being read.
    if (target === "chooseFolder") {
      await bring(store);
      if (store.read().place === "home" && !store.read().section) land("compose");
      return;
    }
    // The model is picked from a list before anything happens.
    if (target === "move" && row) return openChoosing(store, next);
    if (target) land(target); else if (!line && next.startsWith("session/")) land("compose");
  };
  // The page keeps the same ways to leave, so a change to the window's columns does not draw it again.
  const [visit] = useState(() => { const to: Visit = (place, target, line) => go.current(place, target, line); return to; });
  const [leaveSettings] = useState(() => () => comeBack.current());
  useEffect(() => store.leads((...to) => {
    present(undefined);
    visit(...to);
  }), [store, visit]);

  const hideList = () => {
    desk.closeDrawer();
    land("back");
  };
  const turnList = () => {
    if (!desk.tucked) {
      if (desk.list && document.activeElement?.closest("[data-pane=start]")) land("main");
      desk.showList(!desk.list);
    } else if (desk.drawer) hideList();
    else {
      leave("list");
      desk.showList(true);
      land("list");
    }
  };
  const closeColumn = () => {
    fill(false);
    store.choosePane();
    land("column");
  };
  // Opens a kind of column where it was last left, or closes the one that is out.
  const turnColumn = (kind?: Kind) => {
    if (!kind && store.yielded()) { store.choosePane(); return true; }
    kind ??= pane ? besideOf(pane) : available[0];
    if (!kind || desk.drawer) return false;
    if (pane && besideOf(pane) === kind) closeColumn(); else desk.show(kind);
    return true;
  };
  // A column the person asked for takes the keyboard. One that comes back with its conversation leaves it where it is.
  useLayoutEffect(() => {
    if (!store.wants(pane)) return;
    leave("column");
    land("beside");
  }, [pane]);

  // A place that opens by itself takes the focus its pressed control took away with it. At the start the box to type in has it.
  const opened = useRef("");
  useLayoutEffect(() => {
    const home = place === "home";
    if (document.activeElement === document.body && (opened.current || home)) land(home ? "brief" : "main");
    opened.current = place;
  }, [place]);

  const invoke = (name: Shortcut) => {
    if (dialog) return false;
    if (name === "search") {
      store.seek(seeking ? undefined : {});
      return true;
    }
    // The search is over everything else, and the keys are its own until it closes.
    if (seeking) return false;
    switch (name) {
      case "back": travel(-1); return true;
      case "forward": travel(1); return true;
      case "list": turnList(); return true;
      case "help": present("keys"); return true;
      case "folder": visit("home", "chooseFolder"); return true;
      case "new": visit("home", "compose"); return true;
      case "settings": visit("settings", "settingsSearch"); return true;
      case "model": {
        const row = facingHere(store);
        if (row) openChoosing(store, row.id);
        return !!row;
      }
      case "inspect": return available.includes("inspect") && turnColumn("inspect");
      case "beside": return turnColumn();
      case "escape":
        if (floating()) return false;
        if (desk.drawer) hideList();
        // The task or an extension that stands beside the page stays until the person is in it.
        else if (pane && (desk.covered || besideOf(pane) === "inspect" || document.activeElement?.closest("[data-pane=end]"))) closeColumn();
        else if (place === "settings" && !writing(store)) leaveSettings();
        else return false;
        return true;
    }
  };
  useShortcuts(invoke);

  // While the column slides away it still holds what it showed here.
  const last = useRef<{ place: string; pane: Column }>(undefined);
  if (pane) last.current = { place, pane };
  const held = pane ?? (last.current?.place === place ? last.current.pane : undefined);
  return (
    <Box region="shell" data-narrow={desk.tucked || undefined} onKeyDown={event => {
      // Enter in the search moves the focus on before the key comes up. Held down it must not press what it landed on. In words it makes lines.
      if (event.key === "Enter" && event.repeat && (event.target as Element).closest("button, a, summary")) event.preventDefault();
    }}>
      <TitleStrip store={store} compact={desk.compact} invoke={invoke} list={desk.list} visit={visit} available={available} dialog={dialog} present={present}
        beside={pane && besideOf(pane)} turn={turnColumn} />
      <Told store={store} />
      <Box region="workspace" fill="page">
        <Pane side="start" label={ui("views.list")} edge={ui("list.resize")} width={desk.left} range={desk.range.left} open={desk.list} floating={desk.tucked}
          resize={width => desk.resize("left", width)} close={() => { if (desk.drawer) hideList(); else desk.showList(false); }}>
          <Box region="list">
            <Box region="list-places" padding="compact"><Places store={store} home visit={visit} /></Box>
            <Box region="list-body"><Sessions store={store} visit={visit} handle={list} /></Box>
          </Box>
          <Box region="list-foot" edge="top" padding="compact">
            <Places store={store} visit={visit} />
            <AccountMenu store={store} manage={target => visit("settings", target)} visit={target => visit("home", target)} />
          </Box>
        </Pane>
        <Box as="main" region="main" fill={desk.list && !desk.tucked ? "sheet" : "raised"} reference={main} tabIndex={-1} inert={desk.drawer || !!pane && covered}>
          <SideColumn value={{ shown: pane && besideOf(pane), turn: turnColumn }}>{children(visit, leaveSettings)}</SideColumn>
        </Box>
        <Pane side="end" label={held ? besideTitle(besideOf(held)) : ui("beside.title")} edge={ui("inspect.resize")} width={desk.right} range={desk.range.right} open={!!pane && !desk.drawer}
          floating={covered} full={full} resize={width => desk.resize("right", width)} close={closeColumn}>
          {held && <Beside key={place} store={store} pane={held} kinds={available} overlay={covered} full={full} fill={() => fill(!full)} turn={turnColumn} close={closeColumn} visit={visit} />}
        </Pane>
      </Box>
      <Search store={store} visit={visit} />
    </Box>
  );
});
