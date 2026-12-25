// Two designs share the desktop's document: the page's own controls and the independent components. The page styles by tag and by attribute, and the components
// use the same tags and some of the same attributes. So each of the page's sheets reaches down to the first element of a component and stops there. The
// components' own rules all begin with a `du-` class, so nothing has to be kept out in the other direction.
import type { ChildNode, Plugin } from "postcss";

/// Sheets that belong to the document rather than to a control: the values, and the ground everything stands on.
const shared = /\/(?:tokens|ground)\.css$/;
const components = /\/(?:packages\/ui|node_modules)\//;
// What a name finds from anywhere stays outside, where it always worked.
const named = new Set(["keyframes", "font-face", "property"]);


// A slot can hand a subtree back to the page, including another component further down.
export const reach = '(:root, [data-page-slot]) to ([class^="du-"], [class*=" du-"])';

export function apart(): Plugin {
  return {
    postcssPlugin: "daoris-apart",
    Once(root, { AtRule }) {
      const file = root.source?.input.file?.replaceAll("\\", "/") ?? "";
      if (shared.test(file) || components.test(file)) return;
      const inside = root.nodes.filter((node: ChildNode) => node.type !== "atrule" || !named.has(node.name));
      if (!inside.some(node => node.type !== "comment")) return;
      const scope = new AtRule({ name: "scope", params: reach });
      scope.append(...inside);
      root.append(scope);
    },
  };
}
