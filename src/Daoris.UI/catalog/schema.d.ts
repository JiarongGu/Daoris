declare module "virtual:daoris-declarations" {
  type Field = { name: string; type: string; required: boolean; note: string };
  type Signature = { component: boolean; signature: string; note: string; fields: Field[] };
  const declarations: Record<string, Record<string, Signature>>;
  export default declarations;
}
