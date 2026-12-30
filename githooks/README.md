# Git hooks

Adopted from the pattern collection and adapted for this repository (see
`docs/installation/installation.md` for the developer setup).

## Activation

```sh
sh githooks/install-hooks.sh
```

or on Windows `githooks\install-hooks.cmd`. Both set `core.hooksPath` to the committed
`githooks/` directory, so the hooks are versioned with the repository.

## What the hooks do

- **pre-commit**: blocks direct commits on `main`/`staging`; runs the XML-doc,
  razor-usage, stub and enum-coverage checks as warnings.
- **pre-push**: blocks direct pushes to `main`/`staging` (pull requests only) and runs
  the whole-repo strict checks `no-notimplemented-check.py`, `razor-usage-check.py`,
  `enum-coverage-check.py` — unfinished implementations cannot leave the machine.

## Adaptations vs. the pattern collection

- `translation-check.py` and `razor-l10n-check.py` ship in this folder but are **not yet
  wired** into `pre-commit`: this greenfield step has no localization infrastructure.
  They are reactivated when the UI steps introduce localization.
- The secret scan does not run client-side; it runs in CI (`pr-static-quality`) plus as
  repository convention tests.
