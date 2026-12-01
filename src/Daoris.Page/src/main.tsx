import "./tokens.css";
import "./style.css";
import { createRoot } from "react-dom/client";
import { lang } from "./core/translate.ts";
import { railOf, usePlace } from "./core/router.ts";
import { ViewsProvider } from "./core/views.tsx";
import { Asks } from "./places/asks.tsx";
import { Company } from "./places/company.tsx";
import { Home } from "./places/home.tsx";
import { Session, Sessions } from "./places/sessions.tsx";
import { Frame } from "./templates/frame.tsx";

function Shown({ place }: { place: string }) {
  switch (place) {
    case "sessions": return <Sessions />;
    case "asks": return <Asks />;
    case "company": return <Company />;
    case "home": return <Home />;
    default: return <Session place={place} />;
  }
}

function App() {
  const place = usePlace();
  return <ViewsProvider place={place}><Frame current={railOf(place)}><Shown place={place} /></Frame></ViewsProvider>;
}

document.documentElement.lang = lang;
createRoot(document.getElementById("root")!).render(<App />);
