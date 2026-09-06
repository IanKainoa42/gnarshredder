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

            var deck = GameObject.CreatePrimitive(PrimitiveType.Cube);
            deck.name = "Board Visual";
            Object.Destroy(deck.GetComponent<Collider>());
            deck.transform.SetParent(root.transform, false);
            deck.transform.localPosition = new Vector3(0f, 0.05f, 0f);
            deck.transform.localScale = new Vector3(0.55f, 0.08f, 1.9f);
            var deckMaterial = StickRider.CreateMaterial(new Color(0.95f, 0.78f, 0.12f));
            deck.GetComponent<MeshRenderer>().sharedMaterial = deckMaterial;

            var body = root.AddComponent<SurfboardBody>();
            body.AttachOwnedMaterial(deckMaterial);
            body.Bind(query);

            var riderRoot = new GameObject("Rider");
            riderRoot.transform.SetParent(root.transform, false);
            riderRoot.transform.localPosition = new Vector3(0f, 0.06f, 0f);
            var rider = riderRoot.AddComponent<StickRider>();
            rider.Bind(body);

            var brain = root.AddComponent<AutoSurfer>();
            brain.Bind(body, query, faceSign);

            var input = root.AddComponent<SurferInput>();
            input.Bind(body, brain);
            input.BindWater(query);
            return body;
        }
    }
}
