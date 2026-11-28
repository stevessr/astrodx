using System.Text;
using UnityEngine;
using UnityEngine.XR;

namespace AstroDX.Runtime
{
    /// <summary>
    /// Reads the XR CenterEye pose (read-only; never activates or toggles any XR provider or loader)
    /// and applies it to the supplied camera under the shared tracking root.
    /// <para>
    /// The component is parameterless-friendly: it resolves its camera from <see cref="Configure"/>,
    /// otherwise from the GameObject's own Camera, otherwise <c>Camera.main</c>; the tracking root is
    /// the supplied root, otherwise the camera's parent. When XR is inactive or the pose is invalid the
    /// desktop camera is left untouched, so a serialized desktop pose survives unchanged.
    /// </para>
    /// <para>
    /// Runs before default-order scripts (<see cref="DefaultExecutionOrderAttribute"/>) so the pose is
    /// fresh before the application polls input or handles gaze, and the first valid pose initializes the
    /// camera as early as possible. <see cref="HasEverTracked"/> lets presentation perform a one-time
    /// board recenter after the first tracked pose without moving the board every head frame.
    /// </para>
    /// </summary>
    [DefaultExecutionOrder(-1000)]
    public sealed class HeadPoseTracker : MonoBehaviour
    {
        private Camera _camera;
        private Transform _trackingRoot;
        private bool _configured;
        private bool _poseValid;
        private bool _everTracked;
        private InputDevice _headDevice;
        private Pose _headWorldPose;

        private readonly StringBuilder _statusBuilder = new StringBuilder(128);
        private int _statusFlags = -1;
        private string _status = "HeadPose: not configured";

        /// <summary>True when the CenterEye pose was valid on the last update.</summary>
        public bool IsTracked => _poseValid;

        /// <summary>Latches true after the first valid tracked pose (one-time recenter signal).</summary>
        public bool HasEverTracked => _everTracked;

        /// <summary>Last valid head pose in world space (identity until the first valid pose).</summary>
        public Pose HeadWorldPose => _headWorldPose;

        /// <summary>Human-readable tracking/status text, rebuilt only on state change.</summary>
        public string Status => _status;

        /// <summary>
        /// Optional explicit wiring. When not called, the component self-resolves the camera and uses
        /// the camera's parent as the shared tracking root.
        /// </summary>
        public void Configure(Camera camera, Transform trackingRoot = null)
        {
            _camera = camera;
            _trackingRoot = trackingRoot;
            _configured = true;
            RefreshStatus(force: true);
        }

        private void OnEnable()
        {
            RefreshStatus(force: true);
        }

        private void Update()
        {
            Camera camera = ResolveCamera();
            if (camera == null)
            {
                _poseValid = false;
                RefreshStatus(false);
                return;
            }

            if (!XRSettings.isDeviceActive || !TryGetHeadPose(out Vector3 position, out Quaternion rotation))
            {
                // Desktop camera unchanged when XR is inactive.
                _poseValid = false;
                RefreshStatus(false);
                return;
            }

            Transform root = ResolveTrackingRoot(camera);
            Quaternion worldRotation = root != null ? root.rotation * rotation : rotation;
            Vector3 worldPosition = root != null ? root.TransformPoint(position) : position;

            if (root != null && camera.transform.parent == root)
            {
                camera.transform.localPosition = position;
                camera.transform.localRotation = rotation;
            }
            else
            {
                camera.transform.SetPositionAndRotation(worldPosition, worldRotation);
            }

            _poseValid = true;
            _everTracked = true;
            _headWorldPose = new Pose(worldPosition, worldRotation);
            RefreshStatus(false);
        }

        private Camera ResolveCamera()
        {
            if (_camera != null)
                return _camera;

            _camera = GetComponent<Camera>();
            if (_camera == null)
                _camera = Camera.main;
            return _camera;
        }

        private Transform ResolveTrackingRoot(Camera camera)
        {
            if (_trackingRoot != null)
                return _trackingRoot;
            return camera.transform.parent;
        }

        private bool TryGetHeadPose(out Vector3 position, out Quaternion rotation)
        {
            position = default;
            rotation = default;

            if (!_headDevice.isValid)
            {
                _headDevice = InputDevices.GetDeviceAtXRNode(XRNode.CenterEye);
                if (!_headDevice.isValid)
                    return false;
            }

            return _headDevice.TryGetFeatureValue(CommonUsages.centerEyePosition, out position)
                   && _headDevice.TryGetFeatureValue(CommonUsages.centerEyeRotation, out rotation);
        }

        private void RefreshStatus(bool force)
        {
            int flags = 0;
            if (_configured) flags |= 1 << 0;
            if (_camera != null) flags |= 1 << 1;
            if (XRSettings.isDeviceActive) flags |= 1 << 2;
            if (_headDevice.isValid) flags |= 1 << 3;
            if (_poseValid) flags |= 1 << 4;
            if (_everTracked) flags |= 1 << 5;
            if (_camera != null && _camera.transform.parent != null) flags |= 1 << 6;

            if (!force && flags == _statusFlags)
                return;

            _statusFlags = flags;

            if (_camera == null)
            {
                _status = "HeadPose: no camera resolved (desktop camera untouched; XR pose not applied)";
                return;
            }

            var builder = _statusBuilder;
            builder.Clear();
            if (_everTracked)
            {
                builder.Append("HeadPose: CenterEye tracked; camera under ");
                builder.Append(ResolveTrackingRoot(_camera) != null ? "tracking root" : "world (no tracking root)");
            }
            else if (XRSettings.isDeviceActive)
            {
                builder.Append("HeadPose: XR device active but no valid CenterEye pose yet (camera unchanged)");
            }
            else
            {
                builder.Append("HeadPose: XR inactive — desktop camera left unchanged");
            }

            _status = builder.ToString();
        }
    }
}
