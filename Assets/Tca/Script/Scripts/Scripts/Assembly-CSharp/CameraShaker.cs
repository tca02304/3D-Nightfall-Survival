using MilkShake;
using UnityEngine;

public class CameraShaker : MonoBehaviour
{
	public ShakePreset damagePreset;

	public ShakePreset chargePreset;

	public ShakePreset stepShakePreset;

	private Shaker shaker;

	public static CameraShaker Instance;

	private void Awake()
	{
		Instance = this;
		shaker = GetComponent<Shaker>();
		if (shaker == null)
		{
			shaker = GetComponentInChildren<Shaker>(true);
		}
	}

	private void PlayShake(ShakePreset preset, float? strengthScale = null)
	{
		if (!CurrentSettings.cameraShake || shaker == null || preset == null)
		{
			return;
		}
		ShakeInstance instance = shaker.Shake(preset);
		if (instance != null && strengthScale.HasValue)
		{
			instance.StrengthScale = strengthScale.Value;
		}
	}

	public void DamageShake(float shakeRatio)
	{
		shakeRatio = Mathf.Clamp(shakeRatio * 2f, 0.2f, 1f);
		PlayShake(damagePreset, shakeRatio);
	}

	public void StepShake(float shakeRatio)
	{
		PlayShake(stepShakePreset, shakeRatio);
	}

	public void ChargeShake(float shakeRatio)
	{
		shakeRatio = Mathf.Clamp(shakeRatio, 0.2f, 1f);
		PlayShake(chargePreset, shakeRatio);
	}

	public void ShakeWithPreset(ShakePreset preset)
	{
		PlayShake(preset);
	}

	public void ShakeWithPresetAndRatio(ShakePreset preset, float shakeRatio)
	{
		shakeRatio = Mathf.Clamp(shakeRatio * 2f, 0.2f, 1f);
		PlayShake(preset, shakeRatio);
	}
}
