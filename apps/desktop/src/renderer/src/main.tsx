import { useEffect, type ReactNode } from "react";
import { createRoot } from "react-dom/client";
import { ThemeProvider, ToastProvider, WordsProvider } from "@daoris/ui/foundation";
import { CommandProvider } from "@daoris/ui/navigation";
import "@daoris/ui/style.css";
import { App } from "./App.tsx";
import { useKept } from "./core/kept.ts";
import "./window.css";

function Language({ children }: { children: ReactNode }) {
  const [language] = useKept("language"), locale = language === "system" ? navigator.language : language;
  useEffect(() => { document.documentElement.lang = locale; }, [locale]);
  return <WordsProvider locale={locale}>{children}</WordsProvider>;
}

createRoot(document.getElementById("root")!).render(
  <ThemeProvider storageKey="daoris.look"><Language><ToastProvider><CommandProvider><App /></CommandProvider></ToastProvider></Language></ThemeProvider>,
);
