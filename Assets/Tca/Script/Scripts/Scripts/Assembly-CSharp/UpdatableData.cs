using System;
using UnityEngine;

public class UpdatableData : ScriptableObject
{
	public bool autoUpdate;

#pragma warning disable 0067
	public event Action OnValuesUpdated;
#pragma warning restore 0067
}
