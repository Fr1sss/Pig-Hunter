using UnityEngine;

[RequireComponent(typeof(AudioSource))]
public class BackgroundMusic : MonoBehaviour
{
    // запускает фоновую музыку
    private void Start()
    {
        var source = GetComponent<AudioSource>();
        if (source.resource != null)
            source.Play();
    }
}
