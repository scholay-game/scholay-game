# 美术、音频和剧情素材的授权

本仓库的游戏工程（`unity/ScholayGame/Assets`）带有《肖莱物语》的美术、音频和剧情素材。程序部分的授权见 [LICENSE](LICENSE)（MIT），这里说明素材。

## Scholay 制作的素材

工程里由 Scholay 制作的角色、敌人、场景、界面、图标、剧情插图、特效、配音、音效和剧情文字，采用[《肖莱物语》社区创作许可 1.0](LICENSE-IP.md)。这就是该许可第一节所说“权利人以后明确标注采用本许可的具体材料”。使用条件、署名方式和商业门槛都以该许可为准。

## 第三方素材

| 素材 | 位置 | 授权 |
| --- | --- | --- |
| 音乐三首，Juhani Junkala（SubspaceAudio） | `Assets/_Game/Resources/GameAudio/*.ogg` | CC0 1.0，见 `Assets/StreamingAssets/Audio-Credits.txt` |
| PVFX Foundry 像素特效 | `Assets/_Game/Resources/FxLib` 的一部分 | CC0 1.0，见 `Assets/StreamingAssets/VFX-Credits.txt` |
| Kenney Particle Pack、Impact Sounds、RPG Audio | `FxLib` 和 `GameAudio` 的一部分 | CC0 1.0 |
| 霞鹜文楷（LXGW WenKai） | `Assets/_Game/Resources/Fonts` | SIL Open Font License 1.1，全文在同目录的 `LXGWWenKai-OFL.txt` |
| Jersey 10（伤害数字） | `Assets/_Game/Resources/Fonts` | SIL Open Font License 1.1，全文在同目录的 `Jersey10-OFL.txt` |

## 和发行版一样

公开工程里的特效和音效和制作团队发布的桌面版完全相同：都是我们自己制作的（像素特效、发光特效、音效），加上上表的 CC0 素材。早先的版本用过几套不允许再分发素材文件的包，现在游戏里已经不再使用它们。

署名文件（`Assets/StreamingAssets/*-Credits.txt`）里提到的 `asset-library`、`scripts/build_fxlib.py` 等是制作团队开发仓库里的素材库和生成脚本，不在本仓库里；游戏用到的成品都在 `Assets` 里。

`.github/readme` 里的图片只用于本仓库的说明页，其中的友链标识归各自的权利人所有，见 `.github/public-media.json`。
