// Reads private keys (hex, one per line) on stdin; prints "<prv> <packed pub hex>" using circomlibjs, the iden3 reference.
import { buildEddsa, buildBabyjub } from "circomlibjs";
const e = await buildEddsa(), bj = await buildBabyjub();
let input = ""; for await (const c of process.stdin) input += c;
for (const prv of input.split(/\s+/).filter(Boolean))
  console.log(prv, Buffer.from(bj.packPoint(e.prv2pub(Buffer.from(prv, "hex")))).toString("hex"));
