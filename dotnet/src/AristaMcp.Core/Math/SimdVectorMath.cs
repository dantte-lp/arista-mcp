using System.Numerics.Tensors;
using System.Runtime.Intrinsics.Arm;
using System.Runtime.Intrinsics.X86;

namespace AristaMcp.Core.Math;

public static class SimdVectorMath
{
    public static string ActiveSimdBackend
    {
        get
        {
            if (Avx512F.IsSupported)
            {
                return "x86_64 AVX-512F";
            }

            if (Avx2.IsSupported)
            {
                return "x86_64 AVX2+FMA";
            }

            if (AdvSimd.Arm64.IsSupported)
            {
                return "ARM64 NEON";
            }

            return "Scalar TensorPrimitives";
        }
    }

    public static void NormalizeInPlace(Span<float> vector)
    {
        float normSq = TensorPrimitives.Dot(vector, vector);
        if (normSq <= 1e-24f)
        {
            return;
        }

        float invNorm = 1.0f / MathF.Sqrt(normSq);
        TensorPrimitives.Multiply(vector, invNorm, vector);
    }
}
