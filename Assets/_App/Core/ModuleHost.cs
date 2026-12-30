using System.Collections;
using System.Collections.Generic;
using System.Linq;
using PhysioVR.Contracts;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PhysioVR.Core
{
    /// <summary>Loads the chosen module scene and passes session changes on to it.</summary>
    public sealed class ModuleHost : MonoBehaviour
    {
        public IReadOnlyList<ModuleDefinition> Modules { get; private set; }
        public ModuleDefinition Selected { get; private set; }
        public bool Ready => active != null && !loading;

        IModule active;
        Scene scene;
        bool loading;
        SessionState last = SessionState.Waiting;

        public static IReadOnlyList<ModuleDefinition> FindModules() =>
            Resources.LoadAll<ModuleDefinition>("Modules").OrderBy(m => m.order).ThenBy(m => m.id).ToList();

        void Awake() => Modules = FindModules();

        public void Select(ModuleDefinition module)
        {
            if (loading || module == null || (module == Selected && active != null)) return;
            StartCoroutine(Load(module));
        }

        IEnumerator Load(ModuleDefinition module)
        {
            loading = true;
            active = null;
            Selected = module;
            if (scene.isLoaded) yield return SceneManager.UnloadSceneAsync(scene);

            var operation = SceneManager.LoadSceneAsync(module.sceneName, LoadSceneMode.Additive);
            if (operation != null)
            {
                yield return operation;
                scene = SceneManager.GetSceneByName(module.sceneName);
                active = scene.GetRootGameObjects()
                    .Select(root => root.GetComponent<IModule>())
                    .FirstOrDefault(found => found != null);
            }
            if (active == null) Debug.LogError($"Module '{module.id}' has no loadable scene with an IModule.");
            loading = false;
        }

        public void Follow(SessionState state, Pose eyes)
        {
            if (state == last) return;
            if (state == SessionState.Running && last == SessionState.Paused) active?.Resume();
            else if (state == SessionState.Running) active?.Begin(eyes);
            else if (state == SessionState.Paused) active?.Pause();
            else if (state == SessionState.Stopped) active?.Stop();
            last = state;
        }
    }
}
