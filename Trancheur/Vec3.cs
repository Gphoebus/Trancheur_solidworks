// Trancheur - complément SolidWorks
// Petit type vecteur 3D (unités SolidWorks API : mètres).
// Phoebus du F.L.A.L.

using System;

namespace Trancheur
{
    /// <summary>Vecteur 3D immuable, utilisé pour les calculs de projection sur la normale du plan.</summary>
    public struct Vec3
    {
        public readonly double X, Y, Z;

        public Vec3(double x, double y, double z) { X = x; Y = y; Z = z; }

        public static Vec3 operator +(Vec3 a, Vec3 b) => new Vec3(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
        public static Vec3 operator -(Vec3 a, Vec3 b) => new Vec3(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
        public static Vec3 operator -(Vec3 a) => new Vec3(-a.X, -a.Y, -a.Z);
        public static Vec3 operator *(Vec3 a, double k) => new Vec3(a.X * k, a.Y * k, a.Z * k);

        /// <summary>Produit scalaire.</summary>
        public double Dot(Vec3 b) => X * b.X + Y * b.Y + Z * b.Z;

        /// <summary>Produit vectoriel.</summary>
        public Vec3 Cross(Vec3 b) => new Vec3(Y * b.Z - Z * b.Y, Z * b.X - X * b.Z, X * b.Y - Y * b.X);

        public double Length => Math.Sqrt(X * X + Y * Y + Z * Z);

        public Vec3 Normalized()
        {
            double l = Length;
            if (l < 1e-12) throw new InvalidOperationException("Vecteur nul : impossible de le normaliser.");
            return new Vec3(X / l, Y / l, Z / l);
        }

        public override string ToString() => $"({X:0.###}; {Y:0.###}; {Z:0.###})";
    }
}
