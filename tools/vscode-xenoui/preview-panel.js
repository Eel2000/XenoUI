const vscode = require('vscode');
const crypto = require('crypto');
const path = require('path');

const DEBOUNCE_MS = 350;

/**
 * XenoUI Preview webview. Follows the C# document being edited; work happens only
 * while the panel is visible, keystrokes are debounced and only the latest text is
 * rendered. An in-flight request is never cancelled (the server would have to be
 * restarted): a newer edit waits for it and the stale answer is dropped.
 */
class PreviewPanel {
  constructor(client, imageRoot, getScale) {
    this._client = client;
    this._imageRoot = imageRoot;
    this._getScale = getScale;
    this._panel = undefined;
    this._document = undefined;
    this._generation = 0;
    this._busy = false;
    this._dirty = false;
    this._timer = undefined;
    this._state = { document: 'Open a C# file of a XenoUI project.', status: '', previews: [], diagnostics: [] };
    this._subscriptions = [
      vscode.window.onDidChangeActiveTextEditor(editor => {
        if (editor) this._track(editor.document, 0);
      }),
      vscode.workspace.onDidChangeTextDocument(event => {
        if (event.document === this._document) this._track(event.document, DEBOUNCE_MS);
      })
    ];
  }

  /** XenoUI: Open Preview — shows the panel beside the editor, seeded with it. */
  open() {
    if (this._panel) {
      this._panel.reveal(vscode.ViewColumn.Beside, true);
    } else {
      this._panel = vscode.window.createWebviewPanel('xenoui.preview', 'XenoUI Preview',
        { viewColumn: vscode.ViewColumn.Beside, preserveFocus: true },
        { enableScripts: true, localResourceRoots: [vscode.Uri.file(this._imageRoot)] });
      this._panel.iconPath = new vscode.ThemeIcon('device-mobile');
      this._panel.webview.html = this._html(this._panel.webview);
      this._panel.webview.onDidReceiveMessage(message => this._onMessage(message));
      this._panel.onDidChangeViewState(() => {
        if (this._panel.visible) { this._post(); this._schedule(0); }
      });
      this._panel.onDidDispose(() => {
        this._panel = undefined;
        clearTimeout(this._timer);
      });
    }
    const editor = vscode.window.activeTextEditor;
    if (editor) this._track(editor.document, 0);
    else this._post();
  }

  /** XenoUI: Refresh Preview — re-reads the active editor, then renders now. */
  refresh() {
    const editor = vscode.window.activeTextEditor;
    if (editor) this._document = editor.document;
    this._schedule(0);
  }

  _track(document, delay) {
    if (!isCSharp(document)) return;
    this._document = document;
    this._schedule(delay);
  }

  _schedule(delay) {
    clearTimeout(this._timer);
    if (!this._panel || !this._panel.visible || !this._document) return;
    this._timer = setTimeout(() => this._run(), delay);
  }

  async _run() {
    if (this._busy) { this._dirty = true; return; }
    const document = this._document;
    if (!document || !this._panel) return;
    this._busy = true;
    this._dirty = false;
    const generation = ++this._generation;
    this._state.document = path.basename(document.uri.fsPath);
    this._state.busy = true;
    this._post();
    try {
      const response = await this._client.render(document.uri.fsPath, document.getText(), this._getScale());
      if (generation === this._generation && !this._dirty) this._apply(response);
    } finally {
      this._busy = false;
      this._state.busy = false;
      if (this._dirty) this._schedule(0);
      else this._post();
    }
  }

  _apply(response) {
    const state = this._state;
    state.diagnostics = response.diagnostics.map(d => ({
      file: d.file, line: d.line, column: d.column,
      text: `${path.basename(d.file)}(${d.line},${d.column}): ${d.id} ${d.message}`
    }));
    switch (response.status) {
      case 'ok': case 'unchanged': case 'compile-error': case 'no-previews':
        state.previews = response.previews.map(p => this._preview(p));
        state.message = response.status === 'no-previews'
          ? 'No [Preview] in this file.\nAdd [Preview] to a static method returning XenoComponent, or to a XenoPage.'
          : response.status === 'compile-error'
            ? (state.previews.length > 0 ? response.message : 'The code does not compile yet.')
            // Runtime fallback warning, if any: the previews may not match the project.
            : response.message;
        state.status = response.status === 'compile-error'
          ? 'Compilation errors — showing the last successful render'
          : `${response.previews.length} preview(s) · compile ${response.compileMilliseconds} ms · render ${response.renderMilliseconds} ms` +
            (response.runtime ? ` · runtime ${response.runtime}` : '');
        break;
      case 'not-xeno':
        state.previews = [];
        state.message = response.message || 'This file does not belong to a Xeno.SDK project.';
        state.status = '';
        break;
      default:
        state.message = response.message || 'Unknown preview server error.';
        state.status = 'Preview server unavailable';
        break;
    }
  }

  _preview(result) {
    return {
      key: result.key,
      name: result.name,
      // Images are replaced under a new name, never rewritten: the URI is cache-safe.
      image: result.image && this._panel ? this._panel.webview.asWebviewUri(vscode.Uri.file(result.image)).toString() : undefined,
      width: result.width,
      height: result.height,
      details: result.error
        ? 'Render failed'
        : `${Math.round(result.width)}×${Math.round(result.height)} dp · ${result.renderMilliseconds} ms` + (result.group ? ` · ${result.group}` : ''),
      error: result.error,
      hint: result.hint
    };
  }

  _post() {
    if (this._panel) this._panel.webview.postMessage({ type: 'state', state: this._state });
  }

  async _onMessage(message) {
    if (message.type === 'refresh') {
      this.refresh();
    } else if (message.type === 'ready') {
      this._post();
    } else if (message.type === 'open' && typeof message.file === 'string') {
      const position = new vscode.Position(Math.max(0, message.line - 1), Math.max(0, message.column - 1));
      const document = await vscode.workspace.openTextDocument(message.file);
      await vscode.window.showTextDocument(document, { viewColumn: vscode.ViewColumn.One, selection: new vscode.Range(position, position) });
    }
  }

  _html(webview) {
    const nonce = crypto.randomBytes(16).toString('base64');
    return `<!DOCTYPE html>
<html lang="en">
<head>
<meta charset="UTF-8">
<meta http-equiv="Content-Security-Policy" content="default-src 'none'; img-src ${webview.cspSource}; style-src 'nonce-${nonce}'; script-src 'nonce-${nonce}';">
<meta name="viewport" content="width=device-width, initial-scale=1.0">
<style nonce="${nonce}">
  body { margin: 0; padding: 0; color: var(--vscode-foreground); background: var(--vscode-editor-background); font-family: var(--vscode-font-family); font-size: var(--vscode-font-size); }
  header { position: sticky; top: 0; z-index: 1; display: flex; align-items: center; gap: 6px; padding: 6px 10px; background: var(--vscode-sideBar-background, var(--vscode-editor-background)); border-bottom: 1px solid var(--vscode-panel-border, transparent); }
  header .document { font-weight: 600; flex: 1; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
  button { color: var(--vscode-button-secondaryForeground); background: var(--vscode-button-secondaryBackground); border: none; padding: 2px 8px; border-radius: 2px; cursor: pointer; font: inherit; }
  button:hover { background: var(--vscode-button-secondaryHoverBackground); }
  .zoom { min-width: 3.5em; text-align: center; font-variant-numeric: tabular-nums; }
  .status { padding: 4px 10px; color: var(--vscode-descriptionForeground); font-size: 0.9em; }
  .busy { color: var(--vscode-progressBar-background); }
  .message { margin: 10px; padding: 8px 10px; white-space: pre-wrap; border-left: 3px solid var(--vscode-textLink-foreground); background: var(--vscode-textBlockQuote-background); }
  .diagnostics { margin: 10px; padding: 0; list-style: none; }
  .diagnostics li { padding: 2px 0; color: var(--vscode-errorForeground); cursor: pointer; font-family: var(--vscode-editor-font-family); font-size: 0.9em; }
  .diagnostics li:hover { text-decoration: underline; }
  .previews { display: flex; flex-wrap: wrap; gap: 20px; padding: 10px; align-items: flex-start; }
  figure { margin: 0; }
  figcaption { margin-bottom: 4px; }
  figcaption .name { font-weight: 600; }
  figcaption .details { color: var(--vscode-descriptionForeground); font-size: 0.9em; }
  img { display: block; border: 1px solid var(--vscode-panel-border, rgba(128,128,128,.35)); }
  .error { max-width: 360px; padding: 8px; color: var(--vscode-errorForeground); border: 1px solid var(--vscode-inputValidation-errorBorder, currentColor); white-space: pre-wrap; }
  .hint { max-width: 360px; margin-top: 4px; color: var(--vscode-descriptionForeground); white-space: pre-wrap; }
</style>
</head>
<body>
<header>
  <span class="document" id="document"></span>
  <button id="zoomOut" title="Zoom out">−</button>
  <span class="zoom" id="zoom"></span>
  <button id="zoomIn" title="Zoom in">+</button>
  <button id="refresh" title="Refresh">Refresh</button>
</header>
<div class="status" id="status"></div>
<div class="message" id="message" hidden></div>
<ul class="diagnostics" id="diagnostics"></ul>
<div class="previews" id="previews"></div>
<script nonce="${nonce}">
  const vscode = acquireVsCodeApi();
  let zoom = (vscode.getState() || {}).zoom || 1;
  let state;
  const $ = id => document.getElementById(id);
  const element = (tag, className, text) => {
    const node = document.createElement(tag);
    if (className) node.className = className;
    if (text != null) node.textContent = text;
    return node;
  };

  function render() {
    $('zoom').textContent = Math.round(zoom * 100) + ' %';
    if (!state) return;
    $('document').textContent = state.document;
    $('status').textContent = state.busy ? 'Rendering…' + (state.status ? ' · ' + state.status : '') : state.status;
    $('status').classList.toggle('busy', !!state.busy);
    $('message').hidden = !state.message;
    $('message').textContent = state.message || '';
    $('diagnostics').replaceChildren(...state.diagnostics.map(d => {
      const item = element('li', null, d.text);
      item.title = 'Go to ' + d.file + ':' + d.line;
      item.addEventListener('click', () => vscode.postMessage({ type: 'open', file: d.file, line: d.line, column: d.column }));
      return item;
    }));
    $('previews').replaceChildren(...state.previews.map(p => {
      const figure = element('figure');
      const caption = element('figcaption');
      caption.append(element('div', 'name', p.name), element('div', 'details', p.details));
      figure.append(caption);
      if (p.image) {
        const image = element('img');
        image.src = p.image;
        image.alt = p.name;
        // Logical dp map to CSS pixels, so 100 % is the phone's size.
        image.width = Math.max(1, Math.round(p.width * zoom));
        image.height = Math.max(1, Math.round(p.height * zoom));
        figure.append(image);
      }
      if (p.error) figure.append(element('div', 'error', p.error));
      if (p.hint) figure.append(element('div', 'hint', p.hint));
      return figure;
    }));
  }

  function setZoom(value) {
    zoom = Math.min(2, Math.max(0.25, value));
    vscode.setState({ zoom });
    render();
  }

  $('zoomIn').addEventListener('click', () => setZoom(zoom + 0.25));
  $('zoomOut').addEventListener('click', () => setZoom(zoom - 0.25));
  $('refresh').addEventListener('click', () => vscode.postMessage({ type: 'refresh' }));
  window.addEventListener('message', event => {
    if (event.data.type === 'state') { state = event.data.state; render(); }
  });
  render();
  vscode.postMessage({ type: 'ready' });
</script>
</body>
</html>`;
  }

  dispose() {
    clearTimeout(this._timer);
    for (const subscription of this._subscriptions) subscription.dispose();
    if (this._panel) this._panel.dispose();
  }
}

function isCSharp(document) {
  return document.uri.scheme === 'file' && (document.languageId === 'csharp' || document.uri.fsPath.toLowerCase().endsWith('.cs'));
}

module.exports = { PreviewPanel };
