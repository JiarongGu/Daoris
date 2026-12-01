import "./tokens.css";
import "./base.css";
import { createRoot } from "react-dom/client";
import { useKeys } from "./core/use-keys.ts";
import { lang } from "./core/translate.ts";
import { usePlace } from "./core/router.ts";
import { ViewsProvider } from "./core/views.tsx";
import { Asks } from "./places/asks.tsx";
import { Desk } from "./places/desk.tsx";
import { Home } from "./places/home.tsx";
import { Session } from "./places/session.tsx";
import { Studio } from "./places/studio.tsx";
import { Palette } from "./organisms/palette.tsx";
import { Shortcuts } from "./organisms/shortcuts.tsx";
import { Frame } from "./templates/frame.tsx";
import { Toasts } from "./organisms/toasts.tsx";

function Shown({ place }: { place: string }) {
  if (place.startsWith("repository/")) return <Studio place={place} />;
  switch (place) {
    case "asks": return <Asks place={place} />;
    case "desk": return <Desk place={place} />;
    case "studio": return <Studio place={place} />;
    case "home": return <Home place={place} />;
    default: return <Session key={place} place={place} />;   // a new place starts its rail afresh: no detail of the last line stays open
  }
}

function Window({ place }: { place: string }) {
  useKeys();
  return <><Frame><Shown place={place} /></Frame><Palette /><Shortcuts /><Toasts /></>;
}

function App() {
  const place = usePlace();
  return <ViewsProvider place={place}><Window place={place} /></ViewsProvider>;
}

document.documentElement.lang = lang;
createRoot(document.getElementById("root")!).render(<App />);
