using System.Collections.Generic;
using UnityEngine;

namespace GTWLevelEditor
{
    /// <summary>
    /// Props: one of the game's furniture pieces from the editor's copy (GameArt), drawn with its own textures and
    /// solid with a convex collider around its shape. The piece's colour tints it (white shows it as in the game).
    /// If this PC has no copy of the prop, a plain box of the same footprint stands in, so the level still loads.
    /// </summary>
    public partial class LevelObject
    {
        private readonly List<Material> _propMaterials = new List<Material>();
        private readonly List<Color> _propTints = new List<Color>();

        private GameObject BuildProp()
        {
            var record = GameArt.FindProp(Data.prop);
            var mesh = record != null ? GameArt.LoadMesh(record.MeshFile) : null;
            if (mesh == null)
            {
                Plugin.Log.LogWarning($"Prop '{Data.prop}' isn't in this PC's copy of the game's art: showing a box instead.");
                return GameObject.CreatePrimitive(PrimitiveType.Cube);
            }

            var go = new GameObject("Prop");
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>();
            foreach (var m in record.Materials)
            {
                var mat = GameBridge.CreateMaterial(m.Tint);
                var albedo = GameArt.LoadTexture(m.Albedo, false);
                var normal = GameArt.LoadTexture(m.Normal, true);
                foreach (var p in new[] { "_BaseMap", "_MainTex" })
                    if (mat.HasProperty(p)) { mat.SetTexture(p, albedo); mat.SetTextureScale(p, Vector2.one); mat.SetTextureOffset(p, Vector2.zero); }
                if (normal != null && mat.HasProperty("_BumpMap"))
                {
                    mat.SetTexture("_BumpMap", normal);
                    mat.EnableKeyword("_NORMALMAP");
                }
                if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", m.Metallic);
                if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", m.Smoothness);
                _propMaterials.Add(mat);
                _propTints.Add(m.Tint);
            }
            var collider = go.AddComponent<MeshCollider>();
            collider.sharedMesh = mesh;
            collider.convex = true; // a hull around the shape: solid, and cheap for the ball to roll against
            return go;
        }

        /// <summary>
        /// A piece of the game's ramp kit: its real shape, solid along that shape (concave, so you can ride inside
        /// a pipe), with the piece's colour and surface like the editor's own shapes. Without this PC's copy of the
        /// kit, a plain box stands in.
        /// </summary>
        private GameObject BuildGameRamp()
        {
            var record = GameArt.FindRamp(Data.prop);
            var mesh = record != null ? GameArt.LoadRampMesh(record.MeshFile) : null;
            if (mesh == null)
            {
                Plugin.Log.LogWarning($"Game ramp '{Data.prop}' isn't in this PC's copy of the ramp kit: showing a box instead.");
                return GameObject.CreatePrimitive(PrimitiveType.Cube);
            }
            var go = new GameObject("GameRamp");
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>();
            var collider = go.AddComponent<MeshCollider>();
            collider.sharedMesh = mesh;
            collider.convex = false;
            return go;
        }

        /// <summary>Tints each of the prop's materials by the piece's colour (paler while it's the piece being placed).</summary>
        private void RefreshProp()
        {
            if (_propMaterials.Count == 0) return;
            for (int i = 0; i < _propMaterials.Count; i++)
            {
                var c = _propTints[i] * Data.color;
                c.a = 1f;
                GameBridge.SetColor(_propMaterials[i], _isGhost ? Ghostly(c) : c);
            }
        }
    }
}
