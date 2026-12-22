import { useState, type RefObject } from "react";
import type { Actions } from "../core/press.ts";
import type { Screen } from "../core/store.ts";
import { find, type Listing } from "../core/navigation.ts";
import { ui, say } from "../core/translate.ts";
import { Box } from "../atoms/box.tsx";
import { Button } from "../atoms/button.tsx";
import { Choice, Field } from "../atoms/field.tsx";
import { Icon } from "../atoms/icon.tsx";
import { Paragraph, Text } from "../atoms/text.tsx";
import { Time } from "../atoms/time.tsx";
import { Feedback } from "../molecules/press.tsx";
import { SessionOptions } from "../molecules/session-options.tsx";
import "./sessions.css";

type Visit = (place: string, target?: string) => void;

function SessionItem({ row, display, current, visit }: Listing & { current: boolean; visit: Visit }) {
  const { title, latest, meta, folder, unread, muted, detail } = display;
  // The title alone names the entry; the preview is an agent's words and the state line its own text.
  return (
    <Button variant="ghost" full aria-current={current ? "page" : undefined} aria-label={title}
      aria-description={[meta, unread, muted, detail].filter(Boolean).join(" · ")}
      onClick={() => visit(row.id)} title={[title, meta, folder].filter(Boolean).join("\n")}>
      <Box as="span" region="session-item">
        <Text tone="title">{title}</Text><Time brief iso={row.quiet ?? row.at} />
        {latest && <Box as="span" region="session-preview"><Text tone="preview">{latest}</Text></Box>}
        <Box as="span" region="session-detail">
          {unread && <Text tone="live">● {unread}</Text>}
          {muted && <Text tone="faint">{muted}</Text>}
          <Text tone={row.section === "needsYou" || row.quiet ? "attention" : "state"}>{detail}</Text>
          {meta && <Box as="span" region="session-meta" layout="grow"><Text tone="meta">{meta}</Text></Box>}
        </Box>
      </Box>
    </Button>
  );
}

export function Sessions({ screen, actions, visit, search }: {
  screen: Screen; actions: Actions; visit: Visit; search: RefObject<HTMLInputElement | null>;
}) {
  const [query, edit] = useState("");
  const [options, show] = useState<string>();
  const [closed, collapse] = useState(() => new Set(["archived"]));
  const { place, rows } = screen;
  const list = rows.get("sessions");
  const { groups, links, by } = find(screen, query);
  function select(next: string, target?: string) {
    edit("");
    show(undefined);
    if (target === "groupBy") search.current?.closest("nav")?.querySelector("select")?.focus();
    else visit(next, target);
  }
  const first = groups.find(g => query || !closed.has(g.key))?.sessions[0]?.row;
  const enter = () => {
    if (first) select(first.id);
    else if (links[0]) select(links[0].place, links[0].target);
  };
  return (
    <Box as="nav" region="sessions" fill="page" padding="compact" edge="end" shadow="overlay" label={ui("views.list")}
      onKeyDown={event => {
        if (event.nativeEvent.isComposing || event.keyCode === 229) return;
        if (event.key === "Escape" && (options || query)) {
          event.stopPropagation();
          if (options) show(undefined); else edit("");
          search.current?.focus();
        }
        if (event.key !== "ArrowDown" && event.key !== "ArrowUp") return;
        const items = [search.current, ...event.currentTarget.querySelectorAll<HTMLElement>("[data-result] button:first-child")];
        const index = items.indexOf(event.target as HTMLElement);
        if (index < 0) return;
        event.preventDefault();
        items[(index + (event.key === "ArrowDown" ? 1 : -1) + items.length) % items.length]?.focus();
      }}>
      <Box layout="stack">
        <Box layout="split">
          <Button variant="primary" onClick={() => select("home", "brief")}><Icon name="plus" />{ui("newSession")}</Button>
          <Button variant="ghost" aria-current={place === "home" ? "page" : undefined}
            onClick={() => select("home")}><Icon name="home" />{ui("views.home")}</Button>
        </Box>
        <Field search={search} label={ui("searchAll")} value={query} edit={edit} submit={enter} />
        <Choice compact label={ui("press.groupBy")} options={["attention", "repository", "role", "named"]} display={key => say({ key })}
          value={by} edit={text => void actions.run("sessions", list?.version ?? 0, "groupBy", { text })} />
        <Feedback actions={actions} row="sessions" names={["groupBy"]} />
      </Box>
      <Box region="session-results">
        {!list ? <Paragraph tone="soft">{ui("views.replaying")}</Paragraph>
          : query && !groups.length && !links.length && <Paragraph tone="soft">{ui("noResults")}</Paragraph>}
        {groups.map(({ key, title, sessions }) => {
          const expanded = !!query || !closed.has(key);
          return <Box as="section" key={key} data-section={key}>
            <Box region="group-title">
              <Button variant="ghost" full aria-expanded={expanded} disabled={!!query} onClick={() => {
                const next = new Set(closed);
                if (expanded) next.add(key); else next.delete(key);
                collapse(next);
              }}>
                <Icon name={expanded ? "down" : "chevron"} />
                <Text tone={key === "needsYou" ? "attention" : "strong"}>{title}</Text><Text tone="faint">{sessions.length}</Text>
              </Button>
            </Box>
            {expanded && sessions.map(({ row, display }) => {
              const description = ui("sessionOptions", { title: display.title ?? row.id });
              return <Box key={row.id}>
                <Box region="session-row" data-result="">
                  <SessionItem row={row} display={display} current={place === row.id} visit={select} />
                  {row.navigation && <Button variant="ghost" aria-label={description} title={description}
                    aria-expanded={options === row.id} onClick={() => show(options === row.id ? undefined : row.id)}>
                    <Icon name="more" />
                  </Button>}
                </Box>
                {options === row.id && <SessionOptions row={row} actions={actions} />}
              </Box>;
            })}
          </Box>;
        })}
        {links.length > 0 && <Box as="section" edge="section">
          <Text tone="strong">{ui("commands")}</Text>
          {links.map(link => <Box key={link.target ?? link.place} data-result="">
            <Button variant="ghost" full onClick={() => select(link.place, link.target)}>{link.title}</Button>
          </Box>)}
        </Box>}
      </Box>
      <Button variant="ghost" full aria-current={place === "settings" ? "page" : undefined}
        onClick={() => select("settings", "settingsSearch")}><Icon name="settings" />{ui("views.settings")}</Button>
    </Box>
  );
}
