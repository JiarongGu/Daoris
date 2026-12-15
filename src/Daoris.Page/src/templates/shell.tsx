import { useRef, useState, type ReactNode } from "react";
import type { Screen, Store } from "../core/store.ts";
import { say, ui } from "../core/translate.ts";
import { Box } from "../atoms/box.tsx";
import { Button } from "../atoms/button.tsx";
import { Text } from "../atoms/text.tsx";
import { Sessions } from "../organisms/sessions.tsx";
import { TitleStrip } from "../organisms/title-strip.tsx";
import "./shell.css";

export function Shell({ screen, store, children }: { screen: Screen; store: Store; children: ReactNode }) {
  const narrow = () => typeof matchMedia !== "undefined" && matchMedia("(max-width: 44rem)").matches;
  const [shown, setShown] = useState(() => !narrow());
  const [dismissed, dismiss] = useState<number>();
  const main = useRef<HTMLElement>(null);
  const { rows, place, status, refusal } = screen;
  const restart = status?.restart;
  const sessions = rows.get("sessions")?.children.flatMap(id => rows.get(id) ?? []) ?? [];
  const visit = (next: string) => {
    if (narrow()) setShown(false);
    main.current?.focus();
    void store.open({ place: next });
  };
  return (
    <Box className="shell" onKeyDown={event => {
      if (event.key === "Escape" && shown && narrow()) { setShown(false); main.current?.focus(); }
    }}>
      <TitleStrip shown={shown} toggle={() => setShown(!shown)} />
      {restart && dismissed !== restart.revision && <Box className="notice" role="alert">
        <Text>{ui("restart")} · {restart.text}</Text>
        <Button onClick={() => dismiss(restart.revision)}>{ui("dismiss")}</Button>
      </Box>}
      {refusal && <Box className="notice" role="status">
        <Text>{say(refusal.words)} {refusal.text}</Text>
        <Button onClick={store.retry}>{ui("retry")}</Button>
      </Box>}
      <Box className="workspace">
        {shown && <Sessions sessions={sessions} place={place} visit={visit} />}
        <Box as="main" className="main" reference={main} tabIndex={-1}
          onPointerDown={() => { if (narrow()) setShown(false); }}>{children}</Box>
      </Box>
    </Box>
  );
}
