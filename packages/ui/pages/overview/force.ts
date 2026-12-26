// 让一格里的东西停在悬停、按下、有焦点的样子：把样式表里带这几种情形的规则各抄一份，改成认格子上的记号。
const states: [RegExp, string][] = [
  [/:hover/g, "hover"], [/:active/g, "active"], [/:focus-visible|:focus-within|:focus(?![-\w])/g, "focus"],
];
const done = new WeakSet<CSSStyleSheet>();

function copy(list: CSSStyleSheet | CSSGroupingRule): void {
  for (let at = list.cssRules.length - 1; at >= 0; at--) {
    const rule = list.cssRules[at]!;
    if (rule instanceof CSSStyleRule) {
      const selector = states.reduce((text, [state, name]) => text.replace(state, `:is([data-force~="${name}"] *)`), rule.selectorText);
      if (selector !== rule.selectorText) list.insertRule(`${selector} { ${rule.style.cssText} }`, at + 1);
    } else if (rule instanceof CSSGroupingRule) copy(rule);
  }
}

export function forceStates(): void {
  for (const sheet of document.styleSheets) if (!done.has(sheet)) { done.add(sheet); copy(sheet); }
}
