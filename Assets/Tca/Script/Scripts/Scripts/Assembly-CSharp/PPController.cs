using UnityEngine;
using UnityEngine.Rendering.PostProcessing;

public class PPController : MonoBehaviour
{
	private MotionBlur motionBlur;

	private Bloom bloom;

	private AmbientOcclusion ao;

	private ChromaticAberration chromaticAberration;

	private PostProcessProfile profile;

	public static PPController Instance;

	private void Awake()
	{
		if ((bool)Instance)
		{
			Object.Destroy(base.gameObject);
			return;
		}
		Instance = this;
		PostProcessVolume volume = GetComponent<PostProcessVolume>();
		if (volume == null || volume.profile == null)
		{
			return;
		}
		profile = volume.profile;
		motionBlur = profile.GetSetting<MotionBlur>();
		bloom = profile.GetSetting<Bloom>();
		ao = profile.GetSetting<AmbientOcclusion>();
		chromaticAberration = profile.GetSetting<ChromaticAberration>();
	}

	public void SetMotionBlur(bool b)
	{
		if (motionBlur != null)
		{
			motionBlur.enabled.value = b;
		}
	}

	public void SetBloom(int i)
	{
		if (bloom == null)
		{
			return;
		}
		switch (i)
		{
		case 0:
			bloom.enabled.value = false;
			break;
		case 1:
			bloom.enabled.value = true;
			bloom.fastMode.value = true;
			break;
		case 2:
			bloom.enabled.value = true;
			bloom.fastMode.value = false;
			break;
		}
	}

	public void SetAO(bool b)
	{
		if (ao != null)
		{
			ao.enabled.value = b;
		}
		if (chromaticAberration != null)
		{
			chromaticAberration.fastMode.value = !b;
		}
	}

	public void SetChromaticAberration(float f)
	{
		if (chromaticAberration == null)
		{
			return;
		}
		if (f <= 0f)
		{
			chromaticAberration.enabled.value = false;
			return;
		}
		if (!chromaticAberration.enabled)
		{
			chromaticAberration.enabled.value = true;
		}
		chromaticAberration.intensity.value = f;
	}

	public void Reset()
	{
		SetChromaticAberration(0f);
	}
}
