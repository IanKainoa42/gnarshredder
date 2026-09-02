using UnityEngine;

namespace GnarShredder.WaveLab
{
    /// <summary>Where the thumbstick sits when a finger arrives.</summary>
    public enum StickMode
    {
        /// <summary>The stick springs up wherever the thumb lands inside its
        /// half of the screen — nothing to aim at, so nothing to miss.</summary>
        Floating = 0,

        /// <summary>The stick stays on its anchor and only that ring
        /// responds, the way a hardware stick would.</summary>
        Fixed = 1
    }

    /// <summary>
    /// Placement of the touch controls, normalized to the safe area so a
    /// layout survives rotation, a notch change, and a phone-to-iPad move.
    /// (0,0) is the top-left corner of the safe area and (1,1) the
    /// bottom-right — the same top-left origin IMGUI draws in, so nothing
    /// flips an axis at draw time.
    ///
    /// There are two anchors, not three: <see cref="Buttons"/> places the
    /// sprint and stand pair as one cluster. They sit under the same thumb and
    /// are useless apart, so making them separately draggable would only add a
    /// way to strand one off-screen.
    /// </summary>
    public struct ControlLayout
    {
        public Vector2 Stick;
        public Vector2 Buttons;
        public float StickRadius;
        public StickMode Mode;
    }

    /// <summary>
    /// Loads, saves and sanity-checks <see cref="ControlLayout"/>.
    ///
    /// Portrait and landscape keep separate layouts on purpose: a thumb rests
    /// near the middle of the bottom edge when the phone is upright and out in
    /// the corners when it is turned, so no single anchor serves both.
    ///
    /// Screen metrics come in as arguments rather than being read from
    /// <see cref="Screen"/> so the whole type is exercised by EditMode tests
    /// without a display.
    /// </summary>
    public static class ControlLayoutSettings
    {
        public const float MinimumRadius = 44f;
        public const float MaximumRadius = 260f;

        /// <summary>Thumbstick radius in inches. Sizing by DPI rather than by
        /// a fraction of the screen is what makes the stick the same physical
        /// size on an iPhone and on an iPad — a fraction would make the iPad
        /// stick more than twice as wide as a thumb can sweep.</summary>
        public const float RadiusInches = 0.42f;

        /// <summary>Used when the platform reports no usable DPI (the editor
        /// and some simulators report 0).</summary>
        public const float FallbackDpi = 160f;

        /// <summary>However big the screen says a thumb is, the ring still has
        /// to leave room for the rest of the screen.</summary>
        public const float MaximumRadiusFraction = 0.24f;

        /// <summary>Button radius, as a fraction of the stick's. Sized off the
        /// stick so the player's one size slider moves the whole control set
        /// together.</summary>
        public const float ButtonRadiusFraction = 0.5f;

        /// <summary>Centre-to-centre spacing of the stacked buttons, in button
        /// radii. Wide enough that a thumb rolling between them cannot land on
        /// both, tight enough to stay one cluster.</summary>
        public const float ButtonSpacingFraction = 2.35f;

        private const string Prefix = "gs.controls.";

        public static float DefaultRadius(float shortEdge, float dpi)
        {
            var usableDpi = dpi > 1f ? dpi : FallbackDpi;
            var radius = usableDpi * RadiusInches;
            var ceiling = shortEdge > 0f
                ? Mathf.Min(MaximumRadius, shortEdge * MaximumRadiusFraction)
                : MaximumRadius;
            return Mathf.Clamp(radius, MinimumRadius, Mathf.Max(MinimumRadius, ceiling));
        }

        public static ControlLayout Default(bool portrait, float shortEdge, float dpi) => new ControlLayout
        {
            // Upright, both controls ride near the bottom corners a thumb can
            // reach without regripping; turned, they move outboard and up a
            // little because the hands wrap the long edges instead.
            Stick = portrait ? new Vector2(0.22f, 0.86f) : new Vector2(0.13f, 0.80f),
            // The anchor is the lower button of the pair; the other stacks
            // above it, so this sits as low as the stick does.
            Buttons = portrait ? new Vector2(0.86f, 0.88f) : new Vector2(0.91f, 0.84f),
            StickRadius = DefaultRadius(shortEdge, dpi),
            Mode = StickMode.Floating
        };

        public static ControlLayout Sanitize(ControlLayout layout, float shortEdge, float dpi)
        {
            layout.Stick = new Vector2(Mathf.Clamp01(layout.Stick.x), Mathf.Clamp01(layout.Stick.y));
            layout.Buttons = new Vector2(Mathf.Clamp01(layout.Buttons.x), Mathf.Clamp01(layout.Buttons.y));
            var ceiling = shortEdge > 0f
                ? Mathf.Min(MaximumRadius, shortEdge * MaximumRadiusFraction)
                : MaximumRadius;
            ceiling = Mathf.Max(MinimumRadius, ceiling);
            layout.StickRadius = float.IsNaN(layout.StickRadius) || layout.StickRadius <= 0f
                ? DefaultRadius(shortEdge, dpi)
                : Mathf.Clamp(layout.StickRadius, MinimumRadius, ceiling);
            layout.Mode = layout.Mode == StickMode.Fixed ? StickMode.Fixed : StickMode.Floating;
            return layout;
        }

        public static ControlLayout Load(bool portrait, float shortEdge, float dpi)
        {
            var fallback = Default(portrait, shortEdge, dpi);
            var key = Key(portrait);
            if (PlayerPrefs.GetInt(key + "saved", 0) == 0)
            {
                return fallback;
            }

            var layout = new ControlLayout
            {
                Stick = new Vector2(
                    PlayerPrefs.GetFloat(key + "stick.x", fallback.Stick.x),
                    PlayerPrefs.GetFloat(key + "stick.y", fallback.Stick.y)),
                // A layout saved before the sit button became the sprint/stand
                // pair has no "buttons" key, so it falls back to the shipped
                // spot while keeping its stick where the player put it.
                Buttons = new Vector2(
                    PlayerPrefs.GetFloat(key + "buttons.x", fallback.Buttons.x),
                    PlayerPrefs.GetFloat(key + "buttons.y", fallback.Buttons.y)),
                StickRadius = PlayerPrefs.GetFloat(key + "radius", fallback.StickRadius),
                Mode = (StickMode)PlayerPrefs.GetInt(key + "mode", (int)fallback.Mode)
            };
            return Sanitize(layout, shortEdge, dpi);
        }

        public static void Save(bool portrait, ControlLayout layout)
        {
            var key = Key(portrait);
            PlayerPrefs.SetFloat(key + "stick.x", layout.Stick.x);
            PlayerPrefs.SetFloat(key + "stick.y", layout.Stick.y);
            PlayerPrefs.SetFloat(key + "buttons.x", layout.Buttons.x);
            PlayerPrefs.SetFloat(key + "buttons.y", layout.Buttons.y);
            PlayerPrefs.SetFloat(key + "radius", layout.StickRadius);
            PlayerPrefs.SetInt(key + "mode", (int)layout.Mode);
            PlayerPrefs.SetInt(key + "saved", 1);
            PlayerPrefs.Save();
        }

        /// <summary>Forgets both orientations, so the next load returns the
        /// shipped defaults.</summary>
        public static void Clear()
        {
            foreach (var portrait in new[] { true, false })
            {
                var key = Key(portrait);
                PlayerPrefs.DeleteKey(key + "stick.x");
                PlayerPrefs.DeleteKey(key + "stick.y");
                PlayerPrefs.DeleteKey(key + "buttons.x");
                PlayerPrefs.DeleteKey(key + "buttons.y");
                // Left over from the sit button. Cleared so "Reset Layout"
                // really does forget everything.
                PlayerPrefs.DeleteKey(key + "sit.x");
                PlayerPrefs.DeleteKey(key + "sit.y");
                PlayerPrefs.DeleteKey(key + "radius");
                PlayerPrefs.DeleteKey(key + "mode");
                PlayerPrefs.DeleteKey(key + "saved");
            }

            PlayerPrefs.Save();
        }

        /// <summary><see cref="Screen.safeArea"/> counts up from the bottom of
        /// the screen; IMGUI counts down from the top. This is the same
        /// rectangle in IMGUI's frame.</summary>
        public static Rect GuiSafeArea(Rect safeArea, float screenHeight) => new Rect(
            safeArea.xMin,
            screenHeight - safeArea.yMax,
            safeArea.width,
            safeArea.height);

        public static Vector2 ToGui(Vector2 normalized, Rect guiSafe) => new Vector2(
            guiSafe.xMin + normalized.x * guiSafe.width,
            guiSafe.yMin + normalized.y * guiSafe.height);

        public static Vector2 ToNormalized(Vector2 guiPoint, Rect guiSafe)
        {
            if (guiSafe.width <= 0f || guiSafe.height <= 0f)
            {
                return new Vector2(0.5f, 0.5f);
            }

            return new Vector2(
                Mathf.Clamp01((guiPoint.x - guiSafe.xMin) / guiSafe.width),
                Mathf.Clamp01((guiPoint.y - guiSafe.yMin) / guiSafe.height));
        }

        private static string Key(bool portrait) => Prefix + (portrait ? "portrait." : "landscape.");
    }

    /// <summary>
    /// Turns a thumb's offset from the stick centre into the two things the
    /// board takes: how hard you are stroking and which way you are pointing.
    ///
    /// Forward on the stick is a paddle stroke and sideways is a lean, so a
    /// diagonal strokes and turns at once — which is what paddling actually
    /// is. Pulling back is never reverse: easing off to centre is simply no
    /// stroke, and pulling all the way back sits the rider up, the same thing
    /// S and Down do on a keyboard. A back-diagonal therefore sits *and*
    /// steers, which is not a conflict — sitting is how you spin to face a set,
    /// and the board already turns yaw authority up while seated.
    /// </summary>
    public static class VirtualStick
    {
        /// <summary>Slack around centre. A thumb resting on glass drifts, and
        /// without this the board would trickle forward and never pop up.</summary>
        public const float DeadZone = 0.18f;

        /// <summary>How far back the stick must come to sit. Deliberately far
        /// past the dead zone: releasing toward centre is the pop-up, and a
        /// thumb relaxing through the lower half must not drop the rider onto
        /// their tail mid-wave.</summary>
        public const float SitThreshold = 0.55f;

        /// <summary>Converts an IMGUI offset (y counts down) into a stick
        /// vector (y counts up) clamped to the unit disc.</summary>
        public static Vector2 Resolve(Vector2 guiOffset, float radius)
        {
            if (radius <= 0f)
            {
                return Vector2.zero;
            }

            var stick = new Vector2(guiOffset.x / radius, -guiOffset.y / radius);
            return stick.sqrMagnitude > 1f ? stick.normalized : stick;
        }

        public static float Steer(Vector2 stick) => Curve(stick.x);

        public static float Paddle(Vector2 stick) => Mathf.Max(0f, Curve(stick.y));

        /// <summary>Held, not toggled — the same as holding S. Read raw rather
        /// than through <see cref="Curve"/>: this is a threshold, not an axis,
        /// so the dead zone would only shift where it trips.</summary>
        public static bool Sit(Vector2 stick) => stick.y <= -SitThreshold;

        private static float Curve(float axis)
        {
            var magnitude = Mathf.Abs(axis);
            if (magnitude <= DeadZone)
            {
                return 0f;
            }

            return Mathf.Sign(axis) * (magnitude - DeadZone) / (1f - DeadZone);
        }
    }
}
