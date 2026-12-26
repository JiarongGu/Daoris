import { useState } from "react";
import { MergeConflict } from "../diff/MergeConflict.tsx";
import { CodeView } from "../code/CodeView.tsx";
import { mergeText } from "./samples.ts";
import { Button } from "../../foundation/Button.tsx";
import { later, Stage, Toggle, useReport, useSize } from "./Kit.tsx";

const scenes = [["conflicts", "三处冲突"], ["clean", "没有冲突"]] as const;

export function Merging() {
  const size = useSize();
  const report = useReport();
  const [scene, setScene] = useState<(typeof scenes)[number][0]>("conflicts");
  const [locked, setLocked] = useState(false);
  const [done, setDone] = useState<string | null>(null);
  return (
    <Stage
      scenes={scenes} scene={scene} onScene={setScene}
      note={scene === "conflicts" ? "1 留当前的，2 留对方的，3 两边都留，N、P 换一处；也可以自己写。全选完才能完成。" : undefined}
      tools={scene === "conflicts" && <Toggle on={locked} onChange={setLocked}>让保存失败</Toggle>}
    >
      {scene === "clean" ? <MergeConflict value={"export const theme = \"paper\";\n"} path="src/settings/settings.ts" size={size} />
        : done !== null ? (
          <CodeView
            value={done} path="src/settings/settings.ts" size={size}
            notice={<><span>已经合好，冲突标记都去掉了</span><Button size="xs" variant="ghost" onClick={() => setDone(null)}>重新来过</Button></>}
          />
        ) : (
          <MergeConflict
            value={mergeText} path="src/settings/settings.ts" size={size} onChoicesChange={(choices) => report(`已选 ${Object.values(choices).filter((choice) => choice !== undefined).length} 处`)}
            onResolve={async (text) => {
              await later(700);
              if (locked) throw new Error("文件只读，没能写进去");
              setDone(text);
              report("冲突处理完，写回了文件");
            }}
          />
        )}
    </Stage>
  );
}
