import { createHash } from 'node:crypto';
import { readdir, readFile, writeFile } from 'node:fs/promises';
import path from 'node:path';

const root = process.argv[2];
const template = await readFile(new URL('../platforms/MoleWorld.Web/offline-worker.js', import.meta.url), 'utf8');
const files = [];
async function list(relative) {
    for (const entry of await readdir(path.join(root, relative), { withFileTypes: true })) {
        const file = path.posix.join(relative, entry.name);
        if (entry.isDirectory()) await list(file);
        else if (entry.isFile() && file !== 'offline-worker.js' && !/\.d\.(?:ts|mts)$/.test(file)) {
            const bytes = await readFile(path.join(root, file));
            files.push([file, 'sha256-' + createHash('sha256').update(bytes).digest('base64')]);
        }
    }
}
await list('');
files.sort(([a], [b]) => a < b ? -1 : a > b ? 1 : 0);
const version = createHash('sha256').update(template).update(JSON.stringify(files)).digest('hex');
await writeFile(path.join(root, 'offline-worker.js'),
    template.replace('__MOLEWORLD_OFFLINE__', JSON.stringify({version, files})));
console.log(`Prepared ${files.length} offline game files.`);
