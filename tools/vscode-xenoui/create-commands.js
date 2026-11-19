const vscode = require('vscode');
const fs = require('fs');
const path = require('path');
const { isXenoProject } = require('./project-detection');
const {
  validateName, findProject, namespaceFor, rewriteNamespace,
  findRepository, templateSources, localFeed, runDotnet
} = require('./templates');

/**
 * XenoUI: New Project / New Page / New Component, backed by the same `dotnet new`
 * templates as Visual Studio (XenoUI.Templates).
 */
function registerCreateCommands(context, output) {
  const workspaceFolders = () => (vscode.workspace.workspaceFolders || []).map(folder => folder.uri.fsPath);
  let templatesChecked = false;
  let sdkVersion;

  /** Installs the templates when missing (or always when forced); returns the matching Xeno.SDK version. */
  const ensureTemplates = async force => {
    const located = templateSources({ extensionPath: context.extensionPath, workspaceFolders: workspaceFolders() });
    sdkVersion = located.version;
    if (!force && templatesChecked) return;
    if (!force && (await runDotnet(['new', 'list', 'xenoui-page'])).code === 0) {
      templatesChecked = true;
      return;
    }
    if (located.sources.length === 0)
      throw new Error('The XenoUI templates are not installed. Run "dotnet new install XenoUI.Templates" and try again.');
    for (const source of located.sources) {
      output.appendLine(`dotnet new install ${source}`);
      const result = await runDotnet(['new', 'install', source, '--force']);
      output.append(result.stdout + result.stderr);
      if (result.code !== 0)
        throw new Error(`Installing the XenoUI templates failed: ${lastLine(result.stderr || result.stdout)}`);
    }
    templatesChecked = true;
  };

  const newProject = async () => {
    const name = await vscode.window.showInputBox({
      title: 'New XenoUI App (1/4)', prompt: 'Project name', value: 'XenoApp1', validateInput: validateName
    });
    if (!name) return;

    const defaultUri = vscode.workspace.workspaceFolders?.[0]?.uri;
    const parent = await vscode.window.showOpenDialog({
      title: 'New XenoUI App (2/4) — parent folder', canSelectFolders: true, canSelectFiles: false,
      canSelectMany: false, openLabel: 'Create here', defaultUri
    });
    if (!parent) return;
    const target = path.join(parent[0].fsPath, name);
    if (fs.existsSync(target) && fs.readdirSync(target).length > 0) {
      vscode.window.showErrorMessage(`${target} already exists and is not empty.`);
      return;
    }

    const platforms = await vscode.window.showQuickPick(
      [{ label: 'Android', picked: true, alwaysShow: true, description: 'net11.0-android' },
       { label: 'iOS', description: 'net11.0-ios — requires the iOS workload; building needs macOS and Xcode', ios: true }],
      { title: 'New XenoUI App (3/4) — platforms', canPickMany: true, placeHolder: 'Android is always included' });
    if (!platforms) return;

    const feed = await pickFeed(localFeed(findRepository(workspaceFolders())));
    if (feed === undefined) return;

    const args = ['new', 'xenoui', '-n', name, '-o', target];
    if (platforms.some(item => item.ios)) args.push('--ios');
    if (feed) args.push('--feed', feed);

    const created = await vscode.window.withProgress(
      { location: vscode.ProgressLocation.Notification, title: `Creating ${name}…` },
      async () => {
        await ensureTemplates(false);
        if (sdkVersion) args.push('--sdkVersion', sdkVersion);
        return run(args);
      });
    if (!created) return;

    const homePage = vscode.Uri.file(path.join(target, 'Pages', 'HomePage.cs'));
    const choice = await vscode.window.showInformationMessage(`XenoUI app ${name} created in ${target}.`,
      'Open', 'Open in New Window', 'Add to Workspace');
    if (choice === 'Open' || choice === 'Open in New Window') {
      await vscode.commands.executeCommand('vscode.openFolder', vscode.Uri.file(target), { forceNewWindow: choice !== 'Open' });
    } else if (choice === 'Add to Workspace') {
      const index = vscode.workspace.workspaceFolders?.length || 0;
      vscode.workspace.updateWorkspaceFolders(index, 0, { uri: vscode.Uri.file(target) });
      await vscode.window.showTextDocument(homePage);
    }
  };

  const newItem = kind => async uri => {
    const folder = await targetFolder(uri);
    if (!folder) return;
    const project = findProject(folder);
    const projectContent = project ? fs.readFileSync(project, 'utf8') : '';
    if (!project || !isXenoProject(projectContent)) {
      vscode.window.showErrorMessage(`${folder} is not inside a XenoUI project.`);
      return;
    }

    const name = await vscode.window.showInputBox({
      title: `New XenoUI ${kind.title}`, prompt: `${kind.title} name — created in ${path.relative(path.dirname(project), folder) || path.basename(path.dirname(project))}`,
      value: kind.defaultName,
      validateInput: value => validateName(value) ||
        (fs.existsSync(path.join(folder, value + '.cs')) ? `${value}.cs already exists in this folder.` : undefined)
    });
    if (!name) return;

    const created = await vscode.window.withProgress(
      { location: vscode.ProgressLocation.Notification, title: `Creating ${name}…` },
      async () => {
        await ensureTemplates(false);
        return run(['new', kind.template, '-n', name, '-o', folder, '--project', project]);
      });
    if (!created) return;

    const file = path.join(folder, name + '.cs');
    if (!fs.existsSync(file)) {
      vscode.window.showErrorMessage(`dotnet new did not create ${file}. See the XenoUI output channel.`);
      return;
    }
    fs.writeFileSync(file, rewriteNamespace(fs.readFileSync(file, 'utf8'), namespaceFor(project, projectContent, folder)));
    await vscode.window.showTextDocument(vscode.Uri.file(file));
    if (kind.template === 'xenoui-page')
      vscode.window.showInformationMessage(`Register the page in App.OnStart with Page<${name}>(), then Navigate<${name}>().`);
  };

  const run = async args => {
    output.appendLine(`dotnet ${args.join(' ')}`);
    const result = await runDotnet(args);
    output.append(result.stdout + result.stderr);
    if (result.code !== 0) {
      output.show(true);
      vscode.window.showErrorMessage(`dotnet new failed: ${lastLine(result.stderr || result.stdout)}`);
      return false;
    }
    return true;
  };

  const withErrors = command => async (...args) => {
    try { await command(...args); }
    catch (error) {
      output.appendLine(String(error.message || error));
      vscode.window.showErrorMessage(error.message || String(error));
    }
  };

  return [
    vscode.commands.registerCommand('xenoui.newProject', withErrors(newProject)),
    vscode.commands.registerCommand('xenoui.newPage', withErrors(newItem({ title: 'Page', template: 'xenoui-page', defaultName: 'NewPage' }))),
    vscode.commands.registerCommand('xenoui.newComponent', withErrors(newItem({ title: 'Component', template: 'xenoui-component', defaultName: 'NewComponent' }))),
    vscode.commands.registerCommand('xenoui.installTemplates', withErrors(async () => {
      await vscode.window.withProgress(
        { location: vscode.ProgressLocation.Notification, title: 'Installing the XenoUI templates…' },
        () => ensureTemplates(true));
      vscode.window.showInformationMessage('XenoUI templates installed (XenoUI App, XenoUI Page, XenoUI Component).');
    }))
  ];
}

/** Explorer folder or file, else the active editor's folder, else ask. */
async function targetFolder(uri) {
  let fsPath = uri?.scheme === 'file' ? uri.fsPath : vscode.window.activeTextEditor?.document.uri.scheme === 'file'
    ? path.dirname(vscode.window.activeTextEditor.document.uri.fsPath) : undefined;
  if (fsPath && fs.existsSync(fsPath) && !fs.statSync(fsPath).isDirectory())
    fsPath = path.dirname(fsPath);
  if (fsPath) return fsPath;
  const picked = await vscode.window.showOpenDialog({
    canSelectFolders: true, canSelectFiles: false, canSelectMany: false, openLabel: 'Create here',
    defaultUri: vscode.workspace.workspaceFolders?.[0]?.uri
  });
  return picked?.[0].fsPath;
}

/** '' for no local feed, a folder path, or undefined when cancelled. */
async function pickFeed(detected) {
  const items = [];
  if (detected) items.push({ label: 'XenoUI checkout packages', description: detected, feed: detected });
  items.push({ label: 'nuget.org only', description: 'Xeno.SDK must be published there', feed: '' });
  items.push({ label: 'Browse…', description: 'Folder containing Xeno.SDK .nupkg files', browse: true });
  const picked = await vscode.window.showQuickPick(items, { title: 'New XenoUI App (4/4) — Xeno.SDK package source' });
  if (!picked) return undefined;
  if (!picked.browse) return picked.feed;
  const folder = await vscode.window.showOpenDialog({ canSelectFolders: true, canSelectFiles: false, canSelectMany: false, openLabel: 'Use this feed' });
  return folder ? folder[0].fsPath : undefined;
}

function lastLine(text) {
  const lines = String(text).split(/\r?\n/).map(line => line.trim()).filter(Boolean);
  return lines.length ? lines[lines.length - 1] : 'unknown error';
}

module.exports = { registerCreateCommands };
