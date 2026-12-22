using UnityEngine;

public class BackgroundMusic : MonoBehaviour
{
    // запускает фоновую музыку
    private void Start()
    {
        GetComponent<AudioSource>().Play();
    }
}
