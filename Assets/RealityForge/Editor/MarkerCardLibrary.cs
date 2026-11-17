using UnityEditor;
using UnityEditor.XR.ARSubsystems;
using UnityEngine;
using UnityEngine.XR.ARSubsystems;

namespace RealityForge.Editor
{
    /// <summary>
    /// Builds the reference image library for the printed marker cards (S7-T01) from the PNGs that
    /// <c>Tools/make_marker_cards.py</c> writes. Idempotent: an existing library keeps its image GUIDs, so the ARCore
    /// image database and printed cards stay valid across rebuilds.
    /// </summary>
    public static class MarkerCardLibrary
    {
        public const string Folder = "Assets/RealityForge/AR/Markers";
        public const string LibraryPath = Folder + "/MarkerCards.asset";

        /// <summary>Printed card side in meters. Must match CARD_CM in Tools/make_marker_cards.py.</summary>
        public const float CardSizeMeters = 0.09f;

        /// <summary>Printed ground card side in meters (S7-T06). Must match GROUND_CARD_CM in the script.</summary>
        public const float GroundCardSizeMeters = 0.18f;

        public static readonly string[] Cards = { "A", "B", "C", "D" };

        /// <summary>Library entries: the desk cards first (their indices are unchanged), then the ground cards.</summary>
        static int Count => Cards.Length * 2;

        [MenuItem("RealityForge/Setup/Build Marker Card Library")]
        public static XRReferenceImageLibrary Build()
        {
            var library = AssetDatabase.LoadAssetAtPath<XRReferenceImageLibrary>(LibraryPath);
            if (library == null)
            {
                library = ScriptableObject.CreateInstance<XRReferenceImageLibrary>();
                AssetDatabase.CreateAsset(library, LibraryPath);
            }

            while (library.count > Count) library.RemoveAt(library.count - 1);
            while (library.count < Count) library.Add();

            for (var i = 0; i < Count; i++)
            {
                var ground = i >= Cards.Length;
                var letter = Cards[i % Cards.Length];
                var path = Folder + (ground ? "/Ground_Card_" : "/Card_") + letter + ".png";
                PrepareTexture(path);
                var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                if (texture == null) throw new System.InvalidOperationException("Missing " + path + ". Run python Tools/make_marker_cards.py first.");
                var size = ground ? GroundCardSizeMeters : CardSizeMeters;
                library.SetTexture(i, texture, keepTexture: false);
                library.SetName(i, (ground ? "Ground Card " : "Card ") + letter);
                library.SetSpecifySize(i, true);
                library.SetSize(i, new Vector2(size, size));
            }

            EditorUtility.SetDirty(library);
            AssetDatabase.SaveAssets();
            return library;
        }

        /// <summary>ARCore's image tool reads the source file; keep the import uncompressed and without mipmaps.</summary>
        static void PrepareTexture(string path)
        {
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            if (!(AssetImporter.GetAtPath(path) is TextureImporter importer)) return;
            var changed = importer.mipmapEnabled || importer.textureCompression != TextureImporterCompression.Uncompressed || importer.npotScale != TextureImporterNPOTScale.None;
            if (!changed) return;
            importer.mipmapEnabled = false;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.SaveAndReimport();
        }
    }
}
