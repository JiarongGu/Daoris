import { contextBridge, ipcRenderer, type IpcRendererEvent } from "electron";
import type { Bridge } from "../bridge.ts";

const follow = (channel: string, hear: (...given: any[]) => void) => {
  const heard = (_: IpcRendererEvent, ...given: unknown[]) => hear(...given);
  ipcRenderer.on(channel, heard);
  return () => { ipcRenderer.off(channel, heard); };
};

const bridge: Bridge = {
  platform: process.platform,
  host: {
    async call(name, ...params) {
      // Electron puts words of its own before those of an error that is thrown over there.
      const { value, error } = await ipcRenderer.invoke("host.call", name, params[0] ?? {});
      if (error !== undefined) throw new Error(error);
      return value;
    },
    onNotice: hear => follow("host.notice", hear),
    state: () => ipcRenderer.invoke("host.state"),
    onState: hear => follow("host.state", hear),
    restart: () => ipcRenderer.invoke("host.restart"),
  },
  window: {
    paint: colours => ipcRenderer.send("window.paint", colours),
    show: () => ipcRenderer.send("window.show"),
    edit: what => ipcRenderer.send("window.edit", what),
  },
  chooseFolder: () => ipcRenderer.invoke("folder.choose"),
  open: path => ipcRenderer.invoke("path.open", path),
  reveal: path => ipcRenderer.send("path.reveal", path),
};

contextBridge.exposeInMainWorld("daoris", bridge);
