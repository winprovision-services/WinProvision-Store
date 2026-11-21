# Fluent SVG third-party notice

This folder contains Microsoft Fluent UI System Icons in source SVG form. The MIT license text is in `LICENSE`.

## Supplied files

`owner/` contains the 56 functional SVG files supplied by the repository owner. The SVG bytes and filenames are preserved. The supplied folder does not include a commit, release number, or per-file source metadata, so its upstream version is recorded as unspecified in `../icon-sources.json`. Seven product marks from that folder were excluded from the functional icon library; they remain outside this library and retain their own brand identity.

## MCP files

`mcp/` contains only SVG files returned by `get_icon` from `https://fluenticons.co/mcp`, downloaded from the exact versioned URLs provided by that tool. The package is `@fluentui/svg-icons` version `1.1.341`. `mcp/source-manifest.json` records the logical key, official icon name, relative file path, style, size, origin, version, URL, and SHA-256 for each downloaded SVG.

No SVG path data was copied into code or XAML. The application loads SVG files by relative path from the runtime manifest.
