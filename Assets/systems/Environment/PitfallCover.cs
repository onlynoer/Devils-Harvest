using UnityEngine;

namespace DevilsHarvest
{
    /// <summary>
    /// The false floor over a hidden pitfall: a thin skin of ground (no collider) laid over a hole in the terrain.
    /// When something drops through it into the pit's trigger, the skin gives way (hidden) and the open pit shows.
    /// It is laid back once nobody has been inside for <see cref="restoreSeconds"/>.
    /// Sits on the trigger next to <see cref="SpikePitHazard"/>, which deals with the player.
    /// </summary>
    [RequireComponent(typeof(BoxCollider))]
    public sealed class PitfallCover : MonoBehaviour
    {
        [Tooltip("The cover mesh and the twigs on it.")]
        public GameObject cover;
        public AudioSource collapseSound;
        [Min(3f)] public float restoreSeconds = 20f;

        [Header("Footprint in terrain hole cells (written by the builder)")]
        public Vector2Int holeMin;
        public Vector2Int holeSize;

        private float restoreAt = -1f;

        // Idle until something falls in (trigger messages still arrive while disabled).
        private void Awake() => enabled = false;

        private void OnTriggerEnter(Collider other)
        {
            if (other.isTrigger || other is TerrainCollider) return;
            restoreAt = Time.time + restoreSeconds;
            enabled = true;
            if (cover == null || !cover.activeSelf) return;
            cover.SetActive(false);
            if (collapseSound != null) collapseSound.Play();
        }

        private void OnTriggerStay(Collider other)
        {
            if (!other.isTrigger && !(other is TerrainCollider)) restoreAt = Time.time + restoreSeconds;
        }

        private void Update()
        {
            if (restoreAt < 0f || Time.time < restoreAt) return;
            restoreAt = -1f;
            enabled = false;
            if (cover != null) cover.SetActive(true);
        }
    }
}
