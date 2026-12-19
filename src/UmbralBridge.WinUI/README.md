# Companion WinUI 3 preview

This standalone x64 Windows project is outside the shipping solution. It uses the original Companion icons and the Windows App SDK runtime from NuGet. The WinForms build, installer and update channel are unchanged.

From this directory on Windows with the .NET SDK pinned in global.json and the .NET 10 runtime installed:

```powershell
dotnet restore --locked-mode
dotnet build -c Release --no-restore
dotnet run -c Release --no-build
```

The preview opens Preferences in Spanish and follows the Windows app theme. Use the top-right menu to try light and dark mode. The idle interval accepts whole minutes from 1 to 240. Saving updates only the in-memory baseline. Language and startup are demonstration values. The connection, privacy and update pages illustrate the intended flow without accessing the network, credentials, service, registry settings or media sessions. Local rule editing and backend integration are pending.

## Smoke test

Run `dotnet run -c Release --no-build -- --check-ui` on an interactive Windows desktop. This checks navigation, minute bounds, draft changes, theme switching and saving. It also checks rendering at the monitor scale, horizontal bounds with the pane collapsed, maximized and restored layouts, and access to Save by vertical scrolling at the 540 × 420 logical minimum. It writes six PNGs of the XAML content to a new temporary directory, then closes. The system caption buttons are drawn outside this content. A nonzero exit code indicates failure.
