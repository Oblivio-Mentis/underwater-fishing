// Decode geometry in its original glTF axes. Install meshoptimizer next to the invoking folder.
import { readFile, writeFile } from "node:fs/promises";
import { createRequire } from "node:module";
import path from "node:path";
import { pathToFileURL } from "node:url";
const require = createRequire(path.resolve("package.json"));
const modulePath = require.resolve("meshoptimizer/decoder");
const { MeshoptDecoder } = await import(pathToFileURL(modulePath));
const [input, output] = process.argv.slice(2);
if (!output) throw new Error("Expected input.glb and output.obj");
await MeshoptDecoder.ready;
const file = await readFile(input);
const jsonLength = file.readUInt32LE(12);
const doc = JSON.parse(file.subarray(20, 20 + jsonLength).toString());
const binary = file.subarray(28 + jsonLength);
function accessor(index) {
    const field = doc.accessors[index];
    const e = doc.bufferViews[field.bufferView].extensions.EXT_meshopt_compression;
    const view = new Uint8Array(e.count * e.byteStride);
    MeshoptDecoder.decodeGltfBuffer(view, e.count, e.byteStride, binary.subarray(e.byteOffset, e.byteOffset + e.byteLength), e.mode, e.filter);
    return { field, bytes: Buffer.from(view), stride: e.byteStride };
}
const mesh = doc.meshes[0].primitives[0];
const pos = accessor(mesh.attributes.POSITION), ix = accessor(mesh.indices);
if (pos.field.componentType !== 5126 || ix.field.componentType !== 5123) throw new Error("Unexpected mantle vertex format");
const lines = ["# Tripo source, original glTF X/Y/Z orientation"];
for(let i=0;i<pos.field.count;i++){
    lines.push("v " + [0,4,8].map(offset => pos.bytes.readFloatLE(i*pos.stride+offset)).join(" "));
}
for(let i=0;i<ix.field.count;i+=3){
    lines.push("f " + [i,i+1,i+2].map(k=>1+ix.bytes.readUInt16LE(k*ix.stride)).join(" "));
}
await writeFile(output, lines.join("\n") + "\n");

