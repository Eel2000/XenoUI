const vscode = require('vscode');
const cp = require('child_process');
const fs = require('fs');
const os = require('os');
const path = require('path');
const { isXenoAndroidProject } = require('./project-detection');
const { PreviewServerClient, resolveServer } = require('./preview-server');
const { PreviewPanel } = require('./preview-panel');
const { registerCreateCommands } = require('./create-commands');
const { runDotnet } = require('./templates');

let selectedDevice;
let devices = [];

function activate(context) {
  const output = vscode.window.createOutputChannel('XenoUI');
  const status = vscode.window.createStatusBarItem(vscode.StatusBarAlignment.Left, 90);
  status.command = 'xenoui.selectDevice';
  status.tooltip = 'Select a XenoUI target device';
  status.text = '$(device-mobile) XenoUI: detecting…';
  let refreshInFlight;

  const refresh = async (showErrors = true) => {
    if (refreshInFlight)
      return refreshInFlight;
    refreshInFlight = refreshCore(showErrors).finally(() => { refreshInFlight = undefined; });
    return refreshInFlight;
  };

  const refreshCore = async (showErrors) => {
    if ((await findAndroidProjects()).length === 0) {
      status.hide();
      return [];
    }
    status.show();
    try {
      devices = await executeCli(['devices', '--json']);
      if (selectedDevice)
        selectedDevice = devices.find(device => device.id === selectedDevice.id);
      if (!selectedDevice)
        selectedDevice = devices.find(device => device.state === 'online');
      updateStatus(status);
      return devices;
    } catch (error) {
      devices = [];
      selectedDevice = undefined;
      status.text = '$(warning) XenoUI: no devices';
      output.appendLine(String(error));
      if (showErrors)
        vscode.window.showErrorMessage(`XenoUI device detection failed: ${error.message || error}`);
      return [];
    }
  };

  context.subscriptions.push(
    output,
    status,
    vscode.commands.registerCommand('xenoui.refreshDevices', () => refresh(true)),
    vscode.commands.registerCommand('xenoui.selectDevice', async () => {
      await refresh(true);
      const items = devices.map(device => ({
        label: `${device.isEmulator ? '$(device-mobile)' : '$(plug)'} ${device.name}`,
        description: `${device.state} · ${device.id}`,
        detail: `Android API ${device.apiLevel || '?'} · ${(device.architectures || []).join(', ')}`,
        device
      }));
      if (items.length === 0) {
        vscode.window.showInformationMessage('No Android devices detected by XenoUI.');
        return;
      }
      const picked = await vscode.window.showQuickPick(items, { placeHolder: 'Select a XenoUI device' });
      if (picked) {
        selectedDevice = picked.device;
        updateStatus(status);
      }
    }),
    vscode.commands.registerCommand('xenoui.run', async () => {
      if (!selectedDevice)
        await vscode.commands.executeCommand('xenoui.selectDevice');
      if (!selectedDevice || selectedDevice.state !== 'online')
        return;
      const projects = await findAndroidProjects();
      let project = projects[0];
      if (projects.length > 1) {
        const selected = await vscode.window.showQuickPick(
          projects.map(value => ({ label: path.basename(value), description: value, value })),
          { placeHolder: 'Select the XenoUI startup project' });
        project = selected && selected.value;
      }
      if (!project) {
        vscode.window.showErrorMessage('No Android XenoUI application project was found.');
        return;
      }
      output.show(true);
      output.appendLine(`Running ${project} on ${selectedDevice.name} (${selectedDevice.id})`);
      try {
        await executeCli(['run', '--project', project, '--device', selectedDevice.id], line => output.append(line));
      } catch (error) {
        output.appendLine(`\n${error.message || error}`);
        vscode.window.showErrorMessage('XenoUI launch failed. See the XenoUI output channel.');
      }
    })
  );

  const preview = createPreview(context, output);
  context.subscriptions.push(
    preview,
    vscode.commands.registerCommand('xenoui.preview.open', () => preview.open()),
    vscode.commands.registerCommand('xenoui.preview.refresh', () => preview.refresh()),
    ...registerCreateCommands(context, output)
  );

  refresh(false);
  const timer = setInterval(() => refresh(false), 10000);
  context.subscriptions.push({ dispose: () => clearInterval(timer) });
}

/** XenoUI Preview: the webview panel and the render server it drives. */
function createPreview(context, output) {
  // The server writes its PNGs here; it is the only folder the webview may read.
  const imageRoot = path.join(fs.realpathSync(os.tmpdir()), 'XenoUI.Preview', `vscode-${process.pid}`);
  let builtProject;

  const prepare = async () => {
    const server = resolveServer({
      configuredPath: vscode.workspace.getConfiguration('xenoui').get('previewServerPath', ''),
      workspaceFolders: (vscode.workspace.workspaceFolders || []).map(folder => folder.uri.fsPath),
      extensionPath: context.extensionPath
    });
    // Framework development: build the server from the checkout once per session.
    if (server.project && builtProject !== server.project) {
      output.appendLine(`Building ${server.project}`);
      const result = await vscode.window.withProgress(
        { location: vscode.ProgressLocation.Window, title: 'Building the XenoUI preview server' },
        () => runDotnet(['build', server.project, '-c', 'Debug', '-v', 'q', '-nologo']));
      output.append(result.stdout + result.stderr);
      if (result.code !== 0)
        throw new Error('Building the preview server failed. See the XenoUI output channel.');
      builtProject = server.project;
    }
    if (!fs.existsSync(server.dll))
      throw new Error(`Preview server not found: ${server.dll}`);
    return {
      command: 'dotnet',
      args: [server.dll, '--parent', String(process.pid), '--out', imageRoot],
      cwd: path.dirname(server.dll)
    };
  };

  const client = new PreviewServerClient(prepare, { log: line => output.appendLine(line) });
  const panel = new PreviewPanel(client, imageRoot,
    () => vscode.workspace.getConfiguration('xenoui').get('previewScale', 2));
  return {
    open: () => panel.open(),
    refresh: () => panel.refresh(),
    dispose: () => { panel.dispose(); client.dispose(); }
  };
}

function updateStatus(status) {
  if (!selectedDevice) {
    status.text = '$(device-mobile) XenoUI: no devices';
    return;
  }
  const icon = selectedDevice.state === 'online' ? 'device-mobile' : 'warning';
  status.text = `$(${icon}) ${selectedDevice.name}`;
  status.tooltip = `${selectedDevice.id} · ${selectedDevice.state}`;
}

async function findAndroidProjects() {
  const files = await vscode.workspace.findFiles('**/*.csproj', '**/{bin,obj,node_modules}/**');
  const matches = [];
  for (const uri of files) {
    const content = fs.readFileSync(uri.fsPath, 'utf8');
    if (isXenoAndroidProject(content))
      matches.push(uri.fsPath);
  }
  return matches;
}

function cliInvocation(args) {
  const folders = vscode.workspace.workspaceFolders || [];
  for (const folder of folders) {
    const project = path.join(folder.uri.fsPath, 'XenoUI.Tooling', 'XenoUI.Tooling.csproj');
    if (fs.existsSync(project))
      return { command: 'dotnet', args: ['run', '--project', project, '--', ...args] };
  }
  const command = vscode.workspace.getConfiguration('xenoui').get('cliPath', 'xeno');
  return { command, args };
}

function executeCli(args, onOutput) {
  return new Promise((resolve, reject) => {
    const invocation = cliInvocation(args);
    const child = cp.spawn(invocation.command, invocation.args, {
      cwd: vscode.workspace.workspaceFolders?.[0]?.uri.fsPath,
      windowsHide: true,
      shell: false
    });
    let stdout = '';
    let stderr = '';
    child.stdout.on('data', chunk => {
      stdout += chunk;
      if (onOutput) onOutput(chunk.toString());
    });
    child.stderr.on('data', chunk => {
      stderr += chunk;
      if (onOutput) onOutput(chunk.toString());
    });
    child.on('error', reject);
    child.on('close', code => {
      if (code !== 0) {
        reject(new Error(stderr.trim() || `xeno exited with code ${code}`));
        return;
      }
      if (args.includes('--json')) {
        try { resolve(JSON.parse(stdout)); }
        catch (error) { reject(new Error(`Invalid xeno device response: ${error.message}`)); }
      } else {
        resolve(stdout);
      }
    });
  });
}

function deactivate() {}

module.exports = { activate, deactivate };
