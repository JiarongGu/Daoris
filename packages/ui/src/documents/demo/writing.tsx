import { Area } from "../../foundation/input.tsx";
import { useEffect, useState } from "react";
import { Button } from "../../foundation/button.tsx";
import { Markdown } from "../index.ts";
import { sources } from "./data.ts";
import { Toggle, useReport } from "./kit.tsx";

const sample = `### 租金这一项怎么看

老店续租之后，房租会占到流水的 **25.3%**。资料里的分界线是一成半[@rent]，所以只看这一项，*搬走更稳妥*。

| 铺面 | 月租 | 占流水 |
| --- | ---: | ---: |
| 老店 | ¥29,900 | 25.3% |
| 老粮站 | ¥18,600 | 13.1% |

还有两件事要先确认：

1. 检测报告里，东墙的裂缝要不要加固；
2. 装卸口的坡道能不能做到 1:12。

~~~ts
const share = (rent: number, sales: number) => rent / sales;
share(18_600, 142_000); // 0.131
~~~

> [!TIP]
> 按下 <kbd>Ctrl</kbd> <kbd>F</kbd>，可以在上面的长文里查“占流水”。

想看算法，见 https://example.com/rent。这个网址后面的句号不会被算进去。`;

/** 左边写，右边看。也可以让它像模型回答那样一点点长出来。 */
export function Writing() {
  const report = useReport();
  const [text, setText] = useState(sample);
  const [shown, setShown] = useState<number>();
  const [breaks, setBreaks] = useState(false);
  const running = shown !== undefined && shown < text.length;
  useEffect(() => {
    if (!running) return;
    const timer = setTimeout(() => setShown((at = 0) => at + 2 + (at % 5)), 34);
    return () => clearTimeout(timer);
  }, [running, shown]);
  return (
    <>
      <div className="du-documents-demo-line">
        <Button size="xs" icon={running ? "stop" : "play"} onClick={() => setShown(running ? undefined : 0)}>{running ? "停下" : "一点点写出来"}</Button>
        <Toggle checked={breaks} onChange={setBreaks}>单个换行也另起一行</Toggle>
        <span>没写完的加粗、代码和表格先按写完的样子显示，记号不会闪。</span>
      </div>
      <div className="du-documents-demo-split">
        <Area mono maxRows={40} value={text} aria-label="Markdown 原文" spellCheck={false} onChange={(next) => { setShown(undefined); setText(next); }} />
        <div>
          <Markdown text={running ? text.slice(0, shown) : text} streaming={running} breaks={breaks} sources={sources} measure="full" onOpenLink={(href, event) => { event.preventDefault(); report(`打开链接 ${href}`); }} />
        </div>
      </div>
    </>
  );
}
