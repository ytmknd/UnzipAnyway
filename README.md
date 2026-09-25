# UnzipAnyway

<img src="src/Assets/app.png" width="96" alt="UnzipAnyway icon">

A small Windows tool that extracts ZIP files that Windows Explorer fails to extract.

## Why

Windows Explorer's built-in ZIP extraction silently fails (or reports a vague error) on some archives, for example:

- **Long file names.** Archives with long, deeply nested names, especially multi-byte names such as Japanese, exceed an internal path limit in Explorer's ZIP handler. Nothing gets extracted, even though the archive itself is valid.
- **File name encoding.** Archives created on other systems may store names in Shift_JIS or in UTF-8 without the UTF-8 flag, which produces garbled names.
- **Names that are invalid on Windows.** Entries containing `: ? * | < > "`, reserved names such as `CON` or `NUL`, or names ending with a dot or space.
- **AES-encrypted archives.** Explorer can extract only traditional ZipCrypto-encrypted archives. It can't open AES-encrypted archives, such as those created with 7-Zip's AES-256 option.

UnzipAnyway handles all of these.

## Features

- Extracts paths longer than 260 characters.
- Detects file name encoding automatically (UTF-8 flag, strict UTF-8 check, falls back to Shift_JIS / CP932).
- Replaces characters that Windows doesn't allow with full-width equivalents (`:` → `：`, `?` → `？`, …), prefixes reserved names with `_`, and trims trailing dots and spaces.
- Avoids double nesting: if every entry is inside a single top-level folder, that folder becomes the destination instead of `<zip name>\<folder>\...`. This keeps paths short.
- Never overwrites files: existing folders or files get a ` (2)`, ` (3)`, … suffix.
- Protects against zip-slip: entries that would be written outside the destination are skipped.
- Keeps the original timestamps of extracted files.
- Extracts password-protected archives that use ZipCrypto or WinZip AES (128/192/256-bit) encryption.
  - Passwords with non-ASCII characters, such as Japanese, are tried as both UTF-8 and Shift_JIS, because archivers differ in how they encode them.
  - A wrong password is detected, and you're asked again.
  - Every extracted file is checked against its stored CRC-32, so wrong passwords and corrupted data don't go unnoticed.

## Usage

`UnzipAnyway.exe` is a self-contained single file. You don't need to install the .NET runtime.

### GUI

- Drag and drop one or more ZIP files onto the window or onto `UnzipAnyway.exe` itself.
- Or click the drop area to pick files.

Files are extracted next to the ZIP file. By default, the destination folder opens in Explorer when extraction finishes.

If an archive is password-protected, a password dialog appears. Passwords that worked are kept in memory until you close the app, and they're tried first for the next archive. This way, you don't need to type the same password again for a batch of archives. Passwords are never saved to disk.

**Tip:** Put a shortcut to `UnzipAnyway.exe` in your Send To folder (type `shell:sendto` in the Explorer address bar). You can then right-click a ZIP file and choose **Send to → UnzipAnyway**.

### Command line

```
UnzipAnyway.exe --cli [--password <password>]... archive1.zip [archive2.zip ...]
```

- `--password` can be given more than once. Each password is tried in order for every encrypted archive.
- In CLI mode, you aren't prompted for a password. An encrypted archive without a matching password fails with an error.
- The exit code is `0` on success, `1` if any archive failed, and `2` for invalid arguments.

**Note:** A password given on the command line can be visible to other processes and may be saved in your shell history.

**Note:** `UnzipAnyway.exe` is a GUI-subsystem app, so console output appears only when you redirect it, for example `UnzipAnyway.exe --cli a.zip > log.txt`.

## Limitations

- AES passwords are always encoded as UTF-8, which matches WinZip and 7-Zip. An AES archive whose password was encoded as Shift_JIS can't be opened.
- Doesn't support PKWARE Strong Encryption (SES) or split archives (`.z01`, `.z02`, …).
- Files whose full path exceeds 260 characters are extracted, but some applications, such as older Office versions, may not open them. The log shows a warning for such files.

## Building

Requires the .NET 8 SDK or later.

```
# Self-contained single-file executable (no runtime needed, ~70 MB)
dotnet publish src -c Release -r win-x64 --self-contained true ^
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true ^
  -p:EnableCompressionInSingleFile=true -p:DebugType=none -o dist

# Framework-dependent single file (small, requires .NET 8+ Desktop Runtime)
dotnet publish src -c Release -r win-x64 --self-contained false ^
  -p:PublishSingleFile=true -o dist
```

## Project layout

| File | Description |
| --- | --- |
| `src/Extractor.cs` | Extraction logic: encoding detection, password handling, CRC verification, name sanitizing, and path handling |
| `src/MainForm.cs` | WinForms UI with drag and drop |
| `src/PasswordDialog.cs` | Password prompt |
| `src/Program.cs` | Entry point for GUI and `--cli` mode |
| `src/app.manifest` | Long-path awareness and per-monitor DPI |
| `src/Assets/app.ico` | Application icon |
| `src/Assets/make_icon.py` | Regenerates `app.ico` / `app.png` (requires Pillow: `python src/Assets/make_icon.py`) |

## Third-party software

- [SharpCompress](https://github.com/adamhathcock/sharpcompress) (MIT License) reads ZIP archives, including ZipCrypto- and AES-encrypted ones.
- The self-contained executable bundles the .NET 8 Runtime and the Windows Desktop Runtime (both MIT License).

See [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md) for details and full license texts.

## License

UnzipAnyway is released under the [MIT License](LICENSE).

When you redistribute `UnzipAnyway.exe`, include `LICENSE`, `THIRD-PARTY-NOTICES.md`, and the `licenses` folder.
