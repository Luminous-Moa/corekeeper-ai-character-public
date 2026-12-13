import { spawnSync } from 'node:child_process';
import { fileURLToPath } from 'node:url';

const project = fileURLToPath(new URL('ActionInputTests.csproj', import.meta.url));
const result = spawnSync('dotnet', ['run', '--project', project, '-c', 'Release'], { stdio: 'inherit', windowsHide: true });
if (result.error) throw result.error;
process.exitCode = result.status ?? 1;
