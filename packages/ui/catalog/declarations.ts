import { join } from "node:path";
import ts from "typescript";
import type { Plugin } from "vite";

interface Field {
  name: string;
  type: string;
  required: boolean;
  note: string;
}
interface Entry {
  component: boolean;
  signature: string;
  note: string;
  fields: Field[];
}

// Collect the public value signatures from the same barrels consumers import. No TypeScript runtime in the browser.
function describe() {
  const library = join(import.meta.dirname, ".."), entry = join(library, "src/index.ts");
  const config = ts.readConfigFile(join(library, "tsconfig.json"), ts.sys.readFile);
  const { options } = ts.parseJsonConfigFileContent(config.config, ts.sys, library);
  const program = ts.createProgram([entry], options);
  const checker = program.getTypeChecker();
  const root = program.getSourceFile(entry);
  const result: Record<string, Record<string, Entry>> = {};
  if (!root) return result;
  const note = (symbol: ts.Symbol) => ts.displayPartsToString(symbol.getDocumentationComment(checker));
  const target = (s: ts.Symbol) => s.flags & ts.SymbolFlags.Alias ? checker.getAliasedSymbol(s) : s;
  const mod = checker.getSymbolAtLocation(root);
  if (!mod) return result;
  for (const ns of checker.getExportsOfModule(mod)) {
    const members = result[ns.name] = {} as Record<string, Entry>;
    for (const exported of checker.getExportsOfModule(target(ns))) {
      const symbol = target(exported);
      if (!symbol.valueDeclaration) continue;
      const location = symbol.valueDeclaration;
      const type = checker.getTypeOfSymbolAtLocation(symbol, location);
      const fn = type.getCallSignatures()[0];
      const flags = ts.TypeFormatFlags.NoTruncation;
      const signature = fn ? checker.signatureToString(fn, location, flags) : checker.typeToString(type, location);
      const resultType = fn?.getReturnType();
      const variants = resultType?.isUnion() ? resultType.types : [resultType];
      const component = /^[A-Z]/.test(exported.name) && variants.some(part =>
        ["Element", "ReactElement", "ReactPortal"].includes(part?.getSymbol()?.name ?? ""));
      const fields: Field[] = [];
      const first = fn?.parameters[0];
      if (first && component) {
        const props = checker.getTypeOfSymbolAtLocation(first, location);
        const known = new Set<string>();
        for (const branch of props.isUnion() ? props.types : [props]) {
          for (const prop of branch.getProperties()) {
            const source = prop.declarations?.[0]?.getSourceFile();
            if (!source || program.isSourceFileFromExternalLibrary(source)) continue;
            const type = checker.typeToString(checker.getTypeOfSymbolAtLocation(prop, location), location);
            const key = prop.name + ":" + type;
            if (known.has(key)) continue;
            known.add(key);
            const required = !(prop.flags & ts.SymbolFlags.Optional) && !!props.getProperty(prop.name);
            fields.push({ name: prop.name, required, type, note: note(prop) });
          }
        }
      }
      members[exported.name] = { component, signature, note: note(symbol), fields };
    }
  }
  return result;
}

export function declarations(): Plugin {
  const id = "virtual:daoris-declarations";
  return {
    name: "daoris-component-signatures",
    resolveId: name => name === id ? "\0" + id : null,
    load: name => name === "\0" + id ? "export default " + JSON.stringify(describe()) : null,
    handleHotUpdate({ file, server, modules }) {
      if (!/[/\\]src[/\\].*\.tsx?$/.test(file)) return;
      const signatures = server.moduleGraph.getModuleById("\0" + id);
      if (signatures) return [...modules, signatures];
    },
  };
}
