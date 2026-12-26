// 阅读区标题右边留给内容的位置。内容自己带着一排动作时放到这里，正文上面不再另起一行，“更多”也只有一个。
import { createContext } from "react";
import type { MenuEntryList } from "../../navigation/overlay/Menu";

export interface ReaderSlot {
  /** 按钮放在哪里，做完说的那句放在哪里。还没挂上时是空的。 */
  actions: HTMLElement | null;
  said: HTMLElement | null;
  /** 这么宽最多直接露几个，其余收进“更多”。 */
  most: number | undefined;
  /** 接在“更多”最后的。 */
  more: MenuEntryList;
  /** 由内容自己给动作。阅读区让出它那一套，返回的函数把它们还回来。 */
  take: () => () => void;
}

export const ReaderSlot = createContext<ReaderSlot | null>(null);
