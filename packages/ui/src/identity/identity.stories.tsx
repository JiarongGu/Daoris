import type { Meta } from "@storybook/react-vite";
import { AccessProvider, IdentitySwitcher } from "./index.ts";
import { useHost, type Host } from "./demo/host.ts";
import { Accounts as AccountsPage, Connectors as ConnectorsPage, Devices as DevicesPage, FirstRun, Login, PairDialog, People as PeoplePage, Upkeep as UpkeepPage } from "./demo/Pages.tsx";
import { StateGallery } from "./demo/States.tsx";
import type { ReactNode } from "react";
import "./demo/demo.css";

export default {
  title: "组织/账户与接入", id: "identity",
  decorators: [(Story) => <AccessProvider><div className="du-identity-demo"><Story /></div></AccessProvider>],
} satisfies Meta;

/** 人物、厂家、密钥全是编的，只活在这一页里。 */
function Window({ page }: { page: (host: Host) => ReactNode }) {
  const host = useHost(false), { world } = host;
  return (
    <div className="du-identity-demo-window" key={host.round}>
      <nav aria-label="窗口侧栏"><IdentitySwitcher identities={world.identities} current={world.current} invitations={world.invitations} onSwitch={host.identity.onSwitch} onVerify={host.identity.onVerify} onAccept={host.identity.onAccept} onManage={host.identity.onManage} onAdd={host.identity.onAdd} onSignOut={host.identity.onSignOut} /></nav>
      <main>{page(host)}</main>
      <Login host={host} />
      <PairDialog host={host} />
    </div>
  );
}

export const Start = { name: "首次开始", render: () => <Window page={(host) => <FirstRun host={host} onEnter={() => {}} />} /> };
export const People = { name: "身份与组织", render: () => <Window page={(host) => <PeoplePage host={host} />} /> };
export const Accounts = { name: "账号与密钥", render: () => <Window page={(host) => <AccountsPage host={host} />} /> };
export const Connectors = { name: "连接器与授权", render: () => <Window page={(host) => <ConnectorsPage host={host} />} /> };
export const Devices = { name: "设备", render: () => <Window page={(host) => <DevicesPage host={host} />} /> };
export const Upkeep = { name: "断开与记录", render: () => <Window page={(host) => <UpkeepPage host={host} />} /> };
export const States = { name: "各种处境", render: () => <StateGallery /> };
