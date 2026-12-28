import { spawnSync } from 'node:child_process';
import { dirname, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

const currentDir = dirname(fileURLToPath(import.meta.url));
const testFile = resolve(currentDir, 'kit.test.ts');
const [major, minor] = process.versions.node.split('.').map(Number);
const stripFlag = major === 22 && minor < 18 ? ['--experimental-strip-types'] : [];

const result = spawnSync(process.execPath, [...stripFlag, '--test', testFile], {
  stdio: 'inherit',
});
if (result.error) throw result.error;
process.exitCode = result.status ?? 1;
