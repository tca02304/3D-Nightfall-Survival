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
        if (open == null) return;
        if (audioSource == null) audioSource = GetComponent<AudioSource>();
        if (audioSource != null && audioSource.enabled && gameObject.activeInHierarchy)
        {
            audioSource.PlayOneShot(open);
        }
        else
        {
            AudioSource.PlayClipAtPoint(open, transform.position, 0.7f);
        }
    }

    public void CloseChest()
    {
        if (close == null) return;
        if (audioSource == null) audioSource = GetComponent<AudioSource>();
        if (audioSource != null && audioSource.enabled && gameObject.activeInHierarchy)
        {
            audioSource.PlayOneShot(close);
        }
        else
        {
            AudioSource.PlayClipAtPoint(close, transform.position, 0.7f);
        }
    }
}