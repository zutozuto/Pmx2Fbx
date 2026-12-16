using UnityEngine;
using System;
using System.Globalization;

namespace PMX2FBX
{
    internal static class BoneFrame
    {
        static Vector3 Mirror(Vector3 v, bool flip) => flip ? new Vector3(v.x,v.y,-v.z) : v;
        public static Quaternion Rotation(PMXBone[] bones,int i,bool flip)
        {
            var b = bones[i];
            Vector3 y = (uint)b.TailIndex < bones.Length ? bones[b.TailIndex].Position-b.Position : b.TailOffset;
            if (y.sqrMagnitude < 1e-8f && (uint)b.GrantIndex < bones.Length)
            {
                var src = bones[b.GrantIndex];
                y = (uint)src.TailIndex < bones.Length ? bones[src.TailIndex].Position-src.Position : src.TailOffset;
            }
            if (y.sqrMagnitude < 1e-8f && b.Children.Count == 1)
                y = bones[b.Children[0]].Position-b.Position;
            if (y.sqrMagnitude < 1e-8f) y = b.FixedAxis;
            if (y.sqrMagnitude < 1e-8f && b.ParentIndex >= 0) y = b.Position-bones[b.ParentIndex].Position;
            if (y.sqrMagnitude < 1e-8f) return Quaternion.identity;
            y = Mirror(y,flip).normalized;
            var z = Vector3.ProjectOnPlane(Mirror(b.AxisZ,flip),y);
            if (z.sqrMagnitude < 1e-6f) z = Vector3.Cross(Mirror(b.AxisX,flip),y);
            if (z.sqrMagnitude < 1e-6f)
                z = Vector3.ProjectOnPlane(Mathf.Abs(y.z) < .999f ? Vector3.forward : Vector3.right,y);
            return Quaternion.LookRotation(z.normalized,y);
        }

        // FBX XYZ Euler rotation, R = Rz * Ry * Rx. Unity's default Euler order is different.
        public static Vector3 XYZ(Quaternion q)
        {
            Matrix4x4 r = Matrix4x4.Rotate(q);
            float cy = Mathf.Sqrt(r.m00*r.m00+r.m10*r.m10);
            return new Vector3(cy > 1e-6f ? Mathf.Atan2(r.m21,r.m22) : Mathf.Atan2(-r.m12,r.m11),
                Mathf.Atan2(-r.m20,cy), cy > 1e-6f ? Mathf.Atan2(r.m10,r.m00) : 0f) * Mathf.Rad2Deg;
        }

        public static string Matrix(Matrix4x4 m)
        {
            var a = new string[16];
            for (int j=0;j<16;j++) a[j]=m[j].ToString("F9",CultureInfo.InvariantCulture);
            return string.Join(",",a);
        }
    }
}
