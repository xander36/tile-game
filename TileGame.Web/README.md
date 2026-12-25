# No Pockets in the browser

The same game code as `../TileGame`, built for WebAssembly + WebGL with
[KNI](https://github.com/kniEngine/kni), a fork of MonoGame's XNA API that has a browser platform
(official MonoGame has none).

    cd TileGame.Web
    dotnet publish -c Release -o out        # the site is out/wwwroot: plain static files

Serve `out/wwwroot` from any web server (index.html loads everything by relative paths) and open it.
`python3 -m http.server -d out/wwwroot` works for a quick look.

- **KNI 4.2**, not 4.3: 4.3's tools need .NET 10; 4.2 runs on .NET 8 like the desktop game.
- **Content** comes from the desktop build: the project builds `../TileGame` (MonoGame's content
  builder makes the textures and font; KNI reads the same files) and copies its `Content/` folder
  into `wwwroot/Content` with `manifest.txt`, the list of files. A browser can't look in a folder,
  so `Core/GameFiles.cs` answers "does this file exist" from that list. `wwwroot/Content` is not in git.
- **The game code reads its files through `GameFiles`** (TitleContainer streams), never `File.*`,
  so the same code runs in both builds. Dev-only tools (recording, screenshots, `NP_*` variables) are
  desktop-only.
- **Differences**: Esc doesn't quit (a tab has nothing to quit to). The page stops the browser from
  acting on Tab, space, arrows, F1 and F5 so the game gets them, and wakes the sound on the first click or key.
