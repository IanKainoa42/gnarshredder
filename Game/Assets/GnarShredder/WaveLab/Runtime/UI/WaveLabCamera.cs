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

        private void ApplyView()
        {
            if (targetCamera == null)
            {
                return;
            }

            var position = view switch
            {
                ViewMode.Shoreline => new Vector3(0f, 4.5f, 23f),
                ViewMode.Side => new Vector3(-22f, 5.5f, 8f),
                ViewMode.Overhead => new Vector3(0f, 28f, 8f),
                ViewMode.FollowCrest => new Vector3(0f, 3.2f, -12f),
                _ => new Vector3(0f, 18f, -28f)
            };
            var target = view == ViewMode.Overhead ? new Vector3(0f, 0f, 8f) : lookAt;
            transform.SetPositionAndRotation(position, Quaternion.LookRotation(target - position, Vector3.up));
        }
    }
}
