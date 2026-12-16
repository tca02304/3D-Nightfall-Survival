using System;
using UnityEngine;

public class UpdateableData : ScriptableObject
{
	public bool autoUpdate;

#pragma warning disable 0067
	public event Action OnValuesUpdate;
#pragma warning restore 0067
}
