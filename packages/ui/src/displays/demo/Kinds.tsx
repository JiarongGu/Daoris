/* 二十七种常见的块，每种下面写着用了哪个组件。 */
import { useState } from "react";
import { DataTree } from "../../data/index.ts";
import { Card, Disclosure, Text, Truncate } from "../../foundation/index.ts";
import { TabStrip } from "../../navigation/index.ts";
import { DisplayBlocks, DisplayProvider } from "../index.ts";
import { placeName, samples } from "./scene.ts";
import { standard } from "./standard.tsx";

const groups = ["全部", ...new Set(samples.map((sample) => sample.group))];

export function Kinds() {
  const [group, setGroup] = useState("全部");
  const [went, setWent] = useState<string>();
  const shown = samples.filter((sample) => group === "全部" || sample.group === group);
  return (
    <DisplayProvider renderers={standard} onVisit={({ to, outside }) => { setWent(outside ? `在浏览器里打开 ${to}` : `去“${placeName(to)}”`); return true; }}>
      <div className="du-displays-demo-tools">
        <TabStrip label="分类" variant="soft" value={group} onValueChange={setGroup} items={groups.map((name) => ({ id: name, label: name }))} />
        <Text size="sm" tone="subtle" role="status">{went ? `收到事件：${went}` : `${shown.length} 种`}</Text>
      </div>
      <div className="du-displays-demo-kinds">
        {shown.map(({ name, by, block }) => (
          <Card key={name} size="sm" title={name} description={<Truncate>{by}</Truncate>}
            footer={<Disclosure title="来源给的数据" lazy className="du-displays-demo-data"><DataTree label={`${name}的数据`} value={block} depth={3} search={false} height={220} /></Disclosure>}>
            <DisplayBlocks blocks={[block]} />
          </Card>
        ))}
      </div>
    </DisplayProvider>
  );
}
