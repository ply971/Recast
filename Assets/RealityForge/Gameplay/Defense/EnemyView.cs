using UnityEngine;

namespace RealityForge.Gameplay.Defense
{
    /// <summary>
    /// What an enemy looks like on the desk. Pooled by the controller: one is shown per living enemy and goes back to
    /// its pool when the enemy dies. The waiting marker shows while its route to the Core is blocked.
    /// </summary>
    public sealed class EnemyView : MonoBehaviour
    {
        [SerializeField] DefenseHealthBar _bar;
        [SerializeField] GameObject _waitingMarker;

        bool _waiting = true;

        /// <summary>The kind this view belongs to, so it goes back to the right pool.</summary>
        public EnemyArchetype Archetype { get; set; }

        public DefenseHealthBar Bar => _bar;
        public bool WaitingShown => _waiting;

        /// <summary>For the generator and tests.</summary>
        public void Configure(DefenseHealthBar bar, GameObject waitingMarker)
        {
            _bar = bar;
            _waitingMarker = waitingMarker;
        }

        public void Show(Vector3 position, Vector3 heading, float health, bool waiting, Quaternion barFacing)
        {
            transform.SetPositionAndRotation(position, heading.sqrMagnitude > 1e-6f ? Quaternion.LookRotation(heading, Vector3.up) : Quaternion.identity);
            if (_bar != null)
            {
                _bar.Set(health);
                _bar.transform.rotation = barFacing;
            }

            if (waiting == _waiting) return;
            _waiting = waiting;
            if (_waitingMarker != null) _waitingMarker.SetActive(waiting);
        }
    }
}
