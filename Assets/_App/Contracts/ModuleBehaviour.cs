using System.Collections.Generic;
using UnityEngine;

namespace PhysioVR.Contracts
{
    /// <summary>
    /// Base class for modules. At Begin it places itself at the patient's eyes, level and facing the
    /// way they face, and never moves again. Modules work entirely in that frame:
    /// origin = eyes at the start, +X = patient's right, +Y = up, +Z = forward, metres.
    /// </summary>
    public abstract class ModuleBehaviour : MonoBehaviour, IModule
    {
        public Transform Content { get; private set; }
        protected ModuleContext Context { get; private set; }

        public abstract IReadOnlyList<ParameterSpec> Parameters { get; }
        public virtual bool IsComplete => false;
        public virtual string PatientPrompt => "";
        public abstract IReadOnlyList<Metric> Metrics();

        public void Begin(ModuleContext context)
        {
            RemoveContent();
            Context = context;
            transform.SetPositionAndRotation(context.Eyes.position, LevelYaw(context.Eyes.rotation));
            Content = new GameObject("Content").transform;
            Content.SetParent(transform, false);
            OnBegin(context);
        }

        public void Tick(in FrameInput world)
        {
            if (Content == null) return;
            var local = world;
            local.Head = ToLocal(world.Head);
            local.Left.Pose = ToLocal(world.Left.Pose);
            local.Right.Pose = ToLocal(world.Right.Pose);
            OnTick(local);
        }

        public virtual void Pause() { }
        public virtual void Resume() { }

        public void Stop()
        {
            if (Content == null) return;
            OnStop();
            RemoveContent();
        }

        /// <summary>Build the content under <see cref="Content"/> and reset all state.</summary>
        protected abstract void OnBegin(ModuleContext context);

        /// <summary>Poses are in the module frame described on the class.</summary>
        protected abstract void OnTick(in FrameInput local);

        protected virtual void OnStop() { }

        public Pose ToLocal(Pose world)
        {
            var inverse = Quaternion.Inverse(transform.rotation);
            return new Pose(inverse * (world.position - transform.position), inverse * world.rotation);
        }

        public static Quaternion LevelYaw(Quaternion rotation)
        {
            var forward = Vector3.ProjectOnPlane(rotation * Vector3.forward, Vector3.up);
            return forward.sqrMagnitude > 1e-6f ? Quaternion.LookRotation(forward, Vector3.up) : Quaternion.identity;
        }

        void RemoveContent()
        {
            if (Content == null) return;
            if (Application.isPlaying) Destroy(Content.gameObject);
            else DestroyImmediate(Content.gameObject);
            Content = null;
        }
    }
}
