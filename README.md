# 202411581154 — Unity 计算机动画算法技术作业

Unity 2022.3 项目，包含 OBJ 模型浏览器、参数曲线建模、四元数旋转变换、全局变形与 FFD、BVH 动作捕捉演示，以及基于物理的绳索模拟与粒子系统。

## 作业1：OBJ 模型浏览器

这是一个基于 Unity 的运行时 OBJ 浏览器。打开 `Assets/Scenes/SampleScene.unity` 并点击 **Play**，查看器会自动启动并加载 `Assets/Models/SampleCube.obj`。

### 使用方式

1. 在界面中的路径输入框填写 OBJ 文件路径，支持绝对路径和项目内的 `Assets/...` 路径。
2. 点击 **选择文件** 可在 Unity 编辑器的 Play 模式下打开文件选择面板；打包后可直接输入绝对路径。
3. 点击 **加载** 导入模型。右键旋转、中键平移、滚轮缩放，点击 **聚焦** 重新适配视图。

### 顶点数据

`ObjParser` 直接解析 OBJ 文本，不依赖 Unity 模型导入器。加载完成后，模型对象上的 `ObjLoadedModel` 组件保留：

- `SourceVertices`：OBJ 原始 `v` 顶点数组，索引与 OBJ 顶点索引一致；
- `SourceUVs` / `SourceNormals`：原始 UV 与法线数组；
- `SourceTriangleIndices`：OBJ 面三角化后的原始顶点索引；
- `RenderVertexSourceIndices`：Unity 渲染顶点到原始 OBJ 顶点的映射，用于处理 UV 接缝和硬法线拆点；
- `UnityMesh`：用于渲染的 Unity `Mesh`，可访问 `vertices`、`triangles`、`normals` 和 `uv`；
- `ParsedData`：包含顶点、法线、UV 和面的完整解析数据。

当前支持 `v`、`vt`、`vn`、`f`、负索引、注释和多边形面（三角扇拆分）；材质库和纹理暂未导入。后续可在 `ObjLoadedModel` 或其他分析脚本中扩展顶点选取、包围盒、曲率、标记和几何计算。

### 导入并保存到场景

在 Unity 菜单中选择 **Tools > OBJ Viewer > Import OBJ Into Current Scene...**，然后选择 OBJ 文件。程序会在当前场景创建模型对象，并在 `Assets/GeneratedOBJ/` 生成 Mesh 和材质资产。模型对象带有 `ObjLoadedModel` 组件；保存场景后即可保留。再次 Play 时，浏览器优先使用场景中的模型。

也可以把 `.obj` 从 Project 窗口或 Windows 文件管理器拖到 Scene 视图导入并聚焦模型。工程内的 `Assets/Models/CustomPyramid.obj` 可作为手工编辑示例；修改其中的 `v` 和 `f` 行后，可通过运行时路径或编辑器菜单加载。

## 作业二：参数曲线建模与交互

参数曲线工具在 Unity 编辑器中创建和编辑曲线。曲线由可访问的控制点数据生成，并使用 `LineRenderer` 预览。

### 创建曲线

可在菜单中选择：

- **Tools > Parametric Curves > Create Curve Object**：在当前场景中创建曲线对象；
- **Tools > Parametric Curves > Create Demo Scene**：创建并打开 `Assets/Scenes/ParametricCurveScene.unity` 示例场景；
- **Tools > Parametric Curves > Open Demo Scene**：打开已创建的示例场景；
- **GameObject > Parametric Curves > Curve Object**：从 GameObject 菜单创建曲线对象。

创建后，在 Hierarchy 中选中 `Parametric Curve`，并在 Inspector 中调整曲线类型、采样数和控制点。**Add Point** 添加控制点，**Remove Last** 删除末尾控制点，**Reset** 恢复默认点，**Rebuild** 重新生成曲线。

### Scene 视图交互

在 **Scene** 视图中直接按住鼠标左键拖动黄色的 `P0`、`P1` 等控制点。拖动会实时更新控制点数据和曲线预览，并支持 Unity Undo/Redo。滚轮缩放，右键旋转，中键平移视图。对于平面曲线，可启用 Scene 视图的 **2D** 模式方便编辑。

### 曲线类型与转换

Inspector 的 **Curve Type** 支持：

- **Bezier**：贝塞尔曲线；
- **CatmullRom**：Catmull–Rom 曲线；
- **UniformBSpline**：三次均匀 B 样条；
- **Lagrange**：拉格朗日插值曲线。

选择 **Convert To** 目标类型并点击 **Convert Curve** 可转换当前表示。转换通过对原曲线采样后重建控制点完成，因此属于近似转换，并不保证转换前后数学上完全相同。

### 数据与扩展

- `ParametricCurveModel.ControlPoints` 可访问当前控制点；控制点以对象局部坐标保存。
- `ParametricCurveMath.Evaluate` 可按参数 `t` 求曲线位置；`Sample` 可生成离散采样点。
- `ParametricCurveModel` 管理场景组件和 `LineRenderer` 预览；纯曲线算法集中在 `ParametricCurveMath`，便于后续扩展测长、曲率、路径动画、导出和曲面建模等功能。

## 作业3：四元数旋转变换演示

作业3以运行时演示的方式集成在同一场景流程中。打开 `Assets/Scenes/SampleScene.unity` 并点击 **Play**；如需演示自己的模型，先在 OBJ 浏览器中用 **选择文件/加载**，或使用 **Tools > OBJ Viewer > Import OBJ Into Current Scene...** 加载该 OBJ，再点击 **CURVES** 进入作业2，最后点击曲线界面中的 **QUATERNION**。Play 模式下，编辑器菜单会转交给运行时加载器；停止 Play 后再用该菜单才会创建并保存场景模型。作业3会使用 OBJ 浏览器当前加载的模型。点击 **BACK TO CURVE DEMO** 可返回作业2，再点击 **OBJ VIEWER** 返回作业1。

### 交互操作

1. 在界面中输入旋转轴 `(x, y, z)` 和目标角度（度）；旋转轴不能是零向量。
2. 点击 **APPLY AXIS-ANGLE**，使用 `Quaternion.AngleAxis` 将轴角转换为四元数并立即应用到旋转对象。
3. 从当前姿态到输入目标姿态，可分别点击 **ANGLE LERP**、**QUAT LERP** 和 **QUAT SLERP** 比较三种为期两秒的插值。点击 **RESET** 可回到单位姿态，并保留目标轴角，便于重复比较。
4. **ANGLE LERP** 对起点和目标的 Euler XYZ 角分量分别使用 `Mathf.LerpAngle` 插值，再转换成旋转；这种方式可能受欧拉角耦合和万向节锁影响。
5. **QUAT LERP** 使用 `Quaternion.Lerp` 做四元数线性插值并归一化；**QUAT SLERP** 使用 `Quaternion.Slerp` 沿单位四元数球面插值，角速度更均匀。
6. 点击 **COMPOSE +45°**，演示绕输入轴再旋转 45° 的四元数复合，计算顺序为 `q增量 × q当前`。点击 **SHOW -q** 可切换显示符号，观察 `q` 和 `-q` 表示同一旋转，而物体朝向不变。

演示视图显示 RGB 世界坐标轴和随物体旋转的局部坐标轴。若 OBJ 浏览器中已有加载模型，作业3会临时使用该 OBJ 作为旋转对象（包括用户选择的 OBJ）；返回曲线演示时会恢复模型原有父级和 Transform。没有可用 OBJ 时才使用默认方块。界面实时显示四元数分量 `(x, y, z, w)`、对应的 Euler XYZ 角，以及向量 `v = (1, 0, 0)` 经 `q·v` 旋转后的结果。

主要逻辑位于 `QuaternionRotationDemoController`：它负责生成场景可视化、交互界面、轴角转换、四元数复合、Euler 角插值、四元数 Lerp 和 Slerp；演示对象退出时会恢复曲线模式原有相机设置。

## 全局变形演示

菜单 Tools > Global Deformation > Open Demo Scene，然后点击 Play。支持 OBJ 导入、锥化、扭曲、弯曲和 n×n×n 控制点 FFD（n=2–6），可实时拖点或输入坐标。

完整教程见 Assets/Scripts/GlobalDeformation/使用说明.md。默认使用 StreamingAssets 内的细分示例模型，原有 OBJ 浏览器和曲线演示界面也增加了变形入口。

## BVH 动作捕捉演示

1. 打开 `Assets/Scenes/SampleScene.unity`，点击 **Play**，在 **Game** 窗口的 OBJ 浏览器中点击 **BVH**。内置步态示例会自动播放。
2. 点击 **Browse...** 选择课件 data 目录里的 `.bvh`，例如 `008b.bvh`。也可以粘贴文件路径后点击 **Load path**。**Sample** 可切回内置示例。
3. 点击 **Pause** 暂停，再用帧滑条或 **< Frame**、**Frame >** 查看单帧。**Rewind** 回到首帧。右键拖动旋转视角，滚轮缩放。
4. 用 **Skeleton scale** 调整骨长和移动距离，用 **Horizontal motion** 单独调整根节点的水平位移。设为 `0x` 可原地观察动作。**Playback speed** 调整播放时间，**Follow root** 控制相机跟随。
5. **Align ground** 用首帧最低关节对齐地面，并保留之后的抬脚和跳跃。点击 **Back to OBJ Viewer** 返回。

解析器读取 `ROOT`、`JOINT`、`OFFSET`、`CHANNELS`、`End Site`、`Frames` 和 `Frame Time`。每帧按文件声明顺序应用通道，再通过父子关节的局部变换计算预览骨架。该演示播放 BVH 骨架，暂未实现向 OBJ 网格或 Humanoid 角色重定向。

## 基于物理的动画（绳索模拟与粒子系统）

参考课件《基于物理的动画》中的质量-弹簧绳索（`Physics1.h` / `Physics2.h`）与粒子系统（`particleSystem`）实现，提供两种入口方式：

1. 打开 `Assets/Scenes/SampleScene.unity` 点击 **Play**，在 OBJ 浏览器界面点击 **绳索 / 粒子** 进入；点击面板中的 **返回 OBJ 浏览器** 可返回。
2. 或在菜单栏选择 **Tools > Physics Animation > Open Demo Scene** 打开 `Assets/Scenes/PhysicsAnimationScene.unity` 后点击 **Play**。界面顶部按钮或 `Tab` 键可在 **柔体模拟 (绳索)** 与 **粒子系统** 之间切换。

### 柔体模拟（绳索）
- 核心算法位于 `Assets/Scripts/PhysicsAnimation/RopePhysicsCore.cs`（`PhysicsMass`、`PhysicsSimulation`、`PhysicsSpring`、`RopeSimulation`）：80 个质点、79 根阻尼弹簧、半隐式欧拉积分、最大子步 `0.002s`、重力、空气阻尼及平面地面反弹/滑动摩擦/竖直吸收碰撞，并在蓝黑渐变地面上投影绳索影子。
- **交互控制**：`↑/↓/←/→`（或 `W/S/A/D`）前后左右移动绳索固定点，`Home/End`（或 `E/Q`）上下移动固定点；右键拖拽旋转视角，滚轮缩放；面板支持实时调节弹簧弹性系数、阻尼、空气阻力、地面高度与重力，并可重置或甩动末端。

### 粒子系统
- 核心算法位于 `Assets/Scripts/PhysicsAnimation/CustomParticleCore.cs`（`ParticleData`、`CustomParticleSimulation`）：1000 个独立生命周期粒子、12 色彩虹色表、原点重生机制、重力加速度 `yg = -0.8`，使用加法混合着色器（`Physics Animation/ParticleAdditive`）与转换自课件 `Particle.bmp` 的发光纹理 `Assets/Resources/PhysicsAnimation/Particle.png` 动态网格单批次渲染。
- **PPT 键盘交互**：
  - `↑/↓/←/→`：控制粒子发射方向（`xspeed` / `yspeed`）；
  - `Space`：切换彩虹颜色（也可开启面板中的自动彩虹切色）；
  - `1 / 2` 键：放大 / 缩小（调整 `zoom`）；
  - `3 / 4` 键：加快 / 减慢粒子速度（调整 `slowdown`）。
