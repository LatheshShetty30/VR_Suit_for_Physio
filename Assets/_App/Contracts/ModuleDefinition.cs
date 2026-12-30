using UnityEngine;

namespace PhysioVR.Contracts
{
    /// <summary>Put one under any Resources/Modules folder and the core lists it.</summary>
    [CreateAssetMenu(menuName = "PhysioVR/Module definition")]
    public sealed class ModuleDefinition : ScriptableObject
    {
        public string id;
        public string version = "0.1";
        public string title;
        public string sceneName;
        public int order;
        [TextArea] public string therapistNote;
    }
}
