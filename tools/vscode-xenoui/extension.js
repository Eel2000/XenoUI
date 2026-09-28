const vscode = require('vscode');
const cp = require('child_process');
const fs = require('fs');
const path = require('path');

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

  refresh(false);
  const timer = setInterval(() => refresh(false), 10000);
  context.subscriptions.push({ dispose: () => clearInterval(timer) });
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
    if (/net\d+\.\d+-android/i.test(content) &&
        (/XenoUI/i.test(content) || /Sdk\.props/i.test(content)))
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
