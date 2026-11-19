const test = require('node:test');
const assert = require('node:assert/strict');
const path = require('path');
const { PreviewServerClient, resolveServer, parseResponse } = require('./preview-server');

const fake = mode => async () => ({
  command: process.execPath,
  args: [path.join(__dirname, 'test-fixtures', 'fake-preview-server.js'), mode]
});

test('parseResponse fills missing lists and rejects malformed lines', () => {
  assert.deepEqual(parseResponse('{"status":"not-xeno"}'), { status: 'not-xeno', diagnostics: [], previews: [] });
  assert.equal(parseResponse('not json').status, 'error');
  assert.equal(parseResponse('{}').status, 'error');
});

test('resolveServer prefers the setting, then the checkout, then the bundled server', () => {
  assert.equal(resolveServer({ configuredPath: '/x/server.dll', workspaceFolders: ['/repo'], extensionPath: '/ext', exists: () => true }).dll,
    path.resolve('/x/server.dll'));
  const fromRepo = resolveServer({ workspaceFolders: ['/app', '/repo'], extensionPath: '/ext', exists: file => file.startsWith(path.join('/repo')) });
  assert.equal(fromRepo.project, path.join('/repo', 'tools', 'visualstudio', 'XenoUI.PreviewServer', 'XenoUI.PreviewServer.csproj'));
  assert.equal(fromRepo.dll, path.join('/repo', 'tools', 'visualstudio', 'XenoUI.PreviewServer', 'bin', 'Debug', 'net11.0', 'XenoUI.PreviewServer.dll'));
  assert.equal(resolveServer({ workspaceFolders: ['/app'], extensionPath: '/ext', exists: () => false }).dll,
    path.join('/ext', 'server', 'XenoUI.PreviewServer.dll'));
});

test('serializes requests on one server process', async () => {
  const client = new PreviewServerClient(fake('ok'));
  try {
    const [a, b] = await Promise.all([client.render('/a.cs', 'x', 2), client.render('/b.cs', 'y', 2)]);
    assert.equal(a.project, '/a.cs');
    assert.equal(b.project, '/b.cs');
    assert.equal(a.previews[0].name, b.previews[0].name, 'same server process');
  } finally { client.dispose(); }
});

test('restarts a server that exited since the last answer', async () => {
  const client = new PreviewServerClient(fake('exit-after-one'));
  try {
    const first = await client.render('/a.cs', null, 2);
    await new Promise(resolve => setTimeout(resolve, 200));
    const second = await client.render('/a.cs', null, 2);
    assert.equal(first.status, 'ok');
    assert.equal(second.status, 'ok');
    assert.notEqual(first.previews[0].name, second.previews[0].name, 'a new process answered');
  } finally { client.dispose(); }
});

test('reports a server that dies with its last error line', async () => {
  const client = new PreviewServerClient(fake('crash'));
  try {
    const response = await client.render('/a.cs', null, 2);
    assert.equal(response.status, 'error');
    assert.match(response.message, /install \.NET/);
  } finally { client.dispose(); }
});

test('replaces a server that does not answer in time', async () => {
  const client = new PreviewServerClient(fake('silent'), { timeoutMs: 300 });
  try {
    const response = await client.render('/a.cs', null, 2);
    assert.equal(response.status, 'error');
    assert.match(response.message, /did not answer in time/);
  } finally { client.dispose(); }
});

test('reports a missing dotnet', async () => {
  const client = new PreviewServerClient(async () => ({ command: 'xenoui-no-such-dotnet', args: [] }));
  const response = await client.render('/a.cs', null, 2);
  assert.match(response.message, /dotnet was not found/);
  client.dispose();
});
