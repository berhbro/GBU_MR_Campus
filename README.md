# GBU MR Campus

基于 Unity 和 PICO 4 的实体校园沙盘混合现实导览原型。

## 开发环境

- Unity **2022.3.62f3c1**，安装 Android Build Support、Android SDK/NDK 和 OpenJDK。
- PICO Unity Integration SDK **3.4.0**：项目通过 Unity Package Manager 从 PICO 官方 Git 仓库获取，需要 Git 和网络访问。
- 首次打开项目时等待 Unity 导入依赖和资源。构建平台为 Android，入口场景为 `Assets/GBU_MR/CampusMR_Preparation.unity`。
- 中文提示使用 Noto Sans SC，许可见 `Assets/GBU_MR/NotoSansSC-OFL.txt`。

## 体验原型

打开应用后用右手扳机依次在固定的 A、B 参考点标定，再用指针记录一栋示例建筑的位置。用射线指向标记并按扳机查看介绍；短按握键重新记录，长按握键两秒重新标定。点位存储在头显本地，启动时需要用相同的 A、B 点重新标定。

这是单建筑测试原型，真实建筑信息、空间锚点和多设备共享尚未实现。PICO 真机支持情况以实际测试为准。
