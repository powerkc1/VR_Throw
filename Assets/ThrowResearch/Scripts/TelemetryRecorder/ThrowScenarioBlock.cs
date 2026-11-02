using System;
using UnityEngine;

// Component references allow new algorithms without extending ThrowMode or a fixed registry.
[Serializable]
public class ThrowScenarioBlock
{
    public MonoBehaviour algorithm;
    [Min(1)] public int repetitions = 10;
}
