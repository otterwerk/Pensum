# Developing

You need the .NET 10 SDK.

```sh
dotnet test --solution Pensum.slnx
dotnet run --project src/Pensum
```

| Folder | What it is |
|---|---|
| `src/Pensum.Core` | The plan and what you can do with it, without a window |
| `src/Pensum` | The window |
| `tests/Pensum.Tests` | Tests of the plan, and clicks through the real window |
| `otter-kit` | A copy of what all Otterwerk apps share. Don't edit it here: a test fails if you do |

## Sources

A source is a place your work comes from. Azure DevOps is the first. To add one: give it a `SourceKind` in
`src/Pensum.Core/Sources/Source.cs`, put a class that is an `ISource` in its own folder next to `Sources/Azure`, and draw its
card in the settings (`src/Pensum/SourcesView.cs`).

## Working on it

- `PENSUM_DATA` points the app at another folder, so your own plan stays untouched.
- With `PENSUM_SHOTS` set to a folder, the window tests save pictures there, light and dark. The pictures in the README are those.
- Every text is written as `T("Week", "Woche")`, and a test fails when something stays English in German.
- The otter and the header picture are drawn in otter-kit. This repository only has finished copies.
- With `PENSUM_KEYRING=1`, more tests put a token into your real keyring (on Windows, the Credential Manager) and take it out again.

## Installers and releases

```sh
dotnet tool restore
dotnet build installer/Pensum.Installer -c Release -p:Version=0.1.0 -p:InstallKitBuildOnBuild=true
```

On Windows this makes the MSI, on Linux the .deb, .rpm, AppImage and Flatpak. CI installs, updates and removes the MSI on
every pull request. To release, start the **Release** workflow on `main` and type the version.
