using System;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace PhysicsAnimation
{
    /// <summary>
    /// Automated math + Play Mode validation for the Rope and Particle System module.
    /// Run via menu Tools/Physics Animation/Run Validation or Unity -batchmode -executeMethod PhysicsAnimation.PhysicsAnimationValidation.Run
    /// </summary>
    public static class PhysicsAnimationValidation
    {
        private static readonly string OutputDir = Path.GetFullPath("Temp/PhysicsAnimationValidation");

        [MenuItem("Tools/Physics Animation/Run Validation")]
        public static void Run()
        {
            var sb = new StringBuilder();
            try
            {
                Directory.CreateDirectory(OutputDir);
                ValidateRopePhysics(sb);
                ValidateParticleSystem(sb);
                PhysicsAnimationSceneMenu.EnsureScene();
                sb.AppendLine("PASS: PhysicsAnimationScene & materials ensured");

                string reportPath = Path.Combine(OutputDir, "validation.txt");
                File.WriteAllText(reportPath, sb.ToString());
                Debug.Log("[PhysicsAnimationValidation] ALL CHECKS PASSED\n" + sb);
                if (Application.isBatchMode)
                {
                    EditorApplication.Exit(0);
                }
            }
            catch (Exception ex)
            {
                sb.AppendLine("FAIL: " + ex);
                string reportPath = Path.Combine(OutputDir, "validation.txt");
                File.WriteAllText(reportPath, sb.ToString());
                Debug.LogError("[PhysicsAnimationValidation] FAILED: " + ex);
                if (Application.isBatchMode)
                {
                    EditorApplication.Exit(1);
                }
            }
        }

        private static void ValidateRopePhysics(StringBuilder sb)
        {
            RopeSimulation rope = RopeSimulation.CreateDefaultWithInitialSwing();
            Require(rope.NumOfMasses == 80, "Rope mass count == 80");
            Require(rope.Springs.Length == 79, "Rope spring count == 79");
            Require(Mathf.Abs(rope.RestLength - 3.95f) < 1e-4f, "Rope rest length == 3.95m");
            Require(Mathf.Abs(rope.GetMass(79).Velocity.z - 10.0f) < 1e-4f, "Initial tail velocity z == 10");

            // Simulate 200 frames (~3.3s at 60fps)
            for (int f = 0; f < 200; ++f)
            {
                int substeps = rope.Step(1f / 60f);
                Require(substeps >= 1, "Rope substeps >= 1");
            }

            float minY = float.MaxValue;
            for (int i = 0; i < rope.NumOfMasses; ++i)
            {
                Vector3 p = rope.Masses[i].Position;
                Require(IsFinite(p), "Rope mass position finite #" + i);
                if (p.y < minY) minY = p.y;
            }
            Require(minY > rope.GroundHeight - 0.5f, "Ground repulsion holds rope near ground (minY=" + minY + ")");
            Require(rope.Masses[79].Position.y < -0.1f, "Gravity pulls rope downward");

            // Test movable anchor & ground clamp
            rope.SetRopeConnectionVel(new Vector3(3.0f, -10.0f, 3.0f));
            for (int f = 0; f < 60; ++f)
            {
                rope.Step(1f / 60f);
            }
            Require(rope.RopeConnectionPos.x > 2.5f, "Anchor moves in +X");
            Require(rope.RopeConnectionPos.z > 2.5f, "Anchor moves in +Z");
            Require(rope.RopeConnectionPos.y >= rope.GroundHeight - 1e-4f, "Anchor clamped above ground");

            // Test high spring stiffness stability guard
            rope.UpdateSpringParameters(20000f, 0.2f);
            for (int f = 0; f < 30; ++f)
            {
                rope.Step(1f / 60f);
            }
            Require(IsFinite(rope.Masses[79].Position), "High stiffness k=20000 remains finite");

            sb.AppendLine($"PASS: RopeSimulation (minY={minY:F3}, len={rope.ComputeCurrentLength():F3}m)");
        }

        private static void ValidateParticleSystem(StringBuilder sb)
        {
            CustomParticleSimulation ps = new CustomParticleSimulation(seed: 12345);
            Require(ps.Particles.Length == CustomParticleSimulation.MaxParticles, "Particle count == 1000");
            Require(ps.ColorIndex == 0, "Initial color index == 0");
            Require(Mathf.Abs(ps.Slowdown - 2.0f) < 1e-4f, "Initial slowdown == 2.0");
            Require(Mathf.Abs(ps.Zoom - (-40.0f)) < 1e-4f, "Initial zoom == -40.0");

            // Interactive parameter controls & clamping
            for (int i = 0; i < 12; ++i) ps.NextColor();
            Require(ps.ColorIndex == 0, "12 color steps wrap back to 0");

            ps.AdjustEmitterVelocity(500f, -500f);
            Require(Mathf.Abs(ps.XSpeed - 200f) < 1e-4f && Mathf.Abs(ps.YSpeed - (-200f)) < 1e-4f, "Emitter speed clamped [-200, 200]");

            ps.AdjustSlowdown(-10f);
            Require(Mathf.Abs(ps.Slowdown - 0.5f) < 1e-4f, "Slowdown clamped min 0.5");
            ps.AdjustSlowdown(20f);
            Require(Mathf.Abs(ps.Slowdown - 5.0f) < 1e-4f, "Slowdown clamped max 5.0");

            ps.AdjustZoom(100f);
            Require(Mathf.Abs(ps.Zoom - (-6f)) < 1e-4f, "Zoom clamped max -6");
            ps.AdjustZoom(-300f);
            Require(Mathf.Abs(ps.Zoom - (-120f)) < 1e-4f, "Zoom clamped min -120");

            ps.ResetParameters();
            ps.AdjustEmitterVelocity(80f, 120f);
            ps.NextColor(); // colorIndex = 1

            // Advance 120 reference ticks so particles move, die, and respawn
            for (int t = 0; t < 120; ++t)
            {
                ps.UpdateTick(1.0f);
            }

            int movedCount = 0;
            for (int i = 0; i < ps.Particles.Length; ++i)
            {
                ParticleData p = ps.Particles[i];
                Require(IsFinite(new Vector3(p.X, p.Y, p.Z)), "Particle position finite #" + i);
                if (p.X * p.X + p.Y * p.Y + p.Z * p.Z > 1e-6f)
                {
                    movedCount++;
                }
            }
            Require(movedCount > 900, "Particles moving smoothly (moved=" + movedCount + ")");

            // Mesh generation test
            Mesh mesh = new Mesh();
            try
            {
                ps.WriteToMesh(mesh, Vector3.right, Vector3.up);
                Require(mesh.vertexCount == CustomParticleSimulation.MaxParticles * 4, "Particle mesh has 4000 vertices");
                Require(mesh.triangles.Length == CustomParticleSimulation.MaxParticles * 6, "Particle mesh has 6000 indices");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(mesh);
            }

            sb.AppendLine($"PASS: CustomParticleSimulation (moved={movedCount}/1000, mesh=4000 verts)");
        }

        private static bool IsFinite(Vector3 v)
        {
            return !(float.IsNaN(v.x) || float.IsInfinity(v.x)
                     || float.IsNaN(v.y) || float.IsInfinity(v.y)
                     || float.IsNaN(v.z) || float.IsInfinity(v.z));
        }

        private static void Require(bool condition, string message)
        {
            if (!condition)
            {
                throw new Exception("Assertion failed: " + message);
            }
        }
    }
}
