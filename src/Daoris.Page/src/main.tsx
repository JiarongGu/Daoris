import "./tokens.css";
import "./base.css";
import { createRoot } from "react-dom/client";
import { useAppearance } from "./core/appearance.ts";
import { useLook } from "./core/host.ts";
import { useKeys } from "./core/use-keys.ts";
import { usePlace } from "./core/router.ts";
import { ViewsProvider } from "./core/views.tsx";
import { Ask } from "./places/ask.tsx";
import { Asks } from "./places/asks.tsx";
import { Board } from "./places/board.tsx";
import { Desk } from "./places/desk.tsx";
import { Home } from "./places/home.tsx";
import { Session } from "./places/session.tsx";
import { Palette } from "./organisms/palette.tsx";
import { Shortcuts } from "./organisms/shortcuts.tsx";
import { Frame } from "./templates/frame.tsx";
import { Boundary } from "./organisms/boundary.tsx";
import { Silent } from "./organisms/silent.tsx";
import { Toasts } from "./organisms/toasts.tsx";

function Shown({ place }: { place: string }) {
  if (place.startsWith("repository/") || place === "settings" || place.startsWith("settings/")) return <Board place={place} />;
  if (place.startsWith("ask/")) return <Ask key={place} place={place} />;   // a new ask starts its rail afresh
  switch (place) {
    case "asks": return <Asks place={place} />;
    case "desk": return <Desk place={place} />;
    case "studio": return <Board place={place} />;
    case "home": return <Home place={place} />;
    default: return <Session key={place} place={place} />;   // a new place starts its rail afresh: no detail of the last line stays open
  }
}

function Chrome({ place }: { place: string }) {
  useKeys();
  useLook();
  return <><Frame><Shown place={place} /></Frame><Palette /><Shortcuts /><Toasts /><Silent /></>;
}

/// The window under the owner's theme and language: a language chosen draws everything again, so no word of the old one stays.
function Window({ place }: { place: string }) {
  return <Chrome key={useAppearance()} place={place} />;
}

function App() {
  const place = usePlace();
  return <ViewsProvider place={place}><Window place={place} /></ViewsProvider>;
}

createRoot(document.getElementById("root")!).render(<Boundary><App /></Boundary>);
