import react from "@vitejs/plugin-react";
import { defineConfig } from "vite";

// The page is built into `dist/`; the desktop's build lays it beside the app and the app serves it as its embedded resources.
export default defineConfig({
  root: "src",
  base: "./",
  cacheDir: process.env.DAORIS_VITE_CACHE,
  plugins: [react()],
  server: { port: 3920, strictPort: true },   // the desktop's DevUrl; unique among the owner's apps
  build: { outDir: "../dist", emptyOutDir: true },
});
