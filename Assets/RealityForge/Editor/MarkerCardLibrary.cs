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

        public static readonly string[] Cards = { "A", "B", "C", "D" };

        [MenuItem("RealityForge/Setup/Build Marker Card Library")]
        public static XRReferenceImageLibrary Build()
        {
            var library = AssetDatabase.LoadAssetAtPath<XRReferenceImageLibrary>(LibraryPath);
            if (library == null)
            {
                library = ScriptableObject.CreateInstance<XRReferenceImageLibrary>();
                AssetDatabase.CreateAsset(library, LibraryPath);
            }

            while (library.count > Cards.Length) library.RemoveAt(library.count - 1);
            while (library.count < Cards.Length) library.Add();

            for (var i = 0; i < Cards.Length; i++)
            {
                var path = Folder + "/Card_" + Cards[i] + ".png";
                PrepareTexture(path);
                var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                if (texture == null) throw new System.InvalidOperationException("Missing " + path + ". Run python Tools/make_marker_cards.py first.");
                library.SetTexture(i, texture, keepTexture: false);
                library.SetName(i, "Card " + Cards[i]);
                library.SetSpecifySize(i, true);
                library.SetSize(i, new Vector2(CardSizeMeters, CardSizeMeters));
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
