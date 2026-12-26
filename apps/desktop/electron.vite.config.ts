import { defineConfig } from "electron-vite";

// The three parts are found where electron-vite looks for them: src/main, src/preload and src/renderer/index.html.
// What the page takes from refs/ stands beside a tsconfig that wants packages of theirs. Said here in full, none is looked for.
const tsconfigRaw = JSON.stringify({ compilerOptions: { jsx: "react-jsx", target: "ESNext" } });
export default defineConfig({ main: {}, preload: {}, renderer: { esbuild: { tsconfigRaw } } });
