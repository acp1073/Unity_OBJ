using System;
using UnityEngine;

namespace PhysicsAnimation
{
    /// <summary>
    /// Individual particle state (ported from particle.h :: particle).
    /// </summary>
    public struct ParticleData
    {
        public bool Active;
        public float Life;
        public float Fade;

        public float R;
        public float G;
        public float B;

        public float X;
        public float Y;
        public float Z;

        public float Xi;
        public float Yi;
        public float Zi;

        public float Xg;
        public float Yg;
        public float Zg;
    }

    /// <summary>
    /// Custom CPU-simulated particle system with 12 rainbow colors, additive textured quads,
    /// and interactive direction/color/zoom/speed controls (ported from particleSystem.h/.cpp).
    /// </summary>
    public sealed class CustomParticleSimulation
    {
        public const int MaxParticles = 1000;
        public const float ReferenceTickSeconds = 0.033f;

        public const float DefaultSlowdown = 2.0f;
        public const float MinSlowdown = 0.5f;
        public const float MaxSlowdown = 5.0f;

        public const float DefaultZoom = -40.0f;
        public const float MinZoom = -120.0f;
        public const float MaxZoom = -6.0f;

        public const float MinEmitterSpeed = -200.0f;
        public const float MaxEmitterSpeed = 200.0f;

        public static readonly Color[] RainbowColors =
        {
            new Color(1.0f, 0.5f, 0.5f, 1.0f),
            new Color(1.0f, 0.75f, 0.5f, 1.0f),
            new Color(1.0f, 1.0f, 0.5f, 1.0f),
            new Color(0.75f, 1.0f, 0.5f, 1.0f),
            new Color(0.5f, 1.0f, 0.5f, 1.0f),
            new Color(0.5f, 1.0f, 0.75f, 1.0f),
            new Color(0.5f, 1.0f, 1.0f, 1.0f),
            new Color(0.5f, 0.75f, 1.0f, 1.0f),
            new Color(0.5f, 0.5f, 1.0f, 1.0f),
            new Color(0.75f, 0.5f, 1.0f, 1.0f),
            new Color(1.0f, 0.5f, 1.0f, 1.0f),
            new Color(1.0f, 0.5f, 0.75f, 1.0f)
        };

        public readonly ParticleData[] Particles = new ParticleData[MaxParticles];

        public float Slowdown = DefaultSlowdown;
        public float XSpeed;
        public float YSpeed;
        public float Zoom = DefaultZoom;
        public int ColorIndex;
        public Vector3 Gravity = new Vector3(0f, -0.8f, 0f);
        public float ParticleHalfSize = 0.5f;
        public bool RainbowAutoCycle;

        private System.Random rng;
        private float autoColorTimer;

        // Preallocated mesh buffers (4 vertices, 2 triangles per particle).
        private readonly Vector3[] vertices = new Vector3[MaxParticles * 4];
        private readonly Color32[] colors = new Color32[MaxParticles * 4];
        private readonly Vector2[] uvs = new Vector2[MaxParticles * 4];
        private readonly int[] triangles = new int[MaxParticles * 6];
        private bool topologyInitialized;

        public CustomParticleSimulation(int? seed = null)
        {
            rng = seed.HasValue ? new System.Random(seed.Value) : new System.Random();
            Init();
        }

        public Color CurrentColor => RainbowColors[Mathf.Clamp(ColorIndex, 0, RainbowColors.Length - 1)];

        public void ResetParameters()
        {
            Slowdown = DefaultSlowdown;
            XSpeed = 0f;
            YSpeed = 0f;
            Zoom = DefaultZoom;
            ColorIndex = 0;
            Gravity = new Vector3(0f, -0.8f, 0f);
            ParticleHalfSize = 0.5f;
            RainbowAutoCycle = false;
            autoColorTimer = 0f;
        }

        public void Init()
        {
            for (int i = 0; i < MaxParticles; ++i)
            {
                Color c = RainbowColors[(i * RainbowColors.Length) / MaxParticles];
                Particles[i] = new ParticleData
                {
                    Active = true,
                    Life = 1.0f,
                    Fade = rng.Next(100) / 1000.0f + 0.003f,
                    R = c.r,
                    G = c.g,
                    B = c.b,
                    X = 0f,
                    Y = 0f,
                    Z = 0f,
                    Xi = (rng.Next(50) - 26.0f) * 10.0f,
                    Yi = (rng.Next(50) - 25.0f) * 10.0f,
                    Zi = (rng.Next(50) - 25.0f) * 10.0f,
                    Xg = Gravity.x,
                    Yg = Gravity.y,
                    Zg = Gravity.z
                };
            }
        }

        public void NextColor()
        {
            ColorIndex = (ColorIndex + 1) % RainbowColors.Length;
        }

        public void AdjustSlowdown(float delta)
        {
            Slowdown = Mathf.Clamp(Slowdown + delta, MinSlowdown, MaxSlowdown);
        }

        public void AdjustZoom(float delta)
        {
            Zoom = Mathf.Clamp(Zoom + delta, MinZoom, MaxZoom);
        }

        public void AdjustEmitterVelocity(float dx, float dy)
        {
            XSpeed = Mathf.Clamp(XSpeed + dx, MinEmitterSpeed, MaxEmitterSpeed);
            YSpeed = Mathf.Clamp(YSpeed + dy, MinEmitterSpeed, MaxEmitterSpeed);
        }

        public void SetGravity(Vector3 gravity)
        {
            Gravity = gravity;
            for (int i = 0; i < MaxParticles; ++i)
            {
                Particles[i].Xg = gravity.x;
                Particles[i].Yg = gravity.y;
                Particles[i].Zg = gravity.z;
            }
        }

        public void Step(float dt)
        {
            float clampedDt = Mathf.Clamp(dt, 0f, 0.1f);
            if (clampedDt <= 0f)
            {
                return;
            }

            if (RainbowAutoCycle)
            {
                autoColorTimer += clampedDt;
                if (autoColorTimer >= 0.18f)
                {
                    autoColorTimer -= 0.18f;
                    NextColor();
                }
            }

            float tickScale = clampedDt / ReferenceTickSeconds;
            UpdateTick(tickScale);
        }

        /// <summary>
        /// Executes one reference update step scaled by tickScale (1.0 == 33ms reference timer).
        /// Matches particleSystem.cpp :: update().
        /// </summary>
        public void UpdateTick(float tickScale = 1.0f)
        {
            float invScale = 1.0f / (Mathf.Max(MinSlowdown, Slowdown) * 300.0f);
            Color spawnColor = CurrentColor;

            for (int i = 0; i < MaxParticles; ++i)
            {
                if (!Particles[i].Active)
                {
                    continue;
                }

                Particles[i].X += Particles[i].Xi * invScale * tickScale;
                Particles[i].Y += Particles[i].Yi * invScale * tickScale;
                Particles[i].Z += Particles[i].Zi * invScale * tickScale;

                Particles[i].Xi += Particles[i].Xg * tickScale;
                Particles[i].Yi += Particles[i].Yg * tickScale;
                Particles[i].Zi += Particles[i].Zg * tickScale;

                Particles[i].Life -= Particles[i].Fade * tickScale;

                if (Particles[i].Life < 0.0f)
                {
                    Particles[i].Life = 1.0f;
                    Particles[i].Fade = rng.Next(100) / 1000.0f + 0.003f;
                    Particles[i].X = 0.0f;
                    Particles[i].Y = 0.0f;
                    Particles[i].Z = 0.0f;
                    Particles[i].Xi = XSpeed + (rng.Next(60) - 32.0f);
                    Particles[i].Yi = YSpeed + (rng.Next(60) - 30.0f);
                    Particles[i].Zi = rng.Next(60) - 30.0f;
                    Particles[i].Xg = Gravity.x;
                    Particles[i].Yg = Gravity.y;
                    Particles[i].Zg = Gravity.z;
                    Particles[i].R = spawnColor.r;
                    Particles[i].G = spawnColor.g;
                    Particles[i].B = spawnColor.b;
                }
            }
        }

        public void WriteToMesh(Mesh mesh, Vector3 cameraRight, Vector3 cameraUp)
        {
            if (mesh == null)
            {
                return;
            }

            Vector3 right = cameraRight.normalized * ParticleHalfSize;
            Vector3 up = cameraUp.normalized * ParticleHalfSize;
            Vector3 topRight = right + up;
            Vector3 topLeft = -right + up;
            Vector3 bottomRight = right - up;
            Vector3 bottomLeft = -right - up;

            for (int i = 0; i < MaxParticles; ++i)
            {
                int v = i * 4;
                if (!Particles[i].Active)
                {
                    vertices[v] = vertices[v + 1] = vertices[v + 2] = vertices[v + 3] = Vector3.zero;
                    colors[v] = colors[v + 1] = colors[v + 2] = colors[v + 3] = new Color32(0, 0, 0, 0);
                    continue;
                }

                Vector3 center = new Vector3(Particles[i].X, Particles[i].Y, Particles[i].Z);
                vertices[v] = center + topRight;
                vertices[v + 1] = center + topLeft;
                vertices[v + 2] = center + bottomRight;
                vertices[v + 3] = center + bottomLeft;

                byte r = (byte)Mathf.Clamp(Mathf.RoundToInt(Particles[i].R * 255f), 0, 255);
                byte g = (byte)Mathf.Clamp(Mathf.RoundToInt(Particles[i].G * 255f), 0, 255);
                byte b = (byte)Mathf.Clamp(Mathf.RoundToInt(Particles[i].B * 255f), 0, 255);
                byte a = (byte)Mathf.Clamp(Mathf.RoundToInt(Mathf.Clamp01(Particles[i].Life) * 255f), 0, 255);
                Color32 c = new Color32(r, g, b, a);
                colors[v] = c;
                colors[v + 1] = c;
                colors[v + 2] = c;
                colors[v + 3] = c;
            }

            if (!topologyInitialized)
            {
                for (int i = 0; i < MaxParticles; ++i)
                {
                    int v = i * 4;
                    int t = i * 6;
                    uvs[v] = new Vector2(1f, 1f);
                    uvs[v + 1] = new Vector2(0f, 1f);
                    uvs[v + 2] = new Vector2(1f, 0f);
                    uvs[v + 3] = new Vector2(0f, 0f);

                    triangles[t] = v;
                    triangles[t + 1] = v + 1;
                    triangles[t + 2] = v + 2;
                    triangles[t + 3] = v + 2;
                    triangles[t + 4] = v + 1;
                    triangles[t + 5] = v + 3;
                }

                mesh.Clear();
                mesh.MarkDynamic();
                mesh.vertices = vertices;
                mesh.uv = uvs;
                mesh.colors32 = colors;
                mesh.triangles = triangles;
                mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 200f);
                topologyInitialized = true;
            }
            else
            {
                mesh.vertices = vertices;
                mesh.colors32 = colors;
            }
        }
    }
}
