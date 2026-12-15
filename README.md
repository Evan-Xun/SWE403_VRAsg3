# VR 厨房安全培训

在广场走进哪家餐厅，就进入哪一关。离开餐厅后回到广场，可以重新选关。

## 如何运行

1. 克隆仓库，用 Unity Hub 打开仓库根目录，编辑器版本为 **Unity 6000.2.5f1**。
2. 打开 [Restaurant.unity](Assets/_Kitchen/Restaurant/Restaurant.unity)，点击 **Play**。编辑器里用 **WASD** 移动、**Q/E** 转向。Quest 上用左摇杆移动、右摇杆转向。
3. 走过餐厅门槛即可选关，三个关卡都可以直接进入。

## 各自负责的场景

| 成员 | 场景 | 任务 |
| --- | --- | --- |
| A | [中式厨房](Assets/_Kitchen/Training/Levels/Chinese.unity) | 蛋炒饭与油锅起火演练 |
| B | [西式厨房](Assets/_Kitchen/Training/Levels/Western.unity) | 煎鸡胸肉配沙拉与交叉污染演练 |
| C | [烘焙厨房](Assets/_Kitchen/Training/Levels/Baking.unity) | 黄油曲奇与烫伤演练 |

在自己关卡的 `Training Content` 下接入道具和玩法。联调时从广场场景启动，系统会自动加载对应关卡。修改公共广场场景或路由前，先在组内同步。

## 当前进度

三间厨房、广场选关和 Android OpenXR 构建配置已完成。西餐厅已有部分设备抓取和开关交互。烹饪流程、安全演练及计分由各成员继续接入。

如需构建 Quest 测试包，在 Unity 里选择 **VR Culinary Academy → Build Android Test APK**。详细的事件接口、重试和结算接入见 [组员接入说明](KITCHEN_HANDOFF.md)。
