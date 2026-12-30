using UnityEngine;

namespace PhysioVR.Contracts
{
    public enum Colour { Green, Orange, Blue, Wood, Skin, Grey, Red, White }

    /// <summary>Simple shapes for module content, with materials that are included in the build.</summary>
    public static class ModuleKit
    {
        public static Material Material(Colour colour) => Resources.Load<Material>("ModuleColours/" + colour);

        /// <summary>A primitive without a collider, placed relative to its parent.</summary>
        public static Transform Shape(Transform parent, string name, PrimitiveType type, Vector3 position, Vector3 scale, Colour colour)
        {
            var shape = GameObject.CreatePrimitive(type);
            shape.name = name;
            Object.DestroyImmediate(shape.GetComponent<Collider>());
            shape.transform.SetParent(parent, false);
            shape.transform.localPosition = position;
            shape.transform.localScale = scale;
            Paint(shape.transform, colour);
            return shape.transform;
        }

        public static void Paint(Transform shape, Colour colour) =>
            shape.GetComponent<Renderer>().sharedMaterial = Material(colour);

        /// <summary>Unit vector for an angle from straight ahead: +yaw is right, +pitch is up.</summary>
        public static Vector3 Direction(double yawDeg, double pitchDeg) =>
            Quaternion.Euler((float)-pitchDeg, (float)yawDeg, 0) * Vector3.forward;
    }
}
