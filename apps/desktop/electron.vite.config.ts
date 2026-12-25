import { defineConfig } from "electron-vite";

// The three parts are found where electron-vite looks for them: src/main, src/preload and src/renderer/index.html.
export default defineConfig({ main: {}, preload: {}, renderer: {} });
