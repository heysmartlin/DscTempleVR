# DSC Temple VR（云上游名人故居 · 邓世昌故居）— Unity 6 导出版

- 本仓库是 Unity 6000.0.85f2 导出的 Android Gradle 工程，已按 PICO VibeLab「Unity 工程导出与 IL2CPP 预编译」流程处理：
  `libil2cpp.so` 本机预编译随工程提交，`buildIl2Cpp` 已禁用，清单见 `.vibelab-prebuilt.json`。
- 构建：`:launcher:assembleRelease`（IL2CPP / arm64-v8a / targetSdk 35）。
- 版本：0.2.0（Unity 6 版）。使用 PICO CLI 制作。

## 背景音乐

Android 层循环播放 `unityLibrary/src/main/res/raw/dsc_bgm.m4a`（`DscBgm.java`，在 `UnityPlayerActivity` 的 onResume/onPause/onDestroy 中启停）。

配乐：“RPG - Misty Mountains” by Hitctrl — https://opengameart.org/content/rpg-misty-mountains ，CC BY 3.0（https://creativecommons.org/licenses/by/3.0/ ），截取 32–228 秒并做淡入淡出与响度统一。
