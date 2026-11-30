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
    public string referenceId, sourceKind, sourceControllerCsv;
    public bool hasGtSource;
    public string referenceMode, selection, startPlacement;
    public GtReleaseCandidate source;
    public Vector3 startPosition, originalVelocity, appliedVelocity, appliedAngularVelocity;
    public Vector3 targetCenter, predictedContact, gravity;
    public float fixedStepSeconds, radiusM, linearDamping, angularDamping, targetErrorM;
    public bool adjusted;
    public Vector3 analyticalVelocity;
    public float analyticalSpeedMps, analyticalElevationDeg, appliedSpeedMps, appliedElevationDeg;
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
        if (block.task == "floor" && block.referenceMode == "syntheticMinimum")
            return GenerateFloor(block, target, start, aimedForward, liveBall, simulation, folder, out metadata);
        if (block.task != "wall" || block.referenceMode != "measured")
            throw new ArgumentException("Reference policy requires syntheticMinimum floor or measured GT wall.");

        Flight best = null;
        GtReleaseCandidate selected = null;
        Vector3 selectedVelocity = default;
        float bestScore = float.PositiveInfinity;
        // The measured planar GT velocity is rotated into the scene heading only.
        // Neither its forward nor its upward component is fitted or scaled.
        foreach (var c in catalog.Candidates(block.distanceM, block.referenceId).OrderBy(c => c.id, StringComparer.Ordinal))
        {
            Vector3 velocity = target.Forward * c.forwardSpeedMps + Vector3.up * c.upSpeedMps;
            var flight = simulation.Run(start, velocity);
            if (flight == null || !flight.HitWall) continue;
            float score = PlanarError(flight, target);
            if (score >= bestScore) continue;
            best = flight;
            selected = c;
            selectedVelocity = velocity;
            bestScore = score;
        }
        if (best == null)
            throw new InvalidOperationException("No unmodified GT vector reached the wall. Check calibrated start or GT reference ID.");
        string directory = Path.GetDirectoryName(selected.sourceReleaseJson ?? "") ?? "";
        metadata = BaseMetadata(block, target, start, liveBall, simulation, best, selectedVelocity);
        metadata.referenceId = selected.id;
        metadata.sourceKind = "gt";
        metadata.hasGtSource = true;
        metadata.source = selected;
        metadata.sourceControllerCsv = Path.Combine(directory,
            selected.participant + "_" + Path.GetFileName(directory) + "_controller.csv").Replace('\\', '/');
        metadata.selection = "minimum simulated wall-plane error among all recorded-hit GT candidates; raw forward/up velocity preserved";
        metadata.originalVelocity = selectedVelocity;
        metadata.analyticalVelocity = selectedVelocity;
        metadata.analyticalSpeedMps = selectedVelocity.magnitude;
        metadata.analyticalElevationDeg = Elevation(selectedVelocity);
        metadata.adjusted = false;
        return Save(block, best, folder, metadata);
    }

    private static CaptureReferenceTrajectory GenerateFloor(ExperimentBlock block, ThrowTaskTarget target,
        Vector3 start, Vector3 forward, ThrowBall ball, Simulation simulation, string folder,
        out BlockReferenceMetadata metadata)
    {
        float distance = Vector3.ProjectOnPlane(target.Center-start, Vector3.up).magnitude;
        // Sphere-center destination is one radius above the contact plane.
        float height = start.y - (target.FloorY + simulation.Radius);
        float hypotenuse = Mathf.Sqrt(distance*distance + height*height);
        float speed = Mathf.Sqrt(-Physics.gravity.y * (hypotenuse-height));
        float angle = Mathf.Atan2(distance, hypotenuse+height);
        Vector3 direction = forward*Mathf.Cos(angle) + Vector3.up*Mathf.Sin(angle);
        Vector3 seed = direction*speed;
        // Keep this upward launch angle. Refine speed, not GT or participant gain,
        // to account for Unity's integration, damping and sphere contact.
        float lo = speed*.5f, hi = speed*1.2f;
        var lower = simulation.Run(start, direction*lo);
        var upper = simulation.Run(start, direction*hi);
        if (lower == null || upper == null || SignedError(lower,target)>0 || SignedError(upper,target)<0)
            throw new InvalidOperationException("Synthetic floor reference could not bracket target on the finite floor.");
        Flight best = null;
        Vector3 velocity = seed;
        for (int i=0; i<24; i++)
        {
            velocity = direction*((lo+hi)*.5f);
            best = simulation.Run(start,velocity);
            if (best == null) throw new InvalidOperationException("Synthetic reference left the finite floor.");
            float error = SignedError(best,target);
            if (PlanarError(best,target)<=block.toleranceM) break;
            if (error<0) lo=velocity.magnitude;
            else hi=velocity.magnitude;
        }
        if (best == null || PlanarError(best,target)>block.toleranceM)
            throw new InvalidOperationException("Synthetic floor reference did not meet target tolerance.");
        metadata = BaseMetadata(block,target,start,ball,simulation,best,velocity);
        metadata.referenceId = block.id + "_synthetic";
        metadata.sourceKind = "synthetic";
        metadata.hasGtSource = false;
        metadata.selection = "minimum-speed analytical ballistic seed at calibrated height; fixed upward seed angle, speed refined in Unity physics (not a controller gain)";
        metadata.analyticalVelocity = seed;
        metadata.analyticalSpeedMps = speed;
        metadata.analyticalElevationDeg = angle*Mathf.Rad2Deg;
        metadata.adjusted = Vector3.Distance(seed,velocity)>1e-5f;
        return Save(block,best,folder,metadata);
    }

    private static float Elevation(Vector3 velocity) => Mathf.Atan2(velocity.y,
        Vector3.ProjectOnPlane(velocity,Vector3.up).magnitude)*Mathf.Rad2Deg;

    private static BlockReferenceMetadata BaseMetadata(ExperimentBlock block, ThrowTaskTarget target,
        Vector3 start, ThrowBall ball, Simulation simulation, Flight flight, Vector3 velocity) =>
        new BlockReferenceMetadata
        {
            referenceMode = block.referenceMode,
            startPlacement = "calibration midpoint of peak and release controller position (GT position not imposed)",
            startPosition = start, appliedVelocity = velocity, appliedAngularVelocity = Vector3.zero,
            appliedSpeedMps = velocity.magnitude, appliedElevationDeg = Elevation(velocity),
            targetCenter = target.Center, predictedContact = flight.Contact,
            targetErrorM = PlanarError(flight,target), gravity = Physics.gravity,
            fixedStepSeconds = Step, radiusM = simulation.Radius,
            linearDamping = ball.Rigidbody.linearDamping, angularDamping = ball.Rigidbody.angularDamping
        };

    private static CaptureReferenceTrajectory Save(ExperimentBlock block, Flight flight, string folder,
        BlockReferenceMetadata metadata)
    {
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder,block.id+"_reference_ball.csv");
        string csv = Export(flight);
        ThrowCsvStorage.WriteNew(path,csv);
        ThrowCsvStorage.WriteNew(Path.Combine(folder,block.id+"_reference_metadata.json"),JsonUtility.ToJson(metadata,true));
        return CaptureReferenceTrajectory.Parse(csv,path);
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
            if (spheres.Length != 1 || floor is not MeshCollider mesh || mesh.sharedMesh == null)
                throw new ArgumentException("Reference supports one sphere ball and a MeshCollider floor.");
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
            var groundCollider = ground.AddComponent<MeshCollider>();
            groundCollider.sharedMesh = mesh.sharedMesh;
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
