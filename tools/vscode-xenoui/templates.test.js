const test = require('node:test');
const assert = require('node:assert/strict');
const path = require('path');
const { validateName, findProject, namespaceFor, rewriteNamespace, templateSources, localFeed, repositoryVersion } = require('./templates');
const { isXenoProject } = require('./project-detection');

test('validates C# identifiers', () => {
  assert.equal(validateName('ProfilePage'), undefined);
  assert.ok(validateName(''));
  assert.ok(validateName('1Page'));
  assert.ok(validateName('My Page'));
});

test('finds the nearest project above a folder', () => {
  const tree = { [path.resolve('/app')]: ['App.csproj', 'Pages'], [path.resolve('/app/Pages')]: ['HomePage.cs'] };
  const readdir = dir => tree[dir] || [];
  assert.equal(findProject('/app/Pages', readdir), path.resolve('/app/App.csproj'));
  assert.equal(findProject('/elsewhere', readdir), undefined);
});

test('derives the namespace from RootNamespace or the project name, plus folders', () => {
  assert.equal(namespaceFor('/app/DemoApp.csproj', '<Project Sdk="Xeno.SDK"/>', '/app/Pages'), 'DemoApp.Pages');
  assert.equal(namespaceFor('/app/DemoApp.csproj', '<RootNamespace>Acme.Demo</RootNamespace>', path.join('/app', 'Features', 'Profile')), 'Acme.Demo.Features.Profile');
  assert.equal(namespaceFor('/app/Demo-App.csproj', '', '/app'), 'Demo_App');
  assert.equal(namespaceFor('/app/DemoApp.csproj', '', '/app/2024'), 'DemoApp._2024');
});

test('rewrites only the file-scoped namespace', () => {
  const source = 'using XenoUI.Core;\n\nnamespace XenoApp1.Pages;\n\npublic sealed class P { /* XenoApp1 */ }\n';
  assert.equal(rewriteNamespace(source, 'Demo.Screens'), 'using XenoUI.Core;\n\nnamespace Demo.Screens;\n\npublic sealed class P { /* XenoApp1 */ }\n');
});

test('recognizes XenoUI projects', () => {
  assert.equal(isXenoProject('<Project Sdk="Xeno.SDK"><TargetFramework>net10.0-ios</TargetFramework></Project>'), true);
  assert.equal(isXenoProject('<Project Sdk="Microsoft.NET.Sdk"/>'), false);
});

test('installs templates from the checkout, else from the bundled package', () => {
  const repo = path.resolve('/repo');
  const fromRepo = templateSources({
    extensionPath: '/ext', workspaceFolders: [repo],
    exists: file => file.startsWith(repo), read: () => '<XenoPackageVersion Condition="">0.1.0-preview.6</XenoPackageVersion>'
  });
  assert.equal(fromRepo.sources.length, 3);
  assert.equal(fromRepo.version, '0.1.0-preview.6');

  const bundled = templateSources({
    extensionPath: '/ext', workspaceFolders: ['/app'], exists: () => false,
    readdir: () => ['XenoUI.Templates.0.1.0-preview.6.nupkg', 'readme.txt']
  });
  assert.deepEqual(bundled.sources, [path.join('/ext', 'templates', 'XenoUI.Templates.0.1.0-preview.6.nupkg')]);
  assert.equal(bundled.version, '0.1.0-preview.6');

  assert.deepEqual(templateSources({ extensionPath: '/ext', workspaceFolders: [], exists: () => false, readdir: () => [] }).sources, []);
});

test('offers the checkout feed only when Xeno.SDK was packed', () => {
  assert.equal(localFeed('/repo', () => ['Xeno.SDK.0.1.0-preview.6.nupkg']), path.join('/repo', 'artifacts', 'packages'));
  assert.equal(localFeed('/repo', () => []), undefined);
  assert.equal(localFeed(undefined), undefined);
  assert.equal(repositoryVersion('/nowhere', () => { throw new Error('missing'); }), undefined);
});
