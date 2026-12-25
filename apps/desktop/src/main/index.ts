import { join } from "node:path";
import { app, BrowserWindow, nativeTheme, shell } from "electron";

// The page runs apart from Node, as Electron does by default: isolated, in the sandbox. It reaches this process only by what the preload hands it.
function openWindow() {
  const window = new BrowserWindow({
    width: 1280, height: 840, minWidth: 720, minHeight: 480, show: false, autoHideMenuBar: true,
    backgroundColor: nativeTheme.shouldUseDarkColors ? "#17181b" : "#f7f8fa",
    webPreferences: { preload: join(__dirname, "../preload/index.js") },
  });
  window.once("ready-to-show", () => window.show());
  // The page may open its own address in a second window. The web belongs in the person's browser.
  window.webContents.setWindowOpenHandler(({ url }) => {
    if (new URL(url).origin === new URL(window.webContents.getURL()).origin) return { action: "allow" };
    if (/^https?:/.test(url)) void shell.openExternal(url);
    return { action: "deny" };
  });
  // electron-vite names its dev server here. A built window reads its own files.
  if (process.env.ELECTRON_RENDERER_URL) void window.loadURL(process.env.ELECTRON_RENDERER_URL);
  else void window.loadFile(join(__dirname, "../renderer/index.html"));
}

app.on("window-all-closed", () => { if (process.platform !== "darwin") app.quit(); });
app.on("activate", () => { if (BrowserWindow.getAllWindows().length === 0) openWindow(); });
void app.whenReady().then(openWindow);
