# Localization

Key-based localization resources embedded into `ShapeOfDreamsSaveManager.dll`:

- `zh-CN.json` (`Dreamtrace.Localization.zh-CN.json`)
- `en-US.json` (`Dreamtrace.Localization.en-US.json`)

Both files share an identical flat set of semantic keys (`string -> string`) using `string.Format` placeholders (`{0}`, `{1}`, ...). Unsupported game languages fall back to `en-US`.

Run `mods/save-manager/tests/run-tests.ps1` to verify 100% key parity and non-empty values.
