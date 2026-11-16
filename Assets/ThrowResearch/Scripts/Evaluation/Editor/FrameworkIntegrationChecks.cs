using System;
using System.Globalization;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Validates the restored managed framework and both Scene graphs in the isolated
// test project. Does not save scenes or change team A's input thresholds.
public static class FrameworkIntegrationChecks
{
    public static void Run()
    {
        var capture=EditorSceneManager.OpenScene("Assets/Scenes/TestMode.unity",OpenSceneMode.Single);
        CheckMissingScripts(capture);
        var controller=UnityEngine.Object.FindFirstObjectByType<ThrowController>();
        Require(controller!=null,"TestMode ThrowController missing");
        var fields=new SerializedObject(controller);
        Require(fields.FindProperty("grabPolicyBehaviour")!=null && fields.FindProperty("releaseAlgorithm")==null,
            "TestMode still uses the replaced 2x2 controller");
        var ball=Reference<ThrowBall>(fields,"ball");
        Reference<UnityEngine.XR.Interaction.Toolkit.Interactors.XRBaseInputInteractor>(fields,"interactor");
        Reference<ThrowInputSource>(fields,"inputSource");
        Reference<ThrowMotionHistory>(fields,"motionHistory");
        Require(Reference<MonoBehaviour>(fields,"grabPolicyBehaviour") is IGrabPolicy,"Grab policy contract missing");
        var liveBaseline = Reference<XriBaselineThrowAlgorithm>(fields,"baselineAlgorithmBehaviour");
        var liveB = Reference<ProposedBThrowAlgorithm>(fields,"proposedAlgorithmBehaviour");
        Require(liveB.BaselinePolicy == liveBaseline && !liveB.HasStateGenerator, "Live B must share Baseline PoR and have empty State");
        string releaseSettings = ReleaseSettings(liveBaseline);
        string physics=BallPhysics(ball);
        string floor=EnvironmentPhysics(capture,"Plane"),cube=EnvironmentPhysics(capture,"Cube");
        var trial=UnityEngine.Object.FindFirstObjectByType<ThrowTrialManager>();
        Require(trial!=null,"Trial manager missing");
        var recorders=new SerializedObject(trial);
        Reference<ThrowTelemetryRecorder>(recorders,"controllerRecorder");
        Reference<BallTelemetryRecorder>(recorders,"ballRecorder");
        Require(recorders.FindProperty("throwController")==null,"New ConditionCode dependency remains in trial manager");

        var evaluation=EditorSceneManager.OpenScene(ThrowEvaluationSceneBuilder.ScenePath,OpenSceneMode.Single);
        CheckMissingScripts(evaluation);
        var manager=UnityEngine.Object.FindFirstObjectByType<ThrowEvaluationManager>();
        Require(manager!=null && manager.proposedAlgorithm is IThrowAlgorithm,"Evaluation entry missing");
        var selected = manager.proposedAlgorithm as ProposedBThrowAlgorithm;
        Require(selected != null && selected.BaselinePolicy != null && !selected.HasStateGenerator, "B empty state / baseline PoR slot missing");
        Require(ReleaseSettings(selected.BaselinePolicy) == releaseSettings, "Live / Evaluation PoR settings differ");
        Require(BallPhysics(manager.ball)==physics,"Capture/Evaluation Ball physics differ");
        Require(EnvironmentPhysics(evaluation,"Plane")==floor && EnvironmentPhysics(evaluation,"Cube")==cube,
            "Capture/Evaluation collision environments differ");
        Debug.Log("[Framework Integration] PASS: managed ThrowController/Grab Policy/IThrowAlgorithm graph, recorder links, no missing scripts, B baseline PoR, identical Ball/Floor/Cube physics. Scene files and thresholds unchanged.");
    }

    private static string ReleaseSettings(XriBaselineThrowAlgorithm policy)
    {
        var settings = new SerializedObject(policy);
        Require(settings.FindProperty("releaseRule").enumValueIndex == (int)BaselineReleaseRule.GripReleased, "Expected Grip-only PoR");
        return settings.FindProperty("releaseRule").enumValueIndex + ":" + settings.FindProperty("gripReleaseThreshold").floatValue.ToString("R",CultureInfo.InvariantCulture);
    }

    private static T Reference<T>(SerializedObject owner,string field) where T:UnityEngine.Object
    {
        var property=owner.FindProperty(field);
        var value=property!=null?property.objectReferenceValue as T:null;
        Require(value!=null,"Missing reference: "+owner.targetObject.GetType().Name+"."+field);
        return value;
    }
    private static string F(float value)=>value.ToString("R",CultureInfo.InvariantCulture);
    private static string BallPhysics(ThrowBall ball)
    {
        var rb=ball.GetComponent<Rigidbody>(); var sphere=ball.GetComponentInChildren<SphereCollider>();
        Require(rb!=null && sphere!=null,"Ball physics components missing");
        return string.Join("|",F(rb.mass),F(rb.linearDamping),F(rb.angularDamping),rb.useGravity,rb.isKinematic,
            rb.constraints,rb.interpolation,rb.collisionDetectionMode,F(sphere.radius),sphere.center.ToString("F9"),
            sphere.transform.lossyScale.ToString("F9"),sphere.isTrigger,sphere.gameObject.layer,
            AssetDatabase.GetAssetPath(sphere.sharedMaterial));
    }
    private static string EnvironmentPhysics(UnityEngine.SceneManagement.Scene scene,string name)
    {
        var root=scene.GetRootGameObjects().Single(go=>go.name==name);
        var collider=root.GetComponent<Collider>(); Require(collider!=null,"Missing environment collider "+name);
        string shape=collider is BoxCollider box ? box.size.ToString("F9")+box.center.ToString("F9")
            : collider is MeshCollider mesh ? mesh.sharedMesh.name+":"+mesh.convex : collider.GetType().Name;
        var rb=root.GetComponent<Rigidbody>();
        return string.Join("|",collider.GetType().Name,root.transform.position.ToString("F9"),
            root.transform.rotation.ToString("F9"),root.transform.lossyScale.ToString("F9"),root.layer,
            collider.enabled,collider.isTrigger,shape,AssetDatabase.GetAssetPath(collider.sharedMaterial),
            rb!=null ? F(rb.mass)+":"+rb.isKinematic+":"+rb.useGravity+":"+rb.constraints : "no Rigidbody");
    }
    private static void CheckMissingScripts(UnityEngine.SceneManagement.Scene scene)
    {
        foreach(var go in scene.GetRootGameObjects().SelectMany(root=>root.GetComponentsInChildren<Transform>(true)))
            Require(GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(go.gameObject)==0,"Missing script: "+go.name);
    }
    private static void Require(bool condition,string reason)
    { if(!condition) throw new Exception("[Framework Integration] "+reason); }
}
