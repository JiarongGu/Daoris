import { useState } from "react";
import { Button, IconButton, Row, Shortcut, Stack, Text } from "@daoris/ui/foundation";
import { Dialog, Menu, Menubar, MenubarMenu, type MenuEntryList } from "@daoris/ui/navigation";
import type { Beside } from "../core/desk.ts";
import { editKeys, useEditTarget } from "../core/editing.ts";
import type { Visit } from "../core/navigation.ts";
import { facingHere } from "../core/running.ts";
import { keys, type Shortcut as Command } from "../core/shortcuts.ts";
import type { Store } from "../core/store.ts";
import { ui } from "../core/translate.ts";
import { part } from "../core/view.ts";
import { Switcher } from "./switcher.tsx";

export type MenuDialog = "keys" | "intro" | "failed" | undefined;

type Props = {
  store: Store; compact: boolean; visit: Visit; invoke: (name: Command) => boolean;
  list: boolean; available: readonly Beside[]; beside?: Beside; dialog: MenuDialog; present: (dialog: MenuDialog) => void;
};

export const ApplicationMenu = part(function ApplicationMenu({ store, compact, visit, invoke, list, available, beside, dialog, present }: Props) {
  const [recent, show] = useState(false);
  const close = () => present(undefined);
  const target = useEditTarget();
  const command = (id: Command, label: string, disabled = false, checked?: boolean) =>
    ({ id, label, disabled, checked, shortcut: keys[id], onSelect: () => invoke(id) });
  const edit = (id: keyof typeof editKeys) => ({
    id, label: ui(id === "copy" ? "copy" : `menu.${id}`), shortcut: editKeys[id],
    disabled: !target?.accepts(id),
    onSelect: async () => { if (await target?.run(id) === false) present("failed"); },
  });
  const line = { type: "separator" } as const;
  const menus: { letter: string; label: string; entries: MenuEntryList }[] = [
    { letter: "f", label: ui("menu.file"), entries: [
      command("new", ui("press.branch")), command("folder", ui("menu.folder"), store.actions.busy("home", "folder")),
      { id: "recent", label: ui("switch.recent"), shortcut: "Ctrl+Tab", onSelect: () => show(true) },
      line, command("settings", ui("views.settings")),
    ] },
    { letter: "e", label: ui("menu.edit"), entries: [
      edit("undo"), edit("redo"), line, edit("cut"), edit("copy"), edit("paste"), edit("selectAll"),
      line, command("search", ui("act.search")),
    ] },
    { letter: "v", label: ui("menu.view"), entries: [
      command("back", ui("menu.back"), !store.canTravel(-1)), command("forward", ui("menu.forward"), !store.canTravel(1)),
      line, command("list", ui("menu.list"), false, list),
      command("beside", ui("beside.title"), !available.length && !store.yielded(), !!beside || store.yielded()),
      command("inspect", ui("inspect.open"), !available.includes("inspect"), beside === "inspect"),
      line, command("model", ui("choose.open"), !facingHere(store)),
      line, { id: "inbox", label: ui("nav.inbox"), onSelect: () => visit("home", "attention") },
      { id: "members", label: ui("nav.members"), onSelect: () => visit("home", "team") },
      { id: "plugins", label: ui("nav.plugins"), onSelect: () => visit("settings", "extensions") },
    ] },
    { letter: "h", label: ui("menu.help"), entries: [
      { id: "intro", label: ui("menu.intro"), onSelect: () => present("intro") },
      command("help", ui("menu.keys")),
    ] },
  ];
  const shortcuts = menus.flatMap(menu => menu.entries.flatMap(item =>
    item && !item.type && item.shortcut ? [{ label: item.label, shortcut: item.shortcut }] : []));
  return <>
    {compact ? <Menu label={ui("menu.menu")} trigger={<IconButton label={ui("menu.menu")} icon="menu" variant="ghost" size="sm" hint={false} />}
      entries={menus.map(({ label, letter, entries }) => ({ id: letter, label, entries }))} />
      : <Menubar label={ui("menu.menu")}>
        {menus.map(({ letter, label, entries }) => <MenubarMenu key={letter} label={label} letter={letter} entries={entries} showLetter={false} />)}
      </Menubar>}
    {!dialog && <Switcher store={store} visit={visit} open={recent} show={show} />}
    {dialog === "keys" && <Dialog open width="sm" title={ui("menu.keys")} onOpenChange={close}>
      <Stack gap={2}>
        {[...shortcuts, { label: ui("menu.reverse"), shortcut: "Ctrl+Shift+Tab" }].map(({ label, shortcut }) =>
          <Row key={shortcut} justify="between"><Text>{label}</Text><Shortcut keys={shortcut} /></Row>)}
      </Stack>
    </Dialog>}
    {dialog === "intro" && <Dialog open title={ui("menu.intro")} onOpenChange={close}
      footer={<Button variant="solid" onClick={() => { close(); visit("settings", "accounts"); }}>{ui("accounts.manage")}</Button>}>
      <Stack gap={4}>{(["begin", "follow", "output"] as const).map(key => <Text key={key}>{ui(`menu.${key}`)}</Text>)}</Stack>
    </Dialog>}
    {dialog === "failed" && <Dialog open width="sm" title={ui("menu.paste")} onOpenChange={close}>{ui("menu.failed")}</Dialog>}
  </>;
});
