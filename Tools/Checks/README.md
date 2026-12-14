# 建筑管理面板回归检查

本目录保留在开发过程中已执行的 Unity 编辑器检查片段。`.cs.txt` 文件不属于运行时脚本，不会进入 APK。将文件全文作为 Unity MCP 的 `execute_code` 工具的 `code` 参数执行；操作前退出 Play 模式，并连接本项目的 Unity 编辑器。

- `PanelSmokeCheck.cs.txt`：双手射线、按钮禁用、翻页、编辑页刷新、删除确认与取消、同帧双手点击保护、关闭面板及入口隐藏；生成面板截图。
- `PanelHostSmokeCheck.cs.txt`：实际业务回调进入移动流程、取消保留原位置、关闭返回和存档保护。
- `ModeAndDeleteRegression.cs.txt`：独立开发人员模式、兼容旧存档、首次启动清理未标定记录、删除未标定与预设建筑、重载后不复现、保留坐标、空列表及退出开发人员模式。
- `AnchorTriggerGuardCheck.cs`：独立 Mono 检查程序，反射调用按项目实际编译参数生成的 `Assembly-CSharp.dll`，验证恢复中及恢复失败状态下反复按扳机不会进入重新标定，也不会改变恢复代次。参数依次为被检查程序集、项目 `Library/ScriptAssemblies`、Unity `Managed/UnityEngine` 目录。该检查只覆盖恢复输入的早退逻辑，不验证 Unity 原生 API、PlayerPrefs、XR 或实际锚点恢复；外部 Mono 可能输出未绑定 Unity 原生调用的诊断。
- `DeploymentSigningCheck.cs`：独立 Mono 只读检查，加载实际编译的编辑器程序集，使用真实 APK 验证公开签名解析、一致签名允许、不同或空签名拒绝。参数依次为编辑器程序集、Unity `Editor/Data`、项目 `Library/ScriptAssemblies`、新 APK、通过 `adb pull` 读取的现有 APK 副本；当前检查使用内置 Android build-tools 34.0.0。不会安装、卸载或清除头显数据，不替代 Unity Build And Run 拦截流程的真机验收。

检查使用临时预览场景，不保存实际场景。存档回归检查会备份并在 `finally` 中恢复编辑器中的两项建筑 PlayerPrefs，不连接或修改头显存档。截图与检查结果输出至项目根目录 `output/building-panel/`，该目录不提交到仓库。

这些检查覆盖编辑器逻辑；头显中的手柄输入、系统键盘、空间锚点与最终观看效果仍需真机检查。
