using System;
using System.IO;
using PhysioVR.Contracts;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PhysioVR.EditorTools
{
    /// <summary>
    /// Creates the first version of each module scene. Existing scenes are left alone, so they can
    /// be edited by hand. Every position and size here is a placeholder: NEEDS CLINICIAN REVIEW.
    /// Origin = the patient's eyes, +Z = forward, metres.
    /// </summary>
    public static class ModuleScenes
    {
        const string Root = "Assets/_App/Modules";

        [MenuItem("PhysioVR/Create missing module scenes")]
        public static void CreateMissing()
        {
            Create("NeckMobility", "neck", "Neck mobility", 1, Neck);
            Create("Reach", "reach", "Shoulder and arm reach", 2, Reach);
            Create("Balance", "balance", "Balance (seated)", 3, Balance);
            Create("Mirror", "mirror", "Virtual mirror", 4, Mirror);
            Create("Gaze", "gaze", "Gaze stabilisation", 5, Gaze);
            AssetDatabase.SaveAssets();
        }

        static void Create(string name, string id, string title, int order, Action<Transform> build)
        {
            string folder = $"{Root}/{name}";
            string scenePath = $"{folder}/{name}.unity";
            string definitionPath = $"{folder}/Resources/Modules/{id}.asset";
            Directory.CreateDirectory($"{folder}/Resources/Modules");
            AssetDatabase.Refresh();

            if (!File.Exists(scenePath))
            {
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                var module = new GameObject(name).AddComponent<StaticSceneModule>();
                var content = new GameObject("Content").transform;
                content.SetParent(module.transform, false);
                build(content);
                var serialized = new SerializedObject(module);
                serialized.FindProperty("content").objectReferenceValue = content.gameObject;
                serialized.ApplyModifiedPropertiesWithoutUndo();
                EditorSceneManager.SaveScene(scene, scenePath);
            }

            if (AssetDatabase.LoadAssetAtPath<ModuleDefinition>(definitionPath) == null)
            {
                var definition = ScriptableObject.CreateInstance<ModuleDefinition>();
                definition.id = id;
                definition.title = title;
                definition.sceneName = name;
                definition.order = order;
                definition.therapistNote = "Layout preview only: no measurement yet. Placeholder positions: NEEDS CLINICIAN REVIEW.";
                AssetDatabase.CreateAsset(definition, definitionPath);
            }
        }

        static Material Colour(string name, float r, float g, float b)
        {
            string path = $"{Root}/Materials/{name}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material != null) return material;
            Directory.CreateDirectory($"{Root}/Materials");
            AssetDatabase.Refresh();
            material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            material.SetColor("_BaseColor", new Color(r, g, b));
            material.SetFloat("_Smoothness", 0.2f);
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        static Material Green => Colour("Green", 0.20f, 0.75f, 0.40f);
        static Material Orange => Colour("Orange", 0.95f, 0.55f, 0.10f);
        static Material Blue => Colour("Blue", 0.25f, 0.55f, 0.90f);
        static Material Wood => Colour("Wood", 0.45f, 0.32f, 0.20f);
        static Material Skin => Colour("Hand", 0.80f, 0.62f, 0.50f);
        static Material Grey => Colour("Grey", 0.55f, 0.58f, 0.62f);

        static Transform Shape(Transform parent, string name, PrimitiveType type, Vector3 position, Vector3 scale, Material material)
        {
            var shape = GameObject.CreatePrimitive(type);
            shape.name = name;
            UnityEngine.Object.DestroyImmediate(shape.GetComponent<Collider>());
            shape.transform.SetParent(parent, false);
            shape.transform.localPosition = position;
            shape.transform.localScale = scale;
            shape.GetComponent<Renderer>().sharedMaterial = material;
            return shape.transform;
        }

        static Vector3 AtAngle(float yaw, float pitch, float distance) =>
            Quaternion.Euler(-pitch, yaw, 0) * Vector3.forward * distance;

        static void Neck(Transform content)
        {
            var size = Vector3.one * 0.09f;
            Shape(content, "Centre", PrimitiveType.Sphere, AtAngle(0, 0, 1.3f), size, Green);
            Shape(content, "Left", PrimitiveType.Sphere, AtAngle(-30, 0, 1.3f), size, Orange);
            Shape(content, "Right", PrimitiveType.Sphere, AtAngle(30, 0, 1.3f), size, Orange);
            Shape(content, "Up", PrimitiveType.Sphere, AtAngle(0, 20, 1.3f), size, Blue);
            Shape(content, "Down", PrimitiveType.Sphere, AtAngle(0, -20, 1.3f), size, Blue);
        }

        static void Reach(Transform content)
        {
            float[] heights = { -0.40f, -0.10f, 0.20f };
            for (int level = 0; level < heights.Length; level++)
            {
                float y = heights[level];
                Shape(content, $"Shelf{level + 1}", PrimitiveType.Cube, new Vector3(0, y, 0.62f), new Vector3(0.8f, 0.025f, 0.18f), Wood);
                for (int i = -1; i <= 1; i++)
                    Shape(content, $"Item{level + 1}_{i + 2}", PrimitiveType.Sphere, new Vector3(i * 0.26f, y + 0.055f, 0.6f), Vector3.one * 0.08f, level == 1 ? Orange : Green);
            }
        }

        static void Balance(Transform content)
        {
            Shape(content, "Track", PrimitiveType.Cube, new Vector3(0, -1.1f, 3.5f), new Vector3(1.8f, 0.02f, 5f), Grey);
            float[] lanes = { -0.6f, 0.6f, 0f };
            for (int i = 0; i < lanes.Length; i++)
            {
                float z = 2.2f + i * 1.3f;
                Shape(content, $"Gate{i + 1}Left", PrimitiveType.Cylinder, new Vector3(lanes[i] - 0.25f, -0.6f, z), new Vector3(0.05f, 0.5f, 0.05f), Blue);
                Shape(content, $"Gate{i + 1}Right", PrimitiveType.Cylinder, new Vector3(lanes[i] + 0.25f, -0.6f, z), new Vector3(0.05f, 0.5f, 0.05f), Blue);
            }
            Shape(content, "Marker", PrimitiveType.Sphere, new Vector3(0, -0.95f, 1.4f), Vector3.one * 0.18f, Orange);
        }

        static void Mirror(Transform content)
        {
            Shape(content, "Table", PrimitiveType.Cube, new Vector3(0, -0.55f, 0.5f), new Vector3(0.9f, 0.03f, 0.5f), Wood);
            Shape(content, "Midline", PrimitiveType.Cube, new Vector3(0, -0.52f, 0.5f), new Vector3(0.008f, 0.02f, 0.5f), Grey);
            foreach (int side in new[] { -1, 1 })
            {
                var hand = new GameObject(side < 0 ? "LeftHand" : "RightHand").transform;
                hand.SetParent(content, false);
                hand.localPosition = new Vector3(side * 0.2f, -0.51f, 0.45f);
                Shape(hand, "Palm", PrimitiveType.Cube, Vector3.zero, new Vector3(0.085f, 0.025f, 0.095f), Skin);
                for (int finger = 0; finger < 4; finger++)
                    Shape(hand, $"Finger{finger + 1}", PrimitiveType.Cube, new Vector3((finger - 1.5f) * 0.022f, 0, 0.085f), new Vector3(0.017f, 0.018f, 0.07f), Skin);
                Shape(hand, "Thumb", PrimitiveType.Cube, new Vector3(-side * 0.058f, 0, 0.005f), new Vector3(0.022f, 0.02f, 0.065f), Skin);
            }
        }

        static void Gaze(Transform content)
        {
            Shape(content, "Board", PrimitiveType.Cube, new Vector3(0, 0, 1.55f), new Vector3(0.5f, 0.5f, 0.01f), Grey);
            Shape(content, "Target", PrimitiveType.Sphere, new Vector3(0, 0, 1.5f), Vector3.one * 0.04f, Orange);
        }
    }
}
