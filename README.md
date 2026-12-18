# 《邓世昌》MR 互动剧场 — PICO 4 / Unity XR

清末广府民间生活为舞台的 PICO 混合现实互动剧场。本仓库是参赛版本的**代码与工程配置**。

## 环境

| 项 | 版本 |
|---|---|
| Unity | 2022.3.62f3c1 |
| 渲染管线 | URP 14.0.11 |
| XR | PICO Integration SDK 3.4.0（`Packages/com.unity.xr.picoxr`，PICO XR 模式）+ XR Plugin Management 4.4.0 |
| glTF 导入 | com.unity.cloud.gltfast 6.10.1 |
| 目标设备 | PICO 4 / PICO 4 Ultra，Android（IL2CPP，ARM64） |
| 包名 | com.pulsecompass.dsctemplevr |

## 目录

| 目录 | 内容 |
|---|---|
| `Assets/Temple` | 宗祠场景主逻辑：站位切换（TempleVR）、剧情时刻与转场（DscStoryMoments）、可见集（DscPvs）、实地模式与现场布置（FieldMode / FieldLayout） |
| `Assets/DscInteract` | 绑定在场景原有物件上的互动：茶包盘点、账房算盘五关、研墨、倒茶、舰炮落海等 |
| `Assets/DscDog` | 互动狗：A* 绕障、追球叼回、眼球跟随、链式摇尾、跳障碍、壳层毛发 |
| `Assets/DscBirds` | 鸡鸭群与公鸡：撒米、避让、叫声限流 |
| `Assets/DscTour`、`Assets/DscZouwei` | 导览路线与人物走位 |
| `Assets/DscRehearsal`、`Assets/DscRig16`、`Assets/DscChar` | 人物排练、绑骨与表情（编辑器工具为主） |
| `Assets/DscFit1213`、`Assets/DscPlaceCheck` | 场景摆放生成与悬空/穿模检查（编辑器） |
| `Assets/ShellFur` | 壳层毛发着色器 |

## 美术资源

模型、贴图、音频体积约 5 GB，不在本仓库内（版本与本 Commit 对应，按需另行提供）。参赛评审以随附安装包为准。

## 构建

1. 用 Unity 2022.3.62f3c1 打开工程，平台切到 Android。
2. 场景：`Assets/Temple/Scenes/Temple_头显预览.unity`（由 `Temple_摆放_1213.unity` 经编辑器批处理 `DscHmdPack.Batch` 生成：贴图 ASTC 副本、可见集烘焙、按材质合并、翻面修正）。
3. `File > Build Settings > Build`，或命令行 `-executeMethod DscHmdPack.Batch`，输出 `Builds/TempleVR_preview.apk`。

## 版权

© 2026 脉冲罗盘科技（广州）有限责任公司。保留所有权利。第三方组件按各自许可证使用（PICO SDK、Unity 包等见各包内 LICENSE）。

## Android 构建（VibeLab 云打包）

仓库根目录同时是一个 Android Gradle 工程，由 Unity 在打 v24 包时导出（launcher/ + unityLibrary/，已含编译好的 libil2cpp.so 和场景数据），不需要 Unity 和美术源文件就能出包：

```
./gradlew assembleRelease      # 输出 launcher/build/outputs/apk/release/launcher-release.apk
```

需要 JDK 11+ 和 Android SDK（compileSdk 34、build-tools 34.0.0），Gradle 7.5.1 由 wrapper 下载，Android Gradle Plugin 7.4.2。本机实测出包大小与参赛 v24 安装包一致（555,940,680 字节）。

## v24b：背景音乐（v0.1.3）

- 在 v24 基础上加入循环背景音乐，只改 Android 层：`unityLibrary/src/main/java/com/unity3d/player/DscBgm.java`，在 `UnityPlayerActivity` 的 onResume / onPause / onDestroy 里播放、暂停、释放；音频文件 `unityLibrary/src/main/res/raw/dsc_bgm.m4a`（约 3 MB）。Unity 场景与美术数据和 v24 完全相同。
- 音量 0.2，避免盖过人物配音。
- 音乐署名：“RPG - Misty Mountains” by Hitctrl – https://opengameart.org/content/rpg-misty-mountains ，CC BY 3.0。
