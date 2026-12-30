using System.Collections;
using System.Collections.Generic;
using System.Linq;
using PhysioVR.Contracts;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PhysioVR.Core
{
    /// <summary>Finds the modules and loads the chosen one's scene.</summary>
    public sealed class ModuleHost : MonoBehaviour
    {
        IReadOnlyList<ModuleDefinition> modules;
        Scene scene;
        bool loading;

        public IReadOnlyList<ModuleDefinition> Modules => modules ?? (modules = FindModules());
        public ModuleDefinition Selected { get; private set; }
        public IModule Module { get; private set; }
        public bool Ready => Module != null && !loading;

        public static IReadOnlyList<ModuleDefinition> FindModules() =>
            Resources.LoadAll<ModuleDefinition>("Modules").OrderBy(m => m.order).ThenBy(m => m.id).ToList();

        public void Select(ModuleDefinition module)
        {
            if (loading || module == null || (module == Selected && Module != null)) return;
            StartCoroutine(Load(module));
        }

        IEnumerator Load(ModuleDefinition module)
        {
            loading = true;
            Module = null;
            Selected = module;
            if (scene.isLoaded) yield return SceneManager.UnloadSceneAsync(scene);

            var operation = SceneManager.LoadSceneAsync(module.sceneName, LoadSceneMode.Additive);
            if (operation != null)
            {
                yield return operation;
                scene = SceneManager.GetSceneByName(module.sceneName);
                Module = scene.GetRootGameObjects()
                    .Select(root => root.GetComponent<IModule>())
                    .FirstOrDefault(found => found != null);
            }
            if (Module == null) Debug.LogError($"Module '{module.id}' has no loadable scene with an IModule.");
            loading = false;
        }
    }
}
