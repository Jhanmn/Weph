<p align="center">
  <img src="docs/screenshot.png" alt="Weph showing tracked files, the checkpoint timeline of a Word document and the details of the selected checkpoint" width="100%">
</p>

<h1 align="center">Weph</h1>

<p align="center">
  <strong>Version history for Word, Excel and PowerPoint, stored inside the document itself.</strong>
</p>

<p align="center">
  <img src="https://img.shields.io/badge/.NET-10-512BD4" alt=".NET 10">
  <img src="https://img.shields.io/badge/UI-Avalonia-26251E" alt="Avalonia UI">
  <img src="https://img.shields.io/badge/formats-docx%20%C2%B7%20xlsx%20%C2%B7%20pptx-F54E00" alt="Formats: docx, xlsx, pptx">
</p>

<p align="center">
  <a href="#features">Features</a> ·
  <a href="#getting-started">Getting started</a> ·
  <a href="#how-it-works">How it works</a> ·
  <a href="#architecture">Architecture</a>
</p>

Every checkpoint is hidden in a Custom XML Data Store part (`customXml/itemN.xml`) of the Office
package. Office preserves that part when it saves, so the history travels with the file: e-mail it,
copy it, sync it.

## Features

- **Commit checkpoints** with a message, and see which parts of the document changed.
- **Restore any checkpoint.** Uncommitted edits are saved as a safety checkpoint first.
- **Export a copy** of any checkpoint as a standalone document without history.
- **Recover lost checkpoints** from a local backup when another app saves over the document.
- **Spot open documents** through the lock files of Microsoft Office, LibreOffice and WPS Office.

Macro-enabled files, templates and slide shows work too (`.docm`, `.dotx`, `.xlsm`, `.potx`,
`.ppsx` and others).

## Getting started

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```sh
git clone https://github.com/Jhanmn/Weph.git
cd Weph
dotnet run --project src/Weph
```

Drop a document into the window or choose **Track document**, describe its current state and select
**Commit checkpoint**.

Run the tests with:

```sh
dotnet test Weph.slnx
```

## How it works

- **Commit** — the package is split into its zip parts. Each part is stored once, addressed by its
  SHA-256 hash, so unchanged styles, themes and images are shared by every checkpoint. Parts are
  Brotli-compressed and written, with the checkpoint list, into the hidden history part.
- **Restore** — the history is extracted, the chosen checkpoint is rebuilt as the document's
  content, and all checkpoints are embedded again. Uncommitted edits are first saved as a safety
  checkpoint, so a restore never loses work.
- **Status** — relationship and content-type parts are compared semantically, so embedding the
  history does not itself count as a change.

## Architecture

The solution is layered as an onion; dependencies only point inwards.

| Project | Layer | Depends on |
| --- | --- | --- |
| `src/Weph.Engine.Domain` | Entities & domain rules (`CheckpointHistory`, `Snapshot`, `BlobStore`) | — |
| `src/Weph.Engine.Application` | Use cases (`DocumentHistoryService`, `TrackedFilesService`) and ports | Domain |
| `src/Weph.Engine.Infrastructure` | Adapters: Open XML SDK embedder, zip snapshotter, file system, JSON storage | Application |
| `src/Weph.Engine` | `WephEngineExtension` — Unity registration of the engine | Infrastructure |
| `src/Weph` | Avalonia UI (MVVM, CommunityToolkit) and the composition root | Engine |

`test/` mirrors this with one test project per layer plus `Weph.Engine.Tests` (end-to-end and
architecture rules) and `Weph.Tests` (view models, DI wiring, headless rendering).

## Where data is stored

The history lives in the documents. Weph also keeps these in the user's application-data folder
(`~/.config/Weph` on Linux, `%APPDATA%\Weph` on Windows):

| Path | Contents |
| --- | --- |
| `tracked-files.json` | The list of tracked files, only a convenience |
| `history/` | A backup of each document's history, used to recover lost checkpoints |

## Fonts

The UI uses Inter (sans), EB Garamond (editorial serif) and JetBrains Mono (metadata). EB Garamond
and JetBrains Mono live in `src/Weph/Assets/Fonts` and are licensed under the SIL Open Font
License; see the bundled `OFL-*.txt` files.
