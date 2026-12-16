import { useRef, useState, useSyncExternalStore, type ReactNode } from "react";
import type { Screen, Store } from "../core/store.ts";
import { say, ui } from "../core/translate.ts";
import { Box } from "../atoms/box.tsx";
import { Button } from "../atoms/button.tsx";
import { Text } from "../atoms/text.tsx";
import { Sessions } from "../organisms/sessions.tsx";
import { TitleStrip } from "../organisms/title-strip.tsx";
import "./shell.css";

function Notice({ role, children, action, onClick }: {
  role: "alert" | "status"; children: ReactNode; action: string; onClick: () => void;
}) {
  return <Box region="notice" fill="warning" padding="inline" role={role}>
    <Text tone="notice">{children}</Text>
    <Button onClick={onClick}>{action}</Button>
  </Box>;
}

const small = typeof matchMedia === "undefined" ? undefined : matchMedia("(max-width: 44rem)");
function watchSize(changed: () => void) {
  small?.addEventListener("change", changed);
  return () => small?.removeEventListener("change", changed);
}

export function Shell({ screen, store, children }: { screen: Screen; store: Store; children: ReactNode }) {
  const narrow = useSyncExternalStore(watchSize, () => !!small?.matches, () => false);
  const [shown, setShown] = useState(!narrow);
  const [dismissed, dismiss] = useState(0);
  const main = useRef<HTMLElement>(null);
  const { rows, place, status, refusal } = screen;
  const loss = status?.restart;
  const restart = loss && [...loss.previous ?? [], loss].find(item => item.revision > dismissed);
  const sessions = rows.get("sessions")?.children.flatMap(id => rows.get(id) ?? []) ?? [];
  const visit = (next: string) => {
    if (narrow) setShown(false);
    main.current?.focus();
    void store.open({ place: next });
  };
  return (
    <Box region="shell" data-narrow={narrow || undefined} onKeyDown={event => {
      if (event.key === "Escape" && shown && narrow) { setShown(false); main.current?.focus(); }
    }}>
      <TitleStrip shown={shown} toggle={() => setShown(!shown)} />
      {restart && dismissed !== restart.revision && <Notice role="alert" action={ui("dismiss")} onClick={() => dismiss(restart.revision)}>
        {ui("restart")} · {restart.text}
      </Notice>}
      {refusal && <Notice role="status" action={ui("retry")} onClick={store.retry}>
        {say(refusal.words)} {refusal.text}
      </Notice>}
      <Box region="workspace">
        {shown && <Sessions sessions={sessions} place={place} visit={visit} />}
        <Box as="main" region="main" reference={main} tabIndex={-1}
          onPointerDown={() => { if (narrow) setShown(false); }}>{children}</Box>
      </Box>
    </Box>
  );
}
