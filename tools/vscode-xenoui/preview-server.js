const cp = require('child_process');
const fs = require('fs');
const path = require('path');
const readline = require('readline');

const REQUEST_TIMEOUT_MS = 45000;
const SERVER_PROJECT = path.join('tools', 'visualstudio', 'XenoUI.PreviewServer', 'XenoUI.PreviewServer.csproj');
const SERVER_DLL = 'XenoUI.PreviewServer.dll';

/**
 * Where the render server comes from, in order: the `xenoui.previewServerPath`
 * setting, the XenoUI checkout open in the workspace (framework development: built
 * from source), then the copy shipped in the extension's server/ folder.
 */
function resolveServer({ configuredPath, workspaceFolders, extensionPath, exists = fs.existsSync }) {
  if (configuredPath)
    return { dll: path.resolve(configuredPath) };
  for (const folder of workspaceFolders || []) {
    const project = path.join(folder, SERVER_PROJECT);
    if (exists(project))
      return {
        project,
        dll: path.join(path.dirname(project), 'bin', 'Debug', 'net11.0', SERVER_DLL)
      };
  }
  return { dll: path.join(extensionPath, 'server', SERVER_DLL) };
}

function failure(message) {
  return { status: 'error', message, diagnostics: [], previews: [] };
}

/** One JSON line from the server; anything unexpected becomes an error response. */
function parseResponse(line) {
  let response;
  try { response = JSON.parse(line); }
  catch (error) { return failure(`Invalid answer from the preview server: ${error.message}`); }
  if (!response || typeof response.status !== 'string')
    return failure('Empty answer from the preview server.');
  response.diagnostics = response.diagnostics || [];
  response.previews = response.previews || [];
  return response;
}

/**
 * Owns the XenoUI.PreviewServer process: started on first use, restarted after a
 * crash or a timeout, stopped with the extension. One request at a time.
 */
class PreviewServerClient {
  /**
   * @param {() => Promise<{command: string, args: string[], cwd?: string}>} prepare
   *   builds the command line; may build the server first.
   */
  constructor(prepare, { timeoutMs = REQUEST_TIMEOUT_MS, log = () => {} } = {}) {
    this._prepare = prepare;
    this._timeoutMs = timeoutMs;
    this._log = log;
    this._queue = Promise.resolve();
    this._process = undefined;
    this._nextId = 0;
    this._stderr = [];
    this._disposed = false;
  }

  /** Sends one render request; a dead or stuck server is replaced transparently. */
  render(file, text, scale) {
    const run = () => this._render(file, text, scale);
    const result = this._queue.then(run, run);
    this._queue = result.catch(() => {});
    return result;
  }

  async _render(file, text, scale) {
    if (this._disposed)
      return failure('The preview server was stopped.');
    const request = JSON.stringify({ id: ++this._nextId, command: 'render', file, text, scale });
    try {
      let server;
      try { server = await this._send(request); }
      catch (error) {
        if (error.code !== 'EPIPE' && error.code !== 'ERR_STREAM_DESTROYED' && error.code !== 'SERVER_EXITED')
          throw error;
        // The server exited since the last answer (idle timeout, recycling after
        // leaked previews): start a fresh one once, transparently.
        this._stop();
        server = await this._send(request);
      }
      const line = await this._readLine(server);
      if (line === undefined) {
        const reason = this._lastError();
        this._stop();
        return failure(`The preview server stopped${reason ? ': ' + reason : '.'} It will be restarted on the next change.`);
      }
      if (line === null) {
        this._stop();
        return failure('The preview server did not answer in time and was restarted.');
      }
      return parseResponse(line);
    } catch (error) {
      this._stop();
      if (error.code === 'ENOENT')
        return failure('dotnet was not found. Install the .NET 10 SDK or runtime (https://dot.net) and reload the window.');
      return failure(error.message || String(error));
    }
  }

  async _send(request) {
    const server = await this._ensureStarted();
    if (server.exited) {
      const error = new Error('The preview server exited.');
      error.code = 'SERVER_EXITED';
      throw error;
    }
    await new Promise((resolve, reject) => {
      server.child.stdin.write(request + '\n', 'utf8', error => error ? reject(error) : resolve());
    });
    return server;
  }

  /** Next stdout line; undefined when the process ended, null on timeout. */
  _readLine(server) {
    if (server.lines.length > 0)
      return Promise.resolve(server.lines.shift());
    if (server.exited)
      return Promise.resolve(undefined);
    return new Promise(resolve => {
      const timer = setTimeout(() => { server.waiter = undefined; resolve(null); }, this._timeoutMs);
      server.waiter = value => { clearTimeout(timer); server.waiter = undefined; resolve(value); };
    });
  }

  async _ensureStarted() {
    if (this._process && !this._process.exited)
      return this._process;
    this._stop();

    const { command, args, cwd } = await this._prepare();
    const child = cp.spawn(command, args, {
      cwd,
      windowsHide: true,
      shell: false,
      // No telemetry, no first-run work, no roll-forward surprises for a helper process.
      env: { ...process.env, DOTNET_CLI_TELEMETRY_OPTOUT: '1', DOTNET_NOLOGO: '1', DOTNET_gcServer: '0' }
    });
    const server = { child, lines: [], waiter: undefined, exited: false };
    this._stderr = [];

    await new Promise((resolve, reject) => {
      child.once('spawn', resolve);
      child.once('error', reject);
    });
    child.on('error', error => this._log(`Preview server: ${error.message}`));
    child.stdin.on('error', () => {}); // reported by the next write

    readline.createInterface({ input: child.stdout }).on('line', line => {
      if (server.waiter) server.waiter(line);
      else server.lines.push(line);
    });
    readline.createInterface({ input: child.stderr }).on('line', line => {
      this._log(line);
      this._stderr.push(line);
      if (this._stderr.length > 200) this._stderr.splice(0, 100);
    });
    child.on('exit', () => {
      server.exited = true;
      // Let readline flush the last lines before telling a waiting reader.
      setImmediate(() => { if (server.waiter) server.waiter(undefined); });
    });

    this._process = server;
    return server;
  }

  _lastError() {
    const lines = this._stderr.map(line => line.trim()).filter(Boolean);
    return lines.length === 0 ? '' : lines[lines.length - 1];
  }

  _stop() {
    const server = this._process;
    this._process = undefined;
    if (!server || server.exited)
      return;
    try { server.child.stdin.end('{"command":"shutdown"}\n'); } catch { /* already closed */ }
    const timer = setTimeout(() => { if (!server.exited) server.child.kill(); }, 500);
    server.child.once('exit', () => clearTimeout(timer));
  }

  dispose() {
    this._disposed = true;
    this._stop();
  }
}

module.exports = { PreviewServerClient, resolveServer, parseResponse, SERVER_DLL };
