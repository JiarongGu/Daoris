import "./tokens.css";
import "./style.css";
import { createRoot } from "react-dom/client";
import { lang } from "./core/translate.ts";
import { usePlace } from "./core/router.ts";
import { ViewsProvider } from "./core/views.tsx";
import { Home } from "./places/home.tsx";
import { Frame } from "./templates/frame.tsx";

function App() {
  const place = usePlace();
  return <ViewsProvider place={place}><Frame current={place}><Home /></Frame></ViewsProvider>;
}

document.documentElement.lang = lang;
createRoot(document.getElementById("root")!).render(<App />);
