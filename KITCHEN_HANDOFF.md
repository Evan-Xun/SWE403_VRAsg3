# VR 厨房培训 · 组内交接

使用 Unity 6000.2.5f1。打开 `Assets/_Kitchen/Restaurant/Restaurant.unity` 后点 Play。广场是选关入口，走过任一餐厅门槛就开启本轮。走出餐厅会结束本轮并卸载训练模块，建筑和玩家继续留在广场场景。

- 头显通过左摇杆移动、右摇杆连续转向（默认最高每秒 90°），头部跟踪由 OpenXR 提供。Quest 欢迎页按 A 或 X 可将面板重新定位到面前。地面追踪模式下，开始时会同步抬高偏低的视点和手柄，目标视高 1.66 米，最多抬高 0.65 米。进入训练后可以正常下蹲。
- 没接头显时，可在 Unity 编辑器用 WASD 移动、Q/E 转向，点击 Game 窗口后操作。Android 构建不编译这组键盘输入。

## 各自编辑自己的关卡

| 成员 | 独立场景 | 本关 |
| --- | --- | --- |
| A | `Assets/_Kitchen/Training/Levels/Chinese.unity` | 第 1 关，蛋炒饭和 A1–A3 |
| B | `Assets/_Kitchen/Training/Levels/Western.unity` | 第 2 关，煎鸡胸肉配沙拉和 B1–B3 |
| C | `Assets/_Kitchen/Training/Levels/Baking.unity` | 第 3 关，黄油曲奇和 C1–C3 |

在对应场景的 `Training Content` 下放本关设备、食材、碰撞区、步骤脚本和音效。它会由路由对齐到对应餐厅并在进门后启用。已有的工位锚点以餐厅中心为原点。若需对照建筑摆放，可先打开 `Restaurant.unity`，再把自己的关卡拖到 Hierarchy 中加法打开用于对照。测试时从只打开广场场景开始，运行时会自动加载关卡。组员各自保存自己的关卡文件，共用广场和路由改动集中合并。

在 `KitchenLevel` 的 `On Round Started` 接入初始化，`RoundId` 可用作本轮唯一编号。在 `On Round Ended` 停止本轮协程、音效和订阅。运行时生成的本关对象要挂在 `ContentRoot` 下，离开或重试时才会一起卸载。广场主场景现有的西餐厅道具常驻，后续若用它们参与任务，应由本关在每轮初始化时复位。已有两把夹子、烤箱、炉具和冷藏台的基础 XR 组件可继续复用。本次交接的三个模块预留给组员接入烹饪、安全事件、步骤反馈、计分及结算。

## 公共组件接入

- A 的 XR 玩家如果替换临时玩家，保留场景中的一个 `XR Interaction Manager`，并在 `PlazaLevelRouter` 重新绑定头部 Transform 和能定位到广场出生点的 `PlazaLocomotion`。入口检测只读头部位置，不要求手柄或道具碰入口。广场有 `Optional Shared Practice Point` 可接空碗教学。
- C 的结算面板可以调用当前 `KitchenLevel.Router` 上的 `RetryCurrent()`、`ReturnToPlaza()` 和 `GoToNextEntrance()`。返回按钮若需要二次确认，请在确认后调用。只有 `CanAdvance` 为 true 时才显示下一关。下一关按钮把玩家送到下一扇门外，仍需走进去才开启新关。
- 入口区域和关卡文件的绑定集中在广场的 `Training Navigation` 下。场景构建顺序为 `Restaurant`、`Chinese`、`Western`、`Baking`。

## Android 测试构建

当前配置以 Meta Quest 为测试目标，使用 Android ARM64、Vulkan 和 OpenXR。菜单中选择 **VR Culinary Academy → Build Android Test APK**，输出到 `TestBuilds`，需要 Unity 的 Android Build Support、SDK、NDK 和 OpenJDK。该包只用于组内验证当前接入进度。正式构建前仍需要完成组员模块和头显回归。

构建编号为 0.1.0 / 1。Unity 播放模式已验证从烘焙关开始，再进中式和西式，走出后卸载旧关。也测试了整关重试、前往下一扇门和回广场。头显跟踪与摇杆手感需要在 Quest 真机上复核。
