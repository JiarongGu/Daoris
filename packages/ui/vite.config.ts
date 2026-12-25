import { defineConfig } from "vite";
import ts from "typescript";
import { declarations } from "./catalog/declarations.ts";

function entries() {
  const files = ts.sys.readDirectory("src", [".ts"], undefined, ["*/index.ts"]);
  const groups = files.map(file => [file.slice(4, -3), file]);
  return { index: "src/index.ts", ...Object.fromEntries(groups) };
}

export default defineConfig(({ mode }) => ({
  base: "./",
  plugins: mode === "library" ? [] : [declarations()],
  build: mode === "library" ? {
    lib: { entry: entries(), formats: ["es"], fileName: (_, name) => name + ".js", cssFileName: "style" },
    rollupOptions: { external: [/^react(?:-dom)?(?:\/|$)/, "@daoris/documents"] },
  } : { outDir: "site", assetsInlineLimit: () => true, cssCodeSplit: false, rollupOptions: { output: { inlineDynamicImports: true } } },
}));
