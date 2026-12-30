using PhysioVR.Contracts;
using UnityEngine;

namespace PhysioVR.Modules.Mirror
{
    /// <summary>
    /// A simple hand as it holds an upright controller: open fingers along +Z, thumb on top (+Y),
    /// palm facing the other hand. Left and right are exact mirror images.
    /// </summary>
    sealed class HandModel
    {
        const float KnuckleBend = 75, MiddleBend = 90; // degrees at full curl

        public readonly Transform Root;
        readonly Transform[] knuckles = new Transform[4], middles = new Transform[4];
        readonly Transform thumb;
        readonly Quaternion thumbOpen, thumbClosed;
        readonly float outward; // x direction of the back of the hand

        public HandModel(Transform parent, string name, Side side)
        {
            outward = side == Side.Right ? 1 : -1;
            Root = Joint(parent, name, Vector3.zero);
            float x = outward * 0.025f; // the palm lies beside the controller handle
            Part(Root, "Palm", new Vector3(x, 0, 0), new Vector3(0.026f, 0.088f, 0.09f));
            Part(Root, "Wrist", new Vector3(x, 0, -0.07f), new Vector3(0.034f, 0.052f, 0.055f));

            for (int i = 0; i < 4; i++) // index finger at the top, little finger at the bottom
            {
                float length = i == 3 ? 0.030f : 0.038f;
                knuckles[i] = Joint(Root, "Finger" + (i + 1), new Vector3(x, (1.5f - i) * 0.0225f, 0.047f));
                Part(knuckles[i], "Near", new Vector3(0, 0, length / 2), new Vector3(0.018f, 0.019f, length));
                middles[i] = Joint(knuckles[i], "Middle", new Vector3(0, 0, length));
                Part(middles[i], "Far", new Vector3(0, 0, length / 2), new Vector3(0.016f, 0.017f, length));
            }

            thumb = Joint(Root, "Thumb", new Vector3(outward * 0.018f, 0.042f, -0.012f));
            Part(thumb, "Segment", new Vector3(0, 0, 0.03f), new Vector3(0.021f, 0.021f, 0.062f));
            thumbOpen = Quaternion.LookRotation(new Vector3(-outward * 0.3f, 0.8f, 0.5f));
            thumbClosed = Quaternion.LookRotation(new Vector3(-outward * 0.7f, 0.15f, 0.7f));
            Curl(0);
        }

        /// <summary>0 = open, 1 = closed.</summary>
        public void Curl(float amount)
        {
            amount = Mathf.Clamp01(amount);
            // Turning about Y by a negative angle moves +Z towards -X, which is the right hand's palm side.
            var knuckle = Quaternion.Euler(0, -outward * KnuckleBend * amount, 0);
            var middle = Quaternion.Euler(0, -outward * MiddleBend * amount, 0);
            for (int i = 0; i < 4; i++)
            {
                knuckles[i].localRotation = knuckle;
                middles[i].localRotation = middle;
            }
            thumb.localRotation = Quaternion.Slerp(thumbOpen, thumbClosed, amount);
        }

        public void Place(Pose pose)
        {
            Root.localPosition = pose.position;
            Root.localRotation = pose.rotation;
        }

        static Transform Joint(Transform parent, string name, Vector3 position)
        {
            var joint = new GameObject(name).transform;
            joint.SetParent(parent, false);
            joint.localPosition = position;
            return joint;
        }

        static void Part(Transform parent, string name, Vector3 position, Vector3 scale) =>
            ModuleKit.Shape(parent, name, PrimitiveType.Cube, position, scale, Colour.Skin);
    }
}
