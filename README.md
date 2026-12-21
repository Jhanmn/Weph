# Weph — Word, Excel & PowerPoint History

Weph keeps the version history of an Office document **inside the document itself**. Every
checkpoint is hidden in a Custom XML Data Store part (`customXml/itemN.xml`) of the `.docx`,
`.xlsx` or `.pptx` package. Office preserves that part when it saves, so the history travels with
the file: e-mail it, copy it, sync it.

## How it works

* **Commit** — the package is split into its zip parts. Each part is stored once, addressed by its
  SHA-256 hash, so unchanged styles, themes and images are shared by every checkpoint. Parts are
  Brotli-compressed and written, with the checkpoint list, into the hidden history part.
* **Restore** — the history is extracted, the chosen checkpoint is rebuilt as the document's
  content, and all checkpoints are embedded again. Uncommitted edits are first saved as a safety
  checkpoint, so a restore never loses work.
* **Status** — relationship and content-type parts are compared semantically, so embedding the
  history does not itself count as a change.

## Solution layout (onion)

| Project | Layer | Depends on |
| --- | --- | --- |
| `src/Weph.Engine.Domain` | Entities & domain rules (`CheckpointHistory`, `Snapshot`, `BlobStore`) | — |
| `src/Weph.Engine.Application` | Use cases (`DocumentHistoryService`, `TrackedFilesService`) and ports | Domain |
| `src/Weph.Engine.Infrastructure` | Adapters: Open XML SDK embedder, zip snapshotter, file system, JSON storage | Application |
| `src/Weph.Engine` | `WephEngineExtension` — Unity registration of the engine | Infrastructure |
| `src/Weph` | Avalonia UI (MVVM, CommunityToolkit) and the composition root | Engine |

`test/` mirrors this with one test project per layer plus `Weph.Engine.Tests` (end-to-end and
architecture rules) and `Weph.Tests` (view models, DI wiring, headless rendering).

## Build & run

```sh
dotnet test Weph.slnx
dotnet run --project src/Weph
```

Tracked files are listed in `tracked-files.json` in the user's application-data folder
(`~/.config/Weph` on Linux, `%APPDATA%\Weph` on Windows). The list is only a convenience; the
history itself is always in the documents.

## Fonts

The UI uses Inter (sans), EB Garamond (editorial serif) and JetBrains Mono (metadata). EB Garamond
and JetBrains Mono live in `src/Weph/Assets/Fonts` and are licensed under the SIL Open Font
License; see the bundled `OFL-*.txt` files.
