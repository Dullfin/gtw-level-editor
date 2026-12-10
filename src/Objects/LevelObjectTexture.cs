using UnityEngine;

namespace GTWLevelEditor
{
    /// <summary>
    /// Textured surfaces. A textured piece draws a copy of its shape's mesh with texture coordinates projected
    /// in metres (each face takes the axis it mostly faces), so the texture keeps its size however the piece is
    /// stretched, and lines up across pieces of different sizes. The colour tints the texture.
    /// Code that swaps the shape's mesh goes through <see cref="ShapeMesh"/> / <see cref="SetShapeMesh"/>, which
    /// see through the textured copy to the mesh it was made from.
    /// </summary>
    public partial class LevelObject
    {
        private Mesh _texMesh;      // the textured copy shown while a texture is on
        private Mesh _texSource;    // the shape mesh it was made from
        private int _texSig = int.MinValue;
        private int _meshVersion;   // bumped whenever a shape mesh is rebuilt in place
        private SurfaceTextures.Entry _shownSurface;
        private bool _baseCaptured;
        // What the material showed before any surface was put on, to put back when it's removed.
        private Texture _baseTexture, _baseNormal;
        private Vector2 _baseTiling = Vector2.one, _baseOffset;
        private float _baseMetallic, _baseSmoothness = 0.5f;
        private bool _baseNormalOn;
        private static readonly System.Collections.Generic.HashSet<Texture> _warnedClamp = new System.Collections.Generic.HashSet<Texture>();

        /// <summary>Pieces whose main surface can take a texture.</summary>
        public bool CanTexture => Data.IsSolidShape || Data.Kind == ObjectKind.Sign;

        /// <summary>The mesh the shape is built from: the textured copy's source while a texture is on.</summary>
        private Mesh ShapeMesh(MeshFilter mf)
        {
            if (mf == null) return null;
            return _texMesh != null && mf.sharedMesh == _texMesh ? _texSource : mf.sharedMesh;
        }

        /// <summary>Changes the shape's mesh; while textured, the copy is remade from the new mesh instead.</summary>
        private void SetShapeMesh(MeshFilter mf, Mesh mesh)
        {
            if (mf == null) return;
            if (_texMesh != null && mf.sharedMesh == _texMesh)
            {
                if (_texSource != mesh) { _texSource = mesh; _texSig = int.MinValue; }
            }
            else mf.sharedMesh = mesh;
        }

        /// <summary>Call after rebuilding a shape mesh in place (ramp, tube, cut platform, curved wedge).</summary>
        private void ShapeMeshRebuilt() => _meshVersion++;

        private void RefreshTexture()
        {
            var mf = _renderer != null ? _renderer.GetComponent<MeshFilter>() : null;
            if (mf == null || _material == null) return;
            var texture = CanTexture ? SurfaceTextures.Find(Data.texture) : null;   // the surface, textures loaded

            if (texture == null)
            {
                if (_texMesh != null)
                {
                    if (mf.sharedMesh == _texMesh) mf.sharedMesh = _texSource;
                    Destroy(_texMesh);
                    _texMesh = null;
                    _texSource = null;
                    _texSig = int.MinValue;
                }
                ShowTexture(null);
                return;
            }

            if (_texMesh == null || mf.sharedMesh != _texMesh)
            {
                // First texture, or other code put a new mesh on the shape directly.
                _texSource = mf.sharedMesh;
                if (_texMesh == null) _texMesh = new Mesh { name = "LE_Textured" };
                mf.sharedMesh = _texMesh;
                _texSig = int.MinValue;
            }
            if (_texSource == null) return;

            var scale = mf.transform.lossyScale;
            float tile = Mathf.Clamp(Data.textureSize, 0.1f, 100f);
            int sig;
            unchecked
            {
                sig = _texSource.GetInstanceID();
                sig = sig * 31 + _meshVersion;
                sig = sig * 31 + scale.GetHashCode();
                sig = sig * 31 + tile.GetHashCode();
            }
            if (sig != _texSig)
            {
                if (!ProjectTextureCoordinates(_texSource, _texMesh, scale, tile))
                {
                    // The source can't be read: show it untextured rather than broken.
                    mf.sharedMesh = _texSource;
                    ShowTexture(null);
                    return;
                }
                _texSig = sig;
            }
            ShowTexture(texture);
        }

        /// <summary>Puts a surface (colour texture, normal map, metal and shine) on the material, or null to put back the piece's own.</summary>
        private void ShowTexture(SurfaceTextures.Entry surface)
        {
            if (_shownSurface == surface) return;
            string prop = _material.HasProperty("_BaseMap") ? "_BaseMap" : _material.HasProperty("_MainTex") ? "_MainTex" : null;
            if (prop == null) return;
            if (!_baseCaptured)
            {
                _baseCaptured = true;
                _baseTexture = _material.GetTexture(prop);
                _baseTiling = _material.GetTextureScale(prop);
                _baseOffset = _material.GetTextureOffset(prop);
                if (_material.HasProperty("_BumpMap")) _baseNormal = _material.GetTexture("_BumpMap");
                _baseNormalOn = _material.IsKeywordEnabled("_NORMALMAP");
                if (_material.HasProperty("_Metallic")) _baseMetallic = _material.GetFloat("_Metallic");
                if (_material.HasProperty("_Smoothness")) _baseSmoothness = _material.GetFloat("_Smoothness");
            }
            if (surface == null && _shownSurface == null) return; // never textured: leave the material as it was
            _shownSurface = surface;

            var show = surface != null ? surface.Texture : _baseTexture;
            var tiling = surface != null ? Vector2.one : _baseTiling;
            var offset = surface != null ? Vector2.zero : _baseOffset;
            foreach (var p in new[] { "_BaseMap", "_MainTex" })
            {
                if (!_material.HasProperty(p)) continue;
                _material.SetTexture(p, show);
                _material.SetTextureScale(p, tiling);
                _material.SetTextureOffset(p, offset);
            }
            var normal = surface != null ? surface.Normal : _baseNormal;
            bool normalOn = surface != null ? surface.Normal != null : _baseNormalOn;
            if (_material.HasProperty("_BumpMap"))
            {
                _material.SetTexture("_BumpMap", normal);
                _material.SetTextureScale("_BumpMap", tiling);
                _material.SetTextureOffset("_BumpMap", offset);
            }
            if (normalOn) _material.EnableKeyword("_NORMALMAP");
            else _material.DisableKeyword("_NORMALMAP");
            if (_material.HasProperty("_Metallic")) _material.SetFloat("_Metallic", surface != null ? surface.Metallic : _baseMetallic);
            if (_material.HasProperty("_Smoothness")) _material.SetFloat("_Smoothness", surface != null ? surface.Smoothness : _baseSmoothness);
            // URP Lit reads metal and shine from these values only while no metallic map is set.
            if (surface != null && _material.HasProperty("_MetallicGlossMap")) _material.SetTexture("_MetallicGlossMap", null);
            if (surface != null) _material.DisableKeyword("_METALLICSPECGLOSSMAP");

            var texture = surface?.Texture;
            if (texture != null && texture.wrapMode != TextureWrapMode.Repeat && _warnedClamp.Add(texture))
                Plugin.Log.LogWarning($"Texture {texture.name} is set to {texture.wrapMode}, not Repeat: it covers one repeat and then stretches its edge.");
        }

        /// <summary>
        /// Copies <paramref name="source"/> into <paramref name="target"/> with texture coordinates in metres:
        /// each vertex uses the two axes across the direction its face mostly points, scaled by the piece's size.
        /// </summary>
        private static bool ProjectTextureCoordinates(Mesh source, Mesh target, Vector3 scale, float tile)
        {
            if (!source.isReadable)
            {
                Plugin.Log.LogWarning($"Can't texture mesh {source.name}: it isn't readable.");
                return false;
            }
            var vertices = source.vertices;
            var normals = source.normals;
            target.Clear();
            target.indexFormat = source.indexFormat;
            target.vertices = vertices;
            if (normals == null || normals.Length != vertices.Length)
            {
                target.subMeshCount = source.subMeshCount;
                for (int s = 0; s < source.subMeshCount; s++) target.SetTriangles(source.GetTriangles(s), s);
                target.RecalculateNormals();
                normals = target.normals;
            }
            else
            {
                target.normals = normals;
                target.subMeshCount = source.subMeshCount;
                for (int s = 0; s < source.subMeshCount; s++) target.SetTriangles(source.GetTriangles(s), s);
            }

            float sx = Mathf.Abs(scale.x) < 1e-4f ? 1e-4f : scale.x;
            float sy = Mathf.Abs(scale.y) < 1e-4f ? 1e-4f : scale.y;
            float sz = Mathf.Abs(scale.z) < 1e-4f ? 1e-4f : scale.z;
            var uv = new Vector2[vertices.Length];
            for (int i = 0; i < vertices.Length; i++)
            {
                var p = new Vector3(vertices[i].x * sx, vertices[i].y * sy, vertices[i].z * sz) / tile;
                // The face's direction once stretched: a normal scales by the inverse of the size.
                var n = new Vector3(Mathf.Abs(normals[i].x / sx), Mathf.Abs(normals[i].y / sy), Mathf.Abs(normals[i].z / sz));
                if (n.y >= n.x && n.y >= n.z) uv[i] = new Vector2(p.x, p.z);
                else if (n.x >= n.z) uv[i] = new Vector2(p.z, p.y);
                else uv[i] = new Vector2(p.x, p.y);
            }
            target.uv = uv;
            target.RecalculateTangents();
            target.RecalculateBounds();
            return true;
        }
    }
}
