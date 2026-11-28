using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.EnhancedTouch;
// UnityEngine.Touch (legacy) also exists; alias removes the namespace ambiguity.
using Touch = UnityEngine.InputSystem.EnhancedTouch.Touch;

namespace AstroDX.Runtime
{
    /// <summary>
    /// Desktop and touchscreen contact source built only on the Input System package
    /// (active input handler is Input System; no legacy <c>UnityEngine.Input</c> calls).
    /// <para>
    /// The mouse (while its button is held) and every active touch are projected through the context
    /// camera onto the board plane and reported as surface contacts (<see cref="ContactSample.UsesDepth"/> false) with stable ids:
    /// mouse 10, touchscreen 11..30. Keyboard keys 1..8 hold the matching Tap sensor plus its
    /// corresponding A sensor directly for editor play. Menu interaction on desktop is plain mouse
    /// clicking through the Input System UI module; the panel controls are touched with the hands or
    /// controllers on device. Escape is handled by the application, not here.
    /// </para>
    /// </summary>
    public sealed class DesktopContactSource : MonoBehaviour, IContactSource
    {
        private const int MouseContactId = 10;
        private const int TouchContactIdBase = 11;
        private const int MaxTouchContacts = 20;

        private InputContext _context;
        private bool _configured;
        private bool _touchEnabled;

        private readonly StringBuilder _statusBuilder = new StringBuilder(128);
        private int _statusFlags = -1;
        private string _status = "DesktopInput: not configured";

        public void Configure(InputContext context)
        {
            _context = context;
            _configured = true;
            RefreshStatus(force: true);
        }

        private void OnEnable()
        {
            _touchEnabled = true;
            EnhancedTouchSupport.Enable();
            RefreshStatus(force: true);
        }

        private void OnDisable()
        {
            if (_touchEnabled)
            {
                _touchEnabled = false;
                EnhancedTouchSupport.Disable();
            }
            RefreshStatus(force: true);
        }

        public int Collect(ContactSample[] destination, int offset)
        {
            if (!_configured || _context == null || destination == null)
            {
                RefreshStatus(false);
                return 0;
            }

            Camera camera = _context.Camera;
            Transform board = _context.Board;
            if (camera == null || board == null)
            {
                RefreshStatus(false);
                return 0;
            }

            int capacity = destination.Length - offset;
            if (capacity <= 0)
                return 0;

            int count = 0;

            Mouse mouse = Mouse.current;
            if (mouse != null && mouse.leftButton.isPressed && count < capacity)
            {
                // A contact exists only while the button is held, matching touch semantics: a hovering
                // pointer is not a contact and must not inflate ContactCount or pre-arm any sensor.
                if (TryProjectToBoard(camera, board, mouse.position.ReadValue(), out Vector3 mouseWorld))
                {
                    destination[offset + count] = new ContactSample
                    {
                        Id = MouseContactId,
                        WorldPosition = mouseWorld,
                        IsDown = true,
                        UsesDepth = false,
                    };
                    count++;
                }
            }

            if (EnhancedTouchSupport.enabled && count < capacity)
            {
                var touches = Touch.activeTouches;
                int touchCount = touches.Count;
                for (int i = 0; i < touchCount && count < capacity; i++)
                {
                    Touch touch = touches[i];
                    if (!touch.inProgress)
                        continue;

                    int fingerIndex = touch.finger.index;
                    if (fingerIndex < 0 || fingerIndex >= MaxTouchContacts)
                        continue;

                    if (!TryProjectToBoard(camera, board, touch.screenPosition, out Vector3 touchWorld))
                        continue;

                    destination[offset + count] = new ContactSample
                    {
                        Id = TouchContactIdBase + fingerIndex,
                        WorldPosition = touchWorld,
                        IsDown = true,
                        UsesDepth = false,
                    };
                    count++;
                }
            }

            RefreshStatus(false);
            return count;
        }

        private static bool TryProjectToBoard(Camera camera, Transform board, Vector2 screenPosition, out Vector3 world)
        {
            world = default;
            Ray ray = camera.ScreenPointToRay(screenPosition);
            Vector3 normal = board.forward;
            float denominator = Vector3.Dot(ray.direction, normal);
            if (Mathf.Abs(denominator) < 1e-6f)
                return false;

            float distance = Vector3.Dot(board.position - ray.origin, normal) / denominator;
            if (distance <= 0f)
                return false;

            world = ray.origin + ray.direction * distance;
            return true;
        }

        /// <summary>Keys 1..8 hold the matching Tap sensor (0..7) plus its corresponding A sensor (8..15).</summary>
        public ulong DirectHeldSensors
        {
            get
            {
                Keyboard keyboard = Keyboard.current;
                if (keyboard == null)
                    return 0UL;

                ulong held = 0UL;
                if (keyboard.digit1Key.isPressed) held |= (1UL << 0) | (1UL << 8);
                if (keyboard.digit2Key.isPressed) held |= (1UL << 1) | (1UL << 9);
                if (keyboard.digit3Key.isPressed) held |= (1UL << 2) | (1UL << 10);
                if (keyboard.digit4Key.isPressed) held |= (1UL << 3) | (1UL << 11);
                if (keyboard.digit5Key.isPressed) held |= (1UL << 4) | (1UL << 12);
                if (keyboard.digit6Key.isPressed) held |= (1UL << 5) | (1UL << 13);
                if (keyboard.digit7Key.isPressed) held |= (1UL << 6) | (1UL << 14);
                if (keyboard.digit8Key.isPressed) held |= (1UL << 7) | (1UL << 15);
                return held;
            }
        }

        public bool IsAvailable => _configured
                                   && isActiveAndEnabled
                                   && _context != null
                                   && _context.Camera != null
                                   && _context.Board != null;

        public bool IsTracked => _configured
                                 && (Mouse.current != null || Keyboard.current != null || Touchscreen.current != null);

        public string Status => _status;

        /// <summary>Rebuilds the cached status string only when the reported state actually changes.</summary>
        private void RefreshStatus(bool force)
        {
            int flags = 0;
            if (_configured) flags |= 1 << 0;
            if (_context != null) flags |= 1 << 1;
            if (_context != null && _context.Camera != null) flags |= 1 << 2;
            if (_context != null && _context.Board != null) flags |= 1 << 3;
            if (Mouse.current != null) flags |= 1 << 4;
            if (Keyboard.current != null) flags |= 1 << 5;
            if (Touchscreen.current != null) flags |= 1 << 6;
            if (EnhancedTouchSupport.enabled) flags |= 1 << 7;
            if (isActiveAndEnabled) flags |= 1 << 8;

            if (!force && flags == _statusFlags)
                return;

            _statusFlags = flags;

            if (!_configured)
            {
                _status = "DesktopInput: not configured";
                return;
            }

            if (_context == null || _context.Camera == null || _context.Board == null)
            {
                _status = "DesktopInput: waiting for context (camera/board missing)";
                return;
            }

            var builder = _statusBuilder;
            builder.Clear();
            builder.Append("DesktopInput: mouse=").Append(Mouse.current != null ? "yes" : "no");
            builder.Append(" touchscreen=").Append(Touchscreen.current != null ? "yes" : "no");
            builder.Append(" keyboard=").Append(Keyboard.current != null ? "yes" : "no");
            builder.Append(" enhancedTouch=").Append(EnhancedTouchSupport.enabled ? "on" : "off");
            builder.Append("; keys 1-8 = Tap+A, Space = select");
            _status = builder.ToString();
        }
    }
}
