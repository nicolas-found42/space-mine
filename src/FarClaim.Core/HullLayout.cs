using System.Numerics;
using System.Text.Json.Serialization;

namespace FarClaim.Core;

public readonly record struct HullLayout(ushort Cells, byte ServiceCell, byte BridgeOverride = 0)
{
    public const int Width = 5;
    public const int Height = 3;
    public const int CellCount = Width * Height;
    public const int Stern = 6;
    public const int Bridge = 7;
    public const int Bow = 8;
    public const ushort Keel = (1 << Stern) | (1 << Bridge) | (1 << Bow);
    private const ushort FactoryOutline = Keel | (1 << 2) | (1 << 12);
    public static HullLayout Starter => new(FactoryOutline, 2);

    [JsonIgnore]
    public bool Custom => Cells != 0;
    [JsonIgnore]
    public int Panels => Custom ? BitOperations.PopCount(Cells) - 3 : 0;
    [JsonIgnore]
    public int BridgeCell => BridgeOverride == 0 ? Bridge : BridgeOverride - 1;
    public bool Occupied(int cell) => (uint)cell < CellCount && (Cells & (1 << cell)) != 0;
    [JsonIgnore]
    public bool ServiceClear => Occupied(ServiceCell) && ServiceCell != BridgeCell && ServiceCell / Width != 1 &&
        (ServiceCell % Width == Width - 1 || !Occupied(ServiceCell + 1));

    public HullLayout Toggle(int cell) => (uint)cell >= CellCount || (Keel & (1 << cell)) != 0
        ? this : this with { Cells = (ushort)(Cells ^ (1 << cell)) };

    public bool Valid()
    {
        if (!Custom) return ServiceCell == 0 && BridgeOverride == 0;
        if ((Cells & Keel) != Keel || (Cells >> CellCount) != 0 ||
            Occupied(5) || Occupied(9) || (uint)ServiceCell >= CellCount ||
            !Occupied(BridgeCell) || BridgeCell is Stern or Bow)
            return false;

        var linked = (int)Keel;
        var frontier = linked;
        while (frontier != 0)
        {
            var cell = BitOperations.TrailingZeroCount(frontier);
            frontier &= frontier - 1;
            var neighbors = 0;
            if (cell % Width > 0) neighbors |= 1 << (cell - 1);
            if (cell % Width < Width - 1) neighbors |= 1 << (cell + 1);
            if (cell >= Width) neighbors |= 1 << (cell - Width);
            if (cell < CellCount - Width) neighbors |= 1 << (cell + Width);
            var added = neighbors & Cells & ~linked;
            linked |= added;
            frontier |= added;
        }
        return linked == Cells;
    }

    public int PanelLimit(Hull hull) => hull switch
    {
        Hull.Rig or Hull.Surveyor => 4,
        Hull.Miner or Hull.Dredger or Hull.Escort => 6,
        _ => 8
    };

    public int Changes(HullLayout other) => BitOperations.PopCount((uint)(Cells ^ other.Cells)) +
        (ServiceCell != other.ServiceCell ? 1 : 0) + (BridgeCell != other.BridgeCell ? 1 : 0);
}
