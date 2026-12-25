// The window shows the component library's example of a working session until it has a page of its own.
import { createRoot } from "react-dom/client";
import Desk from "@daoris/ui/pages/desk";
import "@daoris/ui/style.css";

createRoot(document.getElementById("root")!).render(<Desk />);
