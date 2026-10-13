// Speaks the XenoUI.PreviewServer protocol for tests. Behaviour from argv[2]:
// "ok" answers every render, "exit-after-one" answers once then exits,
// "silent" never answers, "crash" writes to stderr and exits.
const readline = require('readline');
const mode = process.argv[2];
if (mode === 'crash') {
  process.stderr.write('You must install .NET to run this application.\n');
  process.exit(1);
}
readline.createInterface({ input: process.stdin }).on('line', line => {
  const request = JSON.parse(line);
  if (request.command === 'shutdown') process.exit(0);
  if (mode === 'silent') return;
  process.stdout.write(JSON.stringify({ id: request.id, status: 'ok', project: request.file, previews: [{ key: 'k', name: String(process.pid) }] }) + '\n');
  if (mode === 'exit-after-one') process.exit(0);
});
