using UnityEngine;

[RequireComponent(typeof(AudioSource))]
public class BackgroundMusic : MonoBehaviour
{
    private void Start()
    {
        var source = GetComponent<AudioSource>();
        if (source.resource != null)
            source.Play();
    }
}
