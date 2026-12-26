// The type check: all that tsc says, and one thing it does not. An object written in place may hold no property its type does not know, but
// tsc asks that only while the object is fresh. One made in a callback, as in `entries={list.map(one => ({ id, label, hint }))}`, or kept in a
// variable first, passes with a name nobody reads, and what it said is lost without a word.
//   node check-types.ts [file...] : the whole library, or these files alone
import { relative } from "node:path";
import ts from "typescript";

const root = import.meta.dirname, config = ts.parseJsonConfigFileContent(ts.readConfigFile(root + "/tsconfig.json", ts.sys.readFile).config, ts.sys, root);
const named = process.argv.slice(2).map(file => ts.sys.resolvePath(file)), files = named.length ? named : config.fileNames;
const program = ts.createProgram(files, { ...config.options, noEmit: true }), found = ts.getPreEmitDiagnostics(program), checker = program.getTypeChecker();
const said = new Set<string>();
const tell = (node: ts.Node, text: string) => {
  const file = node.getSourceFile(), { line, character } = file.getLineAndCharacterOfPosition(node.getStart());
  said.add(`${relative(root, file.fileName).replaceAll("\\", "/")}(${line + 1},${character + 1}): error ${text}`);
};

/** What stands in a list or a union, one by one. */
const each = (type: ts.Type, seen = new Set<ts.Type>()): ts.Type[] => {
  if (seen.has(type)) return [];
  seen.add(type);
  const inner = type.isUnion() ? type.types : checker.isArrayType(type) || checker.isTupleType(type) ? checker.getTypeArguments(type as ts.TypeReference) : undefined;
  return inner ? inner.flatMap(one => each(one, seen)) : [type];
};
/** The parts of a type that were written as an object, not declared by a name. */
const written = (type: ts.Type): ts.Type[] => type.isIntersection() ? type.types.flatMap(written) : (type.symbol?.flags ?? 0) & ts.SymbolFlags.ObjectLiteral ? [type] : [];
const open = (type: ts.Type) => !!(type.flags & ts.TypeFlags.TypeParameter) || checker.getIndexInfosOfType(type).length > 0 || type.getProperties().length === 0 || type.getCallSignatures().length > 0
  || type.getProperties().some(({ name }) => name.startsWith("__@iterator"));

/** Holds what an expression gives to the type it is given to. `near`: only what is written in the expression itself. */
function hold(given: ts.Expression, near: boolean): void {
  const target = checker.getContextualType(given);
  if (!target || target.flags & (ts.TypeFlags.Any | ts.TypeFlags.Unknown | ts.TypeFlags.TypeParameter)) return;
  const wanted = each(target).filter(type => type.flags & ts.TypeFlags.Object || type.isIntersection());
  // A target that was itself worked out from what is given says nothing about it.
  if (!wanted.length || wanted.some(type => open(type) || written(type).length > 0)) return;
  const known = new Set(wanted.flatMap(type => type.getProperties().map(({ name }) => name)));
  for (const type of each(checker.getTypeAtLocation(given)).flatMap(written)) for (const { name, declarations } of type.getProperties()) {
    const at = declarations?.[0];
    if (known.has(name) || name.includes("-") || !at || !ts.isObjectLiteralExpression(at.parent)) continue;
    if (near && !(at.getSourceFile() === given.getSourceFile() && at.pos >= given.pos && at.end <= given.end)) continue;
    tell(at, `'${name}' does not exist in ${checker.typeToString(wanted[0]!)}`);
  }
}

for (const source of program.getSourceFiles()) {
  if (source.isDeclarationFile || !source.fileName.startsWith(root.replaceAll("\\", "/") + "/") || named.length && !named.some(file => file.replaceAll("\\", "/") === source.fileName)) continue;
  (function walk(node: ts.Node): void {
    if (ts.isJsxAttribute(node)) { if (node.initializer && ts.isJsxExpression(node.initializer) && node.initializer.expression) hold(node.initializer.expression, false); }
    else if (ts.isCallExpression(node)) for (const given of node.arguments) hold(given, true);
    else if (ts.isPropertyAssignment(node) || ts.isVariableDeclaration(node) && node.type && node.initializer) hold(node.initializer!, false);
    else if (ts.isReturnStatement(node) && node.expression) hold(node.expression, true);
    else if (ts.isArrowFunction(node) && !ts.isBlock(node.body)) hold(node.body, true);
    ts.forEachChild(node, walk);
  })(source);
}

if (found.length) console.log(ts.formatDiagnostics(found, { getCanonicalFileName: name => name, getCurrentDirectory: () => root, getNewLine: () => "\n" }));
if (said.size) console.log([...said].sort().join("\n"));
process.exitCode = found.length || said.size ? 1 : 0;
