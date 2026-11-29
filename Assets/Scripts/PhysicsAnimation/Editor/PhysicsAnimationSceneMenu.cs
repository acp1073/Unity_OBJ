using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PhysicsAnimation
{
    public static class PhysicsAnimationSceneMenu
    {
        public const string ScenePath = "Assets/Scenes/PhysicsAnimationScene.unity";
        private const string ResourcesFolder = "Assets/Resources/PhysicsAnimation";

        [MenuItem("Tools/Physics Animation/Open Demo Scene")]
        public static void OpenDemoScene()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                return;
            }

            EnsureScene();
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        }

        public static void EnsureScene()
        {
            EnsureMaterials();

            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) == null)
            {
                Scene newScene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                EditorSceneManager.SaveScene(newScene, ScenePath);
            }

            Scene target = SceneManager.GetSceneByPath(ScenePath);
            bool closeAfter = !target.IsValid() || !target.isLoaded;
            if (closeAfter)
            {
                target = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
            }

            if (!target.GetRootGameObjects().Any(root => root.GetComponentInChildren<PhysicsAnimationDemoController>() != null))
            {
                GameObject demo = new GameObject("Physics Animation Demo");
                SceneManager.MoveGameObjectToScene(demo, target);
                demo.AddComponent<PhysicsAnimationDemoController>();
                EditorSceneManager.SaveScene(target);
            }

            if (closeAfter)
            {
                EditorSceneManager.CloseScene(target, true);
            }

            EditorBuildSettingsScene[] scenes = EditorBuildSettings.scenes;
            if (!scenes.Any(s => s.path == ScenePath))
            {
                EditorBuildSettings.scenes = scenes.Concat(new[] { new EditorBuildSettingsScene(ScenePath, true) }).ToArray();
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
        }

        public static void Prepare()
        {
            EnsureScene();
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            AssetDatabase.SaveAssets();
        }

        private static void EnsureMaterials()
        {
            if (!AssetDatabase.IsValidFolder("Assets/Resources"))
            {
                AssetDatabase.CreateFolder("Assets", "Resources");
            }
            if (!AssetDatabase.IsValidFolder(ResourcesFolder))
            {
                AssetDatabase.CreateFolder("Assets/Resources", "PhysicsAnimation");
            }

            // Configure Particle.png import settings for clean transparent texture sampling
            string texPath = ResourcesFolder + "/Particle.png";
            TextureImporter importer = AssetImporter.GetAtPath(texPath) as TextureImporter;
            if (importer != null)
            {
                bool dirty = false;
                if (importer.wrapMode != TextureWrapMode.Clamp) { importer.wrapMode = TextureWrapMode.Clamp; dirty = true; }
                if (importer.alphaIsTransparency != true) { importer.alphaIsTransparency = true; dirty = true; }
                if (importer.mipmapEnabled) { importer.mipmapEnabled = false; dirty = true; }
                if (dirty)
                {
                    importer.SaveAndReimport();
                }
            }

            CreateOrUpdateMaterial("GroundMaterial", "Physics Animation/VertexColorUnlit", null);
            Texture2D particleTex = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
            CreateOrUpdateMaterial("ParticleMaterial", "Physics Animation/ParticleAdditive", particleTex);
        }

        private static void CreateOrUpdateMaterial(string matName, string shaderName, Texture2D mainTex)
        {
            string path = ResourcesFolder + "/" + matName + ".mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            Shader shader = Shader.Find(shaderName);
            if (shader == null)
            {
                return;
            }

            if (mat == null)
            {
                mat = new Material(shader) { name = matName };
                if (mainTex != null)
                {
                    mat.mainTexture = mainTex;
                }
                AssetDatabase.CreateAsset(mat, path);
            }
            else
            {
                if (mat.shader != shader)
                {
                    mat.shader = shader;
                    EditorUtility.SetDirty(mat);
                }
                if (mainTex != null && mat.mainTexture != mainTex)
                {
                    mat.mainTexture = mainTex;
                    EditorUtility.SetDirty(mat);
                }
            }
        }
    }
}
