#if !PICO_OPENXR_SDK
using Unity.XR.PXR;
#endif
using System.Collections.Generic;
using AstroDX.Runtime;
using AstroDX.Runtime.Presentation;
using UnityEngine;
using UnityEngine.XR;

namespace AstroDX.Pico
{
    /// <summary>
    ///     Instantiates and manages visible hand meshes and controller models from the PICO SDK prefabs.
    ///     <para>
    ///     Once the main camera is available, the component loads the SDK's
    ///     <c>HandLeft</c>/<c>HandRight</c> and <c>LeftControllerModel</c>/<c>RightControllerModel</c>
    ///     prefabs from <c>Resources/Prefabs/</c> and parents them under the XR tracking root (the main
    ///     camera's parent).
    ///     </para>
    ///     <para>
    ///     Every frame (and before rendering), it polls <see cref="PXR_HandTracking.GetActiveInputDevice"/>
    ///     and shows only the active modality:
    ///     <list type="bullet">
    ///         <item><c>HandTrackingActive</c> → hand meshes active; each hand's mesh renderer stays hidden while that hand reports <c>isActive == 0</c>.</item>
    ///         <item><c>ControllerActive</c>   → controller models active; each controller's local pose and renderer visibility follow <see cref="InputDevices"/> (<see cref="XRNode.LeftHand"/>/<see cref="XRNode.RightHand"/>).</item>
    ///         <item><c>HeadActive</c>          → both hidden.</item>
    ///     </list>
    ///     </para>
    ///     <para>
    ///     The <c>DefaultRay</c> mesh inside each hand's <c>RayPose</c> is disabled because the app uses
    ///     direct-touch interaction exclusively (no laser-pointer rays). The <c>DefaultRay</c> object itself
    ///     is kept alive (not destroyed) because <c>PXR_Hand</c> updates blend shapes on its cached
    ///     <c>SkinnedMeshRenderer</c> references, and disabling <c>DefaultRay</c> directly avoids fighting
    ///     <c>PXR_Hand.UpdateRayPose()</c> toggling <c>RayPose</c>.
    ///     </para>
    /// </summary>
    [DefaultExecutionOrder(-900)]
    [DisallowMultipleComponent]
    public sealed class PicoXrVisuals : MonoBehaviour
    {
        private GameObject _leftHand;
        private GameObject _rightHand;
        private GameObject _leftController;
        private GameObject _rightController;

        private readonly List<Renderer> _leftHandRenderers = new List<Renderer>(4);
        private readonly List<Renderer> _rightHandRenderers = new List<Renderer>(4);
        private readonly List<Renderer> _leftControllerRenderers = new List<Renderer>(8);
        private readonly List<Renderer> _rightControllerRenderers = new List<Renderer>(8);
        private int _leftControllerChildCount = -1;
        private int _rightControllerChildCount = -1;
#if !PICO_OPENXR_SDK
        private static readonly System.Action<int> FoveationHook = ApplyPicoFoveation;
#endif

#if !PICO_OPENXR_SDK
        private HandJointLocations _leftJointCheck;
        private HandJointLocations _rightJointCheck;
        private ActiveInputDevice _activeInputDevice = ActiveInputDevice.HeadActive;
#endif

        private bool _initialized;
        private bool _beforeRenderHooked;
        private int _lastInputDevice = -1;
        private XrControllerTouchSource _controllerSource;

#if !PICO_OPENXR_SDK
        private AstroDXApp _app;

        private void OnSystemRecenter()
        {
            if (_app != null)
                _app.NotifySystemRecenter();
        }
#endif

        private void OnEnable()
        {
#if !PICO_OPENXR_SDK
            _app = GetComponent<AstroDXApp>();
            PXR_Plugin.System.RecenterSuccess += OnSystemRecenter;
#endif
            if (!_beforeRenderHooked)
            {
                Application.onBeforeRender += OnBeforeRender;
                _beforeRenderHooked = true;
            }
        }

        private void OnDisable()
        {
#if !PICO_OPENXR_SDK
            PXR_Plugin.System.RecenterSuccess -= OnSystemRecenter;
#endif
            if (_beforeRenderHooked)
            {
                Application.onBeforeRender -= OnBeforeRender;
                _beforeRenderHooked = false;
            }
        }

        private void Start()
        {
            TryInitialize();
        }

        private void Update()
        {
            if (!_initialized)
            {
                TryInitialize();
                if (!_initialized)
                    return;
            }

#if !PICO_OPENXR_SDK
            if (!IsDeviceRuntime())
                return;

            ActiveInputDevice reported = PXR_HandTracking.GetActiveInputDevice();
            ActiveInputDevice device = reported == ActiveInputDevice.HeadActive
                ? ResolveEffectiveInputDevice(reported, IsAnyHandActive(), IsAnyControllerTracked())
                : reported;
            _activeInputDevice = device;
            if ((int)device != _lastInputDevice)
            {
                _lastInputDevice = (int)device;
                ApplyVisibility(device);
            }

            UpdateActiveVisualState();
#endif
        }

        private void LateUpdate()
        {
            if (!_initialized || !IsDeviceRuntime())
                return;

#if !PICO_OPENXR_SDK
            UpdateControllerPoses();
#endif
        }

        private void OnBeforeRender()
        {
            if (!_initialized || !IsDeviceRuntime())
                return;

#if !PICO_OPENXR_SDK
            UpdateActiveVisualState();
#endif
        }

        private static bool IsDeviceRuntime()
        {
            return !Application.isEditor && Application.platform == RuntimePlatform.Android;
        }

        private void TryInitialize()
        {
            if (_initialized)
                return;

            // Native PXR hand/controller P/Invokes are Android-device only.
            if (!IsDeviceRuntime())
            {
                _initialized = true;
                Debug.Log("[AstroDX] PicoXrVisuals: editor/non-Android — visual models disabled.");
                return;
            }

            Camera cam = Camera.main;
            if (cam == null)
                return;

            Transform trackingRoot = cam.transform.parent != null ? cam.transform.parent : cam.transform;
            _controllerSource = GetComponent<XrControllerTouchSource>();

#if !PICO_OPENXR_SDK
            EnsureJointBuffer(ref _leftJointCheck);
            EnsureJointBuffer(ref _rightJointCheck);
#endif
            InstantiateModels(trackingRoot);
            _initialized = true;

#if !PICO_OPENXR_SDK
            XrGraphicsHook.ApplyFoveationLevel = FoveationHook;
            PassthroughController.Apply();
            KeepTransparentEyeBuffer(cam);
            ActiveInputDevice reported = PXR_HandTracking.GetActiveInputDevice();
            ActiveInputDevice device = reported == ActiveInputDevice.HeadActive
                ? ResolveEffectiveInputDevice(reported, IsAnyHandActive(), IsAnyControllerTracked())
                : reported;
            _activeInputDevice = device;
            _lastInputDevice = (int)device;
            ApplyVisibility(device);
            UpdateActiveVisualState();
            Debug.Log("[AstroDX] PicoXrVisuals: initialized. activeInputDevice=" + device +
                      " (reported=" + reported + ") passthrough=" + PassthroughController.Enabled);
#endif
        }

#if !PICO_OPENXR_SDK
        private void OnApplicationPause(bool pause)
        {
            if (!pause && IsDeviceRuntime())
                PassthroughController.Apply();
        }

        /// <summary>
        ///     Keeps the eye buffer transparent so either background works: the camera room when
        ///     passthrough is on, the PICO scene composited underneath when a theme is selected.
        /// </summary>
        private static void KeepTransparentEyeBuffer(Camera cam)
        {
            if (cam != null)
            {
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(0f, 0f, 0f, 0f);
            }
        }
#endif

        private void InstantiateModels(Transform trackingRoot)
        {
            _leftHand = InstantiatePrefab("Prefabs/HandLeft", trackingRoot, "PicoHandLeft");
            _rightHand = InstantiatePrefab("Prefabs/HandRight", trackingRoot, "PicoHandRight");

            DisableHandRay(_leftHand);
            DisableHandRay(_rightHand);

            CollectHandMeshRenderers(_leftHand, _leftHandRenderers);
            CollectHandMeshRenderers(_rightHand, _rightHandRenderers);

            _leftController = InstantiatePrefab("Prefabs/LeftControllerModel", trackingRoot, "PicoControllerLeft");
            _rightController = InstantiatePrefab("Prefabs/RightControllerModel", trackingRoot, "PicoControllerRight");
        }

        private static GameObject InstantiatePrefab(string resourcePath, Transform parent, string instanceName)
        {
            var prefab = Resources.Load<GameObject>(resourcePath);
            if (prefab == null)
            {
                Debug.LogWarning("[AstroDX] PicoXrVisuals: could not load " + resourcePath);
                return null;
            }

            var instance = Instantiate(prefab, parent);
            instance.name = instanceName;
            instance.transform.localPosition = Vector3.zero;
            instance.transform.localRotation = Quaternion.identity;
            instance.transform.localScale = Vector3.one;
            return instance;
        }

        /// <summary>
        ///     Disables the <c>DefaultRay</c> mesh inside <c>RayPose</c> instead of <c>RayPose</c> itself,
        ///     because <c>PXR_Hand.UpdateRayPose()</c> reactivates <c>RayPose</c> every frame while
        ///     <c>RayValid</c> is true.
        /// </summary>
        private static void DisableHandRay(GameObject handRoot)
        {
            if (handRoot == null)
                return;

            Transform ray = FindChildByName(handRoot.transform, "DefaultRay");
            if (ray == null)
                return;

            ray.gameObject.SetActive(false);
            foreach (Renderer r in ray.GetComponentsInChildren<Renderer>(true))
                r.enabled = false;
        }

        private static void CollectHandMeshRenderers(GameObject handRoot, List<Renderer> destination)
        {
            destination.Clear();
            if (handRoot == null)
                return;

            Transform rayPose = FindChildByName(handRoot.transform, "RayPose");
            var renderers = handRoot.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer r = renderers[i];
                if (rayPose != null && r.transform.IsChildOf(rayPose))
                    continue;
                destination.Add(r);
            }
        }

        private static Transform FindChildByName(Transform root, string targetName)
        {
            for (int i = 0; i < root.childCount; i++)
            {
                Transform child = root.GetChild(i);
                if (string.Equals(child.name, targetName, System.StringComparison.OrdinalIgnoreCase))
                    return child;

                Transform nested = FindChildByName(child, targetName);
                if (nested != null)
                    return nested;
            }
            return null;
        }

#if !PICO_OPENXR_SDK
        private static void EnsureJointBuffer(ref HandJointLocations locations)
        {
            if (locations.jointLocations == null)
            {
                locations.jointLocations = new HandJointLocation[(int)HandJoint.JointMax];
                locations.jointCount = (uint)HandJoint.JointMax;
            }
        }

        private static ActiveInputDevice ResolveEffectiveInputDevice(
            ActiveInputDevice reported, bool anyHandActive, bool anyControllerTracked)
        {
            if (reported != ActiveInputDevice.HeadActive)
                return reported;
            if (anyHandActive)
                return ActiveInputDevice.HandTrackingActive;
            if (anyControllerTracked)
                return ActiveInputDevice.ControllerActive;
            return ActiveInputDevice.HeadActive;
        }

        private bool IsAnyHandActive()
        {
            return (PXR_HandTracking.GetJointLocations(HandType.HandLeft, ref _leftJointCheck) && _leftJointCheck.isActive != 0)
                   || (PXR_HandTracking.GetJointLocations(HandType.HandRight, ref _rightJointCheck) && _rightJointCheck.isActive != 0);
        }

        private static bool IsAnyControllerTracked()
        {
            return TryGetTrackedControllerPose(XRNode.LeftHand, out _, out _)
                   || TryGetTrackedControllerPose(XRNode.RightHand, out _, out _);
        }

        private void ApplyVisibility(ActiveInputDevice device)
        {
            bool showHands = device == ActiveInputDevice.HandTrackingActive;
            bool showControllers = device == ActiveInputDevice.ControllerActive;

            SetActive(_leftHand, showHands);
            SetActive(_rightHand, showHands);
            SetActive(_leftController, showControllers);
            SetActive(_rightController, showControllers);

            if (_controllerSource == null)
                _controllerSource = GetComponent<XrControllerTouchSource>();
            if (_controllerSource != null)
                _controllerSource.RaysEnabled = showControllers;

            Debug.Log("[AstroDX] PicoXrVisuals: visibility updated — hands=" + showHands +
                      " controllers=" + showControllers + " device=" + device);
        }

        private void UpdateActiveVisualState()
        {
            if (_activeInputDevice == ActiveInputDevice.HandTrackingActive)
            {
                UpdateHandRendererVisibility(HandType.HandLeft, ref _leftJointCheck, _leftHandRenderers);
                UpdateHandRendererVisibility(HandType.HandRight, ref _rightJointCheck, _rightHandRenderers);
            }
            else if (_activeInputDevice == ActiveInputDevice.ControllerActive)
            {
                UpdateControllerPoses();
            }
        }

        private void UpdateControllerPoses()
        {
            if (_activeInputDevice != ActiveInputDevice.ControllerActive)
                return;

            UpdateControllerPoseAndVisibility(
                XRNode.LeftHand, _leftController, _leftControllerRenderers, ref _leftControllerChildCount);
            UpdateControllerPoseAndVisibility(
                XRNode.RightHand, _rightController, _rightControllerRenderers, ref _rightControllerChildCount);
        }

        private static void UpdateHandRendererVisibility(
            HandType hand, ref HandJointLocations locations, List<Renderer> renderers)
        {
            bool tracked = PXR_HandTracking.GetJointLocations(hand, ref locations)
                           && locations.isActive != 0;
            SetRenderersEnabled(renderers, tracked);
        }

        private static bool TryGetTrackedControllerPose(XRNode node, out Vector3 position, out Quaternion rotation)
        {
            position = default;
            rotation = default;
            InputDevice device = InputDevices.GetDeviceAtXRNode(node);
            return device.isValid
                   && (device.characteristics & InputDeviceCharacteristics.Controller) != 0
                   && device.TryGetFeatureValue(CommonUsages.isTracked, out bool isTracked)
                   && isTracked
                   && device.TryGetFeatureValue(CommonUsages.devicePosition, out position)
                   && device.TryGetFeatureValue(CommonUsages.deviceRotation, out rotation);
        }

        private static void UpdateControllerPoseAndVisibility(
            XRNode node, GameObject controllerGo, List<Renderer> cachedRenderers, ref int cachedChildCount)
        {
            if (controllerGo == null || !controllerGo.activeInHierarchy)
                return;

            // PXR_ControllerLoader instantiates its child mesh asynchronously across Start/Update.
            int childCount = controllerGo.transform.childCount;
            if (childCount != cachedChildCount)
            {
                cachedChildCount = childCount;
                controllerGo.GetComponentsInChildren(true, cachedRenderers);
            }

            bool tracked = TryGetTrackedControllerPose(node, out Vector3 position, out Quaternion rotation);
            if (tracked)
            {
                controllerGo.transform.localPosition = position;
                controllerGo.transform.localRotation = rotation;
            }

            SetRenderersEnabled(cachedRenderers, tracked);
        }

        private static void ApplyPicoFoveation(int levelIndex)
        {
            FoveationLevel pxrLevel = Mathf.Clamp(levelIndex, 0, 4) switch
            {
                0 => FoveationLevel.None,
                1 => FoveationLevel.Low,
                2 => FoveationLevel.Med,
                3 => FoveationLevel.High,
                _ => FoveationLevel.TopHigh
            };
            bool ok = PXR_FoveationRendering.SetFoveationLevel(pxrLevel, false);
            Debug.Log("[AstroDX] PicoXrVisuals: foveation=" + pxrLevel + " applied=" + ok);
        }
#endif

        private static void SetRenderersEnabled(List<Renderer> renderers, bool enabled)
        {
            for (int i = 0; i < renderers.Count; i++)
            {
                Renderer r = renderers[i];
                if (r != null && r.enabled != enabled)
                    r.enabled = enabled;
            }
        }

        private static void SetActive(GameObject go, bool active)
        {
            if (go != null && go.activeSelf != active)
                go.SetActive(active);
        }

        private void OnDestroy()
        {
#if !PICO_OPENXR_SDK
            if (ReferenceEquals(XrGraphicsHook.ApplyFoveationLevel, FoveationHook))
                XrGraphicsHook.ApplyFoveationLevel = null;
#endif
            if (_leftHand != null) Destroy(_leftHand);
            if (_rightHand != null) Destroy(_rightHand);
            if (_leftController != null) Destroy(_leftController);
            if (_rightController != null) Destroy(_rightController);
        }
    }
}
