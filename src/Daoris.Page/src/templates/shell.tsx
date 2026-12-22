import { useEffect, useLayoutEffect, useRef, useState, useSyncExternalStore, type ReactNode } from "react";
import type { Screen, Store } from "../core/store.ts";
import { say, ui } from "../core/translate.ts";
import { Box } from "../atoms/box.tsx";
import { Button } from "../atoms/button.tsx";
import { Text } from "../atoms/text.tsx";
import { Feedback } from "../molecules/press.tsx";
import { Panels } from "../organisms/panels.tsx";
import { Sessions } from "../organisms/sessions.tsx";
import { TitleStrip } from "../organisms/title-strip.tsx";
import { AccountMenu } from "../organisms/account-menu.tsx";
import { Inspector } from "../organisms/inspector.tsx";
import { Sheet, Splitter } from "../atoms/sheet.tsx";
import "./shell.css";

function Notice({ role, children, action, onClick }: {
  role: "alert" | "status"; children: ReactNode; action: string; onClick: () => void;
}) {
  return <Box region="notice" fill="warning" padding="inline" role={role}>
    <Text tone="notice">{children}</Text>
    <Button onClick={onClick}>{action}</Button>
  </Box>;
}

function watchSize(changed: () => void) {
  window.addEventListener("resize", changed);
  return () => window.removeEventListener("resize", changed);
}

export function Shell({ screen, store, children }: { screen: Screen; store: Store; children: ReactNode }) {
  const width = useSyncExternalStore(watchSize, () => window.innerWidth, () => 1180);
  const [size, resize] = useState(400);
  const session = screen.place.startsWith("session/") ? screen.rows.get(screen.place) : undefined;
  const pane = session && store.pane();
  const narrow = width <= 704 || !!pane && width < size + 280 + 736;
  const overlay = !!pane && width < size + 352;
  const prior = useRef<HTMLElement | null>(null);
  const close = () => {
    store.choosePane();
    setFocus("inspection");
  };
  const [wide, setWide] = useState(true);
  const [drawer, setDrawer] = useState(false);
  const shown = narrow ? drawer : wide;
  const search = useRef<HTMLInputElement>(null);
  const previous = useRef<HTMLElement | null>(null);
  const [focus, setFocus] = useState<string>();
  const [dismissed, dismiss] = useState(0);
  const main = useRef<HTMLElement>(null);
  const { rows, status, refusal } = screen;
  const updates = screen.settings?.general.notifications === false ? [] : rows.get("sessions")?.children.flatMap(id => {
    const row = rows.get(id);
    return row?.navigation?.unread && !row.navigation.muted ? [row] : [];
  }) ?? [];
  const loss = status?.restart;
  const restart = loss && [...loss.previous ?? [], loss].find(item => item.revision > dismissed);
  const openSearch = () => {
    if (document.activeElement instanceof HTMLElement && !document.activeElement.closest("nav"))
      previous.current = document.activeElement;
    if (narrow) setDrawer(true); else setWide(true);
    setFocus("search");
  };
  const dismissSearch = () => {
    setDrawer(false);
    setFocus("return");
  };
  const travel = (step: -1 | 1) => {
    if (!store.canTravel(step)) return;
    setDrawer(false);
    setFocus("main");
    void store.travel(step);
  };
  useEffect(() => { if (!narrow) setDrawer(false); }, [narrow]);
  useEffect(() => {
    function shortcut(event: KeyboardEvent) {
      if (event.isComposing || event.keyCode === 229) return;
      if (event.altKey && !event.ctrlKey && !event.metaKey && !event.shiftKey &&
        (event.key === "ArrowLeft" || event.key === "ArrowRight")) {
        event.preventDefault();
        event.stopPropagation();
        if (!event.repeat) travel(event.key === "ArrowLeft" ? -1 : 1);
        return;
      }
      if (event.key === "Escape" && pane && !drawer && !event.defaultPrevented && !event.repeat) {
        event.preventDefault();
        event.stopPropagation();
        close();
        return;
      }
      if (session && !drawer && event.ctrlKey && event.shiftKey && event.key.toLowerCase() === "e") {
        event.preventDefault();
        if (event.repeat) return;
        if (pane) close();
        else {
          prior.current = document.activeElement as HTMLElement;
          store.choosePane({ tab: "file" });
        }
        return;
      }
      if (!event.ctrlKey || event.key.toLowerCase() !== "k" || event.isComposing || event.keyCode === 229) return;
      event.preventDefault();
      if (!event.repeat) openSearch();
    }
    window.addEventListener("keydown", shortcut, true);
    return () => window.removeEventListener("keydown", shortcut, true);
  }, [narrow, session, pane, drawer, store]);
  const visit = async (next: string, target?: string) => {
    setDrawer(false);
    if (target === "brief" || target === "start") store.actions.edit("home", { task: false });
    if (target?.startsWith("setting/") || target === "accounts" || target === "roles" || target === "permissions") {
      store.actions.edit("settingsSearch", { text: "", kind: target.startsWith("setting/") ? "" : target });
      if (target === "accounts") void store.editor.inspect("machine");
    }
    setFocus("main");
    if (await store.open({ place: next }) && target) {
      if (target === "machine" || target === "usage") store.actions.edit("monitor", { kind: target });
      if (target.startsWith("task/")) store.actions.edit("board", { text: "", key: target });
      else setFocus(target);
    }
  };
  useLayoutEffect(() => {
    if (!focus) return;
    setFocus(undefined);
    if (focus === "search") { search.current?.focus(); search.current?.select(); return; }
    const area = main.current;
    if (!area) return;
    let element: HTMLElement | null = null;
    if (focus === "inspection") {
      element = prior.current?.isConnected ? prior.current : area.querySelector('[data-command="inspect"]');
      prior.current = null;
    }
    else if (focus === "return" && previous.current?.isConnected) element = previous.current;
    else if (focus === "brief") element = area.querySelector("textarea");
    else if (focus === "settingsSearch") element = area.querySelector("input[type=search]");
    else if (focus === "origins") {
      const fold = area.querySelector("[data-setting=origins]")?.closest("details");
      if (fold) fold.open = true;
      element = fold?.querySelector("summary") ?? area.querySelector("[data-region=role-picker] input");
    }
    else if (focus !== "main") element = area.querySelector(`[data-command="${CSS.escape(focus)}"]`);
    (element ?? area).focus();
    element?.scrollIntoView({ block: focus === "machine" || focus === "usage" ? "start" : "nearest" });
  }, [focus, rows]);
  return (
    <Box region="shell" data-narrow={narrow || undefined} onKeyDown={event => {
      if (event.nativeEvent.isComposing || event.keyCode === 229) return;
      // Search can move focus onto a native button before Enter comes up.
      if (event.key === "Enter" && event.repeat) event.preventDefault();
      if (event.key === "Escape" && (drawer || !pane && search.current === event.target)) dismissSearch();
    }}>
      <TitleStrip back={store.canTravel(-1)} forward={store.canTravel(1)} travel={travel}
        shown={shown} search={openSearch} updates={updates} visit={visit} toggle={() => {
        if (shown && narrow) dismissSearch();
        else if (shown) setWide(false);
        else openSearch();
      }} />
      {restart && dismissed !== restart.revision && <Notice role="alert" action={ui("dismiss")} onClick={() => dismiss(restart.revision)}>
        {ui("restart")} · {restart.text}
      </Notice>}
      {refusal && <Notice role="status" action={ui("retry")} onClick={store.retry}>
        {say(refusal.words)} {refusal.text}
      </Notice>}
      {store.actions.operation(screen.place, "select")?.reply?.refusal &&
        <Feedback actions={store.actions} row={screen.place} names={["select"]} />}
      {store.actions.failedReads().map(row =>
        <Feedback key={row} actions={store.actions} row={row} names={["seen"]} />)}
      <Box region="workspace">
        {shown && <Sessions screen={screen} actions={store.actions} visit={visit} search={search} />}
        {drawer && <Box region="backdrop" onPointerDown={dismissSearch} />}
        <Box as="main" region="main" reference={main} tabIndex={-1} inert={drawer || overlay}>
          <Panels rows={rows} visit={visit} />
          {children}
        </Box>
        {session && pane && !drawer && <>
          {!overlay && <Splitter width={size} max={width - 352} resize={resize} />}
          <Sheet width={size} overlay={overlay} close={close}>
            <Inspector key={session.id} session={session} store={store} pane={pane} close={close} overlay={overlay} />
          </Sheet>
        </>}
      </Box>
      {!drawer && <AccountMenu store={store} manage={() => void visit("settings", "accounts")}
        visit={target => void visit("home", target)} />}
    </Box>
  );
}
