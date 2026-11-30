# GBU MR Campus

基于 Unity 和 PICO 4 的实体校园沙盘混合现实导览原型。

## 开发环境

- Unity **2022.3.62f3c1**，安装 Android Build Support、Android SDK/NDK 和 OpenJDK。
- PICO Unity Integration SDK **3.4.0**：项目通过 Unity Package Manager 从 PICO 官方 Git 仓库获取，需要 Git 和网络访问。
- 首次打开项目时等待 Unity 导入依赖和资源。构建平台为 Android，入口场景为 `Assets/GBU_MR/CampusMR_Preparation.unity`。
- 中文提示使用 Noto Sans SC，许可见 `Assets/GBU_MR/NotoSansSC-OFL.txt`。

## 配置建筑资料

选中 `Assets/GBU_MR/CampusBuildings.asset`，在 Inspector 的 Buildings 列表编辑建筑名称、简介和标签高度。当前三个条目均为测试占位内容，不是校方确认资料。可以添加更多条目，但每项的 `id` 必须唯一；改名和排序时保持 `id` 不变，已保存的位置才会继续对应原建筑。不要把同一编号重新用于另一栋建筑。

## 现场操作（工作人员原型）

1. 首次打开时，将右手小球放到与 A、B 参考点同高度的沙盘边缘，按食指扳机确定高度。
2. 用激光落点依次对准固定 A、B 点，各按一次扳机。以后必须使用相同参考点和顺序。
3. 无存档时，按屏幕给出的建筑名称顺序采集：光点对准建筑在水平参考面上的底部位置，按扳机保存，再采下一栋。采集过程中短按并松开侧面握键，可循环切换正在采集的建筑，已有位置会标注“重记”。
4. 全部记录后进入预览；射线指向球形标记会变黄，按扳机显示对应简介。信息目前显示在头部前方的提示面板内。
5. 有存档时，完成 A、B 标定会恢复所有已记录建筑并进入预览。短按握键进入采集，优先补齐尚未记录的建筑；全部已记录时从第一栋开始，继续短按握键可切换目标。
6. 长按侧面握键两秒重新开始高度和 A、B 标定，不删除建筑存档。旧版单建筑位置会作为第一栋占位建筑的位置保留和迁移。

点位以固定建筑编号和沙盘局部坐标保存在头显 PlayerPrefs 的 `GBU_MR_Buildings_v2` 中，不会自动同步回 Git、电脑或另一台头显。卸载或清除应用数据可能删除点位，覆盖安装并非备份。程序启动仍需要工作人员标定；空间锚点自动恢复、管理员入口与多设备共享尚未实现。损坏存档会阻止覆盖，需开发人员排查。

参考面按水平面计算，激光不是实物表面的自动扫描。若建筑屋顶高出参考面，应指向建筑底部而不是屋顶。当前为工作人员验证原型，尚非访客交付版本。

## 构建与验证

打开 `Assets/GBU_MR/CampusMR_Preparation.unity`。检查 Android 平台下启用了 PICO 和 Initialize XR on Startup，可通过 `GBU MR > Check Android XR Setup` 执行检查；构建前也会自动检查，避免生成缺少 XR 加载器的 APK。由开发者手动 Build 或 Build And Run。编辑器验证不等于 PICO 真机测试。

## GitHub 访问不稳定时

仓库保持官方 Git 依赖。若下载失败，可从 PICO 获取并解压 3.4.0，在关闭 Unity 后运行：

```powershell
.\Tools\Set-PicoSdk.ps1 -LocalPath 'D:\YourPath\PICO Unity Integration SDK-3.4.0-20260226'
```

本机绝对路径只在本地使用，提交时不要携带这些 manifest/lock 改动。网络恢复后可运行 `.\Tools\Set-PicoSdk.ps1 -UseGit` 切回。每次切换完成都要重新检查 Android PICO 加载器。
