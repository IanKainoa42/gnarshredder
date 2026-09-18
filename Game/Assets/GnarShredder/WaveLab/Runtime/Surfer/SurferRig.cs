using UnityEngine;

namespace GnarShredder.WaveLab
{
    /// <summary>
    /// Runtime factory assembling the surfer: board rigidbody, stick rider, and
    /// auto-surf brain. Everything is generated in code, matching how the rest
    /// of the Wave Lab scene is built.
    /// </summary>
    public static class SurferRig
    {
        /// <summary>Deck slab geometry, board-local. A Unity cube primitive is
        /// 1 m on a side, so the slab's top face sits half a thickness above
        /// its centre.</summary>
        public const float DeckCentreHeight = 0.05f;

        /// <summary>Rider and board drawn at two-thirds of life size, water at
        /// one to one. Applied as the root transform's scale, so the board
        /// mesh, the stick figure, the buoyancy probes, the collider and the
        /// lip hit box all shrink together while the forces, the mass and the
        /// water stay real. A 2.2 m wave reads as 3.3 m to a rider this size,
        /// which is the cheap way to get a bigger ocean without touching the
        /// solver. The camera's rider-relative offsets follow it in
        /// <see cref="WaveLabCamera"/>.</summary>
        public const float Scale = 2f / 3f;

        public const float DeckThickness = 0.08f;

        public const float DeckWidth = 0.55f;

        public const float DeckLength = 1.9f;

        /// <summary>Height of the rider root above the board origin.</summary>
        public const float RiderRootHeight = 0.06f;

        /// <summary>How far the board and rider are drawn above where the
        /// physics puts them. The hull floats with only seven centimetres of a
        /// six-and-a-half centimetre deck clear of the *solver* surface, and
        /// the surface the player actually sees is not that one: the water
        /// shader displaces its vertices — chop up to half of |eta| sideways
        /// plus the lip nudge — so on any real face the drawn water closes over
        /// a board the solver says is floating. The deck then never rasterises
        /// at all, which is the "where is my surfboard" report: not a stripped
        /// shader and not a dark material, but a board underneath the water it
        /// is riding on.
        ///
        /// This is a compensation, not a fix — the fix is to draw the board
        /// against the same displaced surface, which means running
        /// WaveSurfaceDisplacement.hlsl on the CPU. It is applied to the rider
        /// root as well as the deck so the two rise together and
        /// <see cref="DeckTopAboveRider"/>, a difference of the two, is
        /// untouched; the feet stay on the deck in either case. It is a world
        /// distance (the chop it hides is water, not rider), so the build
        /// divides it by <see cref="Scale"/> before parenting under the scaled
        /// root.</summary>
        public const float VisualLift = 0.12f;

        /// <summary>The deck surface expressed in the rider root's own local
        /// space — the plane the rider's feet must stand on. Derived, because a
        /// literal here silently rots the moment the slab or the root moves.</summary>
        public const float DeckTopAboveRider =
            DeckCentreHeight + DeckThickness * 0.5f - RiderRootHeight;

        /// <summary>Which way the wave peels: +1 right, -1 left, 0 straight in.</summary>
        public static float FaceSign(BathymetryPresetKind preset)
        {
            return preset == BathymetryPresetKind.RightPoint || preset == BathymetryPresetKind.Reef || preset == BathymetryPresetKind.Mavericks ? 1f
                : preset == BathymetryPresetKind.LeftPoint || preset == BathymetryPresetKind.Teahupoo || preset == BathymetryPresetKind.Nazare ? -1f
                : 0f;
        }

        /// <summary>
        /// Where a board starts its ride: outside the break, up-current of the
        /// peel, pointed at the beach. Shared by the first spawn and by the
        /// paddle-out button, because two copies of this drift apart the moment
        /// a preset moves and the button stops putting anyone outside anything.
        /// </summary>
        public static void SpawnPose(
            BathymetryPresetKind preset, WaveGridDescriptor grid,
            out Vector3 position, out Quaternion rotation, float? directionDegrees = null)
        {
            // Point breaks peel from the shallow side toward faceSign, so start up-current of the peel.
            var spawnX = -FaceSign(preset) * grid.Size.x * 0.2f;
            // 0.55 of the 150 m pool is 82.5 m: about 3 m onto the shelf past the
            // ledge at this x, where 0.63 of the 120 m pool used to put it.
            // Teahupoo, Mavericks, and Nazare ledges start further offshore (~0.30-0.38),
            // so spawn outside the break in deep water rather than on the shallow shelf.
            var spawnFractionZ = preset == BathymetryPresetKind.Teahupoo ? 0.30f
                : preset == BathymetryPresetKind.Mavericks ? 0.32f
                : preset == BathymetryPresetKind.Nazare ? 0.38f
                : 0.55f;
            var spawnZ = grid.Origin.y + grid.Size.y * spawnFractionZ;
            position = new Vector3(spawnX, 0.1f, spawnZ);
            var angle = directionDegrees ?? (BathymetryGenerator.TryLocationConditions(preset, out var conditions)
                ? conditions.DirectionDegrees : 0f);
            rotation = Quaternion.Euler(0f, angle, 0f);
        }

        public static SurfboardBody Build(
            Transform parent,
            WaterQueryService query,
            BathymetryPresetKind preset,
            WaveGridDescriptor grid,
            RiderStance stance = RiderStance.Regular,
            float? directionDegrees = null)
        {
            var faceSign = FaceSign(preset);
            SpawnPose(preset, grid, out var spawnPosition, out var spawnRotation, directionDegrees);

            var root = new GameObject("Surfer");
            root.transform.SetParent(parent, false);
            root.transform.SetPositionAndRotation(spawnPosition, spawnRotation);
            root.transform.localScale = Vector3.one * Scale;

            var deck = new GameObject("Board Visual");
            deck.transform.SetParent(root.transform, false);
            deck.transform.localPosition = new Vector3(0f, DeckCentreHeight + VisualLift / Scale, 0f);
            var meshFilter = deck.AddComponent<MeshFilter>();
            var boardMesh = SurfboardMeshBuilder.BuildBoardMesh();
            meshFilter.sharedMesh = boardMesh;
            var meshRenderer = deck.AddComponent<MeshRenderer>();
            // Emissive on purpose: under the neon blacklight an unlit yellow
            // deck goes black, which is the whole "where is my surfboard" report.
            var deckMaterial = StickRider.CreateMaterial(new Color(0.95f, 0.78f, 0.12f), 0.9f);
            meshRenderer.sharedMaterial = deckMaterial;

            var body = root.AddComponent<SurfboardBody>();
            body.AttachOwnedMaterial(deckMaterial);
            body.AttachOwnedMesh(boardMesh);
            body.Bind(query);

            var riderRoot = new GameObject("Rider");
            riderRoot.transform.SetParent(root.transform, false);
            riderRoot.transform.localPosition = new Vector3(0f, RiderRootHeight + VisualLift / Scale, 0f);
            var rider = riderRoot.AddComponent<StickRider>();
            rider.Stance = stance;
            rider.Bind(body);
            rider.BindWater(query);

            var brain = root.AddComponent<AutoSurfer>();
            brain.Bind(body, query, faceSign, spawnRotation.eulerAngles.y);

            var input = root.AddComponent<SurferInput>();
            input.Bind(body, brain);
            input.BindWater(query);
            return body;
        }
    }
}
