# 云岫桌宠 · YunxiuPet

<img src="Assets/pet-icon.png" alt="云岫桌宠图标" width="120">

基于 WPF 与 Win32/DWM 的 Windows 桌面宠物，以原创角色云岫为主角。云岫可以绕着屏幕和应用窗口的边缘爬行。

## 功能

- 沿屏幕工作区边缘循环爬行。
- 右键选择「切换角色（云岫 / 小龙）」即可在云岫和青蓝色小龙间即时切换。小龙采用十二帧伸缩拱背的蠕动动画，所有动作保持静音。
- 左键拎起角色时，她会摆动身体、挥动手脚挣扎；松手下落，快速甩动时带有惯性。
- 下落时自动检测可见窗口的顶部，在窗口上着陆。相互重叠或接触的普通窗口组成同一个外轮廓，角色沿外露的台阶爬行，四周窗口围成的内部空隙也可以独立环绕。将角色拖到封闭空隙中松手，她会垂直下落并沿内圈爬行。窗口位置发生小幅改变时继续跟随原内圈。
- 跟随窗口移动和缩放，窗口最小化或关闭时会重新下落。
- 拎起、下落和着陆播放对应配音，正常爬行时每隔 30–75 秒随机哼歌一次。
- 右键角色或托盘图标可暂停、调头、切换屏幕边缘、贴住当前窗口、开关声音或退出。

## 下载

前往 [GitHub Releases](https://github.com/shupian-sama/yunxiu-pet/releases/latest) 下载 Windows x64 独立 EXE，双击运行。

## 本地编译与运行

环境：Windows 10 / 11、.NET 10 SDK 与 Windows Desktop Runtime。

```powershell
dotnet run
```

发布框架依赖版：

```powershell
dotnet publish -c Release --self-contained false -o dist
```

双击 dist/YunxiuPet.exe 启动程序。

生成独立单文件版：

```powershell
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=None -o dist-standalone
```

## 动画素材

![云岫的十二帧爬行动画](Assets/crawl-v2.png)

爬行动画使用三列四行的透明 PNG 图集，共十二帧，每秒十二帧。下落和着陆姿势位于 Assets/sprites.png。Assets/struggle.png 包含六帧被拎起时的挣扎循环，程序以固定的头部为轴摆动。Assets/dragon-crawl.png 和 Assets/dragon-actions.png 分别包含小龙的十二帧蠕动及拎起、下落、着陆姿势。图标位于 Assets/pet.ico。

## 声音素材

Assets/Sounds 目录内含四段作者提供的录音，依次对应拎起、下落、着陆、哼歌。声音随动作状态切换，互动会打断当前哼歌。录音已裁剪首尾静音并转为 PCM WAV，嵌入程序中。

## 许可

源代码及文档采用 MIT 许可证。云岫是仓库作者的原创角色，角色形象、美术与配音素材随本项目公开供桌宠构建与运行使用，独立使用请联系作者。

互动灵感来自 [pukeygoddess-pet](https://github.com/NagasakiS0y0/pukeygoddess-pet)。





