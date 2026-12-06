using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class SupportPushEditorChecks
{
    private const string ScenePath = "Assets/Scenes/TestMode_AB_2x2.unity";
    [MenuItem("Throw Research/Validate AB Prototype")]
    public static void Run()
    {
        Check(Mathf.Abs(VelocitySupportPushAlgorithm.Gaussian(2.9f, 2.9f, 0.8f, 10f)-10f)<0.0001f, "Gaussian peak");
        Check(VelocitySupportPushAlgorithm.Gaussian(0, 2.9f, 0.8f, 10f)<0.02f, "Gaussian low speed");
        Check(VelocitySupportPushAlgorithm.Gaussian(6, 2.9f, 0.8f, 10f)<0.02f, "Gaussian high speed");
        Vector3 v = new Vector3(2f, 1f, 3f);
        Vector3 lifted = VelocitySupportPushAlgorithm.Lift(v, 10, 85, out float angle);
        Check(Mathf.Abs(v.magnitude-lifted.magnitude)<0.00001f && Mathf.Abs(angle-10)<0.00001f, "A speed preservation");
        Check(Vector3.Angle(Vector3.ProjectOnPlane(v,Vector3.up), Vector3.ProjectOnPlane(lifted,Vector3.up))<0.02f, "A yaw preservation");
        Check(VelocitySupportPushAlgorithm.Lift(Vector3.up,10,85,out angle)==Vector3.up && angle==0, "vertical safety");
        float a=0,b=0;
        for(int i=0;i<72;i++) a+=VelocitySupportPushAlgorithm.AddedSpeed(3f,1f/72,2f,.5f,100);
        for(int i=0;i<120;i++) b+=VelocitySupportPushAlgorithm.AddedSpeed(3f,1f/120,2f,.5f,100);
        Check(Mathf.Abs(a-b)<0.0001f && Mathf.Abs(a-6)<0.0001f,"B timestep invariance, constant speed");
        Check(VelocitySupportPushAlgorithm.AddedSpeed(.49f,.014f,2,.5f,1.5f)==0,"B threshold");
        Check(Mathf.Abs(VelocitySupportPushAlgorithm.AddedSpeed(5,.014f,2,.5f,.03f)-.03f)<.00001f,"B cap");
        // Inspect the new scene additively without saving or changing the current scene.
        Scene scene=SceneManager.GetSceneByPath(ScenePath);
        bool opened=!scene.isLoaded;
        if(opened) scene=EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Additive);
        try
        {
            int algorithms=0, selectors=0;
            foreach(var root in scene.GetRootGameObjects())
            {
                foreach(var algorithm in root.GetComponentsInChildren<VelocitySupportPushAlgorithm>(true))
                {
                    algorithms++;
                    var so=new SerializedObject(algorithm);
                    foreach(string field in new[]{"ball","baseline","handTransform"}) Check(so.FindProperty(field).objectReferenceValue!=null,"AB reference: "+field);
                    Check(algorithm.CurrentCondition==VelocitySupportPushAlgorithm.Condition.A0B0,"default condition");
                }
                selectors+=root.GetComponentsInChildren<SupportPushModeSelector>(true).Length;
                Check(root.GetComponentsInChildren<FourWayThrowAlgorithm>(true).Length==0,"old switcher absent");
            }
            Check(algorithms==1 && selectors==1,"AB scene components");
        }
        finally { if(opened) EditorSceneManager.CloseScene(scene,true); }
        Debug.Log("AB prototype math and scene-reference checks passed. Quest/native-detach timing still requires play testing.");
    }
    private static void Check(bool condition,string message) { if(!condition) throw new InvalidOperationException("AB validation: "+message); }
}
