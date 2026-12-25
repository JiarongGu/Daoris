import { Area } from "../../foundation/input.tsx";
import { useEffect, useState } from "react";
import { Button } from "../../foundation/button.tsx";
import { CodeBlock, CodeGroup, CodeText } from "../code/CodeBlock.tsx";
import { InlineDiff } from "../diff/InlineDiff.tsx";
import { files, longFile, progressAfter, syncAfter } from "./samples.ts";
import { Part, Stage, useReport, useSize } from "./kit.tsx";

const written = syncAfter.slice(0, syncAfter.indexOf("async def push"));

/** 一小截一小截往外写，像模型在回答。 */
function useWriting(text: string) {
  const [length, setLength] = useState(0);
  const done = length >= text.length;
  useEffect(() => {
    if (done) return;
    const timer = window.setTimeout(() => setLength((before) => before + 3 + (before * 7) % 11), 34);
    return () => window.clearTimeout(timer);
  }, [length, done]);
  return { text: text.slice(0, length), done, restart: () => setLength(0) };
}

export function Blocks() {
  const size = useSize();
  const report = useReport();
  const writing = useWriting(written);
  const [tool, setTool] = useState("pnpm");
  const [before, setBefore] = useState("夜间模式会在日落之后自动打开。");
  const [after, setAfter] = useState("夜间模式会在日落前半小时自动打开，也可以手动切换。");
  return (
    <Stage fill={false} note="行文里的代码。短的直接看全，长的先收起，再长就在原地变成能滚动、能查找的阅读器。">
      <Part title="正在写" note="末尾有光标，写的时候不收起，也不跳动。">
        <CodeBlock
          value={writing.text} path="server/sync.py" size={size} streaming={!writing.done} onOpen={() => report("在旁边打开 server/sync.py")}
          actions={writing.done && <Button size="xs" variant="ghost" icon="refresh" onClick={writing.restart}>再写一遍</Button>}
        />
      </Part>
      <Part title="几种写法" note="左右方向键换。选过的那种由外面记着，别处同类的代码可以一起跟着换。">
        <CodeGroup
          label="安装方式" size={size} value={tool} onChange={(id) => { setTool(id); report(`改用 ${id}`); }}
          items={[
            { id: "pnpm", label: "pnpm", language: "shell", value: "pnpm add shelf\npnpm dev --port 5180" },
            { id: "npm", label: "npm", language: "shell", value: "npm install shelf\nnpm run dev -- --port 5180" },
            { id: "docker", label: "Docker", language: "dockerfile", value: "FROM node:24-alpine\nWORKDIR /app\nCOPY . .\nRUN corepack enable && pnpm install --frozen-lockfile\nEXPOSE 5180\nCMD [\"pnpm\", \"start\"]" },
          ]}
        />
      </Part>
      <Part title="要人看的几行" note="带行号，标出重点，其余照常。">
        <CodeBlock value={progressAfter.split("\n").slice(53, 74).join("\n")} language="ts" title="写失败之后" firstLine={54} lineNumbers highlights={[{ start: 61, end: 67 }]} size={size} />
      </Part>
      <Part title="长代码" note="先收起，展开后超过六百行会换成阅读器。">
        <CodeBlock value={files[1].value} path={files[1].path} size={size} collapseAfter={12} />
        <CodeBlock value={longFile(120)} path="src/shared/words.generated.ts" size={size} collapseAfter={8} />
      </Part>
      <Part title="一行与一句">
        <p>把 <CodeText value="const SAVE_DELAY = 400;" language="ts" /> 调小之后，快速翻页也不会丢进度。</p>
        <div className="du-developer-demo-pair">
          <label>原来<Area size="sm" minRows={2} value={before} onChange={setBefore} /></label>
          <label>现在<Area size="sm" minRows={2} value={after} onChange={setAfter} /></label>
        </div>
        <p className="du-developer-demo-sentence"><InlineDiff before={before} after={after} /></p>
      </Part>
      <Part title="没有内容、认不出的语言">
        <CodeBlock value="" language="json" size={size} />
        <CodeBlock value={"10 PRINT \"你好\"\n20 GOTO 10"} language="basic" size={size} />
      </Part>
    </Stage>
  );
}
