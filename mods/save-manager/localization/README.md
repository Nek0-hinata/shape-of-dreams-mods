# Chinese / English UI

The scope is Simplified Chinese and English. Chinese locales use Simplified Chinese; other languages use English. The saved in-game language takes priority over the OS recommendation, which is only used before a profile language is available.

`catalog.json` is embedded in the DLL as `Dreamtrace.Localization.json`. Keys combine the Chinese source, U+001F, and English source so short and long labels with identical English text cannot overwrite each other. Missing resources or new keys fall back to readable source strings. No language downloads or new runtime dependencies are required.

`Text(zh, en)` and native text bindings use the same resolver. Capture status and confirmation presentation with `SaveManagerLocalization.Capture`; render functions must only format already available values and must not perform actions. They run once per supported language, and the resulting immutable text switches without re-running an operation or retaining its game objects.

The slot list rebuilds on game-language changes; official descriptions are read from the stored Continue payload and rendered through the game's localization. Save contents, user names and tags are never rewritten for translation. Historical summaries remain a fallback when an old save is unreadable. Dates parse using invariant rules and display using the selected UI culture.

After editing source pairs, run `python qa/check-localization.py --sync`, review both translations, then run `python qa/check-localization.py`, `qa/run-localization.ps1`, build and the standard regressions. The localization harness uses small game-language stubs and the actual production resolver/resource; it does not replace in-game UI verification.
