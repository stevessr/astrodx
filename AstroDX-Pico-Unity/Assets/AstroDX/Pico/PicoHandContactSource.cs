#if !PICO_OPENXR_SDK
using Unity.XR.PXR;
#endif
using System.Text;
using AstroDX.Runtime;
using UnityEngine;
#if UNITY_ANDROID && !UNITY_EDITOR
using UnityEngine.Android;
#endif

namespace AstroDX.Pico
{
    /// <summary>
    /// Native PICO (Unity.XR.PICO 3.4.0, OS5 native branch) hand contact source.
    /// <para>
    /// Reads 26 preallocated <c>HandJointLocations</c> per hand via the SDK wrapper and emits one depth
    /// contact per hand-surface joint: left ids 0..11, right ids 12..23. The set covers the five
    /// fingertips (unchanged ids and haptics mapping) plus the palm, wrist and the five finger roots,
    /// so cupping the hand over the perimeter keys, resting the palm on them or brushing them with
    /// the back of the hand all register — not only a fingertip press. A joint is emitted only when
    /// the hand reports <c>isActive != 0</c>
    /// and the joint carries the full four validity flags
    /// (<c>OrientationValid|PositionValid|OrientationTracked|PositionTracked</c>, the SDK's own
    /// <c>AllStatus</c> gate). A hand that is active while its joints fail that gate is reported as
    /// "joint validity flags incomplete" instead of silently emitting nothing. Positions are
    /// converted with <c>ToVector3()</c> (SDK z-flip) and transformed from XR tracking space into world
    /// space through the shared <see cref="InputContext.TrackingRoot"/>; depth is resolved by
    /// <see cref="InputHub"/>, not here.
    /// </para>
    /// <para>
    /// The same twelve hand-surface world positions are exposed through <see cref="CollectMenuTouches"/> as
    /// direct screen touch points (stable ids 0..11 left, 12..23 right): the player presses panel controls
    /// by physically touching them, exactly like a touchscreen — there is no aim ray and no pinch edge.
    /// Contact resolution (distance to the panel plane, press/release bands, cancel-on-loss) belongs to
    /// <c>MenuTouchRouter</c>, not here: this source reports only the current fingertip positions and
    /// clears every point whose joint failed the validity gate, so no stale point leaks across frames.
    /// No synthetic samples are ever produced: in the Editor, without the hand-tracking project setting,
    /// or on an unsupported platform the source stays unavailable and reports the reason in
    /// <see cref="Status"/>. The SDK wrapper itself gates every native call on
    /// <c>PXR_ProjectSetting.handTracking</c>, and its P/Invoke bodies are compiled
    /// <c>#if !UNITY_EDITOR &amp;&amp; UNITY_ANDROID</c>; this component never changes that setting,
    /// the manifest, or any XR provider asset.
    /// </para>
    /// </summary>
    public sealed class PicoHandContactSource : MonoBehaviour, IContactSource, IMenuTouchSource
    {
        private const int FingertipCount = 12;
        private const int LeftHandBaseId = 0;
        private const int RightHandBaseId = 5;
        private const string HandTrackingPermission = "com.picovr.permission.HAND_TRACKING";

#if !PICO_OPENXR_SDK
        // Full hand-surface contact: every joint of the hand presses the panel, so cupping the hand
        // over the perimeter keys, resting the palm on them, or brushing them with the back of the
        // hand all register — not only a fingertip press. The palm and wrist carry the bulk of the
        // contact area when the hand is cupped; the metacarpal/proximal joints carry the finger
        // roots. Fingertips stay in the set (first five entries) so the existing per-finger ids,
        // haptics mapping and GameplayRegression expectations are unchanged.
        private static readonly int[] FingertipJointIndices =
        {
            (int)HandJoint.JointThumbTip,
            (int)HandJoint.JointIndexTip,
            (int)HandJoint.JointMiddleTip,
            (int)HandJoint.JointRingTip,
            (int)HandJoint.JointLittleTip,
            (int)HandJoint.JointPalm,
            (int)HandJoint.JointWrist,
            (int)HandJoint.JointThumbMetacarpal,
            (int)HandJoint.JointIndexMetacarpal,
            (int)HandJoint.JointMiddleMetacarpal,
            (int)HandJoint.JointRingMetacarpal,
            (int)HandJoint.JointLittleMetacarpal,
        };

        // Full four-flag validity, matching the contract's "full4flags" gate and the SDK's own
        // PXR_HandSubsystem reference consumer (its AllStatus = OrientationValid | PositionValid |
        // OrientationTracked | PositionTracked). A hand that is isActive but whose joints fail this
        // gate is reported as "joint validity flags incomplete" instead of silently emitting nothing.
        private const HandLocationStatus RequiredJointFlags =
            HandLocationStatus.OrientationValid | HandLocationStatus.PositionValid |
            HandLocationStatus.OrientationTracked | HandLocationStatus.PositionTracked;

        private HandJointLocations _leftLocations;
        private HandJointLocations _rightLocations;
#endif

        private InputContext _context;
        private bool _configured;
        private bool _platformUsable;
        private bool _settingEnabled;
        private bool _permissionRequested;
        private bool _permissionGranted;
        private float _nextPermissionCheckTime;
        private bool _leftTracked;
        private bool _rightTracked;
        private bool _leftFlagsIncomplete;
        private bool _rightFlagsIncomplete;

        // Cached fingertip world positions, refreshed every <see cref="Collect"/> poll. The touch router
        // reads these through <see cref="CollectMenuTouches"/>; every point is cleared whenever the hand
        // or its joint is unavailable, so an interrupted frame never exposes a stale touch point.
        private readonly Vector3[] _leftFingertips = new Vector3[FingertipCount];
        private readonly Vector3[] _rightFingertips = new Vector3[FingertipCount];
        private readonly bool[] _leftFingertipValid = new bool[FingertipCount];
        private readonly bool[] _rightFingertipValid = new bool[FingertipCount];

        private readonly StringBuilder _statusBuilder = new StringBuilder(192);
        private int _statusFlags = -1;
        private string _status = "PICO hands: not configured";

        public void Configure(InputContext context)
        {
            _context = context;
            _platformUsable = !Application.isEditor && Application.platform == RuntimePlatform.Android;
            _settingEnabled = ReadHandTrackingSetting();

#if !PICO_OPENXR_SDK
            EnsureJointBuffers();
#if UNITY_ANDROID && !UNITY_EDITOR
            _permissionGranted = Permission.HasUserAuthorizedPermission(HandTrackingPermission);
            _nextPermissionCheckTime = Time.unscaledTime + 0.5f;
            if (_settingEnabled && !_permissionRequested && !_permissionGranted)
            {
                _permissionRequested = true;
                Permission.RequestUserPermission(HandTrackingPermission);
            }
#endif
#else
            _platformUsable = false;
#endif

            _configured = true;
            RefreshStatus(force: true);
        }

        public int Collect(ContactSample[] destination, int offset)
        {
            if (!_configured || !_platformUsable || !_settingEnabled || destination == null)
            {
                ClearFingertipCache();
                RefreshStatus(false);
                return 0;
            }

            int capacity = destination.Length - offset;
            if (capacity <= 0)
            {
                ClearFingertipCache();
                return 0;
            }

#if !PICO_OPENXR_SDK
            int count = 0;

            bool leftTracked = SampleHand(
                HandType.HandLeft, ref _leftLocations, LeftHandBaseId,
                _leftFingertips, _leftFingertipValid,
                destination, offset, capacity, out int leftWritten, out bool leftIncomplete);
            count += leftWritten;

            bool rightTracked = SampleHand(
                HandType.HandRight, ref _rightLocations, RightHandBaseId,
                _rightFingertips, _rightFingertipValid,
                destination, offset + count, capacity - count, out int rightWritten, out bool rightIncomplete);
            count += rightWritten;

            _leftTracked = leftTracked;
            _rightTracked = rightTracked;
            _leftFlagsIncomplete = leftTracked && leftIncomplete;
            _rightFlagsIncomplete = rightTracked && rightIncomplete;

            RefreshStatus(false);
            return count;
#else
            ClearFingertipCache();
            RefreshStatus(false);
            return 0;
#endif
        }

        /// <summary>
        /// Emits the hand-surface touch points (ids 0..11 left, 12..23 right) from the cache filled by
        /// <see cref="Collect"/>. A point is tracked only when the source is available and that joint
        /// passed the validity gate; everything else reports <c>Tracked = false</c>, so the router never
        /// sees a stale position. Always writes all twelve slots per hand when capacity allows.
        /// </summary>
        public int CollectMenuTouches(MenuTouchSample[] destination, int offset)
        {
            if (destination == null)
                return 0;

            int capacity = destination.Length - offset;
            if (capacity <= 0)
                return 0;

            bool available = IsAvailable;
            int count = 0;

            for (int finger = 0; finger < FingertipCount && count < capacity; finger++)
            {
                bool tracked = available && _leftFingertipValid[finger];
                destination[offset + count] = new MenuTouchSample
                {
                    Id = LeftHandBaseId + finger,
                    WorldPoint = tracked ? _leftFingertips[finger] : default,
                    Tracked = tracked,
                };
                count++;
            }

            for (int finger = 0; finger < FingertipCount && count < capacity; finger++)
            {
                bool tracked = available && _rightFingertipValid[finger];
                destination[offset + count] = new MenuTouchSample
                {
                    // Menu ids must not collide with the left hand's 0..11. The gameplay contact ids
                    // still use RightHandBaseId (5..9); only the menu namespace moves to 12..23.
                    Id = LeftHandBaseId + FingertipCount + finger,
                    WorldPoint = tracked ? _rightFingertips[finger] : default,
                    Tracked = tracked,
                };
                count++;
            }

            return count;
        }

        /// <summary>Drops every cached fingertip position so no stale frame is ever exposed.</summary>
        private void ClearFingertipCache()
        {
            for (int finger = 0; finger < FingertipCount; finger++)
            {
                _leftFingertipValid[finger] = false;
                _rightFingertipValid[finger] = false;
            }
        }

#if !PICO_OPENXR_SDK
        private void EnsureJointBuffers()
        {
            // HandJointLocations marshals jointLocations as a fixed-size ByValArray of JointMax entries;
            // preallocating the arrays once keeps the native marshal out-buffer stable across polls.
            if (_leftLocations.jointLocations == null)
            {
                _leftLocations.jointLocations = new HandJointLocation[(int)HandJoint.JointMax];
                _leftLocations.jointCount = (uint)HandJoint.JointMax;
            }

            if (_rightLocations.jointLocations == null)
            {
                _rightLocations.jointLocations = new HandJointLocation[(int)HandJoint.JointMax];
                _rightLocations.jointCount = (uint)HandJoint.JointMax;
            }
        }

        private bool SampleHand(
            HandType hand,
            ref HandJointLocations locations,
            int baseContactId,
            Vector3[] fingertipCache,
            bool[] fingertipValid,
            ContactSample[] destination,
            int offset,
            int capacity,
            out int written,
            out bool flagsIncomplete)
        {
            written = 0;
            flagsIncomplete = false;

            // Every joint not re-validated below must not leak a position from an earlier frame.
            for (int finger = 0; finger < FingertipCount; finger++)
                fingertipValid[finger] = false;

            bool ok = PXR_HandTracking.GetJointLocations(hand, ref locations);
            if (!ok || locations.isActive == 0 || locations.jointLocations == null)
                return false;

            Transform trackingRoot = _context != null ? _context.TrackingRoot : null;
            if (trackingRoot == null)
                return false;

            HandJointLocation[] joints = locations.jointLocations;
            bool gateFailure = false;
            for (int finger = 0; finger < FingertipCount; finger++)
            {
                HandJointLocation joint = joints[FingertipJointIndices[finger]];
                if ((joint.locationStatus & RequiredJointFlags) != RequiredJointFlags)
                {
                    gateFailure = true;
                    continue;
                }

                // SDK z-flip (x, y, -z) then XR tracking space -> world through the shared tracking root.
                Vector3 trackingLocal = joint.pose.Position.ToVector3();
                Vector3 world = trackingRoot.TransformPoint(trackingLocal);

                // The same world position feeds the menu touch router and the gameplay contact, so a
                // touching fingertip presses UI and board sensors with one consistent location.
                if (written < capacity)
                {
                    destination[offset + written] = new ContactSample
                    {
                        Id = baseContactId + finger,
                        WorldPosition = world,
                        IsDown = true,
                        UsesDepth = true,
                    };
                    written++;
                }

                fingertipCache[finger] = world;
                fingertipValid[finger] = true;
            }

            // A hand is tracked even when no fingertip passed the gate; report that state instead of
            // pretending there is no hand, so a device-side flag mismatch is visible in Status.
            flagsIncomplete = gateFailure && written == 0;
            return true;
        }
#endif

        private static bool ReadHandTrackingSetting()
        {
#if !PICO_OPENXR_SDK
            PXR_ProjectSetting projectSetting = PXR_ProjectSetting.GetProjectConfig();
            return projectSetting != null && projectSetting.handTracking;
#else
            return false;
#endif
        }

        /// <summary>Depth contacts only; all sensor masks come from aggregated hand contacts.</summary>
        public ulong DirectHeldSensors => 0UL;

        public bool IsAvailable =>
            _configured
            && _platformUsable
            && _settingEnabled
            && isActiveAndEnabled
            && _context != null
            && _context.TrackingRoot != null;

        public bool IsTracked => _leftTracked || _rightTracked;

        public string Status => _status;

#if UNITY_ANDROID && !UNITY_EDITOR
        private bool HasHandTrackingPermissionCached()
        {
            if (_permissionGranted)
                return true;

            float now = Time.unscaledTime;
            if (now >= _nextPermissionCheckTime)
            {
                _nextPermissionCheckTime = now + 0.5f;
                _permissionGranted = Permission.HasUserAuthorizedPermission(HandTrackingPermission);
            }
            return _permissionGranted;
        }
#endif

        /// <summary>Rebuilds the cached status string only when the reported state actually changes.</summary>
        private void RefreshStatus(bool force)
        {
            int flags = 0;
            if (_configured) flags |= 1 << 0;
            if (_platformUsable) flags |= 1 << 1;
            if (_settingEnabled) flags |= 1 << 2;
            if (_leftTracked) flags |= 1 << 3;
            if (_rightTracked) flags |= 1 << 4;
            if (isActiveAndEnabled) flags |= 1 << 5;
            if (_context != null && _context.TrackingRoot != null) flags |= 1 << 6;
            if (_leftFlagsIncomplete) flags |= 1 << 7;
            if (_rightFlagsIncomplete) flags |= 1 << 8;
#if UNITY_ANDROID && !UNITY_EDITOR
            if (HasHandTrackingPermissionCached()) flags |= 1 << 9;
#endif

            if (!force && flags == _statusFlags)
                return;

            _statusFlags = flags;
            var builder = _statusBuilder;
            builder.Clear();

            if (!_configured)
            {
                _status = "PICO hands: not configured";
                return;
            }

#if PICO_OPENXR_SDK
            builder.Append("PICO hands: unavailable — OpenXR SDK branch has no native PXR hand reader");
#else
            if (Application.isEditor)
            {
                builder.Append("PICO hands: editor — native PXR hand tracking runs on device only (P/Invoke is #if !UNITY_EDITOR && UNITY_ANDROID). handTracking setting=");
                builder.Append(_settingEnabled ? "1" : "0");
                if (!_settingEnabled)
                    builder.Append("; enable Hand Tracking in PICO project settings before deploying (manual prerequisite)");
            }
            else if (Application.platform != RuntimePlatform.Android)
            {
                builder.Append("PICO hands: unsupported platform ").Append(Application.platform);
            }
            else if (!_settingEnabled)
            {
                builder.Append("PICO hands: disabled — handTracking=0 in PICO project settings; enable Hand Tracking there to run native hands (manual prerequisite, this component never changes SDK settings)");
            }
#if UNITY_ANDROID && !UNITY_EDITOR
            else if (!HasHandTrackingPermissionCached())
            {
                builder.Append("PICO hands: waiting for Android HAND_TRACKING permission");
            }
#endif
            else if (_context == null || _context.TrackingRoot == null)
            {
                builder.Append("PICO hands: enabled but no tracking root configured (poses cannot reach world space)");
            }
            else if (!_leftTracked && !_rightTracked)
            {
                builder.Append("PICO hands: enabled, no tracked hands yet (activeInput=");
                builder.Append(PXR_HandTracking.GetActiveInputDevice());
                builder.Append(")");
            }
            else
            {
                builder.Append("PICO hands: tracking ");
                builder.Append(_leftTracked ? 'L' : '-');
                builder.Append(_rightTracked ? 'R' : '-');
                if (_leftFlagsIncomplete || _rightFlagsIncomplete)
                {
                    builder.Append(" — joint validity flags incomplete for ");
                    builder.Append(_leftFlagsIncomplete ? "left" : "");
                    builder.Append(_leftFlagsIncomplete && _rightFlagsIncomplete ? " and " : "");
                    builder.Append(_rightFlagsIncomplete ? "right" : "");
                    builder.Append("; no fingertip contacts emitted for that hand");
                }
            }
#endif

            _status = builder.ToString();
        }
    }
}
