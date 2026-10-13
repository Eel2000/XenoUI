// Builds one .vsix per platform into artifacts/vscode: the extension, the
// XenoUI.PreviewServer render process (framework-dependent, .NET 10) with only that
// platform's native SkiaSharp/HarfBuzz, and the XenoUI.Templates package.
//
//   node scripts/package.js [--version <x.y.z[-tag]>] [--target <vsce target>]...
const cp = require('child_process');
const fs = require('fs');
const path = require('path');

const extensionDir = path.resolve(__dirname, '..');
const repo = path.resolve(extensionDir, '..', '..');
const output = path.join(repo, 'artifacts', 'vscode');
const staging = path.join(repo, 'artifacts', 'vscode-staging');

/** vsce target → runtimes/ folders of the published server to keep. */
const TARGETS = {
  'darwin-arm64': ['osx'],
  'darwin-x64': ['osx'],
  'linux-x64': ['linux-x64'],
  'linux-arm64': ['linux-arm64'],
  'alpine-x64': ['linux-musl-x64'],
  'win32-x64': ['win-x64'],
  'win32-arm64': ['win-arm64']
};
const EXTENSION_FILES = ['extension.js', 'preview-server.js', 'preview-panel.js', 'create-commands.js', 'templates.js', 'project-detection.js', 'README.md'];

const args = process.argv.slice(2);
const option = name => {
  const values = [];
  args.forEach((value, i) => { if (value === name && args[i + 1]) values.push(args[i + 1]); });
  return values;
};
const version = option('--version')[0]
  || />([^<]+)<\/XenoPackageVersion>/.exec(fs.readFileSync(path.join(repo, 'Directory.Build.props'), 'utf8'))[1];
const targets = option('--target').length ? option('--target') : Object.keys(TARGETS);
for (const target of targets)
  if (!TARGETS[target]) throw new Error(`Unknown target ${target}. Known: ${Object.keys(TARGETS).join(', ')}`);

function run(command, commandArgs, cwd = repo) {
  console.log(`> ${command} ${commandArgs.join(' ')}`);
  const result = cp.spawnSync(command, commandArgs, { cwd, stdio: 'inherit', shell: process.platform === 'win32' });
  if (result.status !== 0) throw new Error(`${command} failed (exit ${result.status}).`);
}

fs.rmSync(staging, { recursive: true, force: true });
fs.mkdirSync(output, { recursive: true });

const server = path.join(staging, 'server');
run('dotnet', ['publish', path.join(repo, 'tools', 'visualstudio', 'XenoUI.PreviewServer', 'XenoUI.PreviewServer.csproj'),
  '-c', 'Release', '-o', server, '--self-contained', 'false', `-p:XenoPackageVersion=${version}`, '-p:NuGetAudit=false', '-v:minimal']);
const templates = path.join(staging, 'templates');
run('dotnet', ['pack', path.join(repo, 'templates', 'XenoUI.Templates', 'XenoUI.Templates.csproj'),
  '-c', 'Release', '-o', templates, `-p:XenoPackageVersion=${version}`, '-p:NuGetAudit=false', '-v:minimal']);

const manifest = JSON.parse(fs.readFileSync(path.join(extensionDir, 'package.json'), 'utf8'));
manifest.version = version;
delete manifest.scripts;

for (const target of targets) {
  const root = path.join(staging, target);
  fs.mkdirSync(root, { recursive: true });
  for (const file of EXTENSION_FILES)
    fs.copyFileSync(path.join(extensionDir, file), path.join(root, file));
  fs.copyFileSync(path.join(repo, 'LICENSE.txt'), path.join(root, 'LICENSE.txt'));
  fs.writeFileSync(path.join(root, 'package.json'), JSON.stringify(manifest, null, 2));
  fs.cpSync(templates, path.join(root, 'templates'), { recursive: true });
  fs.cpSync(server, path.join(root, 'server'), {
    recursive: true,
    filter: source => {
      if (source.endsWith('.pdb')) return false;
      const relative = path.relative(server, source).split(path.sep);
      return relative[0] !== 'runtimes' || relative.length === 1 || TARGETS[target].includes(relative[1]);
    }
  });
  const vsix = path.join(output, `xenoui-${target}-${version}.vsix`);
  run('npx', ['--yes', '@vscode/vsce@3', 'package', '--target', target, '--out', vsix,
    '--allow-missing-repository', '--skip-license'], root);
}
console.log(`VS Code extension: ${output}`);
