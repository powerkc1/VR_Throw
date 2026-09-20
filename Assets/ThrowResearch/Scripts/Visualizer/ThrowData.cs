using System.Collections.Generic;
using UnityEngine;

[System.Serializable]
public struct ThrowSample
{
    public double time;
    public int frame;

    public double sampleInterval;
    public double sampleHz;

    public Vector3 worldPosition;
    public Quaternion worldRotation;

    public Vector3 headWorldPosition;
    public Quaternion headWorldRotation;

    public Vector3 localPosition;
    public Quaternion localRotation;

    public Vector3 runtimeVelocity;
    public Vector3 runtimeAngularVelocity;

    public Vector3 calculatedVelocity;
    public Vector3 calculatedAngularVelocity;

    public float grip;
    public float trigger;
    public float xriGrab;

    public bool grabPressed;
    public bool grabDownEvent;
    public bool grabUpEvent;

    public bool isTracked;
    public int trackingState;
}

public class ThrowData
{
    public string SourcePath { get; private set; }

    public List<ThrowSample> Samples { get; private set; }
        = new List<ThrowSample>();

    public ThrowData(string sourcePath)
    {
        SourcePath = sourcePath;
    }
}