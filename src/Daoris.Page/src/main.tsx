import "@daoris/ui/style.css";
import "./tokens.css";
import "./atoms/ground.css";
import "./atoms/base.css";
import { createRoot } from "react-dom/client";
import { connect } from "./core/host.ts";
import { setLanguage, ui } from "./core/translate.ts";
import { Window } from "./places/window.tsx";
import { Paragraph } from "./atoms/text.tsx";

setLanguage("system");
const root = createRoot(document.getElementById("root")!);
connect().then(store => root.render(<Window store={store} />),
  () => root.render(<Paragraph>{ui("views.unavailable")}</Paragraph>));
