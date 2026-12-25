import { defineConfig } from "vite";
import ts from "typescript";

function entries() {
  const files = ts.sys.readDirectory("src", [".ts"], undefined, ["*/index.ts"]);
  const groups = files.map(file => [file.slice(4, -3), file]);
  return { index: "src/index.ts", ...Object.fromEntries(groups) };
}

// `--mode library` builds the package. Storybook and the tests read this file too and bring their own build.
export default defineConfig(({ mode }) => mode !== "library" ? {} : {
  build: {
    lib: { entry: entries(), formats: ["es"], fileName: (_, name) => name + ".js", cssFileName: "style" },
    rollupOptions: { external: [/^react(?:-dom)?(?:\/|$)/, "@daoris/documents"] },
  },
});
