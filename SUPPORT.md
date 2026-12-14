# Versioning and support policy (draft for V1)

- **Pre-V1 (`0.x`)**: any release may break source/binary compatibility. Breaking changes are listed in the [CHANGELOG](CHANGELOG.md).
- **V1 and later**: [SemVer](https://semver.org). Public API in `XenoUI.Core` and `XenoUI.StandardLibrary` only breaks on a major version. Types documented as internal are not covered.
- **Packages** are published with immutable versions; previews use `-preview.N`, release candidates `-rc.N`.
- **Platforms**: Android (validated), iOS (supported once macOS validation passes, see [V1 checklist](docs/v1-checklist.md)). .NET 10.
- **Experimental** (`experimental/*` branches, native backend): no support or compatibility promise.
- **Security**: report privately to the maintainer rather than in a public issue.
