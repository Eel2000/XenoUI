const cp = require('child_process');
const fs = require('fs');
const path = require('path');

const TEMPLATE_NAMES = ['xenoui-app', 'xenoui-page', 'xenoui-component'];

/** A C# identifier usable as a project, page or component name. */
function validateName(value) {
  if (!value) return 'A name is required.';
  if (!/^[A-Za-z_][A-Za-z0-9_]*$/.test(value)) return 'Use letters, digits and underscores, starting with a letter.';
  return undefined;
}

/** Nearest .csproj at or above `folder`, or undefined. */
function findProject(folder, readdir = fs.readdirSync) {
  for (let dir = path.resolve(folder); ; dir = path.dirname(dir)) {
    let entries = [];
    try { entries = readdir(dir); } catch { /* unreadable: keep climbing */ }
    const project = entries.find(name => name.toLowerCase().endsWith('.csproj'));
    if (project) return path.join(dir, project);
    if (path.dirname(dir) === dir) return undefined;
  }
}

/**
 * Namespace of a file created in `folder`: the project's RootNamespace (or its
 * file name) followed by the folders below the project, like Visual Studio does.
 */
function namespaceFor(projectFile, projectContent, folder) {
  const root = /<RootNamespace>\s*([^<\s]+)\s*<\/RootNamespace>/.exec(projectContent)?.[1]
    || path.basename(projectFile, '.csproj');
  const relative = path.relative(path.dirname(projectFile), folder);
  const segments = relative && !relative.startsWith('..')
    ? relative.split(/[\\/]+/).filter(Boolean)
    : [];
  return [...root.split('.'), ...segments].map(sanitizeSegment).join('.');
}

function sanitizeSegment(segment) {
  const safe = segment.replace(/[^A-Za-z0-9_]/g, '_');
  return /^[0-9]/.test(safe) ? '_' + safe : safe;
}

/**
 * Item templates carry a placeholder namespace that `dotnet new` only binds to
 * RootNamespace once the project is restored: always set it from the project.
 */
function rewriteNamespace(source, namespace) {
  return source.replace(/^namespace\s+[A-Za-z0-9_.]+\s*;/m, `namespace ${namespace};`);
}

/** XenoUI checkout open in the workspace (framework development), or undefined. */
function findRepository(workspaceFolders, exists = fs.existsSync) {
  return (workspaceFolders || []).find(folder =>
    exists(path.join(folder, 'templates', 'XenoUI.Templates', 'XenoUI.Templates.csproj')));
}

/** XenoPackageVersion of a checkout, used as the Xeno.SDK version of new projects. */
function repositoryVersion(repository, read = file => fs.readFileSync(file, 'utf8')) {
  try {
    return />([^<]+)<\/XenoPackageVersion>/.exec(read(path.join(repository, 'Directory.Build.props')))?.[1];
  } catch {
    return undefined;
  }
}

/**
 * What to install when the templates are missing: the package shipped in the
 * extension's templates/ folder, else the template folders of the checkout.
 * Also returns the Xeno.SDK version that matches it.
 */
function templateSources({ extensionPath, workspaceFolders, readdir = fs.readdirSync, exists = fs.existsSync, read }) {
  const repository = findRepository(workspaceFolders, exists);
  if (repository)
    return {
      sources: TEMPLATE_NAMES.map(name => path.join(repository, 'templates', 'XenoUI.Templates', 'content', name)),
      version: repositoryVersion(repository, read)
    };
  let packages = [];
  try { packages = readdir(path.join(extensionPath, 'templates')).filter(name => /^XenoUI\.Templates\..+\.nupkg$/i.test(name)); }
  catch { /* not bundled */ }
  if (packages.length === 0) return { sources: [], version: undefined };
  const file = packages.sort().pop();
  return {
    sources: [path.join(extensionPath, 'templates', file)],
    version: /^XenoUI\.Templates\.(.+)\.nupkg$/i.exec(file)[1]
  };
}

/** Folder with Xeno.SDK packages in a checkout (artifacts/packages), if packed. */
function localFeed(repository, readdir = fs.readdirSync) {
  if (!repository) return undefined;
  const feed = path.join(repository, 'artifacts', 'packages');
  try {
    return readdir(feed).some(name => /^Xeno\.SDK\..+\.nupkg$/i.test(name)) ? feed : undefined;
  } catch {
    return undefined;
  }
}

function runDotnet(args, cwd) {
  return new Promise(resolve => {
    const child = cp.spawn('dotnet', args, {
      cwd,
      windowsHide: true,
      shell: false,
      env: { ...process.env, DOTNET_CLI_TELEMETRY_OPTOUT: '1', DOTNET_NOLOGO: '1' }
    });
    let stdout = '';
    let stderr = '';
    child.stdout.on('data', chunk => { stdout += chunk; });
    child.stderr.on('data', chunk => { stderr += chunk; });
    child.on('error', error => resolve({ code: -1, stdout, stderr: error.code === 'ENOENT' ? 'dotnet was not found. Install the .NET 10 SDK (https://dot.net).' : error.message }));
    child.on('close', code => resolve({ code, stdout, stderr }));
  });
}

module.exports = {
  TEMPLATE_NAMES,
  validateName,
  findProject,
  namespaceFor,
  rewriteNamespace,
  findRepository,
  repositoryVersion,
  templateSources,
  localFeed,
  runDotnet
};
