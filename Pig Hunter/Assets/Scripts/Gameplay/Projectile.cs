using PigHunter.AR;
using UnityEngine;

namespace PigHunter.Gameplay
{
    public sealed class Projectile : MonoBehaviour
    {
        public PigHunt Hunt { private get; set; }

        // передаёт попадание в обработку
        private void OnCollisionEnter(Collision collision)
        {
            if (collision.gameObject.layer != gameObject.layer)
                Hunt.Hit(collision.gameObject, GetComponent<Rigidbody>());
        }
    }
}
