# 沙盘空心菱形标记

原创矢量绘制资源，中心和背景为真正透明。PNG 为 512 × 768 RGBA，采用超采样抗锯齿；不是从概念效果图裁切。

| 文件 | 用途 |
| --- | --- |
| Diamond_Normal.png | 青蓝色常态菱形 |
| Diamond_Hover.png | 射线指向时的较粗亮青色菱形，含轻微柔光 |
| Diamond_Mask.png | 白色常态遮罩，可用 SpriteRenderer.color 或 UI Image.color 着色 |
| Diamond_Stem.png | 独立引导线，可保持不动 |

所有图片采用相同画布和中心，切换常态、高亮时不会产生位置偏移。菱形中心的 Sprite pivot 为 `(0.5, 0.65625)`，Pixels Per Unit 为 9200，物体缩放为 1 时可见菱形宽约 4 cm。引导线使用相同 pivot；与菱形同位置叠放即可。

导入配置：Sprite / Single、Full Rect、Bilinear、Clamp、无纹理压缩、保留 Alpha；不自动生成物理形状。无需安装 SVG 插件即可使用 PNG。图片的剩余空白区域是透明留白，不代表可见图标宽度。

建议的预制体结构：

```text
MarkerAnchor             固定建筑锚点；保留独立射线点击区域
  Billboard              交互逻辑将此节点朝向相机
    Stem                 SpriteRenderer：Diamond_Stem
    FloatingDiamond      SpriteRenderer：Diamond_Normal / Diamond_Hover
    Label                名称；保持相对于 Billboard 不动
```

动画建议：只修改 FloatingDiamond 的局部 Y 坐标：`baseY + 0.003 * sin(2π * time / 2)`，即上下 ±3 mm、周期 2 秒。点击区域、引导线和名称均不跟随跳动。高亮切换图片时保持同一 Transform、同一缩放。需要更容易点击时，单独设置直径约 8–12 cm 的不可见碰撞体，密集建筑应缩小以避免重叠。

CampusBuildingMarker 已使用这些资源替换建筑蓝球：根节点保持单位缩放，独立球形碰撞体半径 5 cm，只让可见菱形上下浮动 ±3 mm、周期 2 秒；名称、引导线和点击区域保持相对稳定。射线指向时切换高亮图片，右手查看资料与左手编辑继续使用原有 HitArea。名称面板宽约 18 cm，并按距离在有限范围缩放。

CampusMR_Preparation 场景的 Calibration Manager 已显式引用常态、高亮及引导线 Sprite，构建时会随场景打包。标定起始高度小球、A/B 黄色参考球和激光落点小球保持原样。建筑坐标保存格式及标记的参考高度偏移也保持原样。

SVG 可编辑源稿位于项目根目录 `ArtSource/DiamondMarker/`，高亮柔光由生成器添加。通过 `python Tools/Generate-DiamondMarkerArt.py` 可重建图片和预览，需要 Pillow。静态及动态预览在项目根目录 `output/diamond-marker/`。
