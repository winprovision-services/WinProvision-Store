# Fluent SVG third-party notice

This folder contains Microsoft Fluent UI System Icons in source SVG form. The MIT license text is in `LICENSE`.

## Supplied files

`owner/` originally contained 56 functional SVG files supplied by the repository owner. Thirteen multicolor interface icons were replaced by the documented MCP variants and removed after their manifest mappings changed. Twenty-one remaining monochrome SVGs had only the literal paint `#212121` changed to `currentColor`; their path geometry and filenames were not changed. The supplied folder does not include a commit, release number, or per-file source metadata, so its upstream version is recorded as unspecified in `../icon-sources.json`. Seven product marks remain outside the functional icon library and retain their own brand identity.

## MCP files

`mcp/` contains only SVG files returned by `get_icon` from `https://fluenticons.co/mcp`, downloaded from the exact versioned URLs provided by that tool. The package is `@fluentui/svg-icons` version `1.1.341`. `mcp/source-manifest.json` records the logical key, official icon name, relative file path, style, size, origin, version, URL, and SHA-256 for each downloaded SVG. The unchanged MIT text in `LICENSE` applies to these Fluent UI System Icons.

No SVG path data was copied into code or XAML. The application loads SVG files by relative path from the runtime manifest.
