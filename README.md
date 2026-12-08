# 肖莱物语 · Scholay Tales

![肖莱物语](.github/readme/keyart.jpg)

<img src=".github/readme/heroes/rhino.png" width="96" align="right" alt="牛犀犀">

戴橙色反戴帽的小犀牛**牛犀犀**，是 [Scholay 学术](https://www.scholay.com/) 的吉祥物和代言人。喜欢这个游戏的话，也欢迎来 [scholay.com](https://www.scholay.com/) 看看，支持我们继续把它做下去。

横版清版动作游戏，带格斗连招、魂系死亡惩罚和 Roguelite 构筑。四名主角共 24 个流派，技能都很有想象力：开犀牛公交车撞进敌群，吹竖笛叫倭黑猩猩帮你装弹。Windows 与 Mac 可以跨平台局域网联机，游戏代码以 MIT 许可开源。

直接试玩可前往 [GitHub Releases](https://github.com/scholay-game/scholay-game/releases)，下载 Windows x64 或 macOS Universal 压缩包，解压后启动 ScholayGame。

## 玩法

![四名主角同屏作战](.github/readme/shots/four-heroes.png)

*第一章斯科拉学校：单人出发时四名主角一同上场，另外三人自动迎敌。*

**清版**　章节线性推进，房间清完才能前进。每章依次是普通房、精英房和关底首领，首领从本章的首领池里随机抽取。六章打完是一个周目，共三个周目，之后进入循环模式。

**格斗**　远程普攻、近战、跳跃、后跳、翻滚之间可以互相衔接，蓄力攻击会贯穿整条弹道。体术流派可以挑空、追击、砸落，打出格斗游戏式的连段。首领的大招都有预警，看准时机翻滚躲开。

<p>
<img src=".github/readme/shots/rhino-lotus.png" width="49%" alt="牛犀犀莲华：挑空">
<img src=".github/readme/shots/rhino-slam.png" width="49%" alt="牛犀犀莲华：砸地">
</p>

*牛犀犀的体术「莲华」：挑空，再落地砸出冲击环。*

**魂系**　倒下后房间重开，本局拿到的器械和试剂都保留。身上的经费掉在倒下的地方，回去就能捡回。没捡回之前再倒下，那份经费就永久消失。

**构筑**　每名角色有三条主干、六个流派，战斗中掉落的文献、材料、食物分别用来培养对应主干的流派。每局选一个主修流派，把它从初始技能一直学到终极技能，再配合器械的触发效果搭出自己的打法。

## 细节

**脑洞**　犀牛召唤老爷车和化学三角龙，大猩猩穿上中世纪重铠或化身美猴王，长颈鹿翻出扑克牌变成梅花鹿，斑马用宝贝球收服敌人、贴爆炸符。每个技能都有专门的动作。

<p>
<img src=".github/readme/shots/buck-ape-rig.png" width="32%" alt="巴克：猿之重械">
<img src=".github/readme/shots/buck-relay-toss.png" width="32%" alt="巴克把空枪抛给小猴">
<img src=".github/readme/shots/buck-relay-catch.png" width="32%" alt="巴克接住小猴扔回的枪">
</p>

*巴克穿上「猿之重械」开火；吹竖笛叫来小倭黑猩猩，开完枪把空枪往后一抛，接住小猴装好扔回来的那把继续打。*

**隐喻**　敌人大多是机甲，舱里坐着不会说话的动物。六章分别是学校、娱乐城、水族研究所、算力中心、会堂和教堂，每一章对应一个学科，也对应一种秩序。

**解谜**　第一章的物理实验室是一间趣味关，要靠实验装置过关。

## 联机与开源

- **局域网联机**：Windows 与 Mac 可以一起玩，最多四人，每人操控一名主角，相机各自跟随。队友倒地可以靠近按住按键扶起。经费和宝箱按玩家分别结算。存档留在房主电脑上，断线后可以重连回原席位。
- **单人也是四人队**：单人出发时四名主角一同上场，你操控一名，另外三名自动迎敌。
- **MIT 开源**：游戏程序、着色器和构建脚本采用 MIT 许可，个人和企业都可以修改、分发、商用。

## 图鉴

<p align="center">
<img src=".github/readme/heroes/rhino.png" width="22%" alt="牛犀犀">
<img src=".github/readme/heroes/gorilla.png" width="22%" alt="巴克">
<img src=".github/readme/heroes/giraffe.png" width="22%" alt="雅美">
<img src=".github/readme/heroes/zebra.png" width="22%" alt="热烈">
</p>

<details>
<summary><b>主角</b>：四名角色，四种武器</summary>

| 角色 | 武器 | 特点 |
| --- | --- | --- |
| 牛犀犀（犀牛） | 书包投球 | 弹药无限，投球手感扎实，召唤和载具最多 |
| 巴克（大猩猩） | 双管霰弹枪 | 一枪 9 颗弹丸，两发后需要装弹，全队最壮 |
| 雅美（长颈鹿） | 弓 | 弹药无限，冷脸淑女游侠，擅长箭雨和随从 |
| 热烈（斑马） | 彩虹法杖 | 不用换弹，挥杖发射法球，元素和符咒都会 |

</details>

<details>
<summary><b>流派</b>：三条主干 × 两个子流派 × 四名角色 = 24 个</summary>

| 主干 | 投入物资 | 子流派 I | 子流派 II |
| --- | --- | --- | --- |
| 🟢 符巫姆 Fumbo | 文献 | 驾乘 / 护甲 / 变身 | 召唤 |
| 🟡 乌斯塔 Ustadi | 材料 | 速射 | 蓄力 |
| 🔴 塔吉巴 Tajriba | 食物 | 近战技 | 体术 |

| 角色 | 符巫姆 I | 符巫姆 II | 乌斯塔 I | 乌斯塔 II | 塔吉巴 I | 塔吉巴 II |
| --- | --- | --- | --- | --- | --- | --- |
| 牛犀犀 | 驾乘召唤 | 自主召唤 | 速射 | 蓄力 | 近战技 | 体术 |
| 巴克 | 机械护甲 | 猿猴召唤 | 速射 | 蓄力 | 近战技 | 体术 |
| 雅美 | 卡牌变身 | 随从召唤 | 速射 | 蓄力 | 近战技 | 体术 |
| 热烈 | 四灵变身 | 飞弹随从 | 元素速射 | 元素蓄力 | 茅山符术 | 阴阳体术 |

每个流派有四个技能：初始核心、中级 A、中级 B、终极。局内技能栏一页九格，1–6 是六个流派的初始核心，7–9 是主修流派的中级和终极。营地试炼开放全部 24 个流派的技能。

</details>

<details>
<summary><b>战役</b>：六章、三周目、32 种敌人</summary>

| 章 | 场景 | 普通敌人 | 精英 | 首领池 |
| --- | --- | --- | --- | --- |
| 1 | 斯科拉学校 | 持盾机甲 · 外骨骼跳跃者 · 拖索机 | 双索牵引机甲 | 王子 · 咒之蛹 · 虫之蛹 |
| 2 | 卢德萨娱乐城 | 清洗工 · 显色巡检球 | 双罐喷射手 | 狄罚 · 白昼 |
| 3 | 拉科拉水族研究所 | 盲鱼群 · 拟色伏击机甲 | 合群鳍阵 | 电鳗电池 |
| 4 | 卡尔肯算力中心 | 奔袭机甲 · 固定机械臂 | 预判机甲 | 讲解员机甲 |
| 5 | 库里恩·肖莱会堂 | 联网护目镜守卫 · 传讯机甲 | 封控机甲 | 议长 |
| 6 | 特莫拉·肖莱教堂 | 自主守门者 · 护群者 | 双印守卫 | 大主教 |

周目终战：一周目巨型狮虎兽，二周目猿骑士，三周目巨型山魈，之后还有一场隐藏战。

</details>

<details>
<summary><b>物资</b>：一种货币、三类培养物资、器械与试剂</summary>

| 类别 | 条目 | 作用 |
| --- | --- | --- |
| 货币 | 经费 | 局内货币，敌人赏金，倒下时掉落 |
| 培养物资 | 文献 · 材料 · 食物 | 分别培养符巫姆、乌斯塔、塔吉巴的流派 |
| 器械 | 火种 · 破甲钉 · 烙印 · 寒霜线圈 · 磁暴电池 · 超频齿轮 · 回收器 | 拿到后本局一直生效，大多是命中时概率触发灼烧、破甲、冰寒等状态 |
| 试剂 | 回复 · 狂暴 · 冰封 | 主动使用，每种最多带 3 支 |

</details>

## 操作

| 操作 | 键盘 | 手柄 |
| --- | --- | --- |
| 远程攻击（按住蓄力） | J | X / RT |
| 近战 | K | Y |
| 后跳 / 方向 + 翻滚 | L | B |
| 跳跃 | 空格 | A |
| 技能与消耗品 | 1–9 | 十字键选格，RB 使用 |
| 交谈 / 扶起队友 | E | LT |

## 运行公开源码版

公开工程就是完整的游戏工程：四名主角的职业与技能、六章战役、首领战、剧情、存档和局域网合作，连同我们自己制作的角色、场景、界面和剧情美术。制作团队的发行版另外用了几套不能再分发素材文件的特效包和音效包，公开工程里换成了 CC0 素材或我们更早的版本，所以克隆下来构建的游戏，部分特效和音效会和发行版不同。素材的授权见[素材授权说明](ASSETS-LICENSE.md)。

1. 克隆 `https://github.com/scholay-game/scholay-game.git`。
2. 在 Unity Hub 安装项目指定的 **Unity 6000.4.11f1**，将 `unity/ScholayGame` 添加为项目并打开。
3. 打开 `Assets/_Game/Scenes/LanLobby.unity`，点击 **Play**，在大厅选择角色后进入试炼或战役。

桌面版本支持 Windows x64、Intel Mac 和 Apple Silicon Mac。维护者的试包和发版步骤见[桌面发版说明](.github/desktop-release.md)。

## 用肖莱的角色讲自己的故事

第一批开放了四名主角的文字设定、八处地点和寻找小狐獴的开场。你可以自己画、写、拍摄，做成游戏，也可以出售合规作品。公开二创时请署明原作、作者和非官方身份。例如可以在漫画末页写上：

> 本作为「作者名」基于 Scholay《肖莱物语》创作的非官方作品。原作材料采用《肖莱物语》社区创作许可 1.0。

非商业创作向所有人开放。商业项目有两条门槛：实际出品方或委托方所属集团上一完整会计年度营业收入达到人民币 1 亿元，或经营者的肖莱衍生作品最近连续 12 个月合计收入达到人民币 100 万元。首次在经营中达线的创作者，其既有作品适用 90 个自然日过渡期。计算口径、署名要求和授权范围见[《肖莱物语》社区创作许可 1.0](LICENSE-IP.md)。

## 软件许可

本仓自有游戏程序、着色器、构建脚本及其技术文档采用 [MIT 许可](LICENSE)。工程里的美术、音频和剧情素材不在 MIT 许可之内，授权见[素材授权说明](ASSETS-LICENSE.md)。个人和企业都可以使用和修改这些程序、分发副本或销售自己的软件，请保留版权和许可声明。代码中的角色名称用于标识对应的游戏对象；世界观和角色的创作授权范围见[社区创作许可](LICENSE-IP.md)。Unity Editor 和项目依赖由各自的提供方授权。

## 友链

- [<img src=".github/readme/friends/linux-do.png" width="20" height="20" alt="" align="absmiddle"> Linux.do](https://linux.do/)
- [<img src=".github/readme/friends/enterscholar.svg" width="20" height="20" alt="" align="absmiddle"> 恩特学术](https://enterscholar.com/)
- [<img src=".github/readme/friends/scholay.svg" width="20" height="20" alt="" align="absmiddle"> Scholay 学术](https://www.scholay.com/)
- [<img src=".github/readme/friends/pixellab.png" width="20" height="20" alt="" align="absmiddle"> PixelLab](https://www.pixellab.ai/)
- [<img src=".github/readme/friends/unity.svg" width="20" height="20" alt="" align="absmiddle"> Unity](https://unity.com/)
