import { Heading, Text } from "../foundation/index.ts";
import { TabList, TabPanel, Tabs } from "../navigation/index.ts";
import { Desk } from "./demo/Desk.tsx";
import { Kinds } from "./demo/Kinds.tsx";
import { Workshop } from "./demo/Workshop.tsx";
import "./demo/demo.css";

export default function Demo() {
  return (
    <div className="du-displays-demo">
      <header>
        <Heading level={1} size="2xl" display>扩展面板</Heading>
        <Text as="p" tone="subtle">来源给内容，宿主给画法，组件负责把它们稳稳地放在界面上。</Text>
      </header>
      <Tabs defaultValue="desk">
        <TabList label="示例" items={[{ id: "desk", label: "实时面板" }, { id: "kinds", label: "常见的块" }, { id: "workshop", label: "自定义与出错" }]} />
        <TabPanel id="desk" keep><Desk /></TabPanel>
        <TabPanel id="kinds" keep><Kinds /></TabPanel>
        <TabPanel id="workshop" keep><Workshop /></TabPanel>
      </Tabs>
    </div>
  );
}
