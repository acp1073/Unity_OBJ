using System;
using UnityEngine;

namespace PhysicsAnimation
{
    /// <summary>
    /// Represents a point mass in 3D space (ported from Physics1.h :: Mass).
    /// Uses symplectic Euler integration: v += (F / m) * dt; x += v * dt.
    /// </summary>
    public sealed class PhysicsMass
    {
        public float Mass;
        public Vector3 Position;
        public Vector3 Velocity;
        public Vector3 Force;

        public PhysicsMass(float mass)
        {
            Mass = Mathf.Max(0.0001f, mass);
        }

        public void ApplyForce(Vector3 appliedForce)
        {
            Force += appliedForce;
        }

        public void Init()
        {
            Force = Vector3.zero;
        }

        public void Simulate(float dt)
        {
            Velocity += (Force / Mass) * dt;
            Position += Velocity * dt;
        }
    }

    /// <summary>
    /// Base container for mass-based physical simulations (ported from Physics1.h :: Simulation).
    /// </summary>
    public class PhysicsSimulation
    {
        public int NumOfMasses { get; }
        public PhysicsMass[] Masses { get; }

        public PhysicsSimulation(int numOfMasses, float massValue)
        {
            if (numOfMasses <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(numOfMasses), "Mass count must be positive.");
            }

            NumOfMasses = numOfMasses;
            Masses = new PhysicsMass[numOfMasses];
            for (int i = 0; i < numOfMasses; ++i)
            {
                Masses[i] = new PhysicsMass(massValue);
            }
        }

        public PhysicsMass GetMass(int index)
        {
            if (index < 0 || index >= NumOfMasses)
            {
                return null;
            }

            return Masses[index];
        }

        public virtual void Init()
        {
            for (int i = 0; i < NumOfMasses; ++i)
            {
                Masses[i].Init();
            }
        }

        public virtual void Solve()
        {
        }

        public virtual void Simulate(float dt)
        {
            for (int i = 0; i < NumOfMasses; ++i)
            {
                Masses[i].Simulate(dt);
            }
        }

        public virtual void Operate(float dt)
        {
            Init();
            Solve();
            Simulate(dt);
        }
    }

    /// <summary>
    /// Damped spring connecting two point masses (ported from Physics2.h :: Spring).
    /// </summary>
    public sealed class PhysicsSpring
    {
        public PhysicsMass Mass1;
        public PhysicsMass Mass2;
        public float SpringConstant;
        public float SpringLength;
        public float FrictionConstant;

        public PhysicsSpring(
            PhysicsMass mass1,
            PhysicsMass mass2,
            float springConstant,
            float springLength,
            float frictionConstant)
        {
            Mass1 = mass1;
            Mass2 = mass2;
            SpringConstant = springConstant;
            SpringLength = springLength;
            FrictionConstant = frictionConstant;
        }

        public void Solve()
        {
            Vector3 springVector = Mass1.Position - Mass2.Position;
            float r = springVector.magnitude;

            Vector3 force = Vector3.zero;
            if (r > 1e-6f)
            {
                force += (springVector / r) * (r - SpringLength) * (-SpringConstant);
            }

            force += -(Mass1.Velocity - Mass2.Velocity) * FrictionConstant;

            Mass1.ApplyForce(force);
            Mass2.ApplyForce(-force);
        }
    }

    /// <summary>
    /// Mass-spring soft-body rope simulation with gravity, air drag, movable anchor,
    /// and spring-damped planar ground collision (ported from Physics2.h :: RopeSimulation).
    /// </summary>
    public sealed class RopeSimulation : PhysicsSimulation
    {
        public const int DefaultNumOfMasses = 80;
        public const float DefaultMassValue = 0.05f;
        public const float DefaultSpringConstant = 10000.0f;
        public const float DefaultSpringLength = 0.05f;
        public const float DefaultSpringFrictionConstant = 0.2f;
        public const float DefaultGravityY = -9.81f;
        public const float DefaultAirFrictionConstant = 0.02f;
        public const float DefaultGroundRepulsionConstant = 100.0f;
        public const float DefaultGroundFrictionConstant = 0.2f;
        public const float DefaultGroundAbsorptionConstant = 2.0f;
        public const float DefaultGroundHeight = -1.5f;
        public const float DefaultMaxSubstepDt = 0.002f;

        public PhysicsSpring[] Springs { get; }
        public Vector3 Gravitation;
        public Vector3 RopeConnectionPos;
        public Vector3 RopeConnectionVel;
        public float GroundRepulsionConstant;
        public float GroundFrictionConstant;
        public float GroundAbsorptionConstant;
        public float GroundHeight;
        public float AirFrictionConstant;
        public float SpringLength { get; }

        public RopeSimulation(
            int numOfMasses = DefaultNumOfMasses,
            float massValue = DefaultMassValue,
            float springConstant = DefaultSpringConstant,
            float springLength = DefaultSpringLength,
            float springFrictionConstant = DefaultSpringFrictionConstant,
            Vector3? gravitation = null,
            float airFrictionConstant = DefaultAirFrictionConstant,
            float groundRepulsionConstant = DefaultGroundRepulsionConstant,
            float groundFrictionConstant = DefaultGroundFrictionConstant,
            float groundAbsorptionConstant = DefaultGroundAbsorptionConstant,
            float groundHeight = DefaultGroundHeight)
            : base(numOfMasses, massValue)
        {
            if (numOfMasses < 2)
            {
                throw new ArgumentOutOfRangeException(nameof(numOfMasses), "Rope requires at least 2 masses.");
            }

            SpringLength = springLength;
            Gravitation = gravitation ?? new Vector3(0f, DefaultGravityY, 0f);
            AirFrictionConstant = airFrictionConstant;
            GroundRepulsionConstant = groundRepulsionConstant;
            GroundFrictionConstant = groundFrictionConstant;
            GroundAbsorptionConstant = groundAbsorptionConstant;
            GroundHeight = groundHeight;

            RopeConnectionPos = Vector3.zero;
            RopeConnectionVel = Vector3.zero;

            for (int i = 0; i < numOfMasses; ++i)
            {
                Masses[i].Position = new Vector3(i * springLength, 0f, 0f);
                Masses[i].Velocity = Vector3.zero;
            }

            Springs = new PhysicsSpring[numOfMasses - 1];
            for (int i = 0; i < numOfMasses - 1; ++i)
            {
                Springs[i] = new PhysicsSpring(
                    Masses[i],
                    Masses[i + 1],
                    springConstant,
                    springLength,
                    springFrictionConstant);
            }
        }

        public static RopeSimulation CreateDefaultWithInitialSwing()
        {
            var sim = new RopeSimulation();
            sim.GetMass(sim.NumOfMasses - 1).Velocity.z = 10.0f;
            return sim;
        }

        public void SetRopeConnectionVel(Vector3 velocity)
        {
            RopeConnectionVel = velocity;
        }

        public void UpdateSpringParameters(float springConstant, float springFrictionConstant)
        {
            for (int i = 0; i < Springs.Length; ++i)
            {
                Springs[i].SpringConstant = springConstant;
                Springs[i].FrictionConstant = springFrictionConstant;
            }
        }

        public void ApplyTailImpulse(Vector3 deltaVelocity)
        {
            Masses[NumOfMasses - 1].Velocity += deltaVelocity;
        }

        public float RestLength => (NumOfMasses - 1) * SpringLength;

        public float ComputeCurrentLength()
        {
            float total = 0f;
            for (int i = 0; i < NumOfMasses - 1; ++i)
            {
                total += Vector3.Distance(Masses[i].Position, Masses[i + 1].Position);
            }
            return total;
        }

        public override void Solve()
        {
            for (int i = 0; i < Springs.Length; ++i)
            {
                Springs[i].Solve();
            }

            for (int i = 0; i < NumOfMasses; ++i)
            {
                PhysicsMass mass = Masses[i];

                // Gravity: F = m * g
                mass.ApplyForce(Gravitation * mass.Mass);

                // Air drag: F = -v * c_air
                mass.ApplyForce(-mass.Velocity * AirFrictionConstant);

                // Planar ground interaction when y < groundHeight
                if (mass.Position.y < GroundHeight)
                {
                    // Horizontal sliding friction (omit y component)
                    Vector3 horizontalVel = new Vector3(mass.Velocity.x, 0f, mass.Velocity.z);
                    mass.ApplyForce(-horizontalVel * GroundFrictionConstant);

                    // Vertical collision absorption (only when moving downwards)
                    if (mass.Velocity.y < 0f)
                    {
                        Vector3 verticalVel = new Vector3(0f, mass.Velocity.y, 0f);
                        mass.ApplyForce(-verticalVel * GroundAbsorptionConstant);
                    }

                    // Ground spring repulsion in +Y normal direction
                    Vector3 repulsion = new Vector3(0f, GroundRepulsionConstant * (GroundHeight - mass.Position.y), 0f);
                    mass.ApplyForce(repulsion);
                }
            }
        }

        public override void Simulate(float dt)
        {
            base.Simulate(dt);

            RopeConnectionPos += RopeConnectionVel * dt;
            if (RopeConnectionPos.y < GroundHeight)
            {
                RopeConnectionPos.y = GroundHeight;
                RopeConnectionVel.y = 0f;
            }

            Masses[0].Position = RopeConnectionPos;
            Masses[0].Velocity = RopeConnectionVel;
        }

        /// <summary>
        /// Advances the simulation over frameDt using substeps bounded by maxPossibleDt
        /// (matching anweihuaView.cpp :: OnTimer with an additional stiffness safety bound).
        /// </summary>
        public int Step(float frameDt, float maxPossibleDt = DefaultMaxSubstepDt)
        {
            float clampedDt = Mathf.Clamp(frameDt, 0f, 0.05f);
            if (clampedDt <= 0f)
            {
                return 0;
            }

            // Ensure numerical stability for symplectic Euler even if springConstant is increased in UI.
            float k = Springs.Length > 0 ? Mathf.Max(1f, Springs[0].SpringConstant) : DefaultSpringConstant;
            float m = Mathf.Max(0.001f, Masses[0].Mass);
            float stableDt = 0.9f / Mathf.Sqrt(k / m);
            float effectiveMaxDt = Mathf.Min(maxPossibleDt, stableDt);

            int numOfIterations = (int)(clampedDt / effectiveMaxDt) + 1;
            float subDt = clampedDt / numOfIterations;
            for (int i = 0; i < numOfIterations; ++i)
            {
                Operate(subDt);
            }

            return numOfIterations;
        }
    }
}
