import { memo, useState, type RefObject } from "react";
import type { Row } from "../gen/views.ts";
import type { Actions } from "../core/press.ts";
import type { Screen } from "../core/store.ts";
import { find } from "../core/navigation.ts";
import { ui, say, label } from "../core/translate.ts";
import { Box } from "../atoms/box.tsx";
import { Button } from "../atoms/button.tsx";
import { Choice, Field } from "../atoms/field.tsx";
import { Icon } from "../atoms/icon.tsx";
import { Paragraph, Text } from "../atoms/text.tsx";
import { Time } from "../atoms/time.tsx";
import { cast } from "../molecules/facts.tsx";
import { Feedback } from "../molecules/press.tsx";
import { SessionOptions } from "../molecules/session-options.tsx";
import "./sessions.css";

type Visit = (place: string, target?: string) => void;

const SessionItem = memo(function SessionItem({ row, current, visit }: { row: Row; current: boolean; visit: Visit }) {
  const title = label(row.title, row.text);
  const { request, resolved, missingProvider } = row.evidence;
  const agent = cast(resolved, missingProvider);
  const meta = [request?.place.repository ?? row.folder, request?.role, agent].filter(Boolean).join(" · ");
  return (
    <Button variant="ghost" full aria-current={current ? "page" : undefined}
      onClick={() => visit(row.id)} title={[title, row.latest, meta, row.folder].filter(Boolean).join("\n")}>
      <Box as="span" region="session-item">
        <Text tone="title">{title}</Text><Time brief iso={row.at} />
        {row.latest && <Box as="span" region="session-preview"><Text tone="preview">{row.latest}</Text></Box>}
        <Box as="span" region="session-meta"><Text tone="preview">{meta}</Text></Box>
        <Box as="span" region="session-detail">
          {row.navigation?.unread && <Text tone="live">● {ui("unread")}</Text>}
          {row.navigation?.muted && <Text tone="faint">{ui("muted")}</Text>}
          <Text tone={row.section === "needsYou" ? "attention" : "state"}>{row.detail && say(row.detail)}</Text>
        </Box>
      </Box>
    </Button>
  );
});

export function Sessions({ screen, actions, visit, search }: {
  screen: Screen; actions: Actions; visit: Visit; search: RefObject<HTMLInputElement | null>;
}) {
  const [query, edit] = useState("");
  const [options, show] = useState<string>();
  const [closed, collapse] = useState(new Set<string>());
  const { place, rows } = screen;
  const list = rows.get("sessions");
  const { groups, links, by } = find(screen, query);
  function select(next: string, target?: string) {
    edit("");
    show(undefined);
    if (target === "groupBy") search.current?.closest("nav")?.querySelector("select")?.focus();
    else visit(next, target);
  }
  const first = groups[0]?.sessions[0];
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
        <Choice label={ui("press.groupBy")} options={["attention", "repository", "role", "named"]} display={key => say({ key })}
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
            {expanded && sessions.map(row => {
              const description = ui("sessionOptions", { title: label(row.title, row.text) ?? row.id });
              return <Box key={row.id}>
                <Box region="session-row" data-result="">
                  <SessionItem row={row} current={place === row.id} visit={select} />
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
    </Box>
  );
}
