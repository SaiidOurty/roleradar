# Role Radar

Follow [CONTRIBUTING.md](CONTRIBUTING.md) for every change: the layer rules, the "use the existing homes" table (don't re-implement pay maths, category links, liveness, plurals or test setup), one main type per file, no database queries or calculations in `.razor` pages.

- Build: `dotnet build RoleRadar.slnx`. Tests run in CI (`dotnet test`); Windows Smart App Control may block running freshly built binaries locally.
- Design rules for the UI are in [docs/DESIGN.md](docs/DESIGN.md).
- `main` is protected: branch, open a PR, wait for the `test` and `docker` checks.
