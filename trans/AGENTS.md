# Translation Sync Instructions

Follow these rules whenever asked to update, sync, or create translation files in this directory (`src/launcher/trans/`):

1. **Master Template Location:**
   - `english.json` is generated at runtime and is **not** stored in this source directory.
   - Read `build/Release/net10.0/trans/english.json` (relative to the workspace root, or `../../../build/Release/net10.0/trans/english.json` from this folder) as the single source of truth for all required keys and their exact order.
   - If `build/Release/net10.0/trans/english.json` does not exist, notify the user to build/run the Release configuration first instead of guessing keys.

2. **Target Files:**
   - Update every `*.json` file inside `src/launcher/trans/` (e.g., `spanish.json`, `portuguese.json`, `turkish.json`), or create a new `<language>.json` in this directory if requested.
   - Never copy or commit `english.json` into `src/launcher/trans/`.

3. **Key Ordering & Incremental Sync:**
   - **Sort keys to match `english.json`:** The resulting JSON object must have its keys in the exact same order as `english.json`.
   - Keep existing valid translations untouched unless the English source meaning changed.
   - Add any missing keys from `english.json`.
   - Remove obsolete keys that no longer exist in `english.json`.
   - Set `"language"` to the native name of the target language (e.g., `"Español"`, `"Português"`, `"Türkçe"`).

4. **Tone & Style:**
   - Use a **formal, polite, and professional register** across all target languages (e.g., formal *"usted"* instead of informal *"tú"* in Spanish, formal *"vous"* in French, *"Sie"* in German, polite *"siz"* in Turkish, etc.).

5. **Strict Whitespace, Token & Formatting Rules:**
   - **Preserve all leading, trailing, and internal whitespace:** Keep spaces like `"  [internal]"`, `" [internal]"`, `"  checking..."`, or `"                                   Install/update a package"` with the exact same spacing and indentation as in `english.json`.
   - **NEVER** translate, reorder, or modify C# format placeholders (`{0}`, `{1}`, `{0:HH:mm:ss}`, `{0,-24}`).
   - **NEVER** translate CLI executable names, flags, or file paths (`LPLauncher`, `--help`, `--version`, `--game`, `lp/manifest.json`, `settings.json`, `assets.zip`, `liblist.gam`).
   - **NEVER** translate proper nouns or technical terms (`Half-Life`, `Steam`, `GitHub`, `Discord`, `Discord RPC`, `ImGui`, `HammerTime`, `OAuth`).
   - Preserve escape sequences such as `\n` and `\t` exactly as they appear in `english.json`.

6. **Output Format:**
   - Write valid UTF-8 JSON (without BOM).
   - Put one key/value property on each line.
   - Do not use indentation, tabs, or spaces around JSON separators (`:` and `,`).
   - Format the root object as `{` on its own first line, each property as `"key":"value"`, and `}` on its own final line.
   - End the file with exactly one newline.
