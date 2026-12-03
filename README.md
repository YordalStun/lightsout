# Lights Out

A Windows app that covers your screens at night while the PC keeps working.

- **Blackout:** plain black on every screen.
- **Night Page:** a dim, dark e-reader page with a big clock (three layouts: Big clock, Story, Clock and notes). Your desktop shows faintly behind it in grey e-ink, refreshed only now and then so nothing flickers. Optional floating dust and paper grain.
- **AI status notes:** a small local vision model (run by [llama.cpp](https://github.com/ggml-org/llama.cpp)) reads a silent full-colour screenshot every few minutes and writes what's still in progress on the page, such as downloads, renders and installs, with time left. Nothing leaves the PC.
- Mutes the PC, keeps it awake, turns down monitor backlights (DDC/CI), pauses Windows animations, and puts it all back when you wake it with a key press.
- One portable folder: `LightsOut.exe`, `engine\`, and `data\` for settings and models.

## Download

Every push builds the portable folder on GitHub: open **Actions → Build portable app**, pick the latest run and download **LightsOut-portable**.

## Build it yourself

Requires the .NET 10 SDK on Windows.

```bash
dotnet test tests/LightsOut.Tests
```

```bash
dotnet publish src/LightsOut/LightsOut.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o out/LightsOut
```

Then put a llama.cpp Windows release into `out/LightsOut/engine/vulkan` (the `win-vulkan-x64` zip) and `out/LightsOut/engine/cpu` (the `win-cpu-x64` zip).

## Layout

| Folder | What's there |
| --- | --- |
| `src/LightsOut.Core` | Logic with no Windows parts: settings, clock wording, AI reply parsing, schedule, model file choice. Unit-tested. |
| `src/LightsOut` | The WPF app: overlay windows, screen capture, sound, backlight, shortcuts, tray, settings window, AI engine. |
| `tests/LightsOut.Tests` | xUnit tests for the core. |
| `design/` | The interactive design mock-up. |
