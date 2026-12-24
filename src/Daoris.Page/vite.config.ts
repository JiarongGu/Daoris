import { fileURLToPath } from "node:url";
import react from "@vitejs/plugin-react";
import { defineConfig } from "vite";
import { apart } from "./apart.ts";

const beside = (path: string) => fileURLToPath(new URL(path, import.meta.url)).replaceAll("\\", "/"), ui = beside("../Daoris.UI/src/");

/// Where the independent components come from: their source, so a clean checkout needs no build of theirs, with this page's one React. A test that draws the
/// page finds them the same way.
export const components = {
  alias: [{ find: "@daoris/ui/style.css", replacement: ui + "foundation/tokens.css" }, { find: /^@daoris\/ui\/([^/]+)$/, replacement: ui + "$1/index.ts" }],
  dedupe: ["react", "react-dom", "@daoris/documents"],
};

// The page is built into `dist/`; the desktop's build lays it beside the app and the app serves it as its embedded resources.
export default defineConfig({
  root: "src",
  base: "./",
  cacheDir: process.env.DAORIS_VITE_CACHE,
  plugins: [react()],
  css: { postcss: { plugins: [apart()] } },
  resolve: components,
  server: { port: 3920, strictPort: true,   // the desktop's DevUrl; unique among the owner's apps
    fs: { allow: ["..", ui, beside("../Packages/Daoris.Documents/")] } },
  build: { outDir: "../dist", emptyOutDir: true },
});
