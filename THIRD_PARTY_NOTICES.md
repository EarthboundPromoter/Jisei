# Third-party components

Jisei's own source is under the [MIT License](LICENSE). These components keep
their own licenses. The libraries ship unmodified, as separate files loaded at
runtime, so you can replace any of them with your own build.

- **Prism** 0.18.2 (`prism.dll`) by Ethin Probst and contributors: MPL-2.0.
  Its licence, its NOTICE and the licences of the libraries inside it,
  including the NVDA Controller Client by NV Access, are in
  `third_party/prism` in the source and `licenses\prism` beside `Jisei.dll`.
  Source: https://github.com/ethindp/prism
- **BepInEx 5** (`BepInEx\core`) by the BepInEx team: LGPL-2.1, in
  [BEPINEX_LICENSE.txt](BEPINEX_LICENSE.txt). Source:
  https://github.com/BepInEx/BepInEx. It ships with:
  - Unity Doorstop (`winhttp.dll`), LGPL-2.1: https://github.com/NeighTools/UnityDoorstop
  - HarmonyX, MonoMod and Mono.Cecil, all MIT, in
    [BEPINEX_PARTS_LICENSE.txt](BEPINEX_PARTS_LICENSE.txt):
    https://github.com/BepInEx/HarmonyX,
    https://github.com/MonoMod/MonoMod,
    https://github.com/jbevain/cecil
- **The key-graph** (`src/Graph`) from
  [wotr-access](https://github.com/bradjrenshaw/wotr-access) by Bradley
  Renshaw: zlib, in [src/Graph/LICENSE](src/Graph/LICENSE). It is compiled
  into `Jisei.dll`, unaltered.
- **miniz** (`installer/third_party/miniz`) by Rich Geldreich and
  contributors: MIT, in its `LICENSE` file. It reads zip files in the
  installer, and is compiled into `JiseiInstaller.exe` with its licence.
