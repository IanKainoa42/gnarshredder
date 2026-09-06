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

        public const float DeckThickness = 0.08f;

        public const float DeckWidth = 0.55f;

        public const float DeckLength = 1.9f;

        /// <summary>Height of the rider root above the board origin.</summary>
        public const float RiderRootHeight = 0.06f;

        /// <summary>The deck surface expressed in the rider root's own local
        /// space — the plane the rider's feet must stand on. Derived, because a
        /// literal here silently rots the moment the slab or the root moves.</summary>
        public const float DeckTopAboveRider =
            DeckCentreHeight + DeckThickness * 0.5f - RiderRootHeight;

        public static SurfboardBody Build(Transform parent, WaterQueryService query, BathymetryPresetKind preset, WaveGridDescriptor grid)
        {
            var faceSign = preset == BathymetryPresetKind.RightPoint || preset == BathymetryPresetKind.Reef ? 1f
                : preset == BathymetryPresetKind.LeftPoint ? -1f
                : 0f;
            // Point breaks peel from the shallow side toward faceSign, so start up-current of the peel.
            var spawnX = -faceSign * grid.Size.x * 0.2f;
            // 0.55 of the 150 m pool is 82.5 m: about 3 m onto the shelf past the
            // ledge at this x, where 0.63 of the 120 m pool used to put it.
            var spawnZ = grid.Origin.y + grid.Size.y * 0.55f;

            var root = new GameObject("Surfer");
            root.transform.SetParent(parent, false);
            root.transform.SetPositionAndRotation(
                new Vector3(spawnX, 0.1f, spawnZ),
                Quaternion.LookRotation(Vector3.forward, Vector3.up));

            var deck = new GameObject("Board Visual");
            deck.transform.SetParent(root.transform, false);
            deck.transform.localPosition = new Vector3(0f, DeckCentreHeight, 0f);
            var meshFilter = deck.AddComponent<MeshFilter>();
            var boardMesh = SurfboardMeshBuilder.BuildBoardMesh();
            meshFilter.sharedMesh = boardMesh;
            var meshRenderer = deck.AddComponent<MeshRenderer>();
            var deckMaterial = StickRider.CreateMaterial(new Color(0.95f, 0.78f, 0.12f));
            meshRenderer.sharedMaterial = deckMaterial;

            var body = root.AddComponent<SurfboardBody>();
            body.AttachOwnedMaterial(deckMaterial);
            body.AttachOwnedMesh(boardMesh);
            body.Bind(query);

            var riderRoot = new GameObject("Rider");
            riderRoot.transform.SetParent(root.transform, false);
            riderRoot.transform.localPosition = new Vector3(0f, RiderRootHeight, 0f);
            var rider = riderRoot.AddComponent<StickRider>();
            rider.Bind(body);
            rider.BindWater(query);

            var brain = root.AddComponent<AutoSurfer>();
            brain.Bind(body, query, faceSign);

            var input = root.AddComponent<SurferInput>();
            input.Bind(body, brain);
            input.BindWater(query);
            return body;
        }
    }
}
