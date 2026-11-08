using UnityEngine;
namespace PigHunter.AR
{
    // Compatibility with the old prefab: detected planes never create zones.
    public sealed class ARSurfaceBoundary : MonoBehaviour
    {
        private void OnEnable()
        {
            var line = GetComponent<LineRenderer>();
            if (line != null) line.enabled = false;
        }
    }
}