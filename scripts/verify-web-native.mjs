import assert from 'node:assert/strict';
import crypto from 'node:crypto';
import {readFile, readdir} from 'node:fs/promises';
import path from 'node:path';
import {pathToFileURL} from 'node:url';

const [siteDir, intermediateDir] = process.argv.slice(2);
if (!siteDir || !intermediateDir) throw new Error('Usage: node verify-web-native.mjs <published-site> <build-intermediates>');

async function files(dir) {
    const items = [];
    for (const item of await readdir(dir, {withFileTypes: true})) {
        const file = path.join(dir, item.name);
        if (item.isDirectory()) items.push(...await files(file));
        else items.push(file);
    }
    return items;
}

const hash = data => crypto.createHash('sha256').update(data).digest('hex');
const site = path.resolve(siteDir);
const wasmPath = path.join(site, 'runtime', 'wasm', 'moleworld.wasm');
const wasm = await readFile(wasmPath);
assert.ok(WebAssembly.validate(wasm), 'the player is a valid WASM module');
const module = await WebAssembly.compile(wasm);
const imports = WebAssembly.Module.imports(module);
const exports = WebAssembly.Module.exports(module);
assert.ok(exports.some(item => item.kind === 'function'), 'native player exports functions');
assert.ok(!imports.concat(exports).some(item => /mono_wasm|coreclr|clrjit/i.test(item.name)), 'unexpected managed runtime symbols');

const published = await files(site);
assert.deepEqual(published.filter(file => /\.wasm$/i.test(file)).map(file => path.resolve(file)), [wasmPath]);
assert.deepEqual(published.filter(file => /\.(?:dll|exe|pdb|deps\.json)$/i.test(file)), []);
const {manifest: boot} = await import(pathToFileURL(path.join(site, 'runtime/generated/resources.g.mjs')));
assert.equal(boot.wasm,'moleworld.wasm');
assert.deepEqual(boot.assemblies, [], 'release must not load managed assemblies');

const intermediates = await files(path.resolve(intermediateDir));
const bitcode = intermediates.filter(file => /MoleWorld\.Web\.\d+\.bc$/.test(file)).sort();
assert.ok(bitcode.length > 0, 'NativeAOT emitted LLVM bitcode partitions');
const objects = [];
for (const bc of bitcode) {
    const llvm = await readFile(bc);
    assert.deepEqual(llvm.subarray(0,4), Buffer.from([0x42,0x43,0xc0,0xde]));
    const obj = await readFile(bc.replace(/\.bc$/, '.o'));
    assert.deepEqual(obj.subarray(0,4), Buffer.from([0x00,0x61,0x73,0x6d]));
    objects.push({partition:path.basename(bc), bitcodeBytes:llvm.length, objectBytes:obj.length});
}

const worker = await readFile(path.join(site,'offline-worker.js'),'utf8');
const match = /^const build = (\{.*\});$/m.exec(worker);
assert.ok(match,'missing offline build manifest');
const manifest = JSON.parse(match[1]);
for (const [relative,integrity] of manifest.files) {
    const full = path.resolve(site, relative);
    assert.ok(full.startsWith(site+path.sep), 'offline resource should be contained in the published site');
    const contents = await readFile(full);
    assert.equal('sha256-'+crypto.createHash('sha256').update(contents).digest('base64'),integrity,relative);
}
console.log(JSON.stringify({wasmBytes:wasm.length,wasmSha256:hash(wasm),imports:imports.length,exports:exports.length,
    bootAssemblies:boot.assemblies,nativeObjects:objects,offlineFiles:manifest.files.length,offlineBuild:manifest.version,publishedFiles:published.length},null,2));
