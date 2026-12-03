LIGHTS OUT
==========

A layer over Windows for nights when the PC has to stay on next to your bed.

  Blackout     Plain black on every screen.
  Night Page   A dim, dark e-reader page with a big clock. Your desktop shows
               faintly behind it in grey, like a switched-off e-reader.

GETTING STARTED
  1. Unzip this folder anywhere you like (Desktop, Documents, a USB stick).
  2. Run LightsOut.exe. The settings open, and a moon appears in the tray.
  3. Press Win+Alt+L for Night Page, or Win+Alt+O for Blackout.
     Press any key to wake the screens again.

  The first time, Windows SmartScreen may say "Windows protected your PC",
  because this app isn't signed. Click "More info", then "Run anyway".

WHAT'S IN THE FOLDER
  LightsOut.exe   The app.
  engine\         The local AI engine (llama.cpp). vulkan\ runs on NVIDIA, AMD
                  and Intel graphics cards; cpu\ is the fallback.
  data\           Made on first run: your settings, downloaded AI models and a log.
  licenses\       Licences for the font and the AI engine.

  Everything stays inside this folder. To move it, close Lights Out (tray icon,
  Quit) and move the whole folder. To remove it, delete the folder (and turn off
  "Start with Windows" first if you turned it on).

AI STATUS NOTES
  Settings > AI status notes > download a model (Qwen2.5-VL 3B is a good start,
  about 3 GB). Every few minutes Lights Out silently copies your screens in full
  colour, without showing anything, and asks the model what is still in
  progress: downloads, renders, installs, updates. The answer is written on the
  page. Screenshots are kept in memory only and never leave the PC.
  Use "Test on my screen now" to try it during the day.

TIPS
  * Turn on Do Not Disturb in Windows so pop-up notifications can't light the
    screen. Lights Out mutes their sound either way.
  * "Turn down the monitor backlight too" works on most external monitors.
    If a monitor ever stays dim, start Lights Out again and it will put the
    brightness back.
