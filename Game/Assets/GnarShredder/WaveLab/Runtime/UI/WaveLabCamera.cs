using UnityEngine;

namespace GnarShredder.WaveLab
{
    public sealed class WaveLabCamera : MonoBehaviour
    {
        public enum ViewMode
        {
            Overview,
            Shoreline,
            Side,
            Overhead,
            FollowCrest
        }

        [SerializeField] private Camera targetCamera;
        [SerializeField] private ViewMode view = ViewMode.Overview;
        [SerializeField] private Vector3 lookAt = new Vector3(0f, 0f, 8f);
        [SerializeField] private Transform followTarget;

        public Camera Camera => targetCamera;

        public ViewMode View => view;

        public void Bind(Camera camera)
        {
            targetCamera = camera;
        }

        public void Awake()
        {
            if (targetCamera == null)
            {
                targetCamera = GetComponent<Camera>();
            }
            ApplyView();
        }

        public void LateUpdate()
        {
            ApplyView();
        }

        public void SetView(ViewMode value)
        {
            view = value;
            ApplyView();
        }

        public void SetFollowTarget(Transform target)
        {
            followTarget = target;
            ApplyView();
        }

        private void ApplyView()
        {
            if (targetCamera == null)
            {
                return;
            }

            if (followTarget != null)
            {
                var targetPosition = followTarget.position;
                var followPosition = targetPosition - followTarget.forward * 5f + Vector3.up * 2.5f;
                var focus = targetPosition + followTarget.forward * 3f + Vector3.up * 0.75f;
                transform.SetPositionAndRotation(followPosition, Quaternion.LookRotation(focus - followPosition, Vector3.up));
                return;
            }

            var position = view switch
            {
                ViewMode.Shoreline => new Vector3(0f, 4.5f, 23f),
                ViewMode.Side => new Vector3(-22f, 5.5f, 8f),
                ViewMode.Overhead => new Vector3(0f, 28f, 8f),
                ViewMode.FollowCrest => new Vector3(0f, 3.2f, -12f),
                _ => new Vector3(0f, 18f, 44f)
            };
            var target = view == ViewMode.Overhead ? new Vector3(0f, 0f, 8f) : lookAt;
            transform.SetPositionAndRotation(position, Quaternion.LookRotation(target - position, Vector3.up));
        }
    }
}
