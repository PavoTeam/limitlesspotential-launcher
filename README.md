# Game Launcher

This is the C# launcher starter. It opens a Veldrid window with an ImGui.NET
interface and the ImGui demo window enabled by default.

Requires the .NET 10 SDK. From the repository root, run:

```powershell
dotnet run --project src/launcher/Launcher.csproj
```

`Veldrid.ImGui` provides the ImGui.NET renderer and input integration;
`Veldrid.StartupUtilities` creates the window and graphics device.
