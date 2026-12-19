using UnityEngine;

namespace Cardboard
{
    public sealed class FactoryCraneLadder : MonoBehaviour
    {
        [SerializeField] Transform[] sections;
        [SerializeField] MeshCollider[] contacts;
        [SerializeField, Min(.01f)] float sectionLength;
        [SerializeField, Min(.1f)] float rollDuration = 1.45f;

        Vector3 attachment;
        float progress, target;

        internal bool Extended => target == 0f && progress == 0f;
        internal float Progress => progress;

        void Awake() => attachment = sections[0].localPosition;

        internal void SetRolled(bool rolled) => target = rolled ? 1f : 0f;

        internal void ResetLadder()
        {
            target = 0f;
            SetProgress(0f);
        }

        internal void ApplyReplica(float value) => target = Mathf.Clamp01(value);

        void LateUpdate()
        {
            if (progress == target) return;
            SetProgress(Mathf.MoveTowards(progress, target, Time.deltaTime / rollDuration));
        }

        void SetProgress(float value)
        {
            progress = value;
            float rolling = progress * sections.Length;
            var hinge = attachment;
            float angle = 0f;
            for (int i = 0; i < sections.Length; i++)
            {
                // Wind from the bottom upwards, with a tighter bend toward the center of the roll.
                float bend = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(rolling - (sections.Length - 1 - i)));
                float turn = i == 0 ? 33f : Mathf.Lerp(55f, 108f, (float)i / (sections.Length - 1));
                angle -= bend * turn;
                var rotation = Quaternion.AngleAxis(angle, Vector3.forward);
                sections[i].SetLocalPositionAndRotation(hinge, rotation);
                hinge += rotation * Vector3.down * sectionLength;
                contacts[i].enabled = progress == 0f;
            }
        }
    }
}
