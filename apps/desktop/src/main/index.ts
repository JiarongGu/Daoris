import { mkdirSync, readFileSync, writeFileSync } from "node:fs";
import { join, resolve } from "node:path";
import { app, BrowserWindow, dialog, ipcMain, Menu, screen, shell, type IpcMainEvent, type Rectangle } from "electron";
import type { Edit } from "../bridge.ts";
import { Host } from "./host.ts";

// Everything is kept in one folder: what Electron keeps for the page, and what the host has in a folder of its own inside.
const given = app.commandLine.getSwitchValue("data");
if (given) app.setPath("userData", resolve(given));
else if (!app.isPackaged) app.setPath("userData", join(app.getPath("appData"), "Daoris Dev"));
const kept = app.getPath("userData"), places = join(kept, "window.json");

/** The height of the page's own title bar, which the system draws its buttons into. */
const CAPTION = 39;

type Place = Partial<Rectangle> & { full?: boolean };
/** Where the window was, if there is still a screen there. */
function lastPlace(): Place {
  try {
    const place: Rectangle & { full: boolean } = JSON.parse(readFileSync(places, "utf8")), { workArea } = screen.getDisplayMatching(place);
    const there = place.x < workArea.x + workArea.width - 80 && place.x + place.width > workArea.x + 80 && place.y >= workArea.y - 8 && place.y < workArea.y + workArea.height - 40;
    return there ? place : { width: place.width, height: place.height, full: place.full };
  } catch { return {}; }
}

let window: BrowserWindow | undefined, host: Host | undefined;
/** Opened again while the last one was still saving. */
let again = false;

const tell = (channel: string, ...given: unknown[]) => { if (window && !window.isDestroyed()) window.webContents.send(channel, ...given); };

function openWindow() {
  const { full, ...place } = lastPlace();
  // The page runs apart from Node, as Electron does by default: isolated, in the sandbox. It reaches this process only by what the preload hands it.
  const own = window = new BrowserWindow({
    width: 1180, height: 780, ...place, minWidth: 460, minHeight: 420, show: false,
    ...process.platform === "darwin" ? { titleBarStyle: "hiddenInset" } : { titleBarStyle: "hidden", titleBarOverlay: { height: CAPTION } },
    webPreferences: { preload: join(__dirname, "../preload/index.js") },
  });
  own.once("ready-to-show", () => { if (full) own.maximize(); own.show(); });
  own.on("close", () => writeFileSync(places, JSON.stringify({ ...own.getNormalBounds(), full: own.isMaximized() })));
  own.on("closed", () => { window = undefined; });
  // The web belongs in the person's browser, and the window shows nothing but its own page.
  own.webContents.setWindowOpenHandler(({ url }) => {
    if (/^(https?|mailto):/.test(url)) void shell.openExternal(url);
    return { action: "deny" };
  });
  own.webContents.on("will-navigate", (event, url) => { if (url !== own.webContents.getURL()) event.preventDefault(); });
  // electron-vite names its dev server here. A built window reads its own files.
  if (process.env.ELECTRON_RENDERER_URL) void own.loadURL(process.env.ELECTRON_RENDERER_URL);
  else void own.loadFile(join(__dirname, "../renderer/index.html"));
}

function show() {
  if (!window) return;
  if (window.isMinimized()) window.restore();
  window.show();
  window.focus();
}

/** The host is not Electron's: that carries an older Node. A packaged window has the one it was packed with. */
function startHost() {
  const beside = app.isPackaged ? join(process.resourcesPath, "host") : join(app.getAppPath(), "../host/dist"), data = join(kept, "host");
  mkdirSync(data, { recursive: true });
  host = new Host({
    node: app.isPackaged ? join(beside, process.platform === "win32" ? "node.exe" : "node") : process.env.npm_node_execpath ?? "node",
    entry: join(beside, "main.js"), data,
    onNotice: (name, params) => tell("host.notice", name, params),
    onState: state => tell("host.state", state),
  });
}

ipcMain.handle("host.call", (_, name: string, params: object) => host!.call(name, params).then(value => ({ value }), (error: Error) => ({ error: error.message })));
ipcMain.handle("host.state", () => host!.state);
ipcMain.handle("host.restart", () => host!.restart());
ipcMain.on("window.show", show);
ipcMain.on("window.edit", ({ sender }, what: Edit) => sender[what]());
ipcMain.on("window.paint", ({ sender }: IpcMainEvent, { ground, ink }: { ground: string; ink: string }) => {
  const own = BrowserWindow.fromWebContents(sender);
  own?.setBackgroundColor(ground);
  // The page shows through behind the buttons, so they darken with it under a dialog.
  if (process.platform !== "darwin") own?.setTitleBarOverlay({ color: "#00000000", symbolColor: ink, height: CAPTION });
});
ipcMain.handle("folder.choose", async () => (await dialog.showOpenDialog(window!, { properties: ["openDirectory", "createDirectory"] })).filePaths[0]);
/** What the system would run instead of showing it. Agents write such files too, so one is only pointed out in its folder. */
const RUNS = /\.(com|exe|scr|pif|cpl|msi|bat|cmd|ps1|vbs|vbe|jse?|wsf|wsh|hta|msc|reg|jar|lnk|url|appref-ms)[. ]*$/i;
ipcMain.handle("path.open", async (_, path: string) => {
  if (RUNS.test(path)) return shell.showItemInFolder(resolve(path));
  const why = await shell.openPath(resolve(path));
  if (why) throw new Error(why);
});
ipcMain.on("path.reveal", (_, path: string) => shell.showItemInFolder(resolve(path)));

if (!app.requestSingleInstanceLock()) app.quit();
else {
  app.setAppUserModelId("app.daoris.desktop");
  // The menus are the page's own. Without this Alt would still open the system's.
  if (process.platform !== "darwin") Menu.setApplicationMenu(null);
  app.on("second-instance", () => { if (window) show(); else again = true; });
  app.on("window-all-closed", () => app.quit());
  app.on("will-quit", event => {
    if (!host) return;
    event.preventDefault();
    const leaving = host;
    host = undefined;
    void leaving.close().then(() => { if (again) app.relaunch(); app.quit(); });
  });
  void app.whenReady().then(() => { startHost(); openWindow(); });
}
