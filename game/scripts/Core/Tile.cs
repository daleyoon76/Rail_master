namespace RailMaster.Core;

public enum TileType
{
    /// <summary>마주 보는 두 변 연결. 기본 방향: 위-아래.</summary>
    Straight,

    /// <summary>인접한 두 변 연결. 기본 방향: 위-오른쪽.</summary>
    Curve,
}

/// <summary>레일 타일 하나의 상태 (종류 + 회전).</summary>
public sealed class Tile
{
    public TileType Type { get; }

    /// <summary>시계 방향 90° 회전 횟수 (0~3).</summary>
    public int Rotation { get; private set; }

    public Tile(TileType type, int rotation = 0)
    {
        Type = type;
        Rotation = ((rotation % 4) + 4) % 4;
    }

    public void RotateCW() => Rotation = (Rotation + 1) % 4;

    public void RotateCCW() => Rotation = (Rotation + 3) % 4;

    public static Dir BaseConnections(TileType type) => type switch
    {
        TileType.Straight => Dir.Up | Dir.Down,
        TileType.Curve => Dir.Up | Dir.Right,
        _ => Dir.None,
    };

    /// <summary>들어오는 변과 나가는 변으로 타일 종류를 결정.</summary>
    public static TileType TypeFor(Dir entry, Dir exit) =>
        entry == DirUtil.Opposite(exit) ? TileType.Straight : TileType.Curve;

    /// <summary>해당 종류의 타일이 주어진 두 변을 연결하려면 몇 번 시계 방향으로 돌려야 하는지.</summary>
    public static int RotationFor(TileType type, Dir connections)
    {
        for (int r = 0; r < 4; r++)
            if (DirUtil.RotateCW(BaseConnections(type), r) == connections)
                return r;
        throw new System.ArgumentException($"{type} 타일로는 {connections} 연결 불가");
    }

    /// <summary>현재 회전 상태에서 연결된 두 변.</summary>
    public Dir Connections => DirUtil.RotateCW(BaseConnections(Type), Rotation);

    /// <summary>entry 변으로 들어왔을 때 나가는 변. 들어올 수 없으면 null.</summary>
    public Dir? ExitFor(Dir entry)
    {
        var c = Connections;
        if ((c & entry) == 0)
            return null;
        return c & ~entry;
    }
}
