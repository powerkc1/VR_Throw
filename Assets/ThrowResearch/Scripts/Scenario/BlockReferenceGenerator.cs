using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;
using UnityEngine.SceneManagement;

[Serializable]
public sealed class BlockReferenceMetadata
{
    public string referenceMode, selection, startPlacement;
    public GtReleaseCandidate source;
    public Vector3 startPosition, originalVelocity, appliedVelocity, appliedAngularVelocity;
    public Vector3 targetCenter, predictedContact, gravity;
    public float fixedStepSeconds, radiusM, linearDamping, angularDamping, targetErrorM;
    public bool adjusted;
}

// Reference generation owns an isolated physics scene. It never moves the live ball.
public static class BlockReferenceGenerator
{
    private const float Step = 0.02f;
    private const float Timeout = 10f;

    public static CaptureReferenceTrajectory Generate(ExperimentBlock block, GtReferenceCatalog catalog,
        ThrowTaskTarget target, Vector3 start, ThrowBall liveBall, Collider floor, string folder,
        out BlockReferenceMetadata metadata)
    {
        if (!float.IsFinite(start.x) || !float.IsFinite(start.y) || !float.IsFinite(start.z) ||
            start.y <= target.FloorY + 0.1f || Time.timeScale != 1 ||
            !Mathf.Approximately(Time.fixedDeltaTime, Step) || Physics.gravity != new Vector3(0, -9.81f, 0))
            throw new ArgumentException("Reference needs valid calibrated start, time scale 1, dt 0.02 and gravity (0,-9.81,0).");
        using var simulation = new Simulation(liveBall, floor, target);
        Vector3 aimedForward = Vector3.ProjectOnPlane(target.Center-start, Vector3.up).normalized;
        if (Vector3.Dot(aimedForward, target.Forward) < 0.1f)
            throw new ArgumentException("Calibrated release must be in front of the participant and before the target.");
        var candidates = catalog.Candidates(block.distanceM, block.referenceId)
            .Select(c => new { candidate = c, seed = SuggestedUpSpeed(c, start, target, simulation.Radius) })
            .Where(c => float.IsFinite(c.seed))
            .OrderBy(c => Mathf.Abs(c.seed - c.candidate.upSpeedMps))
            .ThenBy(c => c.candidate.id, StringComparer.Ordinal).ToArray();
        if (candidates.Length == 0) throw new ArgumentException("GT speed cannot reach this target from calibrated start.");

        Flight best = null;
        GtReleaseCandidate selected = null;
        Vector3 selectedVelocity = default;
        float bestScore = float.PositiveInfinity;
        // Match the observed GT speed and angle as closely as possible while
        // fitting the configured task. No claim of measured impact coordinates.
        foreach (var item in candidates.Take(5))
        {
            var c = item.candidate;
            Vector3 velocity = target.Forward * c.forwardSpeedMps + Vector3.up * c.upSpeedMps;
            Flight flight;
            if (block.referenceMode == "fitTarget")
            {
                float lo = item.seed - 2f, hi = item.seed + 2f;
                Flight lower = simulation.Run(start, aimedForward * c.forwardSpeedMps + Vector3.up * lo);
                Flight upper = simulation.Run(start, aimedForward * c.forwardSpeedMps + Vector3.up * hi);
                if (lower == null || upper == null || SignedError(lower, target) > 0 || SignedError(upper, target) < 0)
                    continue;
                flight = null;
                for (int i = 0; i < 18; i++)
                {
                    velocity = aimedForward * c.forwardSpeedMps + Vector3.up * ((lo+hi)*0.5f);
                    flight = simulation.Run(start, velocity);
                    if (flight == null) break;
                    float signed = SignedError(flight, target);
                    if (Mathf.Abs(signed) <= block.toleranceM && flight.HitWall == (block.task == "wall")) break;
                    if (signed < 0) lo = velocity.y;
                    else hi = velocity.y;
                }
                if (flight == null || flight.HitWall != (block.task == "wall") ||
                    PlanarError(flight, target) > block.toleranceM) continue;
            }
            else
                flight = simulation.Run(start, velocity);
            if (flight == null) continue;
            if (block.task == "wall" && !flight.HitWall) continue;
            float score = block.referenceMode == "fitTarget"
                ? Mathf.Abs(velocity.y-c.upSpeedMps)
                : PlanarError(flight, target);
            if (score >= bestScore) continue;
            best = flight;
            selected = c;
            selectedVelocity = velocity;
            bestScore = score;
        }

        if (best == null) throw new InvalidOperationException("No GT reference met the task constraints. Check calibration, catalog or tolerance.");
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, block.id + "_reference_ball.csv");
        string csv = Export(best);
        ThrowCsvStorage.WriteNew(path, csv);
        metadata = new BlockReferenceMetadata
        {
            source = selected, referenceMode = block.referenceMode,
            selection = block.referenceMode == "fitTarget"
                ? "minimum vertical velocity adjustment among five analytically ranked recorded-hit GT candidates; horizontal heading aimed from calibrated release to target"
                : "minimum simulated target error among five analytically ranked recorded-hit GT candidates",
            startPlacement = "calibration midpoint of peak and release controller position (GT position not imposed)",
            startPosition = start, originalVelocity = target.Forward * selected.forwardSpeedMps + Vector3.up * selected.upSpeedMps,
            appliedVelocity = selectedVelocity, appliedAngularVelocity = Vector3.zero,
            targetCenter = target.Center, predictedContact = best.Contact,
            targetErrorM = PlanarError(best, target), gravity = Physics.gravity,
            fixedStepSeconds = Step, radiusM = simulation.Radius,
            linearDamping = liveBall.Rigidbody.linearDamping, angularDamping = liveBall.Rigidbody.angularDamping,
            adjusted = Vector3.Distance(selectedVelocity,
                target.Forward * selected.forwardSpeedMps + Vector3.up * selected.upSpeedMps) > 1e-5f
        };
        ThrowCsvStorage.WriteNew(Path.Combine(folder, block.id + "_reference_metadata.json"), JsonUtility.ToJson(metadata, true));
        return CaptureReferenceTrajectory.Parse(csv, path);
    }

    private static float SuggestedUpSpeed(GtReleaseCandidate c, Vector3 start, ThrowTaskTarget target, float radius)
    {
        Vector3 horizontal = Vector3.ProjectOnPlane(target.Center-start, Vector3.up);
        float t = horizontal.magnitude / c.forwardSpeedMps;
        if (target.Block.task == "wall")
            t = (Vector3.Dot(horizontal, target.Forward)-radius) /
                (c.forwardSpeedMps * Vector3.Dot(horizontal.normalized, target.Forward));
        if (t <= Step) return float.NaN;
        float height = target.Block.task == "wall" ? target.Center.y : target.FloorY + radius;
        return (height-start.y)/t - 0.5f * Physics.gravity.y * t;
    }

    private static float SignedError(Flight flight, ThrowTaskTarget target)
    {
        if (target.Block.task == "floor")
            return Vector3.Dot(flight.Contact-target.Center, target.Forward);
        if (!flight.HitWall) return -Vector3.Distance(flight.Contact, target.Center);
        return flight.Contact.y-target.Center.y;
    }

    private static float PlanarError(Flight flight, ThrowTaskTarget target)
    {
        Vector3 offset = flight.Contact - target.Center;
        float x = Vector3.Dot(offset, target.Right);
        float y = Vector3.Dot(offset, target.Block.task == "wall" ? Vector3.up : target.Forward);
        return Mathf.Sqrt(x*x + y*y);
    }

    private sealed class Flight
    {
        public readonly List<ThrowState> Samples = new List<ThrowState>();
        public Vector3 Contact;
        public bool HitWall;
    }

    private sealed class Simulation : IDisposable
    {
        private readonly Scene scene;
        private readonly PhysicsScene physics;
        private readonly Rigidbody body;
        private readonly ScenarioImpactProbe probe;
        private readonly Collider wall;
        public float Radius { get; }

        public Simulation(ThrowBall source, Collider floor, ThrowTaskTarget target)
        {
            var spheres = source.GetComponentsInChildren<SphereCollider>().Where(c => c.enabled && !c.isTrigger).ToArray();
            if (spheres.Length != 1 || floor is not (MeshCollider { sharedMesh: not null } or BoxCollider))
                throw new ArgumentException("Reference supports one sphere ball and a solid mesh or box floor.");
            var sphere = spheres[0];
            Vector3 scale = sphere.transform.lossyScale;
            Radius = sphere.radius * Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z));
            if (Vector3.Distance(sphere.transform.TransformPoint(sphere.center), source.transform.position) > 0.001f)
                throw new ArgumentException("Reference sphere center must coincide with the ball root.");
            scene = SceneManager.CreateScene("Scenario Reference " + Guid.NewGuid().ToString("N"),
                new CreateSceneParameters(LocalPhysicsMode.Physics3D));
            physics = scene.GetPhysicsScene();
            var ball = ObjectInScene("Reference sphere");
            var collider = ball.AddComponent<SphereCollider>();
            collider.radius = Radius;
            collider.sharedMaterial = sphere.sharedMaterial;
            body = ball.AddComponent<Rigidbody>();
            body.mass = source.Rigidbody.mass;
            body.linearDamping = source.Rigidbody.linearDamping;
            body.angularDamping = source.Rigidbody.angularDamping;
            body.useGravity = true;
            body.maxAngularVelocity = source.Rigidbody.maxAngularVelocity;
            body.solverIterations = source.Rigidbody.solverIterations;
            body.solverVelocityIterations = source.Rigidbody.solverVelocityIterations;
            body.collisionDetectionMode = source.Rigidbody.collisionDetectionMode;
            probe = ball.AddComponent<ScenarioImpactProbe>();
            var ground = ObjectInScene("Reference floor");
            ground.transform.SetPositionAndRotation(floor.transform.position, floor.transform.rotation);
            ground.transform.localScale = floor.transform.lossyScale;
            Collider groundCollider;
            if (floor is BoxCollider sourceBox)
            {
                var box = ground.AddComponent<BoxCollider>();
                box.center = sourceBox.center;
                box.size = sourceBox.size;
                groundCollider = box;
            }
            else
            {
                var mesh = ground.AddComponent<MeshCollider>();
                mesh.sharedMesh = ((MeshCollider)floor).sharedMesh;
                groundCollider = mesh;
            }
            groundCollider.sharedMaterial = floor.sharedMaterial;
            if (target.Block.task == "wall")
            {
                var wallObject = ObjectInScene("Reference wall");
                wallObject.transform.SetPositionAndRotation(target.Center +
                    Vector3.up * (ThrowTaskTarget.WallHeight * .5f-target.Block.targetHeightM) +
                    target.Forward * (ThrowTaskTarget.WallThickness * .5f),
                    Quaternion.LookRotation(target.Forward, Vector3.up));
                var box = wallObject.AddComponent<BoxCollider>();
                box.size = new Vector3(ThrowTaskTarget.WallWidth, ThrowTaskTarget.WallHeight, ThrowTaskTarget.WallThickness);
                wall = box;
            }
        }

        private GameObject ObjectInScene(string name)
        {
            var obj = new GameObject(name);
            SceneManager.MoveGameObjectToScene(obj, scene);
            return obj;
        }

        public Flight Run(Vector3 start, Vector3 velocity)
        {
            body.isKinematic = true;
            body.position = start;
            body.rotation = Quaternion.identity;
            body.transform.SetPositionAndRotation(start, Quaternion.identity);
            body.isKinematic = false;
            body.linearVelocity = velocity;
            body.angularVelocity = Vector3.zero;
            probe.Hit = false;
            probe.Surface = null;
            body.WakeUp();
            Physics.SyncTransforms();
            var flight = new Flight();
            flight.Samples.Add(new ThrowState(start, Quaternion.identity, velocity, Vector3.zero));
            for (int i = 1; i <= Timeout / Step; i++)
            {
                physics.Simulate(Step);
                flight.Samples.Add(new ThrowState(body.position, body.rotation, body.linearVelocity, body.angularVelocity));
                if (!probe.Hit) continue;
                flight.Contact = probe.Point;
                flight.HitWall = probe.Surface == wall && wall != null;
                return flight;
            }
            return null;
        }

        public void Dispose()
        {
            if (scene.IsValid()) SceneManager.UnloadSceneAsync(scene);
        }
    }

    private static string Export(Flight flight)
    {
        var csv = new StringBuilder("time,fixed_time,frame,sample_interval,px,py,pz,rx,ry,rz,rw,vx,vy,vz,avx,avy,avz,is_held,release_event,impact_event,impact_x,impact_y,impact_z\n");
        for (int i = 0; i < flight.Samples.Count; i++)
        {
            var s = flight.Samples[i];
            bool last = i == flight.Samples.Count-1;
            var p = last ? flight.Contact : Vector3.zero;
            object[] values = { i*(double)Step, i*(double)Step, i, i==0 ? 0 : Step,
                s.position.x,s.position.y,s.position.z,s.rotation.x,s.rotation.y,s.rotation.z,s.rotation.w,
                s.velocity.x,s.velocity.y,s.velocity.z,s.angularVelocity.x,s.angularVelocity.y,s.angularVelocity.z,
                0,i==0?1:0,last?1:0,p.x,p.y,p.z };
            csv.AppendLine(string.Join(",", values.Select(v => ((IFormattable)v).ToString(null, CultureInfo.InvariantCulture))));
        }
        return csv.ToString();
    }
}

public sealed class ScenarioImpactProbe : MonoBehaviour
{
    public bool Hit;
    public Vector3 Point;
    public Collider Surface;
    private void OnCollisionEnter(Collision collision) => Observe(collision);
    private void OnCollisionStay(Collision collision) => Observe(collision);
    private void Observe(Collision collision)
    {
        if (Hit) return;
        Hit = true;
        Surface = collision.collider;
        Point = collision.contactCount > 0 ? collision.GetContact(0).point : transform.position;
    }
}
