using UnityEngine;

public class RandomSfx : MonoBehaviour
{
	public AudioClip[] sounds;

	[Range(0f, 2f)]
	public float maxPitch = 0.8f;

	[Range(0f, 2f)]
	public float minPitch = 1.2f;

	private AudioSource s;

	public bool playOnAwake = true;

	private void Awake()
	{
		s = GetComponent<AudioSource>();
		if (playOnAwake)
		{
			Randomize(0f);
		}
	}

	public void Randomize(float delay)
	{
		if (s == null)
		{
			s = GetComponent<AudioSource>();
		}
		if (s == null || sounds == null || sounds.Length == 0)
		{
			return;
		}
		AudioClip clip = sounds[Random.Range(0, sounds.Length)];
		if (clip == null)
		{
			return;
		}
		s.clip = clip;
		s.pitch = Random.Range(Mathf.Min(minPitch, maxPitch), Mathf.Max(minPitch, maxPitch));
		s.PlayDelayed(delay);
	}
}
