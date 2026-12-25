import { toTime } from "../../foundation/format.ts";
import type { ArtifactVersion, When } from "../types.ts";

/** relativeTime：一周之内说“多久以前”，再早就写日期。clock：秒数写成 3:07 或 1:02:09。 */
export { agoTime as relativeTime, formatBytes, formatClock as clock, fullTime } from "../../foundation/format.ts";
export { moveItem as moved } from "../../foundation/utils.ts";

export const toDate = (when: When): Date => new Date(toTime(when));

/* ---------- 版本 ---------- */

export const versionNumber = (versions: readonly ArtifactVersion[], version: ArtifactVersion): number =>
  version.number ?? versions.indexOf(version) + 1;

export interface VersionSpot {
  version: ArtifactVersion | undefined;
  index: number;
  number: number;
  latest: boolean;
  previous: ArtifactVersion | undefined;
  next: ArtifactVersion | undefined;
}

/** 找到正在看的那一版。没指定或已经不在了，就是最新的一版。 */
export function findVersion(versions: readonly ArtifactVersion[], id: string | undefined): VersionSpot {
  const found = id === undefined ? -1 : versions.findIndex((version) => version.id === id);
  const index = found < 0 ? versions.length - 1 : found;
  const version = versions[index];
  return {
    version, index,
    number: version ? versionNumber(versions, version) : 0,
    latest: index === versions.length - 1,
    previous: versions[index - 1],
    next: versions[index + 1],
  };
}

/** 文件名里不能出现的字符换成空格，首尾的点和空白去掉。 */
export const safeFileName = (name: string): string =>
  name.replace(/[<>:"/\\|?*\u0000-\u001f]/gu, " ").replace(/\s+/gu, " ").replace(/^[\s.]+|[\s.]+$/gu, "").slice(0, 120);

/** 从地址里取主机名；不是地址就原样返回。 */
export function hostOf(address: string): string {
  try { return new URL(address).host || address; } catch { return address; }
}
