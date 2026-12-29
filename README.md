# 疯狂的兔子 · Windows 桌宠

**[下载 v0.2.0 Windows 64 位单文件版（EXE）](https://github.com/whitelisaxnsag9325-alt/sunyuheng/releases/download/v0.2.0/Bwaa-v0.2.0-win-x64.exe)**　 [最新版与校验值](https://github.com/whitelisaxnsag9325-alt/sunyuheng/releases/latest)　 [历史版本](https://github.com/whitelisaxnsag9325-alt/sunyuheng/releases)

下载后直接双击 EXE。若旧版正在运行，请先右键托盘里的兔子图标选择「退出」，再打开新版。

兔子会跟着你打字、移动鼠标和点击。双击兔子，它会举起两只手。v0.2.0 重做了头颈轮廓和表情，调整了抬腕、落键和握鼠的动作。

![演示打字、鼠标移动、左右键和举手互动的动画](media/preview.gif)

动图用浅蓝色衬底展示模型。程序在桌面上显示为透明背景，默认位于主屏右下角。

## 第一次使用

在 Windows 10 或 11 的 64 位电脑上直接运行 EXE，无需安装。需要 .NET Framework 4.8 和支持 OpenGL 3.3 的显卡驱动。本版未做代码签名。

| 操作 | 效果 |
| --- | --- |
| 在其他窗口打字 | 左右手按键位分工，键帽下沉，前沿灯光标出落点 |
| 移动鼠标 | 眼睛看向光标，头部跟转，右手带动小鼠标 |
| 按鼠标左、中、右键或滚动滚轮 | 对应按键下压或滚轮转动 |
| 拖动兔子 | 移到当前屏幕或另一块屏幕 |
| 双击兔子 | 举手张嘴。敲键或点击可提早回到工作状态 |
| 右键兔子或托盘图标 | 播放演示、调节大小、切换键鼠联动和鼠标穿透、隐藏或退出 |

开启穿透或隐藏后，左击托盘里的兔子图标，或再运行一次 EXE 即可唤回。位置和大小仅在当前运行期间生效。

## 输入与隐私

默认开启键鼠联动。程序通过 Windows Raw Input 接收按下、松开和滚轮事件，通过光标位置驱动视线。按键状态仅用于本机动画，不转换为输入文本，不写入日志，也不联网。由于键位会亮起，分享屏幕或输入敏感内容前可右键关闭「键鼠联动」。隐藏桌宠也会停用输入监听。

桌宠键盘有 65 个键位，功能键和数字小键盘等会映射到已有键位。连续快速输入时，多个键可以同时亮起，每只手优先跟随最近的落点。

## 从源码构建

在仓库根目录运行 PowerShell 7。

```powershell
.\build.ps1 -Test
.\bin\Bwaa.exe
```

脚本调用 Windows 自带的 .NET Framework x64 C# 编译器。程序内嵌着色器和图标，模型在启动时创建。运行不依赖预览动图、视频播放器或外部贴图。

```powershell
.\build.ps1 -Preview
.\bin\Preview.exe .\out 480 30
```

第二条命令用同一套渲染器输出 7.5 秒的透明 PNG 序列。最后一个参数设为 0 可导出几张关键帧并测试离屏渲染耗时。预览按键只作用于模型。

- `src/Host.cs` 和 `src/Native.cs` 管理透明窗口、托盘、输入和刷新时钟。
- `src/Pose.cs` 与 `src/Acting.cs` 共同控制视线、表情、呼吸和手部动作。
- `src/Scene.cs`、`src/Sculpt.cs`、`src/Mesh.cs` 和 `src/Desk.cs` 生成兔子、键盘和鼠标的三维网格。
- `src/Gpu.cs`、`src/bwaa.vert` 和 `src/bwaa.frag` 负责离屏绘制、形变和材质。
- `tests/InputTests.cs` 用合成事件检查输入解码与联动，不向系统注入按键。
- `.\build.ps1 -Test -Measure` 检查输入、动作轨迹与画面边界。`.\tests\Check-Desktop.ps1` 会短暂打开测试窗口，使用合成事件检查桌面交互。

这是个人制作的非官方桌宠。
