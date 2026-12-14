# Roadmap: adoption

Focus: make XenoUI easy for .NET developers to try. Items are intentions, not promises.

## Next 4–6 weeks
1. English-first docs: README (done), MAUI comparison (done), translate quick-start and developer guide.
2. Publish preview packages (`Xeno.SDK`, `XenoUI.Core`, `XenoUI.StandardLibrary`, …) to nuget.org, so `dotnet new install` + `dotnet new xenoui` works without cloning.
3. Focused samples: Counter, Todo with `LazyColumn`, master-detail + navigation, forms + validation, NavigationScaffold with FAB, same app in MAUI and XenoUI.
4. Templates: blank app, tabs + navigation, page, component; one-command `xeno run` after creation.
5. MAUI migration guide, expanded with more snippets.

## Tooling
- Smoother Visual Studio `[Preview]` experience.
- More discoverable VS Code extension (create page, preview, deploy).
- Hot reload story (even limited).

## Community
- Enable GitHub Discussions; label `good first issue`.
- Publish benchmark methodology and an "Architecture Decision Records" page (started in [decisions-v1](docs/architecture/decisions-v1.md)).
