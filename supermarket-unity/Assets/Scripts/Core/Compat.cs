// Physics API names changed in Unity 6 (PhysicMaterial -> PhysicsMaterial, velocity -> linearVelocity,
// drag -> linearDamping). These helpers use the right names for the editor version, so opening the project
// never asks for the automatic API update.
using UnityEngine;
#if UNITY_6000_0_OR_NEWER
using PhysMat = UnityEngine.PhysicsMaterial;
using PhysCombine = UnityEngine.PhysicsMaterialCombine;
#else
using PhysMat = UnityEngine.PhysicMaterial;
using PhysCombine = UnityEngine.PhysicMaterialCombine;
#endif

namespace Supermarket
{
    public static class Phys
    {
        public static void SetVelocity(Rigidbody rb, Vector3 v)
        {
#if UNITY_6000_0_OR_NEWER
            rb.linearVelocity = v;
#else
            rb.velocity = v;
#endif
        }

        public static Vector3 Velocity(Rigidbody rb)
        {
#if UNITY_6000_0_OR_NEWER
            return rb.linearVelocity;
#else
            return rb.velocity;
#endif
        }

        public static void SetDamping(Rigidbody rb, float linear, float angular)
        {
#if UNITY_6000_0_OR_NEWER
            rb.linearDamping = linear;
            rb.angularDamping = angular;
#else
            rb.drag = linear;
            rb.angularDrag = angular;
#endif
        }

        /// <summary>A friction material for boxes and other loose objects.</summary>
        public static void SetFriction(Collider c, float dynamicFriction, float staticFriction, float bounciness)
        {
            if (material == null)
                material = new PhysMat("loose") { dynamicFriction = dynamicFriction, staticFriction = staticFriction, bounciness = bounciness, frictionCombine = PhysCombine.Average };
            c.sharedMaterial = material;
        }

        static PhysMat material;
    }
}
