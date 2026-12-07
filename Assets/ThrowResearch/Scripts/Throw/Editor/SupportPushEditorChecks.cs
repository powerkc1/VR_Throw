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
        Vector3 down=VelocitySupportPushAlgorithm.CorrectPitch(v,0,15,85,true,out angle);
        Check(angle<0 && Mathf.Abs(angle+15)<0.001f && Mathf.Abs(down.magnitude-v.magnitude)<0.00001f,"motion A downward and speed preservation");
        Check(Vector3.Angle(Vector3.ProjectOnPlane(v,Vector3.up),Vector3.ProjectOnPlane(down,Vector3.up))<0.02f,"motion A yaw preservation");
        Check(VelocitySupportPushAlgorithm.CorrectPitch(v,0,15,85,false,out angle)==v && angle==0,"motion A up only");
        Check(Mathf.Abs(VelocitySupportPushAlgorithm.MotionBudget(12,7,1.23f,12.5f)-7.76f)<0.00001f,"motion B budget");
        Check(VelocitySupportPushAlgorithm.MotionBudget(3,7,1.23f,12.5f)==0,"motion B no negative budget");
        Check(VelocitySupportPushAlgorithm.MotionBudget(20,1,1.23f,12.5f)==12.5f,"motion B safety ceiling");
        Check(VelocitySupportPushAlgorithm.Sigmoid01(0,10.5f,2)==0,"sigmoid zero at rest");
        float sa5=VelocitySupportPushAlgorithm.SigmoidSupport(9.84f,10,10.5f,2);
        float sa10=VelocitySupportPushAlgorithm.SigmoidSupport(11.11f,10,10.5f,2);
        float sa15=VelocitySupportPushAlgorithm.SigmoidSupport(12,10,10.5f,2);
        Check(sa5>0 && sa10>sa5 && sa15>sa10 && sa15<10,"sigmoid support ordered anchors");
        Check(VelocitySupportPushAlgorithm.SigmoidSupport(14,10,10.5f,2)>sa15,"sigmoid support above 12");
        float low=VelocitySupportPushAlgorithm.Sigmoid01(3,10.5f,2)-VelocitySupportPushAlgorithm.Sigmoid01(2,10.5f,2);
        float mid=VelocitySupportPushAlgorithm.Sigmoid01(11,10.5f,2)-VelocitySupportPushAlgorithm.Sigmoid01(10,10.5f,2);
        float high=VelocitySupportPushAlgorithm.Sigmoid01(17,10.5f,2)-VelocitySupportPushAlgorithm.Sigmoid01(16,10.5f,2);
        Check(mid>low && mid>high,"sigmoid S-shape");
        float whole=VelocitySupportPushAlgorithm.WeightedPathIncrement(5,0,.2,.12f);
        float parts=VelocitySupportPushAlgorithm.WeightedPathIncrement(5,0,.1,.12f)+VelocitySupportPushAlgorithm.WeightedPathIncrement(5,.1,.2,.12f);
        Check(Mathf.Abs(whole-parts)<0.000001f,"weighted path timestep invariance at constant segment speed");
        float q=0, target=0, cumulative=0;
        for(int i=0;i<20;i++)
        {
            q+=VelocitySupportPushAlgorithm.WeightedPathIncrement(2,i*.01,(i+1)*.01,.12f);
            float next=VelocitySupportPushAlgorithm.SigmoidPushTarget(q,17,.3f,.12f);
            cumulative+=VelocitySupportPushAlgorithm.LimitedSigmoidIncrement(target,next,.01f,100000,17-cumulative);
            target=next;
        }
        Check(Mathf.Abs(target-cumulative)<.00001f && target>0 && target<17,"B incremental sigmoid telescopes without clipping");
        Check(Mathf.Abs(VelocitySupportPushAlgorithm.LimitedSigmoidIncrement(1,5,.01f,100,17)-1)<.00001f,"B acceleration protection");
        Check(VelocitySupportPushAlgorithm.LimitedSigmoidIncrement(5,5,.01f,100,17)==0,"B no delayed catch-up");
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
