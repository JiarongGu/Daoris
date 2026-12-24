import { TextButton } from "@daoris/ui/foundation";
import { OptionPicker, PlacePicker, usePromptWords, type PlaceOption } from "@daoris/ui/prompt";
import type { Row } from "../gen/views.ts";
import { canName } from "../core/handing.ts";
import { projectName, type Visit } from "../core/navigation.ts";
import { bring, choose, enter, holderAt, openRoom, registered, roomsIn, siteAt, sites, take } from "../core/opening.ts";
import type { Store } from "../core/store.ts";
import { ui } from "../core/translate.ts";
import { part } from "../core/view.ts";
import { aboveOf, holdsRooms, homeOf, isPath, keyOf, placeName, roomIn, type Site } from "../core/where.ts";

function optionOf(site: Site, direct?: boolean): PlaceOption {
  const id = keyOf(site);
  switch (site.kind) {
    case "none": return site.workspace ? { id, name: site.workspace, icon: "layers", group: ui("workspace") }
      : { id, name: ui("where.none"), detail: ui(direct ? "where.none.agent" : "where.none.team"), ask: ui("where.choose"), icon: "chat" };
    case "project": return { id, name: site.repo.name, path: site.repo.folder, icon: "folder", group: ui("projects") };
    case "gone": return { id, name: site.name, icon: "folder", unavailable: ui("where.gone.short") };
    case "folder": return { id, name: projectName(site.folder), path: site.folder, icon: "folder", group: ui("where.folders") };
  }
}

/// Where the opening's work goes, for the team and for one agent alike: a registered project, a workspace, a folder the person was at work in, any other
/// folder of this computer, or none. A folder is looked at by the host before it is taken, so what stands here is what the agent gets. For a room it is the
/// project the room is in. Whoever picked goes on writing: `done` puts them back in the box.
export const Where = part(function Where({ store, done }: { store: Store; done: () => void }) {
  const { actions } = store, { direct } = actions.draft("home"), now = holderAt(store), all = sites(store);
  if (now.kind === "gone") all.push(now);
  const { place } = usePromptWords();
  return <PlacePicker side="bottom" label={ui("where.title")} folders={all.map(site => optionOf(site, direct))} folder={keyOf(now)} disabled={actions.busy("home", "folder")}
    entry={{ search: ui("where.search"), creates: text => isPath(text) || canName(text),
      createLabel: text => isPath(text) ? place.useFolder(text) : ui("where.new", { name: text }),
      onCreate: text => { if (isPath(text)) void bring(store, text); else choose(store, { kind: "none", workspace: text }); done(); } }}
    onOtherFolder={() => { void bring(store); done(); }} onFolder={id => { take(store, all.find(site => keyOf(site) === id)!); done(); }} />;
});

/// Which room of that project the work goes to, or none. A name nobody has yet opens one. Only a project or a workspace has rooms.
export const InRoom = part(function InRoom({ store, done }: { store: Store; done: () => void }) {
  const now = siteAt(store), above = aboveOf(registered(store), now), room = now.kind === "none" ? now.room : undefined;
  if (!room && !holdsRooms(above)) return null;
  const options = roomsIn(store, now).map((name): PlaceOption => ({ id: name, name, icon: "hash" }));
  return <OptionPicker side="bottom" label={ui("room")} icon="hash" value={room ?? null} empty={ui("room")} disabled={store.actions.busy("home", "folder")}
    options={room ? [{ id: "", name: ui("where.room.none"), icon: "minus" }, ...options] : options} onChange={name => { choose(store, name ? roomIn(above, name) : above); done(); }}
    search={ui("where.room.search")} creates={canName} createLabel={name => ui("where.room.new", { name })} onCreate={holdsRooms(above) ? name => { openRoom(store, above, name); done(); } : undefined} />;
});

/// The room something is in, after its project. Each leads to a new start there.
export const RoomPath = part(function RoomPath({ store, row, visit }: { store: Store; row: Row; visit: Visit }) {
  const repos = registered(store), room = homeOf(repos, store.read().rows, row), above = aboveOf(repos, room);
  const to = (command: string, site: Site, name = placeName(site) || ui("nav.assistant")) => <TextButton tone="neutral" data-command={command} hint={ui("where.begin", { name })}
    onClick={() => { enter(store, site); visit("home", "compose"); }}>{name}</TextButton>;
  return <>{to("project", above)} / {to("room", room)}</>;
});

/// What will happen there, told beside the place under the words.
export function siteNote(site: Site, direct?: boolean) {
  switch (site.kind) {
    case "none": return site.folder ? ui(direct ? "branch.folder" : "where.inPlace", { folder: site.folder }) : site.room ? ui("where.room", { name: site.room }) : site.workspace ? ui("where.workspace") : ui(direct ? "where.own" : "where.none.team");
    case "project": return direct ? ui("branch.folder", { folder: site.repo.folder }) : ui("where.copy", { folder: site.repo.folder, branch: site.repo.line });
    case "folder": return direct ? ui("branch.folder", { folder: site.folder }) : ui("where.inPlace", { folder: site.folder });
    case "gone": return undefined;
  }
}
