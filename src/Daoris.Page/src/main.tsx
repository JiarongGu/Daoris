import "./tokens.css";
import "./base.css";
import { createRoot } from "react-dom/client";
import { useKeys } from "./core/keys.ts";
import { lang } from "./core/translate.ts";
import { usePlace } from "./core/router.ts";
import { ViewsProvider } from "./core/views.tsx";
import { Asks } from "./places/asks.tsx";
import { Home } from "./places/home.tsx";
import { Session } from "./places/session.tsx";
import { Studio } from "./places/studio.tsx";
import { Palette } from "./organisms/palette.tsx";
import { Shortcuts } from "./organisms/shortcuts.tsx";
import { Toasts } from "./organisms/toasts.tsx";

function Shown({ place }: { place: string }) {
  switch (place) {
    case "asks": return <Asks place={place} />;
    case "studio": return <Studio place={place} />;
    case "home": return <Home place={place} />;
    default: return <Session place={place} />;
  }
}

function App() {
  const place = usePlace();
  useKeys();
  return <ViewsProvider place={place}><Shown place={place} /><Palette /><Shortcuts /><Toasts /></ViewsProvider>;
}

document.documentElement.lang = lang;
createRoot(document.getElementById("root")!).render(<App />);
