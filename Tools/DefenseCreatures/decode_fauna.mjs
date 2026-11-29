// Decode a Tripo master for Blender import. Requires @gltf-transform/core,
// @gltf-transform/extensions and meshoptimizer; run with input.glb output.glb.
import { NodeIO } from '@gltf-transform/core';
import { ALL_EXTENSIONS } from '@gltf-transform/extensions';
import { MeshoptDecoder } from 'meshoptimizer';

await MeshoptDecoder.ready;
const io = new NodeIO().registerExtensions(ALL_EXTENSIONS)
    .registerDependencies({ 'meshopt.decoder': MeshoptDecoder });
const document = await io.read(process.argv[2]);
document.getRoot().listExtensionsUsed()
    .find(extension => extension.extensionName === 'EXT_meshopt_compression')?.dispose();
await io.write(process.argv[3], document);
