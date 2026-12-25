import { defineWords, useTable } from "../../foundation/words.tsx";
import { contextEnglish } from "../window/english.ts";
import * as continuity from "../continuity/words.ts";
import * as instructions from "../instructions/words.ts";
import * as knowledge from "../knowledge/words.ts";
import * as memory from "../memory/words.ts";
import * as projects from "../projects/words.ts";
import * as rail from "../rail/words.ts";
import * as research from "../research/words.ts";
import * as contextWindow from "../window/words.ts";
import * as shared from "./common.ts";

/** 组件自己会说的话，按组件分组。需要数字和名字的写成函数，语序由各语言自己决定。 */
const contextChinese = { ...shared, ...rail, ...projects, ...instructions, ...knowledge, ...contextWindow, ...memory, ...continuity, ...research };
export type ContextWords = typeof contextChinese;

export const contextWords = defineWords<ContextWords>("context", contextChinese, contextEnglish as ContextWords);
export const useContextWords = (): ContextWords => useTable(contextWords);
