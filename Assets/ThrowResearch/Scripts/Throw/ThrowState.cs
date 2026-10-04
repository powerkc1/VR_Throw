using System;
using UnityEngine;

[Serializable]
public struct ThrowState
{
    public Vector3 position;
    public Quaternion rotation;

    public Vector3 velocity;
    public Vector3 angularVelocity;


    public ThrowState(
        Vector3 position,
        Quaternion rotation,
        Vector3 velocity,
        Vector3 angularVelocity)
    {
        this.position =
            position;

        this.rotation =
            rotation;

        this.velocity =
            velocity;

        this.angularVelocity =
            angularVelocity;
    }
}