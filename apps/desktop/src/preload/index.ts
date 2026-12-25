import { contextBridge } from "electron";

// All the page can reach of the machine. A new door is added here, by name, and answered in the main process.
contextBridge.exposeInMainWorld("daoris", { platform: process.platform });
