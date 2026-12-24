import ts from "typescript";

// Writes the package's declarations, into the folder given or `dist`. The source names a neighbour as `./x.ts`, as `./x` or as its folder. A consumer that
// resolves as Node does needs the built file's name, or the types behind it are silently missing. The sheets are one `style.css`, which the consumer imports.
const parsed = ts.getParsedCommandLineOfConfigFile("tsconfig.lib.json", ts.sys.args[0] ? { outDir: ts.sys.args[0] } : {},
  { ...ts.sys, onUnRecoverableConfigFileDiagnostic: fault => { throw new Error(ts.flattenDiagnosticMessageText(fault.messageText, "\n")); } })!;

function built(from: string, name: string): string {
  if (!name.startsWith(".")) return name;
  const file = ts.resolveModuleName(name, from, parsed.options, ts.sys).resolvedModule?.resolvedFileName;
  if (!file) throw new Error(from + " names " + name + ", which is not there.");
  const bare = name.replace(/\.tsx?$/, "");
  return bare + (/\/index\.tsx?$/.test(file) && !/(?:^|\/)index$/.test(bare) ? "/index" : "") + ".js";
}

const neighbours: ts.TransformerFactory<ts.SourceFile | ts.Bundle> = context => file => {
  if (ts.isBundle(file)) return file;
  const make = context.factory, literal = (node: ts.StringLiteral) => make.createStringLiteral(built(file.fileName, node.text));
  const visit = (node: ts.Node): ts.Node | undefined => {
    if (ts.isImportDeclaration(node) && ts.isStringLiteral(node.moduleSpecifier))
      return node.moduleSpecifier.text.endsWith(".css") ? undefined
        : make.updateImportDeclaration(node, node.modifiers, node.importClause, literal(node.moduleSpecifier), node.attributes);
    if (ts.isExportDeclaration(node) && node.moduleSpecifier && ts.isStringLiteral(node.moduleSpecifier))
      return make.updateExportDeclaration(node, node.modifiers, node.isTypeOnly, node.exportClause, literal(node.moduleSpecifier), node.attributes);
    const inner = ts.visitEachChild(node, visit, context);
    return ts.isImportTypeNode(inner) && ts.isLiteralTypeNode(inner.argument) && ts.isStringLiteral(inner.argument.literal)
      ? make.updateImportTypeNode(inner, make.updateLiteralTypeNode(inner.argument, literal(inner.argument.literal)), inner.attributes, inner.qualifier, inner.typeArguments, inner.isTypeOf)
      : inner;
  };
  return ts.visitEachChild(file, visit, context);
};

const program = ts.createProgram(parsed.fileNames, parsed.options);
const faults = [...ts.getPreEmitDiagnostics(program)];
if (!faults.length) faults.push(...program.emit(undefined, undefined, undefined, true, { afterDeclarations: [neighbours] }).diagnostics);
if (faults.length) {
  ts.sys.write(ts.formatDiagnostics(faults, { getCurrentDirectory: ts.sys.getCurrentDirectory, getCanonicalFileName: name => name, getNewLine: () => "\n" }));
  ts.sys.exit(1);
}
