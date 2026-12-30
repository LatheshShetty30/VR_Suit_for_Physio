using System;
using System.IO;
using System.Linq;
using PhysioVR.Contracts;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace PhysioVR.EditorTools
{
    /// <summary>
    /// Creates what the modules need when it is missing: the colours their shapes use, and for each
    /// module a scene (one object with the module's component) and a definition. Existing files are
    /// left alone, so they can be edited by hand.
    /// </summary>
    public static class ModuleScenes
    {
        const string Root = "Assets/_App/Modules";
        const string Colours = "Assets/_App/Contracts/Resources/ModuleColours";

        [MenuItem("PhysioVR/Create missing module scenes")]
        public static void CreateMissing()
        {
            CreateColours();
            Create("NeckMobility", "neck", "Neck mobility", 1,
                "Head angle from the starting position. Trunk movement and headset slip add error.");
            Create("Reach", "reach", "Shoulder and arm reach", 2,
                "The shoulder position is estimated, so angles are approximate.");
            Create("Balance", "balance", "Balance (seated)", 3,
                "Head movement is used as a stand-in for body sway. It is not centre of pressure.");
            Create("Mirror", "mirror", "Virtual mirror", 4,
                "Shows a mirrored copy of the healthy hand's controller.");
            Create("Gaze", "gaze", "Gaze stabilisation", 5,
                "Measures head movement only. Eye movement is not measured.");
            AssetDatabase.SaveAssets();
        }

        static void CreateColours()
        {
            Directory.CreateDirectory(Colours);
            AssetDatabase.Refresh();
            foreach (Colour colour in Enum.GetValues(typeof(Colour)))
            {
                string path = $"{Colours}/{colour}.mat";
                if (AssetDatabase.LoadAssetAtPath<Material>(path) != null) continue;
                var material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                material.SetColor("_BaseColor", Value(colour));
                material.SetFloat("_Smoothness", 0.2f);
                AssetDatabase.CreateAsset(material, path);
            }
        }

        static Color Value(Colour colour)
        {
            switch (colour)
            {
                case Colour.Green: return new Color(0.20f, 0.75f, 0.40f);
                case Colour.Orange: return new Color(0.95f, 0.55f, 0.10f);
                case Colour.Blue: return new Color(0.25f, 0.55f, 0.90f);
                case Colour.Wood: return new Color(0.45f, 0.32f, 0.20f);
                case Colour.Skin: return new Color(0.80f, 0.62f, 0.50f);
                case Colour.Grey: return new Color(0.55f, 0.58f, 0.62f);
                case Colour.Red: return new Color(0.80f, 0.20f, 0.18f);
                default: return new Color(0.92f, 0.93f, 0.95f);
            }
        }

        static void Create(string name, string id, string title, int order, string note)
        {
            string folder = $"{Root}/{name}";
            string scenePath = $"{folder}/{name}.unity";
            string definitionPath = $"{folder}/Resources/Modules/{id}.asset";
            Directory.CreateDirectory($"{folder}/Resources/Modules");
            AssetDatabase.Refresh();

            if (!File.Exists(scenePath))
            {
                var type = TypeCache.GetTypesDerivedFrom<ModuleBehaviour>().Single(t => t.Name == name + "Module");
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                new GameObject(name).AddComponent(type);
                EditorSceneManager.SaveScene(scene, scenePath);
            }

            if (AssetDatabase.LoadAssetAtPath<ModuleDefinition>(definitionPath) == null)
            {
                var definition = ScriptableObject.CreateInstance<ModuleDefinition>();
                definition.id = id;
                definition.title = title;
                definition.sceneName = name;
                definition.order = order;
                definition.therapistNote = note;
                AssetDatabase.CreateAsset(definition, definitionPath);
            }
        }
    }
}
