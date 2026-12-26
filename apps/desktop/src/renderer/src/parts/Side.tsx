// The left side: the ways to every place, the conversations under their projects, and the person's accounts at the foot.
import { useMemo, type RefObject } from "react";
import { ConversationList, type ConversationListHandle } from "@daoris/ui/conversation";
import { Button, Icon, IconButton, Text } from "@daoris/ui/foundation";
import { Menu, MenuItem, MenuSeparator, Sidebar, SidebarItem, useWorkspace } from "@daoris/ui/navigation";
import { itemOf, useDesk, type Stop } from "../core/desk.ts";
import { useKept } from "../core/kept.ts";
import { makerName, usePeople } from "../core/people.ts";
import { call, useStore } from "../core/store.ts";
import { useSay } from "../core/words.ts";
import { Mark } from "./Mark.tsx";

function AccountMenu() {
  const say = useSay(), { go } = useDesk(), makers = useStore(state => state.makers), accounts = useStore(state => state.accounts), all = accounts.flatMap(({ agent, accounts }) => accounts.map(one => ({ ...one, agent }))), lapsed = all.filter(({ needsSignIn }) => needsSignIn).length;
  const time = (at: number) => new Intl.DateTimeFormat(document.documentElement.lang, { hour: "2-digit", minute: "2-digit" }).format(at);
  return <Menu side="top" label={say.nav.accounts} trigger={<Button variant="ghost" size="sm" icon="person" end="chevronUp">{say.nav.accounts} {lapsed ? <Text tone="warning"><Icon name="alert" size="sm" /> {lapsed}</Text> : all.length}</Button>}>
    {all.map(({ accountId, agent, name, email, selected, needsSignIn, usedUp, limits }) => <MenuItem key={accountId} description={[makerName(makers, agent), selected && say.accounts.using].filter(Boolean).join(" · ")} onSelect={() => go({ to: "settings", section: "accounts" })}
      end={<Text size="xs" tone={needsSignIn || usedUp ? "warning" : "subtle"}>{needsSignIn ? say.accounts.needsSignIn : usedUp ? usedUp.until ? say.accounts.usedUpUntil(time(usedUp.until)) : say.accounts.usedUp : limits?.session ? say.accounts.left(Math.round(limits.session.usedPercent)) : ""}</Text>}>{name ?? email}</MenuItem>)}
    {all.length > 0 && <MenuSeparator />}
    <MenuItem icon="sliders" onSelect={() => go({ to: "settings", section: "accounts" })}>{say.start.manage}</MenuItem>
    <MenuItem icon="refresh" keepOpen onSelect={() => void call("accounts.refresh")}>{say.accounts.refresh}</MenuItem>
  </Menu>;
}

export function Side({ list }: { list: RefObject<ConversationListHandle | null> }) {
  const say = useSay(), people = usePeople(), { at, go, search, openFolder, setStart } = useDesk(), { leave } = useWorkspace()!;
  const cast = useStore(state => state.cast), rooms = useStore(state => state.rooms), waiting = useStore(state => state.waiting), [drafts] = useKept("drafts"), [view, setView] = useKept("list"), [folded, fold] = useKept("folded");
  const items = useMemo(() => rooms.filter(({ last }) => last).map(room => itemOf(room, { waiting, cast }, people, drafts, say)), [rooms, waiting, cast, people, drafts, say]);
  const to = (stop: Stop) => { go(stop); leave(); }, here = (name: Stop["to"]) => at.to === name;
  const each = (ids: readonly string[], change: { read?: number; archived?: boolean; pinned?: boolean }) => Promise.all(ids.map(id => call("room.change", { id: Number(id), ...change })));
  const place = ({ project }: { project?: string }) => { setStart({ people: [], project: project ? Number(project) : undefined }); to({ to: "start" }); };
  return <div className="side">
    <div className="side-brand"><button type="button" onClick={() => to({ to: "home" })}><Mark />{say.name}</button><IconButton icon="search" label={say.nav.search} shortcut="Mod+K" onClick={search} /></div>
    <Sidebar label={say.name} className="side-places">
      <ul>
        <SidebarItem icon="edit" label={say.nav.start} current={here("start")} onSelect={() => go({ to: "start" })} />
        <SidebarItem icon="chat" label={say.nav.assistant} current={here("home")} onSelect={() => { setStart({ people: [] }); go({ to: "home" }); list.current?.showProject(""); }} />
        <SidebarItem icon="bell" label={say.nav.inbox} current={here("inbox")} meta={waiting.length ? <Text tone="warning" weight="medium">{waiting.length}</Text> : undefined} onSelect={() => go({ to: "inbox" })} />
        <SidebarItem icon="person" label={say.nav.members} current={here("members")} onSelect={() => go({ to: "members" })} />
      </ul>
    </Sidebar>
    <ConversationList ref={list} className="side-talks" items={items} current={at.to === "room" ? String(at.room) : undefined} preview="active" showCreateButton={false}
      projects={[{ id: "", title: say.nav.assistant, icon: "chat" }, ...cast?.projects.map(({ id, name, folder }) => ({ id: String(id), title: name, description: folder })) ?? []]} onOpenProject={openFolder}
      view={view} onViewChange={setView} closed={folded} onClosedChange={fold} ordered={false} onOpen={(id, { entry }) => to({ to: "room", room: Number(id), entry })} onCreate={place}
      onRename={(id, name) => call("room.change", { id: Number(id), name })} onPin={(id, pinned) => each([id], { pinned })} onArchive={(ids, archived) => each(ids, { archived })}
      onUnread={(ids, unread) => Promise.all(ids.map(id => each([id], { read: unread ? 0 : rooms.find(room => String(room.id) === id)?.last?.seq })))} />
    <div className="side-foot">
      <Sidebar label={say.nav.settings} className="side-places"><ul><SidebarItem icon="sliders" label={say.nav.settings} current={here("settings")} onSelect={() => go({ to: "settings" })} /></ul></Sidebar>
      <AccountMenu />
    </div>
  </div>;
}
