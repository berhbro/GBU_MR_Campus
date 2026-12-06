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

1. 在安全区域内选定同一水平面上的固定 A、B 点，并记录实体位置和顺序。将右手小球中心对准参考面高度，按扳机。
2. 先瞄准 A 并立即重复 A，再瞄准 B 并立即重复 B；黄色小球显示首次采样位置。屏幕显示重复差和 A-B 间距。可选瞄准远端 C 两次检查重复差，短按握键跳过。
3. 屏幕显示射线距离和向下角度，角度浅时提示可能放大误差。按右手 A 键新增建筑，输入名称后采集参考面上的位置；短按握键切换预设建筑。
4. 有存档时，完成标定后先检查已恢复的建筑位置；短按握键进入采集。采集重记会替换当前建筑位置。如果提示旧建筑编号不匹配或存档异常，保存会停用，应保留原有数据并联系开发人员。
5. 访客用右手射线指向建筑，按扳机打开介绍，按右手 B 关闭。工作人员同时长按双手握键两秒进入管理菜单：右手 A 新增、右手 B 选择建筑编辑、左手扳机申请重新标定（右手 A 确认、B 取消）、左手 X 返回访客模式。工作人员编辑时，左手射线指向建筑并按左手扳机选择，按面板提示操作。

详细现场准备与测量记录见 [现场标定调试指南](现场标定调试指南.md)。重复差反映采样一致性，不代表绝对精度。
点位以固定建筑编号和沙盘局部坐标保存在头显 PlayerPrefs 的 `GBU_MR_Buildings_v2` 中，不会自动同步回 Git、电脑或另一台头显。卸载或清除应用数据可能删除点位，覆盖安装并非备份。程序启动会尝试恢复已保存的空间锚点，失败时需要工作人员手动标定；此功能尚未经过 PICO 真机验证。工作人员入口尚未设置权限，多设备共享尚未实现。损坏存档会阻止覆盖，需开发人员排查。

参考面按水平面计算，激光不是实物表面的自动扫描。若建筑屋顶高出参考面，应指向建筑底部而不是屋顶。当前为工作人员验证原型，尚非访客交付版本。

## 构建与验证

打开 `Assets/GBU_MR/CampusMR_Preparation.unity`。检查 Android 平台下启用了 PICO 和 Initialize XR on Startup，可通过 `GBU MR > Check Android XR Setup` 执行检查；构建前也会自动检查，避免生成缺少 XR 加载器的 APK。由开发者手动 Build 或 Build And Run。编辑器验证不等于 PICO 真机测试。

## GitHub 访问不稳定时

仓库保持官方 Git 依赖。若下载失败，可从 PICO 获取并解压 3.4.0，在关闭 Unity 后运行：

```powershell
.\Tools\Set-PicoSdk.ps1 -LocalPath 'D:\YourPath\PICO Unity Integration SDK-3.4.0-20260226'
```

本机绝对路径只在本地使用，提交时不要携带这些 manifest/lock 改动。网络恢复后可运行 `.\Tools\Set-PicoSdk.ps1 -UseGit` 切回。每次切换完成都要重新检查 Android PICO 加载器。
