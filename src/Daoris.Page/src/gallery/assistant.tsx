import "@daoris/ui/style.css";
import "../tokens.css";
import "../atoms/ground.css";
import "../atoms/base.css";
import { useState } from "react";
import { createRoot } from "react-dom/client";
import { Button, Row, Text, TextButton } from "@daoris/ui/foundation";
import { connect } from "../core/host.ts";
import type { Store } from "../core/store.ts";
import { lang, setLanguage } from "../core/translate.ts";
import { Window } from "../places/window.tsx";
import { pretend, type Host } from "./assistant-host.ts";
import type { Said } from "./guide.ts";

/// The desktop's own window, through its own bridge, over a host that works at a pace a person can follow. The gallery holds a state still. This one goes on.
const query = new URLSearchParams(location.search), said = ({ zh, en }: Said) => lang === "zh-Hans" ? zh : en;
const words = {
  gallery: { zh: "回到画廊", en: "Back to the gallery" }, restart: { zh: "宿主重启", en: "Restart the host" }, lang: { zh: "English", en: "中文" },
  light: { zh: "浅色", en: "Light" }, dark: { zh: "深色", en: "Dark" },
  hint: { zh: "从主页开始新工作。在已有的会话里，发“发布”会先问你，发“找个帮手”会分给另一个智能体",
    en: "Begin new work from Home. In a conversation already here, “publish” asks you first and “helper” brings in another agent" },
};

const look = document.documentElement.dataset;
look.theme = query.get("theme") ?? "light";

function Preview({ store, host }: { store: Store; host: Host }) {
  const [, turn] = useState("");
  const speak = (to: string) => { setLanguage(to); turn(to); store.actions.paint(); };
  const dress = (to: string) => { look.theme = to; turn(to); };
  return <div style={{ height: "100%", display: "flex", flexDirection: "column" }}>
    <div style={{ flex: "none", padding: "6px 12px" }}><Row gap={2} wrap>
      <TextButton onClick={() => location.assign("gallery.html")}>{said(words.gallery)}</TextButton>
      <Button size="sm" onClick={host.restart}>{said(words.restart)}</Button>
      <Button size="sm" variant="ghost" onClick={() => speak(lang === "zh-Hans" ? "en" : "zh-Hans")}>{said(words.lang)}</Button>
      <Button size="sm" variant="ghost" onClick={() => dress(look.theme === "dark" ? "light" : "dark")}>{said(look.theme === "dark" ? words.light : words.dark)}</Button>
      <Text size="sm" tone="subtle">{said(words.hint)}</Text>
    </Row></div>
    <div style={{ flex: "1 1 0", minHeight: 0 }}><Window store={store} /></div>
  </div>;
}

setLanguage(query.get("lang") ?? "zh-Hans");
const root = createRoot(document.getElementById("root")!), host = pretend(Number(query.get("pace") ?? 1));
connect().then(store => {
  if (!store.actions.unsent("session/31")) store.actions.edit("session/31", { text: "把改好的日历发布出去" });
  root.render(<Preview store={store} host={host} />);
}, (fault: Error) => root.render(<p>{fault.message}</p>));
