using System;

namespace RailMaster.Core;

/// <summary>
/// 프로토타입용 임시 스테이지. 정답 경로를 하나 깔고, 나머지 칸은 랜덤 타일로 채운 뒤 전부 무작위 회전시킨다.
/// 스테이지 데이터 구조(Resource)가 생기면 대체한다.
/// </summary>
public static class PrototypeStage
{
    // 4×4 정답 경로: (0,0)왼쪽 진입 → … → (3,3)오른쪽 탈출
    //   (0,0) 직선 좌-우   (1,0) 곡선 좌-하
    //   (1,1) 직선 상-하   (1,2) 곡선 상-우
    //   (2,2) 직선 좌-우   (3,2) 곡선 좌-하
    //   (3,3) 곡선 상-우
    private static readonly (int x, int y, TileType type)[] SolutionTiles =
    {
        (0, 0, TileType.Straight),
        (1, 0, TileType.Curve),
        (1, 1, TileType.Straight),
        (1, 2, TileType.Curve),
        (2, 2, TileType.Straight),
        (3, 2, TileType.Curve),
        (3, 3, TileType.Curve),
    };

    public static Board Create(int? seed = null)
    {
        var rng = seed is null ? new Random() : new Random(seed.Value);
        const int size = 4;
        var tiles = new Tile[size, size];

        foreach (var (x, y, type) in SolutionTiles)
            tiles[x, y] = new Tile(type, rng.Next(4));

        for (int x = 0; x < size; x++)
        for (int y = 0; y < size; y++)
            tiles[x, y] ??= new Tile(rng.Next(2) == 0 ? TileType.Straight : TileType.Curve, rng.Next(4));

        var board = Board.WithStandardPorts(tiles);

        // 시작하자마자 풀려 있으면 다시 섞는다.
        if (PathValidator.Trace(board).Success)
            return Create(rng.Next());

        return board;
    }
}
