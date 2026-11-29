using UnityEngine;

namespace PhysicsAnimation
{
    public enum PhysicsDemoMode
    {
        Rope = 0,
        Particles = 1
    }

    /// <summary>
    /// Interactive Unity runtime controller for both:
    /// 1) Mass-spring soft-body rope simulation (柔体模拟 - 绳索)
    /// 2) Custom 1000-particle additive billboard system (粒子系统)
    /// </summary>
    public sealed class PhysicsAnimationDemoController : MonoBehaviour
    {
        public const string SceneName = "PhysicsAnimationScene";
        private const int PreviewLayer = 30;

        [SerializeField] private PhysicsDemoMode initialMode = PhysicsDemoMode.Rope;

        private bool initialized;
        private GameObject returnTarget;
        private ObjOrbitCamera viewerOrbit;
        private bool viewerOrbitWasEnabled;

        private Camera previewCamera;
        private PhysicsDemoMode currentMode;
        private bool isPlaying = true;

        // Rope simulation state & render objects
        private RopeSimulation ropeSim;
        private GameObject ropeRoot;
        private LineRenderer ropeLine;
        private LineRenderer ropeShadowLine;
        private Transform ropeAnchorMarker;
        private Transform ropeGroundTransform;
        private Transform ropeGridTransform;
        private Vector3[] ropePositions;
        private Vector3[] shadowPositions;
        private Material lineMaterial;
        private Material groundMaterial;
        private Material anchorMaterial;

        private float ropeSpringConstant = RopeSimulation.DefaultSpringConstant;
        private float ropeSpringFriction = RopeSimulation.DefaultSpringFrictionConstant;
        private float ropeAirFriction = RopeSimulation.DefaultAirFrictionConstant;
        private float ropeGroundHeight = RopeSimulation.DefaultGroundHeight;
        private float ropeGroundRepulsion = RopeSimulation.DefaultGroundRepulsionConstant;
        private float ropeGravityY = RopeSimulation.DefaultGravityY;
        private float ropeAnchorMoveSpeed = 3.0f;
        private int lastRopeSubsteps;

        // Particle simulation state & render objects
        private CustomParticleSimulation particleSim;
        private GameObject particleRoot;
        private Mesh particleMesh;
        private Material particleMaterial;
        private Texture2D fallbackParticleTexture;
        private float spaceHoldTimer;

        // Camera orbit state (separate defaults per mode)
        private float ropeYaw = 10f;
        private float ropePitch = 10f;
        private float ropeDistance = 5.4f;

        private float particleYaw;
        private float particlePitch;

        private GUIStyle swatchStyle;
        private Texture2D swatchTex;

        public PhysicsDemoMode CurrentMode => currentMode;
        public RopeSimulation RopeSim => ropeSim;
        public CustomParticleSimulation ParticleSim => particleSim;

        public void Initialize(GameObject viewerToReturn, PhysicsDemoMode mode = PhysicsDemoMode.Rope)
        {
            returnTarget = viewerToReturn;
            initialMode = mode;
            EnsureInitialized();
            SetMode(mode);
        }

        private void Start()
        {
            EnsureInitialized();
        }

        private void EnsureInitialized()
        {
            if (initialized)
            {
                return;
            }

            initialized = true;

            Camera main = Camera.main;
            viewerOrbit = main == null ? null : main.GetComponent<ObjOrbitCamera>();
            if (viewerOrbit != null)
            {
                viewerOrbitWasEnabled = viewerOrbit.enabled;
                viewerOrbit.enabled = false;
            }

            SetupCamera();
            SetupRopeVisuals();
            SetupParticleVisuals();

            ResetRopeSimulation();
            ResetParticleSimulation();

            SetMode(initialMode);
            UpdateCameraTransform();
        }

        private void SetupCamera()
        {
            GameObject camObj = new GameObject("Physics Animation Camera");
            camObj.transform.SetParent(transform, false);
            previewCamera = camObj.AddComponent<Camera>();
            previewCamera.depth = 100f;
            previewCamera.cullingMask = 1 << PreviewLayer;
            previewCamera.clearFlags = CameraClearFlags.SolidColor;
            previewCamera.backgroundColor = new Color(0.015f, 0.02f, 0.035f, 1f);
            previewCamera.fieldOfView = 45f;
            previewCamera.nearClipPlane = 0.1f;
            previewCamera.farClipPlane = 300f;
        }

        private void SetupRopeVisuals()
        {
            ropeRoot = new GameObject("Rope Visuals") { layer = PreviewLayer };
            ropeRoot.transform.SetParent(transform, false);

            lineMaterial = new Material(Shader.Find("Sprites/Default"));

            // Blue-to-black gradient ground quad (matches anweihuaView.cpp OnDraw)
            Shader groundShader = Shader.Find("Physics Animation/VertexColorUnlit");
            if (groundShader == null)
            {
                groundShader = Shader.Find("Sprites/Default");
            }
            groundMaterial = LoadOrCreateMaterial("PhysicsAnimation/GroundMaterial", groundShader);

            GameObject groundObj = new GameObject("Rope Ground") { layer = PreviewLayer };
            groundObj.transform.SetParent(ropeRoot.transform, false);
            MeshFilter groundFilter = groundObj.AddComponent<MeshFilter>();
            MeshRenderer groundRenderer = groundObj.AddComponent<MeshRenderer>();
            groundFilter.sharedMesh = BuildGradientGroundMesh();
            groundRenderer.sharedMaterial = groundMaterial;
            ropeGroundTransform = groundObj.transform;

            // Subtle ground reference grid
            GameObject gridObj = new GameObject("Rope Ground Grid") { layer = PreviewLayer };
            gridObj.transform.SetParent(ropeRoot.transform, false);
            ropeGridTransform = gridObj.transform;
            Color gridColor = new Color(0.22f, 0.35f, 0.58f, 0.32f);
            for (int i = -10; i <= 10; i += 2)
            {
                CreateLine(ropeGridTransform, "GridX_" + i, gridColor, 0.012f, 2)
                    .SetPositions(new[] { new Vector3(-10f, 0f, i), new Vector3(10f, 0f, i) });
                CreateLine(ropeGridTransform, "GridZ_" + i, gridColor, 0.012f, 2)
                    .SetPositions(new[] { new Vector3(i, 0f, -10f), new Vector3(i, 0f, 10f) });
            }

            // Ground shadow line (black, width ~2px equivalent)
            ropeShadowLine = CreateLine(ropeRoot.transform, "Rope Shadow", new Color(0.02f, 0.02f, 0.03f, 0.95f), 0.032f, RopeSimulation.DefaultNumOfMasses);

            // Rope line (bright yellow, width ~4px equivalent)
            ropeLine = CreateLine(ropeRoot.transform, "Rope Line", new Color(1.0f, 0.94f, 0.12f, 1.0f), 0.055f, RopeSimulation.DefaultNumOfMasses);
            ropeLine.numCapVertices = 4;
            ropeLine.numCornerVertices = 2;

            // Movable anchor point sphere marker
            GameObject anchorObj = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            anchorObj.name = "Rope Anchor Marker";
            anchorObj.layer = PreviewLayer;
            anchorObj.transform.SetParent(ropeRoot.transform, false);
            anchorObj.transform.localScale = Vector3.one * 0.11f;
            Collider col = anchorObj.GetComponent<Collider>();
            if (col != null)
            {
                Destroy(col);
            }
            Shader anchorShader = Shader.Find("Unlit/Color");
            if (anchorShader == null)
            {
                anchorShader = Shader.Find("Sprites/Default");
            }
            anchorMaterial = new Material(anchorShader);
            anchorMaterial.color = new Color(1.0f, 0.42f, 0.16f, 1.0f);
            anchorObj.GetComponent<MeshRenderer>().sharedMaterial = anchorMaterial;
            ropeAnchorMarker = anchorObj.transform;

            ropePositions = new Vector3[RopeSimulation.DefaultNumOfMasses];
            shadowPositions = new Vector3[RopeSimulation.DefaultNumOfMasses];
        }

        private void SetupParticleVisuals()
        {
            particleRoot = new GameObject("Particle Visuals") { layer = PreviewLayer };
            particleRoot.transform.SetParent(transform, false);

            MeshFilter mf = particleRoot.AddComponent<MeshFilter>();
            MeshRenderer mr = particleRoot.AddComponent<MeshRenderer>();

            particleMesh = new Mesh { name = "CustomParticlesMesh" };
            mf.sharedMesh = particleMesh;

            Shader particleShader = Shader.Find("Physics Animation/ParticleAdditive");
            if (particleShader == null)
            {
                particleShader = Shader.Find("Sprites/Default");
            }
            particleMaterial = LoadOrCreateMaterial("PhysicsAnimation/ParticleMaterial", particleShader);

            Texture2D tex = Resources.Load<Texture2D>("PhysicsAnimation/Particle");
            if (tex == null)
            {
                fallbackParticleTexture = CreateFallbackRadialTexture(32);
                tex = fallbackParticleTexture;
            }
            particleMaterial.mainTexture = tex;
            mr.sharedMaterial = particleMaterial;
        }

        private static Material LoadOrCreateMaterial(string resourcePath, Shader fallbackShader)
        {
            Material asset = Resources.Load<Material>(resourcePath);
            if (asset != null)
            {
                return new Material(asset);
            }

            return new Material(fallbackShader);
        }

        private static Mesh BuildGradientGroundMesh()
        {
            Mesh mesh = new Mesh { name = "RopeGroundMesh" };
            // Near edge (z = -20, closer to camera) is blue; far edge (z = +20) fades to black.
            mesh.vertices = new[]
            {
                new Vector3( 20f, 0f, -20f),
                new Vector3(-20f, 0f, -20f),
                new Vector3(-20f, 0f,  20f),
                new Vector3( 20f, 0f,  20f)
            };
            mesh.colors = new[]
            {
                new Color(0.02f, 0.18f, 0.85f, 1f),
                new Color(0.02f, 0.18f, 0.85f, 1f),
                new Color(0.0f,  0.01f, 0.04f, 1f),
                new Color(0.0f,  0.01f, 0.04f, 1f)
            };
            mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            mesh.RecalculateNormals();
            return mesh;
        }

        private static Texture2D CreateFallbackRadialTexture(int size)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            float half = (size - 1) * 0.5f;
            for (int y = 0; y < size; ++y)
            {
                for (int x = 0; x < size; ++x)
                {
                    float dx = (x - half) / half;
                    float dy = (y - half) / half;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    float v = Mathf.Clamp01(1.0f - d);
                    v = v * v;
                    tex.SetPixel(x, y, new Color(v, v, v, v));
                }
            }
            tex.Apply();
            return tex;
        }

        private LineRenderer CreateLine(Transform parent, string objectName, Color color, float width, int pointCount)
        {
            GameObject child = new GameObject(objectName) { layer = PreviewLayer };
            child.transform.SetParent(parent, false);
            LineRenderer line = child.AddComponent<LineRenderer>();
            line.useWorldSpace = true;
            line.sharedMaterial = lineMaterial;
            line.positionCount = pointCount;
            line.startColor = color;
            line.endColor = color;
            line.widthMultiplier = width;
            return line;
        }

        public void SetMode(PhysicsDemoMode mode)
        {
            currentMode = mode;
            if (ropeRoot != null)
            {
                ropeRoot.SetActive(mode == PhysicsDemoMode.Rope);
            }
            if (particleRoot != null)
            {
                particleRoot.SetActive(mode == PhysicsDemoMode.Particles);
            }
            if (previewCamera != null)
            {
                previewCamera.backgroundColor = mode == PhysicsDemoMode.Particles
                    ? Color.black
                    : new Color(0.015f, 0.02f, 0.035f, 1f);
            }

            SyncCurrentVisuals();
        }

        public void ResetRopeSimulation()
        {
            ropeSpringConstant = RopeSimulation.DefaultSpringConstant;
            ropeSpringFriction = RopeSimulation.DefaultSpringFrictionConstant;
            ropeAirFriction = RopeSimulation.DefaultAirFrictionConstant;
            ropeGroundHeight = RopeSimulation.DefaultGroundHeight;
            ropeGroundRepulsion = RopeSimulation.DefaultGroundRepulsionConstant;
            ropeGravityY = RopeSimulation.DefaultGravityY;
            ropeAnchorMoveSpeed = 3.0f;

            ropeSim = RopeSimulation.CreateDefaultWithInitialSwing();
            SyncRopeVisuals();
        }

        public void ResetParticleSimulation()
        {
            if (particleSim == null)
            {
                particleSim = new CustomParticleSimulation();
            }
            else
            {
                particleSim.ResetParameters();
                particleSim.Init();
            }

            SyncParticleVisuals();
        }

        public void ResetCamera()
        {
            if (currentMode == PhysicsDemoMode.Rope)
            {
                ropeYaw = 10f;
                ropePitch = 10f;
                ropeDistance = 5.4f;
            }
            else
            {
                particleYaw = 0f;
                particlePitch = 0f;
                if (particleSim != null)
                {
                    particleSim.Zoom = CustomParticleSimulation.DefaultZoom;
                }
            }

            UpdateCameraTransform();
        }

        private void Update()
        {
            if (!initialized)
            {
                return;
            }

            if (Input.GetKeyDown(KeyCode.Tab))
            {
                SetMode(currentMode == PhysicsDemoMode.Rope ? PhysicsDemoMode.Particles : PhysicsDemoMode.Rope);
            }

            float dt = Time.deltaTime;

            if (currentMode == PhysicsDemoMode.Rope)
            {
                HandleRopeInput();
                if (isPlaying)
                {
                    ApplyRopeRuntimeParameters();
                    lastRopeSubsteps = ropeSim.Step(dt);
                }
                SyncRopeVisuals();
            }
            else
            {
                HandleParticleInput(dt);
                if (isPlaying)
                {
                    particleSim.Step(dt);
                }
                SyncParticleVisuals();
            }
        }

        private void LateUpdate()
        {
            if (!initialized)
            {
                return;
            }

            UpdateCameraTransform();
            if (currentMode == PhysicsDemoMode.Particles)
            {
                SyncParticleVisuals();
            }
        }

        private void HandleRopeInput()
        {
            Vector3 anchorVel = Vector3.zero;
            if (Input.GetKey(KeyCode.UpArrow) || Input.GetKey(KeyCode.W))
            {
                anchorVel.z += ropeAnchorMoveSpeed;
            }
            if (Input.GetKey(KeyCode.DownArrow) || Input.GetKey(KeyCode.S))
            {
                anchorVel.z -= ropeAnchorMoveSpeed;
            }
            if (Input.GetKey(KeyCode.LeftArrow) || Input.GetKey(KeyCode.A))
            {
                anchorVel.x -= ropeAnchorMoveSpeed;
            }
            if (Input.GetKey(KeyCode.RightArrow) || Input.GetKey(KeyCode.D))
            {
                anchorVel.x += ropeAnchorMoveSpeed;
            }
            if (Input.GetKey(KeyCode.Home) || Input.GetKey(KeyCode.E) || Input.GetKey(KeyCode.PageUp))
            {
                anchorVel.y += ropeAnchorMoveSpeed;
            }
            if (Input.GetKey(KeyCode.End) || Input.GetKey(KeyCode.Q) || Input.GetKey(KeyCode.PageDown))
            {
                anchorVel.y -= ropeAnchorMoveSpeed;
            }

            ropeSim.SetRopeConnectionVel(anchorVel);
        }

        private void HandleParticleInput(float dt)
        {
            float tickScale = Mathf.Clamp(dt, 0f, 0.1f) / CustomParticleSimulation.ReferenceTickSeconds;

            // 3 / 4: speed up / slow down (matches particleSystem.cpp)
            if (Input.GetKey(KeyCode.Alpha3) || Input.GetKey(KeyCode.Keypad3))
            {
                particleSim.AdjustSlowdown(-0.02f * tickScale);
            }
            if (Input.GetKey(KeyCode.Alpha4) || Input.GetKey(KeyCode.Keypad4))
            {
                particleSim.AdjustSlowdown(0.02f * tickScale);
            }

            // 1 / 2: zoom in / zoom out (matches particleSystem.cpp)
            if (Input.GetKey(KeyCode.Alpha1) || Input.GetKey(KeyCode.Keypad1))
            {
                particleSim.AdjustZoom(0.2f * tickScale);
            }
            if (Input.GetKey(KeyCode.Alpha2) || Input.GetKey(KeyCode.Keypad2))
            {
                particleSim.AdjustZoom(-0.2f * tickScale);
            }

            // Space: cycle rainbow color (instant on key down + smooth cycle while held)
            if (Input.GetKeyDown(KeyCode.Space))
            {
                particleSim.NextColor();
                spaceHoldTimer = 0f;
            }
            else if (Input.GetKey(KeyCode.Space))
            {
                spaceHoldTimer += dt;
                if (spaceHoldTimer >= 0.08f)
                {
                    spaceHoldTimer -= 0.08f;
                    particleSim.NextColor();
                }
            }

            // Arrow keys: control emission direction (xspeed / yspeed)
            float dx = 0f;
            float dy = 0f;
            if (Input.GetKey(KeyCode.UpArrow))
            {
                dy += 2.0f * tickScale;
            }
            if (Input.GetKey(KeyCode.DownArrow))
            {
                dy -= 2.0f * tickScale;
            }
            if (Input.GetKey(KeyCode.RightArrow))
            {
                dx += 2.0f * tickScale;
            }
            if (Input.GetKey(KeyCode.LeftArrow))
            {
                dx -= 2.0f * tickScale;
            }
            if (dx != 0f || dy != 0f)
            {
                particleSim.AdjustEmitterVelocity(dx, dy);
            }
        }

        private void ApplyRopeRuntimeParameters()
        {
            ropeSim.UpdateSpringParameters(ropeSpringConstant, ropeSpringFriction);
            ropeSim.AirFrictionConstant = ropeAirFriction;
            ropeSim.GroundHeight = ropeGroundHeight;
            ropeSim.GroundRepulsionConstant = ropeGroundRepulsion;
            ropeSim.Gravitation = new Vector3(0f, ropeGravityY, 0f);
        }

        private void SyncCurrentVisuals()
        {
            if (currentMode == PhysicsDemoMode.Rope)
            {
                SyncRopeVisuals();
            }
            else
            {
                SyncParticleVisuals();
            }
        }

        private void SyncRopeVisuals()
        {
            if (ropeSim == null || ropeLine == null)
            {
                return;
            }

            float gh = ropeSim.GroundHeight;
            if (ropeGroundTransform != null)
            {
                ropeGroundTransform.position = new Vector3(0f, gh - 0.02f, 0f);
            }
            if (ropeGridTransform != null)
            {
                ropeGridTransform.position = new Vector3(0f, gh - 0.015f, 0f);
            }

            int count = ropeSim.NumOfMasses;
            if (ropePositions.Length != count)
            {
                ropePositions = new Vector3[count];
                shadowPositions = new Vector3[count];
                ropeLine.positionCount = count;
                ropeShadowLine.positionCount = count;
            }

            for (int i = 0; i < count; ++i)
            {
                Vector3 p = ropeSim.Masses[i].Position;
                ropePositions[i] = p;
                shadowPositions[i] = new Vector3(p.x, gh - 0.01f, p.z);
            }

            ropeLine.SetPositions(ropePositions);
            ropeShadowLine.SetPositions(shadowPositions);

            if (ropeAnchorMarker != null)
            {
                ropeAnchorMarker.position = ropeSim.RopeConnectionPos;
            }
        }

        private void SyncParticleVisuals()
        {
            if (particleSim == null || particleMesh == null || previewCamera == null)
            {
                return;
            }

            Transform camT = previewCamera.transform;
            particleSim.WriteToMesh(particleMesh, camT.right, camT.up);
        }

        private void UpdateCameraTransform()
        {
            if (previewCamera == null)
            {
                return;
            }

            if (currentMode == PhysicsDemoMode.Rope)
            {
                Quaternion rot = Quaternion.Euler(ropePitch, ropeYaw, 0f);
                Vector3 target = new Vector3(0.4f, -0.55f, 0f);
                Vector3 offset = rot * new Vector3(0f, 0f, -ropeDistance);
                previewCamera.transform.SetPositionAndRotation(target + offset, rot);
            }
            else
            {
                float dist = particleSim != null ? Mathf.Abs(particleSim.Zoom) : 40f;
                Quaternion rot = Quaternion.Euler(particlePitch, particleYaw, 0f);
                Vector3 offset = rot * new Vector3(0f, 0f, -dist);
                previewCamera.transform.SetPositionAndRotation(offset, rot);
            }
        }

        private void OnGUI()
        {
            if (!initialized)
            {
                return;
            }

            float uiScale = Mathf.Clamp(Mathf.Min(Screen.width / 1000f, Screen.height / 640f), 0.7f, 1.8f);
            Matrix4x4 previousMatrix = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(new Vector3(uiScale, uiScale, 1f));

            Rect panel = new Rect(14f, 14f, 340f, 585f);
            GUILayout.BeginArea(panel, GUI.skin.box);

            GUILayout.Label("基于物理的动画 · 绳索与粒子系统");

            // Mode switcher buttons
            GUILayout.BeginHorizontal();
            GUI.backgroundColor = currentMode == PhysicsDemoMode.Rope ? new Color(0.25f, 0.65f, 0.95f) : Color.white;
            if (GUILayout.Button("柔体模拟 (绳索)", GUILayout.Height(28f)))
            {
                SetMode(PhysicsDemoMode.Rope);
            }
            GUI.backgroundColor = currentMode == PhysicsDemoMode.Particles ? new Color(0.25f, 0.65f, 0.95f) : Color.white;
            if (GUILayout.Button("粒子系统", GUILayout.Height(28f)))
            {
                SetMode(PhysicsDemoMode.Particles);
            }
            GUI.backgroundColor = Color.white;
            GUILayout.EndHorizontal();

            GUILayout.Space(4f);

            if (currentMode == PhysicsDemoMode.Rope)
            {
                DrawRopeUI();
            }
            else
            {
                DrawParticleUI();
            }

            GUILayout.FlexibleSpace();
            GUILayout.Label("Tab 切换模式  |  右键拖拽旋转视角  |  滚轮缩放");

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("重置视角"))
            {
                ResetCamera();
            }
            if (returnTarget != null && GUILayout.Button("返回 OBJ 浏览器"))
            {
                gameObject.SetActive(false);
                returnTarget.SetActive(true);
                Destroy(gameObject);
            }
            GUILayout.EndHorizontal();

            GUILayout.EndArea();

            HandleMouseOrbit(panel);
            GUI.matrix = previousMatrix;
        }

        private void DrawRopeUI()
        {
            GUILayout.Label("质量-弹簧模型（80 质点 · 79 弹簧 · 欧拉积分）");

            GUILayout.BeginHorizontal();
            if (GUILayout.Button(isPlaying ? "暂停" : "继续"))
            {
                isPlaying = !isPlaying;
            }
            if (GUILayout.Button("重置绳索"))
            {
                ResetRopeSimulation();
            }
            if (GUILayout.Button("甩动末端"))
            {
                ropeSim.ApplyTailImpulse(new Vector3(4f, 2f, 10f));
            }
            GUILayout.EndHorizontal();

            GUILayout.Space(4f);
            GUILayout.Label("键盘交互（移动固定点）：");
            GUILayout.Label("  ↑/↓/←/→ (或 W/S/A/D)：前后左右移动");
            GUILayout.Label("  Home/End (或 E/Q)：上下移动固定点");

            GUILayout.Space(4f);
            ropeSpringConstant = DrawSlider("弹簧弹性系数 k", ropeSpringConstant, 1000f, 20000f, "F0");
            ropeSpringFriction = DrawSlider("弹簧阻尼系数", ropeSpringFriction, 0.0f, 2.0f, "F2");
            ropeAirFriction = DrawSlider("空气阻尼系数", ropeAirFriction, 0.0f, 0.2f, "F3");
            ropeGroundHeight = DrawSlider("地面高度 Y", ropeGroundHeight, -3.0f, 0.0f, "F2");
            ropeGroundRepulsion = DrawSlider("地面反弹系数", ropeGroundRepulsion, 10f, 300f, "F0");
            ropeGravityY = DrawSlider("重力加速度 gY", ropeGravityY, -20.0f, 0.0f, "F2");
            ropeAnchorMoveSpeed = DrawSlider("固定点移动速度", ropeAnchorMoveSpeed, 1.0f, 10.0f, "F1");

            ApplyRopeRuntimeParameters();

            GUILayout.Space(4f);
            Vector3 head = ropeSim.RopeConnectionPos;
            Vector3 tail = ropeSim.Masses[ropeSim.NumOfMasses - 1].Position;
            float curLen = ropeSim.ComputeCurrentLength();
            GUILayout.Label($"固定点: ({head.x:F2}, {head.y:F2}, {head.z:F2})");
            GUILayout.Label($"末端点: ({tail.x:F2}, {tail.y:F2}, {tail.z:F2})");
            GUILayout.Label($"当前长度: {curLen:F2}m / 原长 {ropeSim.RestLength:F2}m  (子步 {lastRopeSubsteps})");
        }

        private void DrawParticleUI()
        {
            GUILayout.Label($"粒子数量：{CustomParticleSimulation.MaxParticles}  ·  加法混合发光纹理");

            GUILayout.BeginHorizontal();
            if (GUILayout.Button(isPlaying ? "暂停" : "继续"))
            {
                isPlaying = !isPlaying;
            }
            if (GUILayout.Button("重新爆发"))
            {
                particleSim.Init();
                SyncParticleVisuals();
            }
            if (GUILayout.Button("切换颜色 (Space)"))
            {
                particleSim.NextColor();
            }
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            particleSim.RainbowAutoCycle = GUILayout.Toggle(particleSim.RainbowAutoCycle, "自动彩虹切色");
            if (GUILayout.Button("重置参数", GUILayout.Width(90f)))
            {
                particleSim.ResetParameters();
            }
            GUILayout.EndHorizontal();

            // Color swatch row
            EnsureSwatchStyle();
            GUILayout.BeginHorizontal();
            GUILayout.Label($"当前色号：{particleSim.ColorIndex + 1} / {CustomParticleSimulation.RainbowColors.Length}", GUILayout.Width(115f));
            Color prevBg = GUI.backgroundColor;
            GUI.backgroundColor = particleSim.CurrentColor;
            GUILayout.Box(GUIContent.none, swatchStyle, GUILayout.Height(18f), GUILayout.ExpandWidth(true));
            GUI.backgroundColor = prevBg;
            GUILayout.EndHorizontal();

            GUILayout.Space(4f);
            GUILayout.Label("PPT 键盘交互：");
            GUILayout.Label("  ↑/↓/←/→：控制发射方向 (xspeed/yspeed)");
            GUILayout.Label("  空格 Space：切换彩虹颜色");
            GUILayout.Label("  1 / 2 键：放大 / 缩小 (zoom)");
            GUILayout.Label("  3 / 4 键：加快 / 减慢速度 (slowdown)");

            GUILayout.Space(4f);
            particleSim.XSpeed = DrawSlider("水平发射速度 xspeed", particleSim.XSpeed, CustomParticleSimulation.MinEmitterSpeed, CustomParticleSimulation.MaxEmitterSpeed, "F1");
            particleSim.YSpeed = DrawSlider("竖直发射速度 yspeed", particleSim.YSpeed, CustomParticleSimulation.MinEmitterSpeed, CustomParticleSimulation.MaxEmitterSpeed, "F1");
            particleSim.Slowdown = DrawSlider("减速因子 slowdown (小=快)", particleSim.Slowdown, CustomParticleSimulation.MinSlowdown, CustomParticleSimulation.MaxSlowdown, "F2");
            particleSim.Zoom = DrawSlider("视距缩放 zoom (大=近)", particleSim.Zoom, CustomParticleSimulation.MinZoom, CustomParticleSimulation.MaxZoom, "F1");

            float yg = DrawSlider("竖直重力加速度 yg", particleSim.Gravity.y, -3.0f, 2.0f, "F2");
            if (!Mathf.Approximately(yg, particleSim.Gravity.y))
            {
                particleSim.SetGravity(new Vector3(particleSim.Gravity.x, yg, particleSim.Gravity.z));
            }
            particleSim.ParticleHalfSize = DrawSlider("粒子半尺寸", particleSim.ParticleHalfSize, 0.15f, 1.5f, "F2");
        }

        private void EnsureSwatchStyle()
        {
            if (swatchStyle != null)
            {
                return;
            }

            swatchTex = new Texture2D(1, 1);
            swatchTex.SetPixel(0, 0, Color.white);
            swatchTex.Apply();
            swatchStyle = new GUIStyle(GUI.skin.box);
            swatchStyle.normal.background = swatchTex;
        }

        private static float DrawSlider(string label, float value, float min, float max, string format)
        {
            GUILayout.Label($"{label}: {value.ToString(format)}");
            return GUILayout.HorizontalSlider(value, min, max);
        }

        private void HandleMouseOrbit(Rect uiPanel)
        {
            Event e = Event.current;
            if (e == null || uiPanel.Contains(e.mousePosition))
            {
                return;
            }

            if (e.type == EventType.MouseDrag && e.button == 1)
            {
                if (currentMode == PhysicsDemoMode.Rope)
                {
                    ropeYaw += e.delta.x * 0.4f;
                    ropePitch = Mathf.Clamp(ropePitch - e.delta.y * 0.4f, -60f, 75f);
                }
                else
                {
                    particleYaw += e.delta.x * 0.4f;
                    particlePitch = Mathf.Clamp(particlePitch - e.delta.y * 0.4f, -75f, 75f);
                }
                e.Use();
            }
            else if (e.type == EventType.ScrollWheel)
            {
                if (currentMode == PhysicsDemoMode.Rope)
                {
                    ropeDistance = Mathf.Clamp(ropeDistance * Mathf.Exp(e.delta.y * 0.08f), 1.5f, 25f);
                }
                else if (particleSim != null)
                {
                    particleSim.AdjustZoom(-e.delta.y * 1.5f);
                }
                e.Use();
            }
        }

        private void OnDestroy()
        {
            if (viewerOrbit != null)
            {
                viewerOrbit.enabled = viewerOrbitWasEnabled;
            }
            if (lineMaterial != null) Destroy(lineMaterial);
            if (groundMaterial != null) Destroy(groundMaterial);
            if (anchorMaterial != null) Destroy(anchorMaterial);
            if (particleMaterial != null) Destroy(particleMaterial);
            if (particleMesh != null) Destroy(particleMesh);
            if (fallbackParticleTexture != null) Destroy(fallbackParticleTexture);
            if (swatchTex != null) Destroy(swatchTex);
        }
    }
}
