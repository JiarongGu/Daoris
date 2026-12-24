import { displays, type Beside } from "../core/desk.ts";
import { phrase } from "../core/display.ts";
import type { Shortcut } from "../core/shortcuts.ts";
import { here, type Visit } from "../core/navigation.ts";
import { needsPerson } from "../core/settings.ts";
import { waiting } from "../core/team.ts";
import type { Store } from "../core/store.ts";
import { ui } from "../core/translate.ts";
import { part } from "../core/view.ts";
import { useCaption } from "../core/window.ts";
import { Box } from "../atoms/box.tsx";
import { Button, IconButton } from "../atoms/button.tsx";
import { ResizeHandle } from "../atoms/resize-handle.tsx";
import { Signal } from "../atoms/signal.tsx";
import { Text } from "../atoms/text.tsx";
import { ApplicationMenu, type MenuDialog } from "./application-menu.tsx";
import "./title-strip.css";

/// What waits for the person and what moved since they looked. Counted once for the window, so it is seen from every place.
const Waiting = part(function Waiting({ store, visit }: { store: Store; visit: Visit }) {
  const screen = store.read(), { settings } = screen, { asks, waits: jobs } = waiting(screen);
  const needs = asks.length + jobs.length;
  const updates = settings?.general.notifications === false ? [] : store.unread();
  const waits = ui("strip.needs", { number: String(needs) }), moved = ui("strip.new", { number: String(updates.length) });
  return <Box region="title-waits" aria-live="polite">
    {needs > 0 && <Button command="needs" variant="ghost" title={waits} aria-label={waits} onClick={() => visit("home", "attention")}>
      <Signal kind="you" /><Box as="span" region="title-hint"><Text tone="attention">{waits}</Text></Box>
      <Box as="span" region="title-count" aria-hidden="true"><Text tone="attention">{needs}</Text></Box>
    </Button>}
    {updates[0] && <Button command="updates" variant="ghost" aria-label={moved} onClick={() => visit(updates[0]!)}
      title={ui("sessionUpdate", { title: store.text(updates[0]) ?? ui("views.session") })}><Signal kind="live" />
      <Box as="span" region="title-hint"><Text tone="live">{moved}</Text></Box></Button>}
  </Box>;
});

/// The space between the menus and the notices moves the window.
export const TitleStrip = part(function TitleStrip({ store, list, beside, turn, visit, ...menu }: {
  store: Store; list: boolean; beside?: Beside; turn: (kind: Beside) => void; visit: Visit;
  compact: boolean; invoke: (name: Shortcut) => boolean; available: readonly Beside[]; dialog: MenuDialog; present: (dialog: MenuDialog) => void;
}) {
  const caption = useCaption();
  const shown = store.glean("displays", displays), home = store.read().place === "home" && !store.read().section;
  const lapsed = store.glean("lapsed", ({ rows }) => !!rows.get("accounts")?.providers?.some(({ accounts }) => accounts.some(needsPerson))) && !list;
  return <Box as="header" region="title-strip" label={here(store.read()).title} fill="page" padding="start" selectable={false} data-strip=""
    onPointerDown={caption.onPointerDown} onMouseDown={caption.onMouseDown} onDoubleClick={caption.onDoubleClick} onContextMenu={caption.onContextMenu}>
    {caption.hosted && !caption.maximized && <ResizeHandle edge="top" onPointerDown={caption.onResize} />}
    <Box region="title-start">
      <IconButton icon="side" label={ui("sidebar")} aria-expanded={list} onClick={() => menu.invoke("list")} />
      <IconButton icon="back" label={ui("goBack")} disabled={!store.canTravel(-1)} onClick={() => menu.invoke("back")} />
      <IconButton icon="forward" label={ui("goForward")} disabled={!store.canTravel(1)} onClick={() => menu.invoke("forward")} />
      <Box region="app-menu">
        <ApplicationMenu store={store} list={list} beside={beside} visit={visit} compact={menu.compact}
          invoke={menu.invoke} available={menu.available} dialog={menu.dialog} present={menu.present} />
      </Box>
      {!list && !home && !menu.compact && <IconButton icon="plus" label={ui("strip.start")} command="new" onClick={() => menu.invoke("new")} />}
    </Box>
    <Box region="title-end">
      <Waiting store={store} visit={visit} />
      <Box region="title-tools" role="group" label={ui("strip.tools")}>
        {!list && <IconButton icon="search" label={ui("search")} command="search" aria-haspopup="dialog" onClick={() => store.seek({})} />}
        {shown.length > 0 && <IconButton icon="extension" command="displays" aria-expanded={beside === "displays"}
          label={ui("strip.displays", { names: shown.map(row => phrase(row.panel!.title) ?? row.id).join(" · ") })} onClick={() => turn("displays")} />}
        {/* The list has Settings at its foot. */}
        {!list && <Box region="title-spare"><IconButton icon={lapsed ? "alert" : "settings"} command="settings" label={ui(lapsed ? "strip.accounts" : "strip.settings")}
          onClick={() => visit("settings", lapsed ? "accounts" : "settingsSearch")} /></Box>}
      </Box>
      {caption.hosted && <Box region="title-strip-room" reference={caption.room} aria-hidden="true">
        <Box region="caption-slot" /><Box region="caption-slot" /><Box region="caption-slot" />
      </Box>}
    </Box>
  </Box>;
});
