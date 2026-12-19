using System;
using Meta.XR.MRUtilityKit;
using UnityEngine;

namespace LightOrbs
{
    /// <summary>
    /// Phase 1: load the room (MRUK) and render it with an EffectMesh using the MRUK
    /// "HighlightsAndShadows" shader so virtual lights brighten and shade the real room (Passthrough Relighting).
    ///
    /// Scene setup: add the MRUK prefab/building block ("MR Utility Kit") with Scene Settings >
    /// Data Source = Device With Prefab Fallback and Load Scene On Startup = on. Add an EffectMesh
    /// (MRUK Core/Tools/EffectMesh prefab) and assign it here. This script sets the material and labels.
    /// </summary>
    public class RoomLoader : MonoBehaviour
    {
        public const string RelightShaderName = "Meta/MRUK/Scene/HighlightsAndShadows"; // URP version; verified in MRUK v210

        [Tooltip("EffectMesh that renders the room for relighting. Leave its Spawn On Start = CurrentRoomOnly.")]
        public EffectMesh effectMesh;

        [Tooltip("Optional: material using " + RelightShaderName + ". Created at runtime if empty.")]
        public Material relightMaterial;

        [Range(0, 1)] public float shadowIntensity = 0.8f;
        [Range(0, 1)] public float highlightAttenuation = 0.8f;

        public event Action<MRUKRoom> RoomReady;
        public MRUKRoom Room { get; private set; }

        void Start()
        {
            if (MRUK.Instance == null)
            {
                Debug.LogError("[LightOrbs] MRUK not in scene. Add the MR Utility Kit building block.");
                return;
            }
            if (effectMesh != null)
            {
                if (relightMaterial == null)
                {
                    var shader = Shader.Find(RelightShaderName);
                    if (shader == null)
                        Debug.LogError("[LightOrbs] Shader '" + RelightShaderName + "' not found. The project must use URP; also assign a material in the Inspector so the shader is included in the build (see SETUP.md).");
                    else
                        relightMaterial = new Material(shader);
                }
                if (relightMaterial != null)
                {
                    // Property names verified in HighlightsAndShadows.shader (MRUK v210).
                    relightMaterial.SetFloat("_ShadowIntensity", shadowIntensity);
                    relightMaterial.SetFloat("_HighLightAttenuation", highlightAttenuation);
                    effectMesh.MeshMaterial = relightMaterial;
                }
                effectMesh.CastShadow = false;
                // Relight walls, floor, ceiling and furniture.
                effectMesh.Labels = MRUKAnchor.SceneLabels.WALL_FACE | MRUKAnchor.SceneLabels.FLOOR | MRUKAnchor.SceneLabels.CEILING
                                  | MRUKAnchor.SceneLabels.TABLE | MRUKAnchor.SceneLabels.COUCH | MRUKAnchor.SceneLabels.STORAGE
                                  | MRUKAnchor.SceneLabels.BED | MRUKAnchor.SceneLabels.SCREEN | MRUKAnchor.SceneLabels.LAMP
                                  | MRUKAnchor.SceneLabels.OTHER;
                // VERIFY: turn on the EffectMesh "Colliders" option in the Inspector so thrown orbs bounce off the room.
            }
            MRUK.Instance.RegisterSceneLoadedCallback(OnSceneLoaded);
        }

        void OnSceneLoaded()
        {
            Room = MRUK.Instance.GetCurrentRoom();
            if (Room == null) { Debug.LogWarning("[LightOrbs] Scene loaded but no current room. Run Space Setup on the Quest."); return; }
            Debug.Log("[LightOrbs] Room loaded with " + Room.Anchors.Count + " anchors");
            RoomReady?.Invoke(Room);
        }

        /// <summary>Raycast against the scene model (walls, furniture). Used by AimAssist and orb hits.</summary>
        public bool RaycastRoom(Ray ray, float maxDist, out RaycastHit hit, out MRUKAnchor anchor)
        {
            hit = default; anchor = null;
            return Room != null && Room.Raycast(ray, maxDist, out hit, out anchor);
        }
    }
}
