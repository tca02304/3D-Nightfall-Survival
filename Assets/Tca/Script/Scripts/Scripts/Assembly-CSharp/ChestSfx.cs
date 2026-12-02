using UnityEngine;

public class ChestSfx : MonoBehaviour
{
    public AudioClip open;

    public AudioClip close;

    private AudioSource audioSource;

    private void Awake()
    {
        audioSource = GetComponent<AudioSource>();
    }

    public void OpenChest()
    {
        audioSource.clip = open;
        audioSource.Play();
    }

    public void CloseChest()
    {
        audioSource.clip = close;
        audioSource.Play();
    }
}