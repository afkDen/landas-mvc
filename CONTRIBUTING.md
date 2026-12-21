# Contributing

`main` always builds and passes its tests. Changes reach it through a pull request.

## Branches

Start from an up-to-date `main` and name the branch after the work:

- `feature/saved-places` for something new
- `fix/report-photo-rotation` for a bug
- `docs/setup-steps` for documents
- `chore/update-packages` for upkeep

Keep one topic per branch. Only one open branch at a time should add an EF Core migration, because two migrations made in parallel conflict in the snapshot file.

## Commits

Write `type(scope): summary` in the present tense, for example `feat(reports): let walkers edit their own report`. If the reason is not obvious from the summary, add it in the body.

## Pull requests

1. Run `dotnet build -warnaserror` and `dotnet test`.
2. Open the pages you changed at phone and desktop width.
3. Push the branch and open a pull request that says what changed and how you checked it.
4. Merge with a merge commit once the checks pass, then delete the branch.

If you add a setup step, a table or a route, update `README.md`, `ARCHITECTURE.md` or `SPEC.md` in the same pull request.
