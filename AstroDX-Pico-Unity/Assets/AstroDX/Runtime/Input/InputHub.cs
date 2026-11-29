using System;
using System.Text;
using UnityEngine;

namespace AstroDX.Runtime
{
    /// <summary>
    /// Central input aggregation point for gameplay.
    /// <para>
    /// The application calls <see cref="Configure(InputContext)"/> once and then <see cref="Poll"/> exactly
    /// once per frame, before judgement runs. Contacts are gathered from every <see cref="IContactSource"/>
    /// on the same GameObject, converted into a single 41-sensor <see cref="SensorFrame"/>, and rising /
    /// falling edges are computed exactly once per poll so that one physical press produces one rising edge.
    /// </para>
    /// <para>
    /// Depth contacts (native hands) use a per-contact arming state machine in world metres so a finger
    /// appearing inside the press zone (tracking loss, reacquisition) can never phantom-press: it must first
    /// be in front of the board beyond <see cref="InputContext.ReleaseDepth"/>. Overlapping contacts are
    /// OR-aggregated, so a sensor is released only after every finger covering it has released.
    /// </para>
    /// <para>
    /// Contact convention: a source reports a surface contact (mouse/touch) with <c>IsDown</c> already
    /// resolved, and a depth contact (native hands) with <c>IsDown</c> meaning "the tracked contact
    /// exists this poll" while <see cref="InputHub"/> alone decides pressed/released from world-metre
    /// depth. A depth contact that is absent, or that arrives with <c>IsDown</c> false, is treated as
    /// lost and disarmed immediately, so a loss can never leave a sensor latched.
    /// </para>
    /// <para>No per-frame managed allocations: buffers, depth state and status strings are cached.</para>
    /// </summary>
    public sealed class InputHub : MonoBehaviour
    {
        /// <summary>Maximum number of contact samples aggregated per frame (stable ids: hands 0..9, mouse 10, touchscreen 11..30).</summary>
        public const int MaxContacts = 32;

        private const byte DepthIdle = 0;
        private const byte DepthArmed = 1;
        private const byte DepthPressed = 2;

        private InputContext _context;
        private IContactSource[] _sources = Array.Empty<IContactSource>();
        private bool _sourcesDiscovered;
        private IMenuTouchSource[] _touchSources = Array.Empty<IMenuTouchSource>();
        private IMenuRaySource[] _raySources = Array.Empty<IMenuRaySource>();
        private readonly MenuTouchSample[] _menuTouches = new MenuTouchSample[MenuTouchRouterCapacity];
        private readonly MenuRaySample[] _menuRays = new MenuRaySample[MenuRayRouterCapacity];
        public MenuTouchSample[] MenuTouches => _menuTouches;
        public int MenuTouchCount { get; private set; }
        public MenuRaySample[] MenuRays => _menuRays;
        public int MenuRayCount { get; private set; }

        /// <summary>Fits the menu touch router: 12 hand joints per hand plus 2 controllers.</summary>
        public const int MenuTouchRouterCapacity = 26;

        /// <summary>Fits left and right controller rays (with headroom for future sources).</summary>
        public const int MenuRayRouterCapacity = 4;

        private readonly ContactSample[] _contactBuffer = new ContactSample[MaxContacts];
        private int _contactCount;

        // Depth arming state machine, indexed by stable contact id. A contact id that is not seen
        // during a poll is disarmed immediately (tracking loss clears presses without stale hits).
        private readonly byte[] _depthState = new byte[MaxContacts];
        private readonly int[] _depthStamp = new int[MaxContacts];
        private readonly Vector2[] _prevBoardPos = new Vector2[MaxContacts];
        private readonly int[] _prevBoardStamp = new int[MaxContacts];
        private int _pollCounter;

        private SensorFrame _frame;
        private ulong _held;

        /// <summary>Sensors currently covered by left-hand contacts (hands 0..4, controller 26/28).</summary>
        public ulong LeftHeldSensors { get; private set; }

        /// <summary>Sensors currently covered by right-hand contacts (hands 5..9, controller 27/29).</summary>
        public ulong RightHeldSensors { get; private set; }

        private readonly StringBuilder _statusBuilder = new StringBuilder(256);
        private string[] _sourceStatusCache = Array.Empty<string>();
        private int[] _sourceFlagCache = Array.Empty<int>();
        private string _status = "InputHub: not configured";

        /// <summary>Current aggregated sensor frame. Valid after the last <see cref="Poll"/>.</summary>
        public ref readonly SensorFrame Frame => ref _frame;

        /// <summary>Number of contact samples written into <see cref="ContactBuffer"/> by the last poll.</summary>
        public int ContactCount => _contactCount;

        /// <summary>Stable-id contact samples for the last poll (first <see cref="ContactCount"/> entries are valid).</summary>
        public ContactSample[] ContactBuffer => _contactBuffer;

        /// <summary>Human-readable availability/tracking status of the hub and every discovered source.</summary>
        public string Status => _status;

        /// <summary>
        /// Stores the context and configures every discovered contact source. Source discovery happens
        /// once; calling again only re-configures with the new context.
        /// </summary>
        public void Configure(InputContext context)
        {
            _context = context;
            if (!_sourcesDiscovered)
            {
                _sources = GetComponents<IContactSource>();
                _touchSources = GetComponents<IMenuTouchSource>();
                _raySources = GetComponents<IMenuRaySource>();
                _sourceStatusCache = new string[_sources.Length];
                _sourceFlagCache = new int[_sources.Length];
                _sourcesDiscovered = true;
            }

            for (int i = 0; i < _sources.Length; i++)
            {
                IContactSource source = _sources[i];
                if (source != null)
                    source.Configure(context);
            }

            ResetDepthStates();
            _frame = default;
            _held = 0UL;
            _contactCount = 0;
            RebuildStatus();
        }

        /// <summary>
        /// Aggregates input for this frame. Called exactly once per frame by the application before
        /// judgement; edges are computed here and only here.
        /// </summary>
        public void Poll()
        {
            _pollCounter++;
            _contactCount = 0;
            MenuTouchCount = 0;
            MenuRayCount = 0;

            if (_context == null)
            {
                _frame = default;
                _held = 0UL;
                RebuildStatus();
                return;
            }

            int count = 0;
            for (int i = 0; i < _sources.Length; i++)
            {
                IContactSource source = _sources[i];
                if (source == null || !source.IsAvailable)
                    continue;

                int remaining = MaxContacts - count;
                if (remaining > 0)
                {
                    int written = source.Collect(_contactBuffer, count);
                    if (written > remaining)
                        written = remaining;
                    if (written > 0)
                        count += written;
                }
            }

            for (int i = 0; i < _touchSources.Length && MenuTouchCount < _menuTouches.Length; i++)
            {
                int written = _touchSources[i].CollectMenuTouches(_menuTouches, MenuTouchCount);
                MenuTouchCount += Mathf.Clamp(written, 0, _menuTouches.Length - MenuTouchCount);
            }

            for (int i = 0; i < _raySources.Length && MenuRayCount < _menuRays.Length; i++)
            {
                int written = _raySources[i].CollectMenuRays(_menuRays, MenuRayCount);
                MenuRayCount += Mathf.Clamp(written, 0, _menuRays.Length - MenuRayCount);
            }

            _contactCount = count;

            ulong held = 0UL;
            ulong leftHeld = 0UL;
            ulong rightHeld = 0UL;
            Transform board = _context.Board;
            if (board != null)
            {
                float planeScale = (Mathf.Abs(board.lossyScale.x) + Mathf.Abs(board.lossyScale.y)) * 0.5f;
                float depthScale = Mathf.Abs(board.lossyScale.z);
                if (planeScale < 1e-5f)
                    planeScale = 1f;
                if (depthScale < 1e-5f)
                    depthScale = 1f;

                // Depth thresholds and contact radius are world metres even when the board transform is
                // scaled: depth is converted from board-local to world metres, and the contact radius is
                // converted from world metres to board units for BoardLayout (normalized, radius 1 ring).
                float pressDepth = _context.PressDepth;
                float releaseDepth = _context.ReleaseDepth;
                if (releaseDepth < pressDepth)
                    releaseDepth = pressDepth;
                float backDisarmDepth = Mathf.Max(releaseDepth, 0.080f);
                // Wide-window mode widens the physical target as well, so a fingertip that lands
                // near a sensor still counts while a developer debugs on a slow machine.
                float radiusScale = _context.ContactRadiusScale;
                if (radiusScale < 1f)
                    radiusScale = 1f;
                float contactRadius = _context.ContactRadius * radiusScale / planeScale;
                if (contactRadius < 0f)
                    contactRadius = 0f;

                Matrix4x4 worldToBoard = board.worldToLocalMatrix;

                for (int i = 0; i < count; i++)
                {
                    ContactSample contact = _contactBuffer[i];
                    Vector3 local = worldToBoard.MultiplyPoint3x4(contact.WorldPosition);
                    Vector2 boardPoint = new Vector2(local.x, local.y);
                    bool activeContact = false;

                    if (contact.UsesDepth)
                    {
                        int id = contact.Id;
                        if (id < 0 || id >= MaxContacts)
                            continue;

                        if (!contact.IsDown)
                        {
                            // The source reports the depth contact as gone this poll: clear immediately.
                            _depthState[id] = DepthIdle;
                            _prevBoardStamp[id] = 0;
                            continue;
                        }

                        float depth = local.z * depthScale;
                        byte state = _depthState[id];
                        switch (state)
                        {
                            case DepthIdle:
                                // Arm only while in front of the board beyond ReleaseDepth.
                                if (depth <= -releaseDepth)
                                    state = DepthArmed;
                                break;
                            case DepthArmed:
                                if (depth > backDisarmDepth)
                                    state = DepthIdle;
                                else if (depth >= -pressDepth)
                                    state = DepthPressed;
                                break;
                            case DepthPressed:
                                if (depth < -releaseDepth)
                                    state = DepthArmed;
                                else if (depth > backDisarmDepth)
                                    state = DepthIdle;
                                break;
                        }

                        _depthState[id] = state;
                        _depthStamp[id] = _pollCounter;
                        activeContact = state == DepthPressed;
                    }
                    else if (contact.IsDown)
                    {
                        // Surface samples (mouse/touch) are down directly.
                        activeContact = true;
                    }

                    if (!activeContact)
                    {
                        if ((uint)contact.Id < MaxContacts)
                            _prevBoardStamp[contact.Id] = 0;
                        continue;
                    }

                    ulong contactMask = SampleSweptSensorMask(contact.Id, boardPoint, contactRadius);
                    held |= contactMask;

                    int side = ClassifyHand(contact.Id);
                    if (side < 0)
                        leftHeld |= contactMask;
                    else if (side > 0)
                        rightHeld |= contactMask;
                }

                // Any depth contact not seen this poll loses its arming/press state at once.
                for (int id = 0; id < MaxContacts; id++)
                {
                    if (_depthState[id] != DepthIdle && _depthStamp[id] != _pollCounter)
                    {
                        _depthState[id] = DepthIdle;
                        _prevBoardStamp[id] = 0;
                    }
                }
            }
            else
            {
                ResetDepthStates();
            }

            for (int i = 0; i < _sources.Length; i++)
            {
                IContactSource source = _sources[i];
                if (source == null || !source.IsAvailable)
                    continue;
                held |= source.DirectHeldSensors;
            }

            // Edges are computed exactly once per poll. Overlapping contacts were OR-ed above, so a
            // sensor stays held until every covering contact has released.
            ulong pressed = held & ~_held;
            ulong released = _held & ~held;
            _frame = new SensorFrame(held, pressed, released);
            _held = held;
            LeftHeldSensors = leftHeld;
            RightHeldSensors = rightHeld;

            RebuildStatus();
        }

        private ulong SampleSweptSensorMask(int contactId, Vector2 boardPoint, float contactRadius)
        {
            ulong mask = BoardLayout.GetSensorMask(boardPoint, contactRadius);
            if ((uint)contactId >= MaxContacts)
                return mask;

            if (_prevBoardStamp[contactId] == _pollCounter - 1)
            {
                Vector2 prev = _prevBoardPos[contactId];
                float dist = Vector2.Distance(prev, boardPoint);
                float step = Mathf.Max(contactRadius * 0.85f, 0.045f);
                if (dist > step)
                {
                    int steps = Mathf.Min(8, Mathf.CeilToInt(dist / step));
                    for (int s = 1; s < steps; s++)
                    {
                        Vector2 sample = Vector2.Lerp(prev, boardPoint, s / (float)steps);
                        mask |= BoardLayout.GetSensorMask(sample, contactRadius);
                    }
                }
            }

            _prevBoardPos[contactId] = boardPoint;
            _prevBoardStamp[contactId] = _pollCounter;
            return mask;
        }

        private static int ClassifyHand(int contactId)
        {
            if ((contactId >= 0 && contactId <= 4) || contactId == 26 || contactId == 28)
                return -1;
            if ((contactId >= 5 && contactId <= 9) || contactId == 27 || contactId == 29)
                return 1;
            return 0;
        }

        /// <summary>
        /// Drops the current frame (edges, contacts, touch points) without dropping sensor continuity:
        /// a finger that is still down does not re-emit a Pressed edge on the next poll, which prevents
        /// phantom hold/pinch reacquisition across pause or scene-state changes.
        /// </summary>
        public void Clear()
        {
            _frame = default;
            _contactCount = 0;
            MenuTouchCount = 0;
            MenuRayCount = 0;
        }

        private void ResetDepthStates()
        {
            Array.Clear(_depthState, 0, _depthState.Length);
            Array.Clear(_prevBoardStamp, 0, _prevBoardStamp.Length);
        }

        private void RebuildStatus()
        {
            bool changed = false;
            for (int i = 0; i < _sources.Length; i++)
            {
                IContactSource source = _sources[i];
                string text = source != null ? source.Status : "(missing)";
                int flags = source == null
                    ? 0
                    : (source.IsAvailable ? 1 : 0) | (source.IsTracked ? 2 : 0);

                if (flags != _sourceFlagCache[i] || !string.Equals(text, _sourceStatusCache[i], StringComparison.Ordinal))
                {
                    _sourceFlagCache[i] = flags;
                    _sourceStatusCache[i] = text;
                    changed = true;
                }
            }

            if (!changed)
                return;

            _statusBuilder.Clear();
            _statusBuilder.Append("Input: ").Append(_sources.Length).Append(" source(s)");
            if (_context == null)
                _statusBuilder.Append("; context=null");
            else if (_context.Board == null)
                _statusBuilder.Append("; board=null (contacts cannot map to sensors)");
            else
                _statusBuilder.Append("; board=ok");

            for (int i = 0; i < _sources.Length; i++)
            {
                IContactSource source = _sources[i];
                _statusBuilder.Append(" | ");
                if (source == null)
                {
                    _statusBuilder.Append("(missing source)");
                    continue;
                }

                _statusBuilder.Append(source.GetType().Name);
                _statusBuilder.Append(source.IsAvailable ? " avail" : " unavailable");
                _statusBuilder.Append(source.IsTracked ? ",tracked: " : ",untracked: ");
                _statusBuilder.Append(source.Status);
            }

            _status = _statusBuilder.ToString();
        }
    }
}
