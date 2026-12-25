import { defineWords, useTable } from "../foundation/words.tsx";

const chinese = {
  version: {
    all: (n: number) => `全部 ${n} 个版本`, changes: (added: number, removed: number) => `增加 ${added} 行，减少 ${removed} 行`, compareLatest: "和最新的比", comparePrevious: "和上一版比", duplicate: "另存成新的", earlier: "更早的版本",
    latest: "最新", name: "给这一版起名字", next: "后一版", none: "还没有版本", noneText: "每改一次，这里就多一版。", nowOf: (n: number, all: number) => `第 ${n} 版，共 ${all} 版`, number: (n: number) => `版本 ${n}`, previous: "前一版", published: "正在分享",
    rename: "改名字", restore: "恢复这一版", restoreHint: "会新建一版，现在的内容还在历史里", restoredFrom: (n: number) => `从版本 ${n} 恢复`, title: "版本历史", toLatest: "看最新的", viewingOld: (n: number, latest: number) => `正在看版本 ${n}，最新的是版本 ${latest}`,
    download: "下载这一版", pin: "一直留着", unpin: "不再一直留着", pinned: "一直留着", gone: "内容已清理", folded: (n: number) => `${n} 次自动保存`, choose: "选两版比较", choosing: (n: number): string => n === 0 ? "选两版来比" : n === 1 ? "再选一版" : "选好了", compare: "比一比", pick: (name: string) => `选${name}来比`, more: (name: string) => `${name}的更多动作`, failed: "没有取到版本", actionFailed: "没办成，再试一次",
  },
};
type FileWords = typeof chinese;

const english: FileWords = {
  version: {
    all: (n) => `All ${n} versions`, changes: (added, removed) => `${added} ${added === 1 ? "line" : "lines"} added, ${removed} removed`, compareLatest: "Compare with latest", comparePrevious: "Compare with previous", duplicate: "Save as a new one", earlier: "Earlier versions",
    latest: "Latest", name: "Name this version", next: "Next version", none: "No versions yet", noneText: "Every change adds one here.", nowOf: (n, all) => `Version ${n} of ${all}`, number: (n) => `Version ${n}`, previous: "Previous version", published: "Shared",
    rename: "Rename", restore: "Restore this version", restoreHint: "Adds a new version. The current one stays in history", restoredFrom: (n) => `Restored from version ${n}`, title: "Version history", toLatest: "Go to latest", viewingOld: (n, latest) => `Viewing version ${n}. The latest is version ${latest}`,
    download: "Download this version", pin: "Keep for good", unpin: "Stop keeping for good", pinned: "Kept for good", gone: "Content was cleared", folded: (n) => `${n} automatic saves`, choose: "Compare two", choosing: (n) => n === 0 ? "Pick two versions" : n === 1 ? "Pick one more" : "Ready", compare: "Compare", pick: (name) => `Pick ${name} to compare`, more: (name) => `More actions for ${name}`, failed: "The versions did not load", actionFailed: "That did not work. Try again.",
  },
};

export const fileWords = defineWords("files", chinese, english);
export const useFileWords = (): FileWords => useTable(fileWords);
