#if !PICO_OPENXR_SDK
using Unity.XR.PXR;
#endif
using UnityEngine;

namespace AstroDX.Pico
{
    /// <summary>
    ///     Centralises the XR display background: video passthrough (the camera room) or an opaque surface
    ///     the PICO compositor fills from the selected PICO scene (theme).
    ///     <para>
    ///     One app builds against both PICO SDK variants resident in Library/PackageCache. The legacy PXR
    ///     runtime takes an explicit see-through switch, and PXR_Manager (a Unity singleton) re-asserts
    ///     that switch after every pause, so resuming has to put the requested state back. The OpenXR
    ///     runtime takes its background from the camera clear and has no switch here.
    ///     </para>
    /// </summary>
    public static class PassthroughController
    {
        /// <summary>Camera passthrough requested (true) versus the selected scene background (false).</summary>
        public static bool Enabled { get; private set; } = true;

        /// <summary>Requests the display background and applies it now on device.</summary>
        public static void SetPassthrough(bool enabled)
        {
            Enabled = enabled;
            Apply();
        }

        /// <summary>Re-asserts the stored request. Safe to call repeatedly.</summary>
        public static void Apply()
        {
#if UNITY_ANDROID && !UNITY_EDITOR && !PICO_OPENXR_SDK
            try
            {
                if (PXR_Manager.EnableVideoSeeThrough != Enabled)
                    PXR_Manager.EnableVideoSeeThrough = Enabled;
                else
                    PXR_Plugin.Boundary.UPxr_SetSeeThroughBackground(Enabled);
            }
            catch (System.Exception error)
            {
                Debug.LogWarning("[AstroDX] PassthroughController: " + error.Message);
            }
#endif
        }

        /// <summary>Installs a runner so the request is re-applied once the XR session resumes.</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Install()
        {
            AstroDX.Runtime.Presentation.XrGraphicsHook.SetPassthrough = SetPassthrough;
            var runner = new GameObject("[AstroDX] Passthrough");
            Object.DontDestroyOnLoad(runner);
            runner.AddComponent<PassthroughRunner>();
        }

        /// <summary>Re-asserts the request after the app comes back from one of the headset's system pauses.</summary>
        sealed class PassthroughRunner : MonoBehaviour
        {
            void Start()
            {
                Apply();
            }

            void OnApplicationPause(bool paused)
            {
                if (!paused)
                    Apply();
            }
        }
    }
}
