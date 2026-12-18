namespace FarClaim.Core;

public sealed partial class RockBody
{
    public const float MinimumCohesion = .7f;
    public const float MaximumCohesion = 1.3f;
    private const int CohesionLattice = 5;

    // Research note 28: porosity and cohesion vary through the material independently
    // of the outline. A smooth seeded field keyed by the parent rock gives weak, porous
    // patches and dense knots. Remnants keep parent coordinates, so they share the field.
    // A cut visits each queued cell once and creates new bodies. Sample just those
    // cells instead of building a full field for every short-lived fragment.
    public float Cohesion(int cell) => (uint)cell < Size * Size
        ? SampleCohesion(Source, cell % Size + .5f, cell / Size + .5f)
        : 1;

    private static float SampleCohesion(int source, float x, float y)
    {
        float u = x / CohesionLattice, v = y / CohesionLattice;
        int i = (int)u, j = (int)v;
        float fu = Smooth(u - i), fv = Smooth(v - j);
        var top = float.Lerp(Node(source, i, j), Node(source, i + 1, j), fu);
        var bottom = float.Lerp(Node(source, i, j + 1), Node(source, i + 1, j + 1), fu);
        return MinimumCohesion + (MaximumCohesion - MinimumCohesion) * float.Lerp(top, bottom, fv);

        static float Smooth(float t) => t * t * (3 - 2 * t);
    }

    // An integer hash, independent of the outline's xorshift sequence and the campaign RNG.
    private static float Node(int source, int i, int j)
    {
        var h = unchecked((uint)source * 0x9E3779B1u ^ (uint)i * 0x85EBCA6Bu ^ (uint)j * 0xC2B2AE35u ^ 0x27D4EB2Fu);
        h ^= h >> 15;
        h = unchecked(h * 0x2C1B3C6Du);
        h ^= h >> 12;
        h = unchecked(h * 0x297A2D39u);
        h ^= h >> 15;
        return (h >> 8) / 16777215f;
    }
}
