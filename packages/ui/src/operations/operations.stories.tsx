import type { Meta } from "@storybook/react-vite";
import { ToastProvider } from "../foundation/toast.tsx";
import { OperationsProvider } from "./index.ts";
import { LiveCenter } from "./demo/center.tsx";
import { useHost } from "./demo/host.ts";
import { StateGallery } from "./demo/states.tsx";
import "./demo/demo.css";

export default {
  title: "组织/运行与调度", id: "operations",
  decorators: [(Story) => <OperationsProvider><ToastProvider><div className="du-operations-demo"><Story /></div></ToastProvider></OperationsProvider>],
} satisfies Meta;

const Living = () => <div className="du-operations-demo-window"><LiveCenter host={useHost(false)} /></div>;

export const Center = { name: "调度台", render: () => <Living /> };
export const States = { name: "各种处境", render: () => <div className="du-operations-demo-gallery"><StateGallery /></div> };
